using PitWall.Contracts;

namespace PitWall.Engine;

public enum TyreCompound
{
    Soft,
    Medium,
    Hard,
    Intermediate,
    Wet,
}

public enum RiskAppetite
{
    Conservative,
    Balanced,
    Aggressive,
}

public sealed record DegradationRateCandidate(
    decimal SecondsPerLap,
    decimal Low,
    decimal High,
    int SampleStints,
    int SampleLaps,
    bool Manual);

public sealed record DegradationResolution(
    bool Reliable,
    decimal? SecondsPerLap,
    decimal Low,
    decimal High,
    string Source,
    string Reason,
    int SampleStints,
    int SampleLaps)
{
    public static DegradationResolution Unreliable() =>
        new(false, null, 0m, 0m, "暂无可靠数据", "样本不足或缺少可比数据，不显示精确倍率。", 0, 0);
}

public static class DegradationRateResolver
{
    public const int MinimumStints = 3;
    public const int MinimumCleanLaps = 10;

    public static DegradationResolution Resolve(
        DegradationRateCandidate? manual,
        DegradationRateCandidate? automatic,
        bool manualLocked)
    {
        if (manual is not null)
        {
            Validate(manual);
            return new DegradationResolution(
                true,
                manual.SecondsPerLap,
                manual.Low,
                manual.High,
                "手动倍率",
                manualLocked ? "手动值已锁定，自动更新永不覆盖。" : "手动值优先于自动候选。",
                0,
                0);
        }

        if (automatic is not null &&
            automatic.SampleStints >= MinimumStints &&
            automatic.SampleLaps >= MinimumCleanLaps &&
            automatic.SecondsPerLap >= 0)
        {
            Validate(automatic);
            return new DegradationResolution(
                true,
                automatic.SecondsPerLap,
                automatic.Low,
                automatic.High,
                "自动学习",
                $"来自 {automatic.SampleStints} 个可比 stint、{automatic.SampleLaps} 个干净绿旗圈。",
                automatic.SampleStints,
                automatic.SampleLaps);
        }

        return DegradationResolution.Unreliable() with
        {
            SampleStints = automatic?.SampleStints ?? 0,
            SampleLaps = automatic?.SampleLaps ?? 0,
            Reason = "暂无可靠数据：需要至少 3 个可比 stint 且 10 个干净绿旗圈。",
        };
    }

    private static void Validate(DegradationRateCandidate candidate)
    {
        if (candidate.SecondsPerLap is < 0 or > 0.5m ||
            candidate.Low < 0 ||
            candidate.High < candidate.Low ||
            candidate.Low > candidate.SecondsPerLap ||
            candidate.SecondsPerLap > candidate.High)
        {
            throw new ArgumentOutOfRangeException(nameof(candidate), "每圈损耗倍率必须在 0～0.5 秒/圈且位于区间内。");
        }
    }
}

public sealed record StintPlan(int StartLap, int EndLap, TyreCompound Compound);

public sealed record StrategyPlan(
    string Role,
    int StopCount,
    IReadOnlyList<StintPlan> Stints,
    decimal ExpectedTimeSeconds,
    decimal LowTimeSeconds,
    decimal HighTimeSeconds,
    decimal Confidence,
    string StartingTyre,
    string PitWindows,
    string TyreTarget,
    string FuelTarget,
    string RainPlan,
    string SafetyCarPlan,
    string RuleNotes,
    string Rationale);

public sealed record StrategyInput(
    GameTitle Game,
    RaceKind RaceKind,
    RaceLength RaceLength,
    int TotalLaps,
    bool IsWet,
    string TrackName,
    SamePerformanceState SamePerformance,
    CarPerformanceSnapshot? Performance,
    RiskAppetite Risk,
    DriverPreference Preference,
    decimal BaseLapSeconds,
    decimal PitLaneLossSeconds,
    decimal? FuelPerLapKg,
    DegradationRateCandidate? ManualDegradation,
    DegradationRateCandidate? AutomaticDegradation,
    bool ManualRateLocked);

public sealed record StrategyVersion
{
    public int SchemaVersion { get; init; } = 1;
    public required string Id { get; init; }
    public string StrategyId { get; init; } = string.Empty;
    public int VersionNumber { get; init; }
    public string? ParentVersionId { get; init; }
    public required GameTitle Game { get; init; }
    public required RaceKind RaceKind { get; init; }
    public required RaceLength RaceLength { get; init; }
    public required int TotalLaps { get; init; }
    public required bool IsWet { get; init; }
    public required string TrackName { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public decimal? FuelPerLapKg { get; init; }
    public decimal? BaseLapSeconds { get; init; }
    public required SamePerformanceState SamePerformance { get; init; }
    public string? PerformanceSnapshotId { get; init; }
    public required RiskAppetite Risk { get; init; }
    public required DegradationResolution Degradation { get; init; }
    public required string InputFingerprint { get; init; }
    public required StrategyPlan Primary { get; init; }
    public required StrategyPlan Backup { get; init; }
    public required string Explanation { get; init; }
    public required string Disclaimer { get; init; }
    public IReadOnlyList<string> MissingBasis { get; init; } = [];
}

/// <summary>
/// Deterministic finite-horizon strategy search over legal stop counts and tyre combinations.
/// Primary and at least one backup are retained. Sprint and 5-lap events are never forced to pit.
/// </summary>
public static class StrategyEngine
{
    public const string FixedDisclaimer = "辅助估算，不保证游戏内效果。";
    private static readonly TyreCompound[] DryTyres = [TyreCompound.Soft, TyreCompound.Medium, TyreCompound.Hard];
    private static readonly TyreCompound[] WetTyres = [TyreCompound.Intermediate, TyreCompound.Wet];

    public static StrategyVersion Generate(StrategyInput input, DateTimeOffset createdAt)
    {
        if (input.TotalLaps < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(input), "策略至少需要 2 圈。");
        }

        if (input.BaseLapSeconds <= 0 || input.PitLaneLossSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(input), "基准圈速必须为正且进站损失不能为负。");
        }

        var vector = PerformanceVectorBuilder.Build(input.Performance, input.SamePerformance);
        var degradation = DegradationRateResolver.Resolve(input.ManualDegradation, input.AutomaticDegradation, input.ManualRateLocked);
        var missing = new List<string>(vector.MissingBasis);
        if (!degradation.Reliable) missing.Add(degradation.Reason);
        if (input.FuelPerLapKg is null) missing.Add("缺少每圈燃油消耗，燃油目标保持未知。");
        if (TrackCatalog.Find(input.TrackName) is null) missing.Add("该赛道没有版本化策略资料，使用通用基线。");

        var minimumStops = MinimumStops(input);
        var maximumStops = Math.Min(2, Math.Max(minimumStops, (input.TotalLaps - 1) / 5));
        var compounds = input.IsWet ? WetTyres : DryTyres;
        var candidates = new List<StrategyPlan>();
        for (var stops = minimumStops; stops <= maximumStops; stops++)
        {
            foreach (var startCompound in compounds)
            {
                candidates.Add(BuildPlan(input, stops, startCompound, degradation, vector, "候选", missing));
            }
        }

        var ordered = candidates
            .OrderBy(plan => plan.ExpectedTimeSeconds)
            .ThenBy(plan => plan.StopCount)
            .ThenBy(plan => plan.StartingTyre, StringComparer.Ordinal)
            .ToArray();
        if (ordered.Length < 2)
        {
            throw new InvalidOperationException("无法生成主方案与备选方案。");
        }

        var primary = ordered[0] with { Role = "主方案" };
        var backupSource = ordered.Skip(1).FirstOrDefault(plan =>
            plan.Stints.Select(item => item.Compound).SequenceEqual(primary.Stints.Select(item => item.Compound)) == false ||
            plan.StopCount != primary.StopCount)
            ?? ordered[1];
        var backup = backupSource with { Role = "备选方案" };
        var id = Guid.CreateVersion7().ToString("N");
        return new StrategyVersion
        {
            Id = id,
            StrategyId = id,
            Game = input.Game,
            RaceKind = input.RaceKind,
            RaceLength = input.RaceLength,
            TotalLaps = input.TotalLaps,
  IsWet = input.IsWet,
  FuelPerLapKg = input.FuelPerLapKg,
  BaseLapSeconds = input.BaseLapSeconds,
  TrackName = input.TrackName,
            CreatedAt = createdAt,
            SamePerformance = input.SamePerformance,
            PerformanceSnapshotId = input.Performance?.Id,
            Risk = input.Risk,
            Degradation = degradation,
            InputFingerprint = Fingerprint(input, degradation, vector),
            Primary = primary,
            Backup = backup,
            Explanation =
                $"在可用轮胎与进站次数内按预计总时间排序；{vector.Explanation} 损耗倍率来源：{degradation.Source}。" +
                $"风险偏好 {input.Risk}，偏好取向 {input.Preference.RiskAppetite}。",
            Disclaimer = FixedDisclaimer,
            MissingBasis = missing,
        };
    }

    private static int MinimumStops(StrategyInput input)
    {
        if (input.RaceKind == RaceKind.Sprint || input.TotalLaps <= 5 || input.IsWet)
        {
            return 0;
        }

        return input.RaceLength == RaceLength.FiveLaps ? 0 : 1;
    }

    private static StrategyPlan BuildPlan(
        StrategyInput input,
        int stops,
        TyreCompound startCompound,
        DegradationResolution degradation,
        PerformanceVector vector,
        string role,
        IReadOnlyList<string> missing)
    {
        var stintCount = stops + 1;
        var stints = new List<StintPlan>(stintCount);
        var baseLength = input.TotalLaps / stintCount;
        var remainder = input.TotalLaps % stintCount;
        var lap = 1;
        var compounds = input.IsWet ? WetTyres : DryTyres;
        for (var stintIndex = 0; stintIndex < stintCount; stintIndex++)
        {
            var length = baseLength + (stintIndex >= stintCount - remainder ? 1 : 0);
            var compound = SelectCompound(input, startCompound, stintIndex, length, compounds);
            stints.Add(new StintPlan(lap, lap + length - 1, compound));
            lap += length;
        }

        return CreatePlan(input, stints, stops, degradation, vector, missing, role, null);
    }

    /// <summary>
    /// Builds a bounded what-if plan that forces the first stop after <paramref name="pitLap"/> laps.
    /// It keeps the baseline starting compound and, when possible, stop count; the remaining laps are
    /// redistributed by the same deterministic rules used by the normal generator. This never writes a
    /// strategy version and does not represent the live race state.
    /// </summary>
    public static StrategyPlan GenerateForcedFirstPit(
        StrategyInput input,
        StrategyPlan baseline,
        int pitLap,
        TyreCompound? nextCompound)
    {
        if (pitLap < 1 || pitLap >= input.TotalLaps)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pitLap),
                $"首次进站圈必须在 1～{input.TotalLaps - 1} 圈之间。");
        }

        if (baseline.Stints.Count == 0)
        {
            throw new ArgumentException("基准计划没有可用分段。", nameof(baseline));
        }

        var compounds = input.IsWet ? WetTyres : DryTyres;
        if (nextCompound is { } forcedCompound && !compounds.Contains(forcedCompound))
        {
            throw new ArgumentOutOfRangeException(
                nameof(nextCompound),
                input.IsWet ? "湿地首停后配方只能使用半雨胎或全雨胎。" : "干地首停后配方只能使用软胎、中性胎或硬胎。");
        }

        var vector = PerformanceVectorBuilder.Build(input.Performance, input.SamePerformance);
        var degradation = DegradationRateResolver.Resolve(input.ManualDegradation, input.AutomaticDegradation, input.ManualRateLocked);
        var missing = new List<string>(vector.MissingBasis);
        if (!degradation.Reliable) missing.Add(degradation.Reason);
        if (input.FuelPerLapKg is null) missing.Add("缺少每圈燃油消耗，燃油目标保持未知。");
        if (TrackCatalog.Find(input.TrackName) is null) missing.Add("该赛道没有版本化策略资料，使用通用基线。");

        var startCompound = baseline.Stints[0].Compound;
        var remainingLaps = input.TotalLaps - pitLap;
        var stops = Math.Min(Math.Max(1, baseline.StopCount), remainingLaps);
        var stints = new List<StintPlan>(stops + 1)
        {
            new(1, pitLap, startCompound),
        };
        var baseLength = remainingLaps / stops;
        var remainder = remainingLaps % stops;
        var lap = pitLap + 1;
        for (var index = 0; index < stops; index++)
        {
            var length = baseLength + (index >= stops - remainder ? 1 : 0);
            var compound = index == 0 && nextCompound is { } selected
                ? selected
                : SelectCompound(input, startCompound, index + 1, length, compounds);
            stints.Add(new StintPlan(lap, lap + length - 1, compound));
            lap += length;
        }

        var nextLabel = nextCompound is { } next
            ? CompoundName(next)
            : "由内置规则按剩余长度选择";
        var reason = $"受约束试算：首次进站固定在第 {pitLap} 圈，首停后配方 {nextLabel}；共 {stops} 次进站，" +
                     "其余分段按剩余圈数与风险/偏好由内置规则分配并计算。";
        return CreatePlan(input, stints, stops, degradation, vector, missing, "试算场景", reason);
    }

    private static StrategyPlan CreatePlan(
        StrategyInput input,
        IReadOnlyList<StintPlan> stints,
        int stops,
        DegradationResolution degradation,
        PerformanceVector vector,
        IReadOnlyList<string> missing,
        string role,
        string? reasonOverride)
    {
        var stintCount = stops + 1;
        var rate = degradation.Reliable ? degradation.SecondsPerLap!.Value : 0.07m;
        var lowRate = degradation.Reliable ? degradation.Low : 0.03m;
        var highRate = degradation.Reliable ? degradation.High : 0.14m;
        var central = ExpectedTime(input, stints, stops, rate, vector);
        var low = ExpectedTime(input, stints, stops, lowRate, vector) - 0.6m;
        var high = ExpectedTime(input, stints, stops, highRate, vector) + (degradation.Reliable ? 0.8m : 4.5m);
        var confidence = 0.42m;
        if (degradation.Reliable) confidence += 0.22m;
        if (input.SamePerformance != SamePerformanceState.Unconfirmed) confidence += 0.08m;
        if (vector.Confidence > 0.75m && input.SamePerformance == SamePerformanceState.Disabled) confidence += 0.05m;
        if (input.FuelPerLapKg is not null) confidence += 0.05m;
        if (input.IsWet) confidence -= 0.1m;
        if (missing.Count > 0) confidence -= 0.04m * Math.Min(3, missing.Count);

        var pitWindows = stops == 0
            ? "无需进站（0 停）"
            : string.Join("；", stints.Take(stintCount - 1).Select(stint =>
                $"第 {Math.Max(1, stint.EndLap - 1)}–{Math.Min(input.TotalLaps - 1, stint.EndLap + 1)} 圈"));
        var tyreTarget = string.Join(" → ", stints.Select(item => $"{CompoundName(item.Compound)} L{item.StartLap}-{item.EndLap}"));
        var fuelTarget = input.FuelPerLapKg is null
            ? "未知（缺少每圈油耗）"
            : $"约 {input.FuelPerLapKg.Value:0.00} kg/圈，全程约 {input.FuelPerLapKg.Value * input.TotalLaps + 1m:0.0} kg（含未知安全余量，仅推算）";
        var wetPlan = input.IsWet
            ? "当前为湿地：雨量减弱时优先评估半雨胎窗口，必须依据实际天气与积水反馈。"
            : "若开始降雨：停止升温软胎目标，准备半雨胎，扩大进站窗口并降低对干地损耗的置信。";
        var safetyCarPlan = "若安全车或虚拟安全车出动：优先保养轮胎与燃油，检查当前 stint 目标；是否进站由人工确认。";
        var rules = new List<string>();
        if (input.RaceKind == RaceKind.Sprint)
        {
            rules.Add("冲刺赛不强制进站；是否停站由赛程、规则与条件决定。");
        }

        if (input.TotalLaps <= 5)
        {
            rules.Add("短程不预设必然进站；本方案可包含 0 停。");
        }
        else if (input.RaceKind == RaceKind.Race)
        {
            rules.Add(input.IsWet
                ? "湿地条件不套用干地强制停站假设。"
                : "干地正赛以至少一次停站作为规则基线；具体规则以当前游戏版本为准。");
        }

        var ruleNotes = string.Join(" ", rules);
        var reason = reasonOverride ??
                     $"{(input.IsWet ? "湿地" : "干地")}、{input.RaceKind}、{stops} 次进站、起手 {CompoundName(stints[0].Compound)}；按预计总时间与风险偏好排序。";
        if (reasonOverride is null && vector.ExcludedBySamePerformance)
        {
            reason += " 同性能开启，不把车辆性能差异计入方案。";
        }

        return new StrategyPlan(
            role,
            stops,
            stints,
            Math.Round(central, 2, MidpointRounding.AwayFromZero),
            Math.Round(Math.Min(low, central), 2, MidpointRounding.AwayFromZero),
            Math.Round(Math.Max(high, central), 2, MidpointRounding.AwayFromZero),
            Math.Clamp(confidence, 0.2m, 0.9m),
            CompoundName(stints[0].Compound),
            pitWindows,
            tyreTarget,
            fuelTarget,
            wetPlan,
            safetyCarPlan,
            ruleNotes,
            reason);
    }

    private static decimal ExpectedTime(
        StrategyInput input,
        IReadOnlyList<StintPlan> stints,
        int stops,
        decimal degradationPerLap,
        PerformanceVector vector)
    {
        var time = 0m;
        var riskFactor = input.Risk switch
        {
            RiskAppetite.Aggressive => 1.12m,
            RiskAppetite.Conservative => 0.9m,
            _ => 1m,
        };
        var preferenceFactor = input.Preference.RiskAppetite switch
        {
            "Aggressive" => 1.04m,
            "Conservative" => 0.96m,
            _ => 1m,
        };
        var priorityFactor = input.Preference.Priority switch
        {
            "Tyres" => 0.93m,
            "Fuel" => 1.02m,
            _ => 1m,
        };
        var stopRiskCost = input.Risk switch
        {
            RiskAppetite.Aggressive => 0.25m,
            RiskAppetite.Conservative => 2.2m,
            _ => 0.8m,
        };
        var performanceLapAdjustment = (vector.Overall - 50m) * -0.01m;
        foreach (var stint in stints)
        {
            var length = stint.EndLap - stint.StartLap + 1;
            time += length * (input.BaseLapSeconds + CompoundOffset(stint.Compound, input.IsWet) + performanceLapAdjustment);
            time += degradationPerLap * CompoundDegradationFactor(stint.Compound) * riskFactor * preferenceFactor * priorityFactor * length * (length - 1) / 2m;
            time += Math.Max(0m, length - 3) * Math.Max(0m, (25m - vector.ReliabilityOffset) * 0.01m);
        }

        time += stops * (input.PitLaneLossSeconds + stopRiskCost);
        return time;
    }

    private static decimal CompoundDegradationFactor(TyreCompound compound) => compound switch
    {
        TyreCompound.Soft => 1.65m,
        TyreCompound.Medium => 1.0m,
        TyreCompound.Hard => 0.68m,
        TyreCompound.Intermediate => 1.15m,
        TyreCompound.Wet => 0.85m,
        _ => 1m,
    };

    private static TyreCompound SelectCompound(
        StrategyInput input,
        TyreCompound startCompound,
        int stintIndex,
        int length,
        TyreCompound[] compounds)
    {
        if (stintIndex == 0)
        {
            return startCompound;
        }

        if (input.IsWet)
        {
            return length >= 12 ? TyreCompound.Wet : TyreCompound.Intermediate;
        }

        return input.Risk switch
        {
            RiskAppetite.Aggressive => compounds[stintIndex % 2 == 0 ? 0 : 1],
            RiskAppetite.Conservative => length >= 10 ? TyreCompound.Hard : TyreCompound.Medium,
            _ => length >= 18 ? TyreCompound.Hard : TyreCompound.Medium,
        };
    }

    private static decimal CompoundOffset(TyreCompound compound, bool wet) => compound switch
    {
        TyreCompound.Soft => -0.35m,
        TyreCompound.Medium => 0m,
        TyreCompound.Hard => 0.35m,
        TyreCompound.Intermediate => wet ? 0.2m : 8m,
        TyreCompound.Wet => wet ? 0.9m : 14m,
        _ => 0m,
    };

    private static string CompoundName(TyreCompound compound) => compound switch
    {
        TyreCompound.Soft => "软胎",
        TyreCompound.Medium => "中性胎",
        TyreCompound.Hard => "硬胎",
        TyreCompound.Intermediate => "半雨胎",
        TyreCompound.Wet => "全雨胎",
        _ => compound.ToString(),
    };

    private static string Fingerprint(StrategyInput input, DegradationResolution degradation, PerformanceVector vector)
    {
        var text = string.Join('|',
            input.Game, input.RaceKind, input.RaceLength, input.TotalLaps, input.IsWet,
            input.TrackName, input.SamePerformance, input.Performance?.Id, input.Risk,
            input.Preference.RiskAppetite, input.BaseLapSeconds, input.PitLaneLossSeconds,
            input.FuelPerLapKg, degradation.Source, degradation.SecondsPerLap, vector.Overall);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
