using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server.History;
using PitWall.Server.Rates;
using PitWall.Server.Security;
using PitWall.Storage;
using PitWall.Telemetry;

namespace PitWall.Server.Endpoints;

public static class HistoryEndpoints
{
    public static void MapHistoryEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/history", (SessionStore sessions) =>
        {
            var manifests = sessions.List(out var diagnostics);
            return Results.Ok(new SessionHistoryListDto(
                manifests.Select(ToItem).ToArray(),
                diagnostics.Select(item => item.Message).ToArray()));
        });

        app.MapGet("/api/v1/history/{sessionId}", (string sessionId, SessionStore sessions) =>
        {
            var manifest = sessions.List(out _).SingleOrDefault(item => item.Id == sessionId)
                ?? throw new ApiProblemException(404, "SESSION_NOT_FOUND", "未找到该场比赛记录。", "请刷新历史列表后重试。");
            var directory = sessions.FindSessionDirectory(sessionId)
                ?? throw new ApiProblemException(409, "SESSION_CORRUPT", "该场次目录缺失，原清单仍保留。", "请检查数据目录或从备份恢复。");
            try
            {
                var laps = sessions.ReadCommittedLaps(directory, manifest);
                var events = sessions.ReadCommittedEvents(directory, manifest);
                var semantics = Enum.TryParse<GameTitle>(manifest.Game, ignoreCase: false, out var recordedGame)
                    ? GameSemanticsCatalog.For(recordedGame)
                    : null;
                return Results.Ok(new SessionHistoryDetailDto(
                    ToItem(manifest),
                    laps.Select(lap => new StoredLapDto(
                        lap.LapNumber,
                        lap.LapTimeMs,
                        lap.Sector1Ms,
                        lap.Sector2Ms,
                        lap.Valid,
                        lap.ActualTyreCompound,
                        lap.TyresAgeLaps,
                        lap.FuelRemainingKg,
                        lap.CompletedAt,
                        lap.Simulated,
                        lap.Source,
                        semantics?.DescribeActualTyre(lap.ActualTyreCompound, 0) ?? "未知")).ToArray(),
                    events.Select(item => new StoredEventDto(
                        item.Sequence,
                        item.Type,
                        item.OccurredAt,
                        item.Detail,
                        item.Simulated)).ToArray(),
                    manifest.Segments.Select(item => new StoredSegmentDto(
                        item.Index,
                        item.FileName,
                        item.LengthBytes,
                        item.FrameCount,
                        item.CreatedAt)).ToArray(),
                    ReadSnapshots(directory),
                    SessionReviewService.Read(directory)));
            }
            catch (CorruptDocumentException exception)
            {
                throw new ApiProblemException(409, "SESSION_CORRUPT", exception.Message, "原文件已保留，其他场次仍可读取；请查看诊断或从备份恢复。");
            }
        });

        app.MapPost("/api/v1/history/{sessionId}/ai-summary", async (
            string sessionId,
            SessionReviewService summaries,
            CancellationToken cancellationToken) =>
            Results.Ok(await summaries.GenerateAsync(sessionId, cancellationToken)))
            .RequireCapability(Capability.WriteNonDestructive);

        app.MapDelete("/api/v1/history/{sessionId}", async (
            HttpContext context,
            string sessionId,
            SessionStore sessions,
            RacePlanStore racePlans,
            SessionDeletionAuditLog audit,
            TrackRateStore rates,
            TrackRateService rateService,
            IDataClock clock) =>
        {
            var target = sessions.List(out _).SingleOrDefault(item => item.Id == sessionId)
                ?? throw new ApiProblemException(
                    404,
                    "SESSION_NOT_FOUND",
                    "未找到该场比赛记录。",
                    "请刷新历史列表后重试。");
            var request = await ApiEndpointHelpers.ReadJsonAsync<DeleteHistorySessionRequest>(context);
            if (!request.Confirmed)
            {
                throw new ApiProblemException(
                    400,
                    "DELETE_CONFIRMATION_REQUIRED",
                    "删除比赛记录需要明确确认。",
                    "请在页内确认后再删除；取消不会改动任何资料。");
            }

            if (target.Status == StoredSessionStatus.Active)
            {
                throw new ApiProblemException(
                    409,
                    "SESSION_ACTIVE",
                    "该场次正在记录中，不能删除。",
                    "请先停止接收并等待场次封存，再在历史页删除。");
            }

            SessionManifest removed;
            try
            {
                removed = sessions.DeleteSession(sessionId);
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(
                    409,
                    "SESSION_DELETE_FAILED",
                    exception.Message,
                    "请刷新历史列表，确认该场次已停止记录后重试。");
            }

            var now = clock.UtcNow;
            var racePlanVersionsRemoved = 0;
            string? racePlanCleanupProblem = null;
            try
            {
                racePlanVersionsRemoved = racePlans.DeleteSession(sessionId);
            }
            catch (SessionWriteException exception)
            {
                racePlanCleanupProblem = exception.Message;
            }

            audit.Append(new SessionDeletionAuditEntry(
                now,
                removed.Game,
                removed.TrackName,
                removed.Id,
                removed.Status.ToString(),
                removed.Simulated,
                removed.StartedAt,
                removed.EndedAt,
                removed.Laps.Count,
                removed.Events.Count,
                removed.Segments.Count));

            var refreshed = false;
            var diagnostics = new List<string>();
            string summary;
            if (!Enum.TryParse<GameTitle>(removed.Game, ignoreCase: false, out var game))
            {
                summary = "场次已删除；该游戏标识无法识别，未重算自动倍率。";
            }
            else
            {
                try
                {
                    var cleared = rates.RemoveAutomatic(game, removed.TrackName);
                    var result = rateService.Recompute(new RecomputeRatesRequest(game, removed.TrackName));
                    refreshed = true;
                    summary =
                        $"已清除 {cleared} 个旧自动倍率范围并按剩余场次重建：扫描 {result.SessionsScanned} 场、可用 {result.SessionsEligible} 场、得到 {result.Learned.Count} 个范围。";
                    diagnostics.AddRange(result.Diagnostics);
                }
                catch (Exception exception)
                {
                    summary = $"场次已删除，但自动倍率重算失败，请稍后在备战页手动重新学习：{exception.Message}";
                }
            }

            if (racePlanCleanupProblem is null)
            {
                summary += $" 已清理 {racePlanVersionsRemoved} 个实时计划版本。";
            }
            else
            {
                summary += $" 实时计划版本清理失败：{racePlanCleanupProblem}";
                diagnostics.Add(racePlanCleanupProblem);
            }

            return Results.Ok(new SessionDeletedDto(
                removed.Id,
                game,
                removed.TrackName,
                removed.Status.ToString(),
                removed.StartedAt,
                removed.EndedAt,
                removed.Laps.Count,
                removed.Events.Count,
                removed.Segments.Count,
                now,
                refreshed,
                summary,
                diagnostics,
                audit.LogPath,
                racePlanVersionsRemoved));
        }).RequireCapability(Capability.DeleteSessions);
    }

    private static SessionHistoryItemDto ToItem(SessionManifest manifest)
    {
        if (!Enum.TryParse<GameTitle>(manifest.Game, out var game))
        {
            throw new ApiProblemException(409, "SESSION_CORRUPT", "场次清单包含未知游戏标识。", "请升级程序或从备份恢复。");
        }

        return new SessionHistoryItemDto(
            manifest.Id,
            game,
            manifest.TrackName,
            manifest.SessionType,
            manifest.RaceLength,
            manifest.StartedAt,
            manifest.EndedAt,
            manifest.Status.ToString(),
            manifest.Simulated,
            manifest.IsComplete,
            manifest.Laps.Count,
            manifest.Events.Count,
            manifest.Segments.Count,
            manifest.WeatherCode,
            manifest.AirTemperatureC,
            manifest.TrackTemperatureC,
            manifest.IncompleteReason);
    }

    internal static SessionEmbeddedSnapshotDto? ReadSnapshots(string sessionDirectory)
    {
        var path = SafeNames.ResolveUnderRoot(sessionDirectory, "snapshots", "embedded.v1.json");
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<SessionEmbeddedSnapshotDto>(
                File.ReadAllBytes(path),
                PitWallJson.Options);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
