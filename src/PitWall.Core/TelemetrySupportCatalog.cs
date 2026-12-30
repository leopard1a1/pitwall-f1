using PitWall.Contracts;

namespace PitWall.Core;

/// <summary>
/// One compiled statement of what a game may do in normal operation. Synthetic verification alone,
/// a real-capture flag alone, or an empty evidence reference can never promote F1 23/F1 24 to live.
/// </summary>
public sealed record TelemetrySupportEntry(
    GameTitle Game,
    string DisplayName,
    TelemetrySupportKind SupportKind,
    bool SyntheticFrameVerified,
    bool RealCaptureSigned,
    string CodecVersion,
    string ProtocolSource,
    string CapabilitiesSummary,
    string EvidenceReference,
    bool IsBaselineException = false,
    string? VerificationNote = null);

/// <summary>
/// Immutable, compiled support catalog. Production code uses <see cref="Default"/>; tests may build
/// another validated catalog and inject it through a test host, but settings, HTTP, environment
/// variables and shipped command-line arguments cannot modify an instance.
/// </summary>
public sealed class TelemetrySupportCatalog
{
    private static readonly GameTitle[] RequiredGames = [GameTitle.F1_25, GameTitle.F1_24, GameTitle.F1_23];
    private readonly IReadOnlyDictionary<GameTitle, TelemetrySupportEntry> _entries;

    public TelemetrySupportCatalog(IEnumerable<TelemetrySupportEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var list = entries.ToArray();
        if (list.Length != RequiredGames.Length ||
            list.Select(item => item.Game).Distinct().Count() != RequiredGames.Length ||
            RequiredGames.Any(game => list.All(item => item.Game != game)))
        {
            throw new InvalidOperationException("遥测支持目录必须且只能包含 F1 25、F1 24、F1 23 各一项。");
        }

        foreach (var entry in list)
        {
            Validate(entry);
        }

        _entries = list.ToDictionary(item => item.Game);
        Games = list.OrderBy(item => Array.IndexOf(RequiredGames, item.Game)).ToArray();
    }

    public static TelemetrySupportCatalog Default { get; } = new(
    [
        new(
            GameTitle.F1_25,
            "F1 25",
            TelemetrySupportKind.LiveTelemetry,
            SyntheticFrameVerified: true,
            RealCaptureSigned: false,
            "f1-25-udp/1",
            "EA SPORTS F1 25 UDP specification（社区整理）",
            "Session、Lap Data、Car Telemetry、Car Status、Event、Final Classification；真实抓包尚未签收。",
            "docs/verification/S2.md",
            IsBaselineException: true),
        new(
            GameTitle.F1_24,
            "F1 24",
            TelemetrySupportKind.LocalPlan,
            SyntheticFrameVerified: true,
            RealCaptureSigned: false,
            "f1-24-udp/1",
            "F1 24（2024）公开 UDP 规范",
            "独立 F1 24 Codec 与语义映射；真实抓包尚未签收，正式运行不启用实时解码。",
            "docs/verification/1.0.1/f1-24.md"),
        new(
            GameTitle.F1_23,
            "F1 23",
            TelemetrySupportKind.LiveTelemetry,
            SyntheticFrameVerified: true,
            RealCaptureSigned: true,
            "f1-23-udp/1",
            "F1 23（2023）公开 UDP 规范与前身解析器对照",
            "独立 F1 23 Codec 与语义映射；用户依据真实上海站抓包明确授权签收，覆盖范围与未覆盖场景见证据记录。",
            "docs/verification/1.0.1/f1-23.md",
            VerificationNote: "签收依据为 2026-12-30 上海站真实短程数据，未覆盖完整圈、进站与最终分类。"),
    ]);

    public IReadOnlyList<TelemetrySupportEntry> Games { get; }

    public TelemetrySupportEntry Resolve(GameTitle game) =>
        _entries.TryGetValue(game, out var entry)
            ? entry
            : throw new InvalidOperationException($"支持目录中没有游戏 {game}。");

    public bool LiveTelemetryEnabled(GameTitle game) =>
        Resolve(game).SupportKind == TelemetrySupportKind.LiveTelemetry;

    public int IndexOf(GameTitle game) => Games.ToList().FindIndex(item => item.Game == game);

    public GameTitle GameAt(int index)
    {
        if (index < 0 || index >= Games.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return Games[index].Game;
    }

    public string DescribeOption(GameTitle game)
    {
        var entry = Resolve(game);
        var status = entry.SupportKind == TelemetrySupportKind.LiveTelemetry ? "实时遥测" : "本地方案";
        return $"{entry.DisplayName} · {status}";
    }

    public string DescribeHint(GameTitle game)
    {
        var entry = Resolve(game);
        if (entry.SupportKind == TelemetrySupportKind.LiveTelemetry)
        {
            return entry.RealCaptureSigned
                ? $"{entry.DisplayName} 已按用户确认完成本游戏真实抓包签收，可按该游戏协议接收实时遥测。" +
                  (string.IsNullOrWhiteSpace(entry.VerificationNote) ? string.Empty : " " + entry.VerificationNote)
                : $"{entry.DisplayName} 使用既有入口与标签；真实抓包签收尚未完成，不影响本版其他游戏的本地方案。";
        }

        return $"{entry.DisplayName} 目前仅作为本地方案默认游戏；尚未通过实时遥测所需的全部验证，收到的游戏 UDP 数据不会作为有效遥测解析。";
    }

    public IReadOnlyList<GameTelemetrySupportDto> ToDto() =>
        Games.Select(entry => new GameTelemetrySupportDto(
            entry.Game,
            entry.DisplayName,
            entry.SupportKind,
            entry.SupportKind == TelemetrySupportKind.LiveTelemetry,
            DescribeOption(entry.Game),
            DescribeHint(entry.Game),
            entry.CodecVersion,
            entry.ProtocolSource,
            entry.SyntheticFrameVerified,
            entry.RealCaptureSigned)).ToArray();

    private static void Validate(TelemetrySupportEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.DisplayName) ||
            string.IsNullOrWhiteSpace(entry.CodecVersion) ||
            string.IsNullOrWhiteSpace(entry.ProtocolSource) ||
            string.IsNullOrWhiteSpace(entry.CapabilitiesSummary))
        {
            throw new InvalidOperationException($"{entry.Game} 的支持目录缺少显示名、Codec、协议或能力摘要。");
        }

        var live = entry.SupportKind == TelemetrySupportKind.LiveTelemetry;
        if (entry.Game == GameTitle.F1_25)
        {
            if (!entry.IsBaselineException || !live)
            {
                throw new InvalidOperationException("F1 25 必须保留 1.0.0 基线条目：唯一基线例外且为实时遥测。");
            }

            return;
        }

        if (entry.IsBaselineException)
        {
            throw new InvalidOperationException("基线例外只允许用于 F1 25。");
        }

        var verifiedAndSigned = entry.SyntheticFrameVerified &&
            entry.RealCaptureSigned &&
            !string.IsNullOrWhiteSpace(entry.EvidenceReference);
        if (live != verifiedAndSigned)
        {
            throw new InvalidOperationException(
                $"{entry.Game} 只有合成帧验证、真实抓包签收和证据引用同时成立时才能标为实时遥测。");
        }
    }
}
