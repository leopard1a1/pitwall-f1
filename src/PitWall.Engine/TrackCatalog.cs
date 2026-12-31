using System.Globalization;
using PitWall.Contracts;

namespace PitWall.Engine;

public sealed record TrackFactDefinition(
    string Key,
    string Label,
    string? Value,
    string Unit,
    string Source,
    bool IsProvided,
    bool IsModelValue);

public sealed record TrackCharacteristicDefinition(
    string Key,
    string Label,
    string Unit,
    decimal Value,
    string Source,
    bool IsModelValue,
    string Note);

public sealed record TrackBaselineDefinition(
    string Weather,
    string Name,
    string Source,
    string VerificationNote,
    DateTimeOffset? VerifiedAt,
    IReadOnlyDictionary<string, decimal> Values,
    bool Verified = false);

public sealed record TrackDefinition(
    string Id,
    int Order,
    string Name,
    string OriginalName,
    string GrandPrix,
    string Country,
    string City,
    bool IsAdditional,
    string TrackType,
    IReadOnlyList<string> Aliases,
    decimal? LengthMetres,
    int? Turns,
    int? StandardLaps,
    IReadOnlyList<TrackFactDefinition> Facts,
    IReadOnlyList<TrackCharacteristicDefinition> Characteristics,
    bool CharacteristicsComplete,
    TrackBaselineDefinition? DryBaseline,
    TrackBaselineDefinition? WetBaseline,
    string DryBaselineNote,
    string WetBaselineNote);

/// <summary>
/// Game-specific product track directory. F1 23 has exactly the 26 tracks from PRD 4.3.1;
/// F1 24 and F1 25 keep the legacy 1.0.1 name lists without inheriting F1 23's directory.
/// This is separate from the telemetry raw-track mapping in PitWall.Telemetry.
/// </summary>
public static partial class TrackCatalog
{
    public const string F123TrackCatalogVersion = "f1-23-tracks/1";
    public const string LegacyTrackCatalogVersion = "legacy-tracks/1";
    public const string F123VerificationNote =
        "F1 23 的 26 条主赛道（23 条赛历 + 3 条附加）。身份、长度、弯道数与标准圈数按公开赛历/赛道资料整理并标明来源，尚未做游戏内逐项核对；赛道特性为 PitWall track-model/1 的模型估算，不是游戏官方数据；当前没有经核对的干地或湿地基准。";
    public const string LegacyVerificationNote =
        "F1 24、F1 25 保持 1.0.1 既有名称清单（6 项），不是 F1 23 的 26 条目录；未完成游戏内核对。";

    private const string PublicFactsSource = "公开赛历/赛道资料（2023 赛季口径；未做游戏内逐项核对）";
    private const string UnavailableSource = "未提供";
    private const string ModelSource = "PitWall track-model/1（工程估算，非游戏官方；未做实机核对）";
    private const string ModelNote = "模型值：供后续赛道上下文使用，不等同于游戏事实或官方数据。";
    private const string NoDryBaselineNote = "暂无经核对的干地基准";
    private const string NoWetBaselineNote = "暂无经核对的湿地基准";
    private const string LegacyBaselineNote = "非 F1 23 赛道目录：未提供调校基准";

    public static IReadOnlyList<string> CharacteristicKeys { get; } =
    [
        "low_speed_corners",
        "mid_speed_corners",
        "high_speed_corners",
        "straights",
        "braking_demand",
        "traction_demand",
        "kerb_demand",
        "roughness",
        "tyre_pressure_demand",
        "downforce_demand",
        "tyre_wear",
        "wet_sensitivity",
    ];

    private sealed record TrackModelSeed(
        int LowSpeedCorners,
        int MidSpeedCorners,
        int HighSpeedCorners,
        int Straights,
        int BrakingDemand,
        int TractionDemand,
        int KerbDemand,
        int Roughness,
        int TyrePressureDemand,
        int DownforceDemand,
        int TyreWear,
        int WetSensitivity);

    private static TrackModelSeed S(
        int low,
        int mid,
        int high,
        int straights,
        int braking,
        int traction,
        int kerb,
        int roughness,
        int tyrePressure,
        int downforce,
        int tyreWear,
        int wetSensitivity) =>
        new(low, mid, high, straights, braking, traction, kerb, roughness, tyrePressure, downforce, tyreWear, wetSensitivity);

    private static TrackDefinition Define(
        int order,
        string id,
        string name,
        string originalName,
        string grandPrix,
        string country,
        string city,
        bool isAdditional,
        string[] aliases,
        decimal lengthMetres,
        int turns,
        int standardLaps,
        TrackModelSeed seed)
    {
        var characteristics = BuildCharacteristics(seed);
        var facts = new[]
        {
            ProvidedFact("length", "赛道长度", lengthMetres.ToString("0.#", CultureInfo.InvariantCulture), "m"),
            ProvidedFact("turns", "弯道数", turns.ToString(CultureInfo.InvariantCulture), "个"),
            ProvidedFact("standard_laps", "标准圈数", standardLaps.ToString(CultureInfo.InvariantCulture), "圈"),
            MissingFact("tyre_compounds", "可用轮胎配方"),
            MissingFact("lap_record", "基准圈速"),
            MissingFact("pit_lane_loss", "进站损失"),
        };
        return new TrackDefinition(
            id,
            order,
            name,
            originalName,
            grandPrix,
            country,
            city,
            isAdditional,
            isAdditional ? "附加" : "赛历",
            aliases,
            lengthMetres,
            turns,
            standardLaps,
            facts,
            characteristics,
            characteristics.Count == CharacteristicKeys.Count,
            null,
            null,
            NoDryBaselineNote,
            NoWetBaselineNote);
    }

    private static TrackDefinition Legacy(
        int order,
        string id,
        string name) =>
        new(
            id,
            order,
            name,
            string.Empty,
            "既有名称清单",
            string.Empty,
            string.Empty,
            false,
            "既有",
            [],
            null,
            null,
            null,
            [],
            [],
            false,
            null,
            null,
            LegacyBaselineNote,
            LegacyBaselineNote);

    private static TrackFactDefinition ProvidedFact(string key, string label, string value, string unit) =>
        new(key, label, value, unit, PublicFactsSource, true, false);

    private static TrackFactDefinition MissingFact(string key, string label) =>
        new(key, label, null, string.Empty, UnavailableSource, false, false);

    private static IReadOnlyList<TrackCharacteristicDefinition> BuildCharacteristics(TrackModelSeed seed) =>
    [
        Characteristic("low_speed_corners", "低速弯", "个", seed.LowSpeedCorners),
        Characteristic("mid_speed_corners", "中速弯", "个", seed.MidSpeedCorners),
        Characteristic("high_speed_corners", "高速弯", "个", seed.HighSpeedCorners),
        Characteristic("straights", "直道段数", "段", seed.Straights),
        Characteristic("braking_demand", "制动需求", "0–100", seed.BrakingDemand),
        Characteristic("traction_demand", "牵引需求", "0–100", seed.TractionDemand),
        Characteristic("kerb_demand", "路肩需求", "0–100", seed.KerbDemand),
        Characteristic("roughness", "粗糙度", "0–100", seed.Roughness),
        Characteristic("tyre_pressure_demand", "胎压需求", "0–100", seed.TyrePressureDemand),
        Characteristic("downforce_demand", "下压力需求", "0–100", seed.DownforceDemand),
        Characteristic("tyre_wear", "轮胎损耗", "0–100", seed.TyreWear),
        Characteristic("wet_sensitivity", "湿地敏感度", "0–100", seed.WetSensitivity),
    ];

    private static TrackCharacteristicDefinition Characteristic(string key, string label, string unit, int value) =>
        new(key, label, unit, value, ModelSource, true, ModelNote);

    private static readonly IReadOnlyList<TrackDefinition> F123Tracks =
    [
        Define(1, "bahrain", "巴林国际赛道", "Bahrain International Circuit", "巴林大奖赛", "巴林", "萨基尔", false,
            ["巴林", "Bahrain", "Sakhir", "巴林大奖赛"], 5412m, 15, 57,
            S(7, 6, 2, 3, 82, 76, 58, 54, 68, 55, 78, 42)),
        Define(2, "jeddah", "吉达滨海赛道", "Jeddah Corniche Circuit", "沙特阿拉伯大奖赛", "沙特阿拉伯", "吉达", false,
            ["吉达", "Jeddah", "Jeddah Corniche", "沙特阿拉伯大奖赛", "沙特"], 6174m, 27, 50,
            S(8, 10, 9, 3, 70, 58, 42, 35, 60, 78, 55, 38)),
        Define(3, "albert-park", "阿尔伯特公园赛道", "Albert Park Circuit", "澳大利亚大奖赛", "澳大利亚", "墨尔本", false,
            ["阿尔伯特公园", "Albert Park", "墨尔本", "Melbourne", "澳大利亚大奖赛"], 5278m, 14, 58,
            S(4, 6, 4, 2, 68, 62, 45, 40, 58, 76, 58, 50)),
        Define(4, "baku", "巴库城市赛道", "Baku City Circuit", "阿塞拜疆大奖赛", "阿塞拜疆", "巴库", false,
            ["巴库", "Baku", "Baku City", "阿塞拜疆大奖赛"], 6003m, 20, 51,
            S(9, 7, 4, 2, 84, 78, 52, 58, 62, 48, 60, 36)),
        Define(5, "miami", "迈阿密国际赛车场", "Miami International Autodrome", "迈阿密大奖赛", "美国", "迈阿密", false,
            ["迈阿密", "Miami", "迈阿密国际赛车场", "迈阿密大奖赛"], 5412m, 19, 57,
            S(7, 7, 5, 3, 72, 66, 48, 42, 62, 68, 62, 56)),
        Define(6, "imola", "伊莫拉赛道", "Autodromo Internazionale Enzo e Dino Ferrari", "艾米利亚-罗马涅大奖赛", "意大利", "伊莫拉", false,
            ["伊莫拉", "Imola", "艾米利亚-罗马涅", "艾米利亚-罗马涅大奖赛"], 4909m, 19, 63,
            S(6, 7, 6, 1, 78, 66, 72, 72, 62, 80, 68, 60)),
        Define(7, "monaco", "摩纳哥赛道", "Circuit de Monaco", "摩纳哥大奖赛", "摩纳哥", "蒙特卡洛", false,
            ["摩纳哥", "Monaco", "Monte Carlo", "摩纳哥大奖赛"], 3337m, 19, 78,
            S(13, 5, 1, 1, 72, 88, 60, 66, 54, 95, 48, 47)),
        Define(8, "barcelona", "巴塞罗那-加泰罗尼亚赛道", "Circuit de Barcelona-Catalunya", "西班牙大奖赛", "西班牙", "巴塞罗那", false,
            ["巴塞罗那", "加泰罗尼亚", "Barcelona", "Catalunya", "西班牙大奖赛"], 4657m, 14, 66,
            S(5, 5, 4, 2, 72, 68, 52, 44, 64, 88, 80, 50)),
        Define(9, "canada", "吉尔·维伦纽夫赛道", "Circuit Gilles Villeneuve", "加拿大大奖赛", "加拿大", "蒙特利尔", false,
            ["吉尔·维伦纽夫", "Gilles Villeneuve", "蒙特利尔", "Montreal", "加拿大大奖赛"], 4361m, 14, 70,
            S(6, 4, 4, 2, 84, 78, 66, 50, 60, 70, 58, 48)),
        Define(10, "red-bull-ring", "红牛环", "Red Bull Ring", "奥地利大奖赛", "奥地利", "施皮尔贝格", false,
            ["红牛环", "Red Bull Ring", "施皮尔贝格", "Spielberg", "奥地利大奖赛"], 4318m, 10, 71,
            S(3, 4, 3, 2, 78, 72, 58, 56, 60, 66, 62, 48)),
        Define(11, "silverstone", "银石赛道", "Silverstone Circuit", "英国大奖赛", "英国", "银石", false,
            ["银石", "Silverstone", "英国大奖赛"], 5891m, 18, 52,
            S(4, 6, 8, 2, 74, 64, 54, 50, 66, 84, 78, 68)),
        Define(12, "hungaroring", "亨格罗林赛道", "Hungaroring", "匈牙利大奖赛", "匈牙利", "布达佩斯", false,
            ["亨格罗林", "Hungaroring", "布达佩斯", "Budapest", "匈牙利大奖赛"], 4381m, 14, 70,
            S(7, 5, 2, 1, 64, 72, 50, 52, 56, 82, 64, 46)),
        Define(13, "spa", "斯帕-弗朗科尔尚赛道", "Circuit de Spa-Francorchamps", "比利时大奖赛", "比利时", "斯帕", false,
            ["斯帕", "Spa", "Spa-Francorchamps", "Spa Francorchamps", "比利时大奖赛"], 7004m, 20, 44,
            S(5, 6, 9, 3, 72, 64, 58, 62, 70, 74, 70, 82)),
        Define(14, "zandvoort", "赞德沃特赛道", "Circuit Zandvoort", "荷兰大奖赛", "荷兰", "赞德沃特", false,
            ["赞德沃特", "Zandvoort", "荷兰大奖赛"], 4259m, 14, 72,
            S(6, 5, 3, 1, 68, 70, 62, 58, 60, 86, 62, 58)),
        Define(15, "monza", "蒙扎国家赛车场", "Autodromo Nazionale Monza", "意大利大奖赛", "意大利", "蒙扎", false,
            ["蒙扎", "Monza", "意大利大奖赛"], 5793m, 11, 53,
            S(5, 3, 3, 2, 94, 82, 64, 50, 60, 30, 58, 44)),
        Define(16, "singapore", "滨海湾街道赛道", "Marina Bay Street Circuit", "新加坡大奖赛", "新加坡", "新加坡", false,
            ["新加坡", "滨海湾", "Marina Bay", "Singapore", "新加坡大奖赛"], 4928m, 19, 62,
            S(12, 5, 2, 2, 86, 84, 58, 64, 58, 90, 62, 66)),
        Define(17, "suzuka", "铃鹿国际赛车场", "Suzuka International Racing Course", "日本大奖赛", "日本", "铃鹿", false,
            ["铃鹿", "Suzuka", "日本大奖赛"], 5807m, 18, 53,
            S(5, 5, 8, 2, 76, 68, 58, 52, 64, 86, 76, 64)),
        Define(18, "lusail", "卢赛尔国际赛道", "Lusail International Circuit", "卡塔尔大奖赛", "卡塔尔", "卢赛尔", false,
            ["卢赛尔", "Lusail", "Losail", "卡塔尔大奖赛"], 5419m, 16, 57,
            S(4, 6, 6, 2, 80, 72, 64, 60, 66, 78, 76, 44)),
        Define(19, "cota", "美洲赛道", "Circuit of the Americas", "美国大奖赛", "美国", "奥斯汀", false,
            ["美洲赛道", "COTA", "Circuit of the Americas", "奥斯汀", "Austin", "美国大奖赛"], 5513m, 20, 56,
            S(7, 7, 6, 2, 82, 74, 72, 74, 68, 76, 72, 58)),
        Define(20, "mexico", "罗德里格斯兄弟赛道", "Autódromo Hermanos Rodríguez", "墨西哥城大奖赛", "墨西哥", "墨西哥城", false,
            ["罗德里格斯兄弟", "Hermanos Rodriguez", "墨西哥城", "Mexico City", "墨西哥城大奖赛", "墨西哥大奖赛"], 4304m, 17, 71,
            S(8, 5, 4, 2, 88, 74, 60, 52, 66, 74, 62, 48)),
        Define(21, "interlagos", "若泽·卡洛斯·帕塞赛道（英特拉格斯）", "Autódromo José Carlos Pace", "圣保罗大奖赛", "巴西", "圣保罗", false,
            ["英特拉格斯", "Interlagos", "若泽·卡洛斯·帕塞", "圣保罗", "Sao Paulo", "São Paulo", "圣保罗大奖赛", "巴西大奖赛"], 4309m, 15, 71,
            S(5, 5, 5, 2, 78, 78, 62, 62, 64, 72, 68, 68)),
        Define(22, "las-vegas", "拉斯维加斯大道赛道", "Las Vegas Strip Circuit", "拉斯维加斯大奖赛", "美国", "拉斯维加斯", false,
            ["拉斯维加斯", "Las Vegas", "Vegas", "拉斯维加斯大奖赛"], 6201m, 17, 50,
            S(8, 5, 4, 2, 84, 72, 44, 38, 64, 52, 52, 30)),
        Define(23, "yas-marina", "亚斯码头赛道", "Yas Marina Circuit", "阿布扎比大奖赛", "阿联酋", "阿布扎比", false,
            ["亚斯码头", "Yas Marina", "阿布扎比", "Abu Dhabi", "阿布扎比大奖赛"], 5281m, 16, 58,
            S(7, 5, 4, 2, 74, 70, 56, 42, 62, 70, 60, 40)),
        Define(24, "shanghai", "上海国际赛车场", "Shanghai International Circuit", "附加赛道", "中国", "上海", true,
            ["上海", "Shanghai", "上赛", "上海大奖赛", "中国大奖赛"], 5451m, 16, 56,
            S(5, 5, 6, 2, 80, 70, 58, 48, 64, 76, 72, 60)),
        Define(25, "paul-ricard", "保罗·里卡德赛道", "Circuit Paul Ricard", "附加赛道", "法国", "勒卡斯特莱", true,
            ["保罗里卡德", "保罗·里卡德", "Paul Ricard", "Le Castellet", "卡斯特莱", "法国大奖赛"], 5842m, 15, 53,
            S(5, 5, 5, 3, 76, 68, 60, 46, 64, 72, 68, 52)),
        Define(26, "algarve", "阿尔加维国际赛道", "Autódromo Internacional do Algarve", "附加赛道", "葡萄牙", "波尔蒂芒", true,
            ["阿尔加维", "Portimao", "Portimão", "波尔蒂芒", "葡萄牙大奖赛"], 4653m, 15, 66,
            S(5, 5, 5, 2, 74, 70, 64, 64, 62, 72, 68, 56)),
    ];

    private static readonly IReadOnlyList<TrackDefinition> LegacyTracks =
    [
        Legacy(1, "legacy-bahrain", "巴林国际赛道"),
        Legacy(2, "legacy-shanghai", "上海国际赛车场"),
        Legacy(3, "legacy-silverstone", "银石"),
        Legacy(4, "legacy-monza", "蒙扎"),
        Legacy(5, "legacy-singapore", "新加坡滨海湾"),
        Legacy(6, "legacy-unlisted-test", "未收录测试赛道"),
    ];

    public static IReadOnlyList<TrackDefinition> For(GameTitle game) =>
        game == GameTitle.F1_23 ? F123Tracks : LegacyTracks;

    public static TrackDefinition? FindForGame(GameTitle game, string trackName) =>
        For(game).FirstOrDefault(item => string.Equals(item.Name, trackName, StringComparison.Ordinal));

    public static bool IsCatalogTrack(GameTitle game, string? trackName) =>
        !string.IsNullOrWhiteSpace(trackName) && FindForGame(game, trackName) is not null;

    public static string VersionFor(GameTitle game) =>
        game == GameTitle.F1_23 ? F123TrackCatalogVersion : LegacyTrackCatalogVersion;

    public static string VerificationNoteFor(GameTitle game) =>
        game == GameTitle.F1_23 ? F123VerificationNote : LegacyVerificationNote;

    /// <summary>
    /// A baseline is usable only when it is explicitly verified and every one of the unified
    /// 21 setup fields is present, legal and matches the game's setup catalog. Today no track
    /// has a verified baseline, so callers disable both load buttons with the catalog note.
    /// </summary>
    public static TrackBaselineDefinition? UsableBaseline(TrackDefinition track, bool wet)
    {
        var baseline = wet ? track.WetBaseline : track.DryBaseline;
        if (baseline is null || !baseline.Verified)
        {
            return null;
        }

        var catalog = GameCatalog.For(GameTitle.F1_23);
        if (baseline.Values.Count != catalog.Parameters.Count)
        {
            return null;
        }

        foreach (var definition in catalog.Parameters)
        {
            if (!baseline.Values.TryGetValue(definition.Parameter.ToString(), out var value) ||
                !GameSetupCatalog.IsLegal(definition, value))
            {
                return null;
            }
        }

        return baseline;
    }
}
