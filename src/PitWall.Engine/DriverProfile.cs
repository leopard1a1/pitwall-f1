using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Engine;

public enum ProfileDimension
{
    LapTimeConsistency,
    SpeedVariation,
    Aggression,
    BrakingHabit,
    ThrottleHabit,
    TyreManagement,
    FuelSaving,
    WetPerformance,
    MistakeTendency,
    Overtaking,
    Defending,
}

public enum ProfileDimensionStatus
{
    Available,
    InsufficientSamples,
    UnsupportedByGameData,
}

public sealed record ProfileLap(
    GameTitle Game,
    string SessionId,
    int LapNumber,
    DateTimeOffset CompletedAt,
    uint LapTimeMs,
    bool IsValid,
    bool? IsWet,
    bool Simulated);

public sealed record ProfileDimensionResult(
    ProfileDimension Dimension,
    string Name,
    ProfileDimensionStatus Status,
    decimal? Value,
    string Band,
    int SampleLaps,
    int SampleSessions,
    decimal Confidence,
    IReadOnlyList<string> Basis,
    IReadOnlyList<string> Limitations);

public sealed record DriverProfileVersion
{
    public int SchemaVersion { get; init; } = 1;
    public required string Id { get; init; }
    public required GameTitle Game { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }
    public DateTimeOffset? ClearedAt { get; init; }
    public required int ValidLapCount { get; init; }
    public required int SessionCount { get; init; }
    public required decimal OverallConfidence { get; init; }
    public required string OverallBand { get; init; }
    public required IReadOnlyList<ProfileDimensionResult> Dimensions { get; init; }
}

public sealed record DriverPreference(string RiskAppetite, string Priority)
{
    public static DriverPreference Default { get; } = new("Balanced", "Balanced");

    public DriverPreference WithRisk(string riskAppetite) =>
        this with { RiskAppetite = ValidateRisk(riskAppetite) };

    public DriverPreference WithPriority(string priority) =>
        this with { Priority = ValidatePriority(priority) };

    private static string ValidateRisk(string value) =>
        value is "Conservative" or "Balanced" or "Aggressive"
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), "驾驶取向只能是 Conservative、Balanced 或 Aggressive。");

    private static string ValidatePriority(string value) =>
        value is "Tyres" or "Fuel" or "Balanced"
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), "优先级只能是 Tyres、Fuel 或 Balanced。");
}

/// <summary>
/// Builds an explainable profile only from real, valid, post-clear laps. Fields that the game telemetry
/// cannot support remain explicitly unsupported instead of being invented from lap times.
/// </summary>
public static class DriverProfileCalculator
{
    private const int DefaultMinimumValidLaps = 10;
    private const int DefaultMinimumSessions = 2;

    public static DriverProfileVersion Build(
        string profileId,
        GameTitle game,
        IReadOnlyList<ProfileLap> laps,
        DateTimeOffset generatedAt,
        DateTimeOffset? clearedAt = null,
        bool? wetFilter = null,
        int minimumValidLaps = DefaultMinimumValidLaps,
        int minimumSessions = DefaultMinimumSessions)
    {
        var eligible = laps
            .Where(lap => lap.Game == game &&
                          lap.IsValid &&
                          !lap.Simulated &&
                          lap.LapTimeMs > 0 &&
                          (!clearedAt.HasValue || lap.CompletedAt > clearedAt.Value) &&
                          (!wetFilter.HasValue || (lap.IsWet.HasValue && lap.IsWet.Value == wetFilter.Value)))
            .ToArray();
        var sessions = eligible.Select(lap => lap.SessionId).Distinct(StringComparer.Ordinal).Count();
        var hasEnough = eligible.Length >= minimumValidLaps && sessions >= minimumSessions;
        var overallConfidence = hasEnough
            ? Math.Min(0.9m, 0.35m + eligible.Length * 0.025m + sessions * 0.05m)
            : 0m;
        var dimensions = Enum.GetValues<ProfileDimension>()
            .Select(dimension => BuildDimension(dimension, eligible, hasEnough, minimumValidLaps, minimumSessions))
            .ToArray();

        return new DriverProfileVersion
        {
            Id = profileId,
            Game = game,
            GeneratedAt = generatedAt,
            ClearedAt = clearedAt,
            ValidLapCount = eligible.Length,
            SessionCount = sessions,
            OverallConfidence = overallConfidence,
            OverallBand = !hasEnough ? "样本不足" : overallConfidence >= 0.75m ? "中高" : "中等",
            Dimensions = dimensions,
        };
    }

    private static ProfileDimensionResult BuildDimension(
        ProfileDimension dimension,
        ProfileLap[] eligible,
        bool hasEnough,
        int minimumValidLaps,
        int minimumSessions)
    {
        var name = DimensionName(dimension);
        if (dimension is not (ProfileDimension.LapTimeConsistency or ProfileDimension.SpeedVariation))
        {
            return new ProfileDimensionResult(
                dimension,
                name,
                ProfileDimensionStatus.UnsupportedByGameData,
                null,
                "该游戏接口数据不支持",
                eligible.Length,
                eligible.Select(lap => lap.SessionId).Distinct().Count(),
                0m,
                [],
                ["当前规范数据包不提供判断该维度所需的行为字段，不以圈速猜测。"]);
        }

        if (!hasEnough)
        {
            return new ProfileDimensionResult(
                dimension,
                name,
                ProfileDimensionStatus.InsufficientSamples,
                null,
                "样本不足",
                eligible.Length,
                eligible.Select(lap => lap.SessionId).Distinct().Count(),
                0m,
                [],
                [$"至少需要 {minimumValidLaps} 个有效圈与 {minimumSessions} 场真实数据。"]);
        }

        var seconds = eligible.Select(lap => lap.LapTimeMs / 1000d).ToArray();
        var average = seconds.Average();
        var variance = seconds.Sum(value => (value - average) * (value - average)) / seconds.Length;
        var standardDeviation = Math.Sqrt(variance);
        decimal value;
        string band;
        string limitation;
        if (dimension == ProfileDimension.LapTimeConsistency)
        {
            value = Math.Clamp((decimal)(1d - standardDeviation / average * 10d), 0m, 1m);
            band = value >= 0.8m ? "稳定" : value >= 0.55m ? "中等" : "波动较大";
            limitation = "以圈速标准差相对均值衡量一致性，圈速受赛道、燃油与交通影响，不等同于驾驶能力。";
        }
        else
        {
            var best = seconds.Min();
            var median = seconds.OrderBy(value => value).ElementAt(seconds.Length / 2);
            value = (decimal)Math.Max(0d, median - best);
            band = value <= 0.35m ? "变化小" : value <= 1.0m ? "中等" : "变化较大";
            limitation = "以中位圈速与最快圈的差值观察节奏变化，不能区分交通、天气、燃油与失误原因。";
        }

        var confidence = Math.Min(0.9m, 0.4m + eligible.Length * 0.025m + eligible.Select(lap => lap.SessionId).Distinct().Count() * 0.04m);
        var basis = eligible
            .OrderBy(lap => lap.LapTimeMs)
            .ThenBy(lap => lap.CompletedAt)
            .Take(5)
            .Select(lap => $"{lap.SessionId}:{lap.LapNumber}")
            .ToArray();
        return new ProfileDimensionResult(
            dimension,
            name,
            ProfileDimensionStatus.Available,
            Math.Round(value, 4, MidpointRounding.AwayFromZero),
            band,
            eligible.Length,
            eligible.Select(lap => lap.SessionId).Distinct().Count(),
            confidence,
            basis,
            [limitation, "只使用真实、有效、清理纪元之后且符合干湿筛选的圈。"]);
    }

    private static string DimensionName(ProfileDimension dimension) => dimension switch
    {
        ProfileDimension.LapTimeConsistency => "圈速稳定性",
        ProfileDimension.SpeedVariation => "速度变化",
        ProfileDimension.Aggression => "激进 / 保守",
        ProfileDimension.BrakingHabit => "刹车习惯",
        ProfileDimension.ThrottleHabit => "给油习惯",
        ProfileDimension.TyreManagement => "轮胎管理",
        ProfileDimension.FuelSaving => "燃油节省",
        ProfileDimension.WetPerformance => "雨战表现",
        ProfileDimension.MistakeTendency => "失误倾向",
        ProfileDimension.Overtaking => "超车倾向",
        ProfileDimension.Defending => "防守倾向",
        _ => dimension.ToString(),
    };
}
