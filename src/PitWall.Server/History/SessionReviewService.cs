using System.Text.Json;
using PitWall.Ai;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server.Endpoints;
using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.History;

/// <summary>
/// Builds a bounded post-session fact package, asks the configured AI to summarize only those facts,
/// and falls back to the built-in factual summary when AI is unavailable or its output is invalid.
/// The resulting summary is saved inside the immutable session directory for history review.
/// </summary>
public sealed class SessionReviewService(EngineerAiService ai, SessionStore sessions)
{
    private static readonly string[] SummaryLimitations =
    [
        "总结只使用已提交圈、事件、场次清单与关闭时内嵌副本，不读取原始 UDP 帧明细。",
        "未提供的数据（缺失的轮胎/燃油/对手读数、未记录的进站等）保持未知，不推断为已发生。",
        "AI 输出经过引用与 Schema 校验；不可用或校验失败时使用内置规则摘要（非 AI）。",
    ];

    public async Task<SessionReviewSummaryDto> GenerateAsync(
        string sessionId,
        CancellationToken cancellationToken)
    {
        var manifest = sessions.List(out _).SingleOrDefault(item => item.Id == sessionId)
            ?? throw new ApiProblemException(
                404,
                "SESSION_NOT_FOUND",
                "未找到该场比赛记录。",
                "请刷新历史列表后重试。");
        if (manifest.Status == StoredSessionStatus.Active)
        {
            throw new ApiProblemException(
                409,
                "SESSION_ACTIVE",
                "该场次仍在记录中，不能生成赛后总结。",
                "请先停止接收并等待场次封存，再生成赛后总结。");
        }

        var directory = sessions.FindSessionDirectory(sessionId)
            ?? throw new ApiProblemException(
                409,
                "SESSION_CORRUPT",
                "该场次目录缺失，原清单仍保留。",
                "请检查数据目录或从备份恢复。");

        IReadOnlyList<LapRecord> laps;
        IReadOnlyList<SessionEventRecord> events;
        try
        {
            laps = sessions.ReadCommittedLaps(directory, manifest);
            events = sessions.ReadCommittedEvents(directory, manifest);
        }
        catch (CorruptDocumentException exception)
        {
            throw new ApiProblemException(
                409,
                "SESSION_CORRUPT",
                exception.Message,
                "原文件已保留，其他场次仍可读取；请查看诊断或从备份恢复。");
        }

        var facts = BuildFacts(manifest, laps, events, HistoryEndpoints.ReadSnapshots(directory));
        var result = await ai.AskWithFallbackAsync(
            "请生成这场比赛的赛后总结：概括已提交圈与事件、数据完整状态、关闭时是否内嵌了方案副本以及关键局限。" +
            "只能使用事实包中的内容，不得自行计算或推断未提供的圈速、油耗、轮胎磨损、对手或进站原因。",
            "history",
            facts,
            cancellationToken);
        var byId = facts.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var evidence = result.EvidenceIds
            .Where(byId.ContainsKey)
            .Distinct(StringComparer.Ordinal)
            .Select(id =>
            {
                var fact = byId[id];
                return new SessionReviewEvidenceDto(fact.Id, fact.Source, fact.ObservedAt, fact.Quality, fact.Text);
            })
            .ToArray();
        var summary = new SessionReviewSummaryDto(
            sessionId,
            result.GeneratedAt,
            result.UsedFallback,
            result.State,
            result.Model,
            result.Answer,
            result.EvidenceIds,
            evidence,
            SummaryLimitations,
            result.Error);
        try
        {
            WriteAtomic(directory, summary);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ApiProblemException(
                409,
                "REVIEW_SUMMARY_SAVE_FAILED",
                "赛后总结未能写入场次目录：" + exception.Message,
                "原始圈、事件与内嵌副本未受影响；请检查数据目录权限后重试。");
        }

        return summary;
    }

    public static SessionReviewSummaryDto? Read(string sessionDirectory)
    {
        var path = SafeNames.ResolveUnderRoot(sessionDirectory, "snapshots", "review.v1.json");
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<SessionReviewSummaryDto>(
                File.ReadAllBytes(path),
                PitWallJson.Options);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static List<AiFact> BuildFacts(
        SessionManifest manifest,
        IReadOnlyList<LapRecord> laps,
        IReadOnlyList<SessionEventRecord> events,
        SessionEmbeddedSnapshotDto? snapshot)
    {
        var observedAt = manifest.UpdatedAt;
        var facts = new List<AiFact>
        {
            new(
                "session:identity",
                "场次清单",
                manifest.StartedAt,
                "已提交记录",
                $"场次：{manifest.Game} · {manifest.TrackName} · {manifest.SessionType} · {manifest.RaceLength}；开始 {manifest.StartedAt:yyyy-MM-dd HH:mm:ss zzz}，结束 {manifest.EndedAt:yyyy-MM-dd HH:mm:ss zzz}。"),
            new(
                "session:status",
                "场次清单",
                observedAt,
                manifest.IsComplete ? "完整" : "不完整",
                manifest.IsComplete
                    ? "状态：已收到有效完赛信号（Ended/完整）。"
                    : $"状态：{manifest.Status}；未完成原因：{manifest.IncompleteReason ?? "未提供"}；不得视为正常完赛。"),
            new(
                "session:weather",
                "场次清单",
                observedAt,
                "记录读数",
                $"天气代码：{manifest.WeatherCode}；气温：{(manifest.AirTemperatureC is { } air ? air + "°C" : "未知")}；赛道温度：{(manifest.TrackTemperatureC is { } track ? track + "°C" : "未知")}；原始段：{manifest.Segments.Count} 段；模拟/测试源：{(manifest.Simulated ? "是" : "否")}。"),
        };

        if (laps.Count == 0)
        {
            facts.Add(new AiFact(
                "laps:summary",
                "已提交圈",
                observedAt,
                "缺失",
                "没有已提交圈记录；无法报告圈速。"));
        }
        else
        {
            var timed = laps.Where(item => item.Valid && item.LapTimeMs > 0).ToArray();
            var best = timed.Length == 0 ? null : timed.Min(item => item.LapTimeMs);
            var text = $"已提交 {laps.Count} 圈；有效 {laps.Count(item => item.Valid)} 圈；最后提交圈号 {laps.Max(item => item.LapNumber)}；" +
                       (best is { } bestMs
                           ? $"最快有效圈 {FormatLapMs(bestMs)}。"
                           : "没有带有效圈速的圈，最快圈未知。");
            facts.Add(new AiFact("laps:summary", "已提交圈", observedAt, "已提交记录", text));
        }

        var typeCounts = events
            .GroupBy(item => item.Type, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{group.Key}×{group.Count()}")
            .ToArray();
        facts.Add(new AiFact(
            "events:summary",
            "已提交事件",
            observedAt,
            "已提交记录",
            typeCounts.Length == 0
                ? "没有已提交事件记录。"
                : $"已提交事件 {events.Count} 条：{string.Join("、", typeCounts)}。"));

        var pitLaps = events
            .Where(item => item.Type == "PlayerPitEntry")
            .Select(item => ParsePitLap(item.Detail))
            .Where(item => item is not null)
            .Select(item => item!.Value)
            .Distinct()
            .OrderBy(item => item)
            .ToArray();
        facts.Add(new AiFact(
            "events:pits",
            "遥测 PlayerPitEntry",
            observedAt,
            "游戏状态采样",
            pitLaps.Length > 0
                ? $"记录到玩家进入维修区状态跳变，当前圈为第 {string.Join("、", pitLaps)} 圈；这是 LapData PitStatus 采样，不是官方进站统计。"
                : "没有记录到 PlayerPitEntry；旧场次可能未采集该事件，不能据此判定没有进站。"));
        var safetyCarCount = events.Count(item => item.Type == "SafetyCar");
        facts.Add(new AiFact(
            "events:safety-car",
            "已提交事件",
            observedAt,
            "已提交记录",
            safetyCarCount > 0
                ? $"记录到 {safetyCarCount} 条 SafetyCar（SCAR）事件。"
                : "没有记录到 SafetyCar（SCAR）事件；不等于比赛未出动安全车。"));

        facts.Add(new AiFact(
            "snapshot:embedded",
            "关闭时内嵌副本",
            snapshot?.CapturedAt ?? observedAt,
            snapshot is null ? "缺失" : "已内嵌",
            snapshot is null
                ? "关闭时没有内嵌副本（旧场次或未捕获），不能推断当时的方案版本。"
                : $"关闭时内嵌：就绪方案修订 {snapshot.ReadyPlan?.Revision.ToString() ?? "无"}；调教 v{snapshot.Setup?.VersionNumber.ToString() ?? "无"}；策略 v{snapshot.Strategy?.VersionNumber.ToString() ?? "无"}；车辆性能快照 v{snapshot.Performance?.VersionNumber.ToString() ?? "无"}；实时计划版本 {snapshot.RacePlans.Count} 个；提示 {snapshot.Notes.Count} 条。"));
        facts.Add(new AiFact(
            "limits:scope",
            "PitWall 范围说明",
            observedAt,
            "规则",
            "事实包不包含原始 UDP 帧细节、对手策略、进站时长、轮胎磨损模型或未记录数据；总结不得编造这些内容，也不得把试算/建议当作已发生事实。"));
        return facts;
    }

    private static int? ParsePitLap(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(detail);
            return document.RootElement.TryGetProperty("lap", out var lap) &&
                   lap.TryGetInt32(out var value) &&
                   value > 0
                ? value
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string FormatLapMs(uint milliseconds)
    {
        var minutes = milliseconds / 60_000;
        var seconds = milliseconds % 60_000 / 1_000;
        var millis = milliseconds % 1_000;
        return minutes > 0
            ? $"{minutes}:{seconds:00}.{millis:000}"
            : $"{seconds}.{millis:000} 秒";
    }

    private static void WriteAtomic(string sessionDirectory, SessionReviewSummaryDto summary)
    {
        var folder = SafeNames.ResolveUnderRoot(sessionDirectory, "snapshots");
        Directory.CreateDirectory(folder);
        var target = SafeNames.ResolveUnderRoot(folder, "review.v1.json");
        var temp = SafeNames.ResolveUnderRoot(folder, $"review.v1.json.tmp-{Guid.CreateVersion7():N}");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(summary, PitWallJson.Options);
        File.WriteAllBytes(temp, bytes);
        try
        {
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }
}
