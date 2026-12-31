using PitWall.Contracts;

namespace PitWall.Engine;

/// <summary>
/// Stable field keys for the unified F1-series setup catalog. The old 11-parameter
/// baseline was removed on 2026-12-31 by explicit user decision; persisted data
/// written with it is deleted at startup and is no longer read.
/// </summary>
public enum SetupParameter
{
    FuelLoadKg,
    FrontWing,
    RearWing,
    OnThrottleDifferential,
    OffThrottleDifferential,
    FrontCamber,
    RearCamber,
    FrontToe,
    RearToe,
    FrontSuspension,
    RearSuspension,
    FrontAntiRollBar,
    RearAntiRollBar,
    FrontRideHeight,
    RearRideHeight,
    BrakePressure,
    FrontBrakeDistributionPercent,
    FrontRightTyrePressurePsi,
    FrontLeftTyrePressurePsi,
    RearRightTyrePressurePsi,
    RearLeftTyrePressurePsi,
}

public sealed record SetupParameterDefinition(
    SetupParameter Parameter,
    string Group,
    string Name,
    string Unit,
    int Decimals,
    decimal Minimum,
    decimal Maximum,
    decimal Step,
    bool RainSensitive,
    string Direction,
    string Reason,
    string Tradeoff,
    string? MinimumLabel = null,
    string? MaximumLabel = null,
    bool StepsVerified = false,
    string StepSource = "临时步进，未取得游戏实机核对证据");

public sealed record GameSetupCatalog(
    GameTitle Game,
    string Version,
    bool VerifiedByGameUi,
    string VerificationNote,
    IReadOnlyList<SetupParameterDefinition> Parameters)
{
    public static bool IsLegal(SetupParameterDefinition definition, decimal value)
    {
        if (value < definition.Minimum || value > definition.Maximum)
        {
            return false;
        }

        var steps = (value - definition.Minimum) / definition.Step;
        return steps == decimal.Truncate(steps);
    }

    public SetupParameterDefinition Definition(SetupParameter parameter) =>
        Parameters.Single(item => item.Parameter == parameter);
}

/// <summary>
/// The F1 series shares one setup catalog (20 vehicle parameters + fuel load).
/// Ranges/names/units follow the 1.1.0 product decision. Legal discrete steps have
/// not yet been checked against the real games, so every field is explicitly marked
/// unverified and uses a temporary display-precision step.
/// </summary>
public static class GameCatalog
{
    public const string UnifiedCatalogVersion = "f1-series-setup-unified/2";
    public const string UnifiedVerificationNote =
        "F1 系列（F1 23／F1 24／F1 25）统一使用 21 项目录。名称、单位、范围与显示精度按产品口径；合法离散步进尚未取得游戏实机逐项核对证据，当前为临时步进，未标记“已核对”。";

    private static readonly IReadOnlyList<SetupParameterDefinition> UnifiedParameters =
    [
        new(SetupParameter.FrontWing, "空气动力学", "前翼气动设置", "", 0, 0m, 50m, 1m, true,
            "数值越大，翼片角度越大",
            "前翼角度影响前轴下压力与转向响应。",
            "角度过大会增加阻力并可能让后轴更活跃。"),
        new(SetupParameter.RearWing, "空气动力学", "尾翼气动设置", "", 0, 0m, 50m, 1m, true,
            "数值越大，翼片角度越大",
            "尾翼角度用于稳定后轴与高速平衡。",
            "更高尾翼增加下压力，也增加直道阻力。"),
        new(SetupParameter.OnThrottleDifferential, "变速箱", "油门差速器调节", "%", 0, 50m, 100m, 1m, false,
            "50 已解锁、100 已锁定；越高越锁死",
            "出弯时调节后轴牵引与转向倾向。",
            "更高值偏稳定，但可能增加出弯推头。"),
        new(SetupParameter.OffThrottleDifferential, "变速箱", "非油门差速器调节", "%", 0, 50m, 100m, 1m, false,
            "50 已解锁、100 已锁定；越高越锁死",
            "入弯收油时影响后轴稳定性。",
            "更低值更灵活，但收油时后轴更易滑动。"),
        new(SetupParameter.FrontCamber, "悬挂几何", "前轮垂直倾角", "°", 2, -3.50m, -2.50m, 0.01m, false,
            "数值越小，负外倾越大",
            "前轮外倾影响前轴横向抓地与转向响应。",
            "更大的负外倾可提高弯中抓地，但会牺牲直线制动与轮胎内侧温度。"),
        new(SetupParameter.RearCamber, "悬挂几何", "后轮垂直倾角", "°", 2, -2.00m, -1.00m, 0.01m, false,
            "数值越小，负外倾越大",
            "后轮外倾影响后轴横向抓地与出弯牵引。",
            "更大的负外倾可提高弯中稳定性，但会减少直线牵引。"),
        new(SetupParameter.FrontToe, "悬挂几何", "前轮前束", "°", 2, 0.00m, 0.10m, 0.01m, false,
            "数值越大，前束角越大",
            "前轮前束影响直线稳定性与入弯响应。",
            "前束值过大会增加轮胎拖曳与磨损。"),
        new(SetupParameter.RearToe, "悬挂几何", "后轮前束", "°", 2, 0.10m, 0.30m, 0.01m, false,
            "数值越大，前束角越大",
            "后轮前束影响后轴直线稳定性与转向倾向。",
            "后束值过大会降低直道效率并增加轮胎磨损。"),
        new(SetupParameter.FrontSuspension, "悬挂", "前悬挂", "", 0, 1m, 41m, 1m, false,
            "数值越大越硬",
            "前悬挂硬度影响前轴侧倾支撑与路肩响应。",
            "更硬的前悬挂响应更快，但在颠簸和路肩上可能损失抓地。",
            "软 1", "硬 41"),
        new(SetupParameter.RearSuspension, "悬挂", "后悬挂", "", 0, 1m, 41m, 1m, false,
            "数值越大越硬",
            "后悬挂硬度影响后轴侧倾支撑与出弯稳定性。",
            "更硬的后悬挂可稳定车身，但可能降低机械抓地。",
            "软 1", "硬 41"),
        new(SetupParameter.FrontAntiRollBar, "悬挂", "前防倾杆", "", 0, 1m, 21m, 1m, false,
            "数值越大越硬",
            "决定前轴侧倾刚度与转向响应。",
            "更硬的前轴响应更快，但颠簸路面可能损失抓地。",
            "软 1", "硬 21"),
        new(SetupParameter.RearAntiRollBar, "悬挂", "后防倾杆", "", 0, 1m, 21m, 1m, false,
            "数值越大越硬",
            "决定后轴侧倾刚度与出弯稳定性。",
            "更硬的后轴更灵活，但可能引发转向过度。",
            "软 1", "硬 21"),
        new(SetupParameter.FrontRideHeight, "悬挂", "前轮车身高度", "", 0, 30m, 50m, 1m, true,
            "数值越大，车身越高",
            "车身高度影响底板下压力与颠簸容忍度。",
            "更低带来更多下压力，但更容易触底。"),
        new(SetupParameter.RearRideHeight, "悬挂", "后轮车身高度", "", 0, 30m, 50m, 1m, true,
            "数值越大，车身越高",
            "后轮车身高度调节底板倾角与后轴稳定性。",
            "过低可能触底，过高会损失下压力。"),
        new(SetupParameter.BrakePressure, "刹车", "刹车压力", "%", 0, 80m, 100m, 1m, false,
            "数值越大，最大刹车压力越大",
            "刹车压力决定最大制动力。",
            "更高刹车压力可缩短制动距离，但更容易锁死。"),
        new(SetupParameter.FrontBrakeDistributionPercent, "刹车", "前轮刹车分配", "%", 0, 50m, 70m, 1m, true,
            "数值越大，前轴分配越高",
            "调节前后制动力分配。",
            "更多前分配更稳定，但过多会增加前轮锁死。"),
        new(SetupParameter.FrontRightTyrePressurePsi, "轮胎", "右前胎压", "psi", 1, 22.0m, 25.0m, 0.1m, true,
            "数值越大，胎压越高",
            "右前胎压影响该轮接地面积、温度与响应。",
            "更高胎压降低滚动阻力但减少抓地；四个轮位独立调整。"),
        new(SetupParameter.FrontLeftTyrePressurePsi, "轮胎", "左前胎压", "psi", 1, 22.0m, 25.0m, 0.1m, true,
            "数值越大，胎压越高",
            "左前胎压影响该轮接地面积、温度与响应。",
            "更高胎压降低滚动阻力但减少抓地；四个轮位独立调整。"),
        new(SetupParameter.RearRightTyrePressurePsi, "轮胎", "右后胎压", "psi", 1, 20.0m, 23.0m, 0.1m, true,
            "数值越大，胎压越高",
            "右后胎压影响该轮接地面积、温度与稳定性。",
            "更高胎压降低滚动阻力但减少抓地；四个轮位独立调整。"),
        new(SetupParameter.RearLeftTyrePressurePsi, "轮胎", "左后胎压", "psi", 1, 20.0m, 23.0m, 0.1m, true,
            "数值越大，胎压越高",
            "左后胎压影响该轮接地面积、温度与稳定性。",
            "更高胎压降低滚动阻力但减少抓地；四个轮位独立调整。"),
        new(SetupParameter.FuelLoadKg, "载油量", "载油量", "公斤", 0, 5m, 110m, 1m, false,
            "数值越大，燃油质量越大",
            "载油量是准备输入，影响总重、加速与制动表现。",
            "更多燃油可延长可跑圈数，但增加重量；可跑圈数需有赛道、赛程与消耗依据，载油量不等同于实时剩余燃油。"),
    ];

    public static IReadOnlyList<GameSetupCatalog> All { get; } = Enum.GetValues<GameTitle>()
        .Select(game => new GameSetupCatalog(
            game,
            UnifiedCatalogVersion,
            false,
            UnifiedVerificationNote,
            UnifiedParameters))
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

public static partial class TrackCatalog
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
