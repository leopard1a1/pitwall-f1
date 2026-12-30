using PitWall.Contracts;

namespace PitWall.Engine;

public enum SetupParameter
{
    FrontWing,
    RearWing,
    OnThrottleDifferential,
    OffThrottleDifferential,
    FrontAntiRollBar,
    RearAntiRollBar,
    FrontRideHeight,
    RearRideHeight,
    BrakeBiasPercent,
    FrontTyrePressurePsi,
    RearTyrePressurePsi,
}

public sealed record SetupParameterDefinition(
    SetupParameter Parameter,
    string Name,
    decimal Minimum,
    decimal Maximum,
    decimal Step,
    bool RainSensitive,
    string Reason,
    string Tradeoff);

public sealed record GameSetupCatalog(
    GameTitle Game,
    string Version,
    bool VerifiedByGameUi,
    IReadOnlyList<SetupParameterDefinition> Parameters);

/// <summary>
/// Versioned setup ranges. The values are an engineering baseline pending the real game catalog review;
/// no code assumes a range outside this catalog, and the UI must show the unverified source status.
/// </summary>
public static class GameCatalog
{
    private static readonly IReadOnlyList<SetupParameterDefinition> Baseline =
    [
        new(SetupParameter.FrontWing, "前翼", 0m, 50m, 1m, true, "前翼角度影响前轴下压力与转向响应。", "角度过大会增加阻力并可能让后轴更活跃。"),
        new(SetupParameter.RearWing, "后翼", 0m, 50m, 1m, true, "后翼角度用于稳定后轴与高速平衡。", "更高后翼增加下压力，也增加直道阻力。"),
        new(SetupParameter.OnThrottleDifferential, "油门差速", 10m, 100m, 5m, false, "出弯时调节后轴牵引与转向倾向。", "更高值偏稳定，但可能增加出弯推头。"),
        new(SetupParameter.OffThrottleDifferential, "收油差速", 10m, 100m, 5m, false, "入弯收油时影响后轴稳定性。", "更低值更灵活，但收油时后轴更易滑动。"),
        new(SetupParameter.FrontAntiRollBar, "前防倾杆", 1m, 11m, 1m, false, "决定前轴侧倾刚度与转向响应。", "更硬的前轴响应更快，但颠簸路面可能损失抓地。"),
        new(SetupParameter.RearAntiRollBar, "后防倾杆", 1m, 11m, 1m, false, "决定后轴侧倾刚度与出弯稳定性。", "更硬的后轴更灵活，但可能引发转向过度。"),
        new(SetupParameter.FrontRideHeight, "前离地高度", 1m, 11m, 1m, true, "离地高度影响底板下压力与颠簸容忍度。", "更低带来更多下压力，但更容易触底。"),
        new(SetupParameter.RearRideHeight, "后离地高度", 1m, 11m, 1m, true, "后离地高度调节底板倾角与后轴稳定性。", "过低可能触底，过高会损失下压力。"),
        new(SetupParameter.BrakeBiasPercent, "刹车偏置", 50m, 70m, 0.5m, true, "调节前后制动力分配。", "更多前偏置更稳定，但过多会增加前轮锁死。"),
        new(SetupParameter.FrontTyrePressurePsi, "前轮胎压", 20m, 26m, 0.1m, true, "影响前轮接地面积、温度与响应。", "更高胎压降低滚动阻力但减少抓地。"),
        new(SetupParameter.RearTyrePressurePsi, "后轮胎压", 20m, 26m, 0.1m, true, "影响后轮接地面积、温度与稳定性。", "更高胎压降低滚动阻力但减少抓地。"),
    ];

    public static IReadOnlyList<GameSetupCatalog> All { get; } = Enum.GetValues<GameTitle>()
        .Select(game => new GameSetupCatalog(game, $"{game.ToString().ToLowerInvariant()}-setup-baseline/1", false, Baseline))
        .ToArray();

    public static GameSetupCatalog For(GameTitle game) =>
        All.Single(item => item.Game == game);
}

public sealed record TrackProfile(
    GameTitle Game,
    string TrackName,
    decimal? LengthMetres,
    decimal? PitLaneLossSeconds,
    string Source,
    bool IsProfileVerified);

public static class TrackCatalog
{
    private static readonly IReadOnlyDictionary<string, TrackProfile> Known = new[]
    {
        new TrackProfile(GameTitle.F1_25, "巴林国际赛道", 5412m, 22m, "版本化目录基线，未完成全量游戏核对", false),
        new TrackProfile(GameTitle.F1_25, "上海国际赛车场", 5451m, 23m, "版本化目录基线，未完成全量游戏核对", false),
        new TrackProfile(GameTitle.F1_25, "银石", 5891m, 21m, "版本化目录基线，未完成全量游戏核对", false),
        new TrackProfile(GameTitle.F1_25, "蒙扎", 5793m, 23m, "版本化目录基线，未完成全量游戏核对", false),
        new TrackProfile(GameTitle.F1_25, "新加坡滨海湾", 4940m, 25m, "版本化目录基线，未完成全量游戏核对", false),
    }.ToDictionary(item => item.TrackName, StringComparer.Ordinal);

    public static TrackProfile? Find(string trackName) => Known.GetValueOrDefault(trackName);
}

