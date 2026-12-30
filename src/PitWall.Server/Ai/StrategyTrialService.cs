using System.Text.Json;
using PitWall.Contracts;
using PitWall.Engine;
using PitWall.Server.Endpoints;
using PitWall.Server.Security;
using PitWall.Server.Rates;
using PitWall.Storage;

namespace PitWall.Server.Ai;

internal sealed record ResolvedStrategyBase(
    StrategyVersion Stored,
    StrategyInput Input,
    GenerateStrategyRequest Request);

/// <summary>
/// Built-in trial calculator. It never writes a strategy version: both the workbench trial and an AI
/// proposal only compare the current saved base against the same engine re-run with typed adjustments.
/// </summary>
internal sealed class StrategyTrialService(StrategyStore strategies, GarageStore garage, TrackRateService rates)
{
    private readonly StrategyStore _strategies = strategies;
    private readonly GarageStore _garage = garage;
    private readonly TrackRateService _rates = rates;

    public ResolvedStrategyBase ResolveBaseline(string? baseVersionId, GenerateStrategyRequest? request)
    {
        if (string.IsNullOrWhiteSpace(baseVersionId) || request is null || string.IsNullOrWhiteSpace(request.StrategyId))
        {
            throw new ApiProblemException(
                400,
                "TRIAL_BASE_REQUIRED",
                "试算必须引用已保存的策略版本和基准输入。",
                "请先保存策略版本，再从最新版本发起试算。");
        }

        IReadOnlyList<StrategyVersion> chain;
        try
        {
            chain = _strategies.ListChain(request.Game, request.TrackName, request.StrategyId);
        }
        catch (CorruptDocumentException exception)
        {
            throw new ApiProblemException(
                409,
                "STRATEGY_HISTORY_CORRUPT",
                "策略历史中存在损坏版本，无法校验试算基准。",
                "请先处理策略历史诊断后重试：" + exception.Message);
        }

        var stored = chain.SingleOrDefault(item => item.Id == baseVersionId)
            ?? throw new ApiProblemException(
                404,
                "TRIAL_BASE_NOT_FOUND",
                "试算引用的策略版本不存在。",
                "请刷新策略历史并重新选择最新版本。");
        if (chain[^1].Id != stored.Id)
        {
            throw new ApiProblemException(
                409,
                "TRIAL_BASE_NOT_LATEST",
                "试算基准不是该策略的最新版本，可能已被其他操作更新。",
                "请刷新策略历史并基于最新版本重新生成试算。");
        }

        var input = StrategyRequests.BuildInput(request, _garage, _rates);
        var generated = StrategyRequests.GenerateFromInput(input, DateTimeOffset.UnixEpoch);
        if (!Matches(generated, stored))
        {
            throw new ApiProblemException(
                409,
                "TRIAL_BASE_MISMATCH",
                "基准输入与已保存的策略版本不一致，试算已拒绝。",
                "请重新加载最新策略版本对应的输入后再试算。");
        }

        return new ResolvedStrategyBase(stored, input, request);
    }

    public StrategyTrialResultDto RunTrial(
        ResolvedStrategyBase resolved,
        StrategyTrialAdjustmentsDto? adjustments,
        DateTimeOffset now)
    {
        ValidateAdjustments(adjustments);
        var adjustedInput = ApplyAdjustments(resolved.Input, adjustments!);
        var optimized = StrategyRequests.GenerateFromInput(adjustedInput, now);
        var forcedPitLap = adjustments!.PitAtLap;
        var nextCompound = ParseCompound(adjustments.NextCompound);
        if (nextCompound is not null && forcedPitLap is null)
        {
            if (optimized.Primary.StopCount == 0)
            {
                throw Invalid("基准主方案没有进站，换首停后配方还需指定首次进站圈位。");
            }

            forcedPitLap = optimized.Primary.Stints[0].EndLap;
        }

        var trial = optimized;
        if (forcedPitLap is { } pitLap)
        {
            trial = optimized with
            {
                Primary = StrategyEngine.GenerateForcedFirstPit(adjustedInput, optimized.Primary, pitLap, nextCompound),
                Backup = StrategyEngine.GenerateForcedFirstPit(adjustedInput, optimized.Backup, pitLap, nextCompound),
            };
        }

        return BuildResult(
            resolved.Stored,
            resolved.Input,
            adjustedInput,
            trial,
            adjustments,
            forcedPitLap,
            nextCompound,
            now);
    }

    /// <summary>Re-runs the typed adjustment for adoption and returns the new version to save in the same chain.</summary>
    public StrategyVersion CreateAdjustedVersion(
        GenerateStrategyRequest baseRequest,
        StrategyTrialAdjustmentsDto? adjustments,
        string strategyId,
        DateTimeOffset now)
    {
        ValidateAdjustments(adjustments);
        if (adjustments is not null &&
            (adjustments.ExtraLaps is not null ||
             adjustments.PitAtLap is not null ||
             adjustments.NextCompound is not null))
        {
            throw new ApiProblemException(
                409,
                "TRIAL_SCENARIO_NOT_ADOPTABLE",
                "动态试算场景不能直接采用为策略版本。",
                "再跑 N 圈、指定首次进站圈位或首停后配方只用于比较估算；如需保存正式策略，请按目标赛程/赛制重新生成并保存。");
        }

        var input = StrategyRequests.BuildInput(baseRequest, _garage, _rates);
        var adjustedInput = ApplyAdjustments(input, adjustments!);
        return StrategyRequests.GenerateFromInput(adjustedInput, now) with { StrategyId = strategyId };
    }

    public static void ValidateAdjustments(StrategyTrialAdjustmentsDto? adjustments)
    {
        if (adjustments is null || adjustments.IsEmpty)
        {
            throw new ApiProblemException(
                400,
                "TRIAL_ADJUSTMENTS_REQUIRED",
                "试算至少需要一项类型化调整。",
                "请指定风险、保胎/省油目标、基准圈速、进站损失、每圈油耗或手动损耗倍率中的至少一项。");
        }

        if (adjustments.Risk is not null &&
            !StrategyTrialText.RiskOptions.Contains(adjustments.Risk, StringComparer.Ordinal))
        {
            throw Invalid("风险选项无效。");
        }

        if (adjustments.PreferencePriority is not null &&
            !StrategyTrialText.PriorityOptions.Contains(adjustments.PreferencePriority, StringComparer.Ordinal))
        {
            throw Invalid("保胎/省油/均衡目标选项无效。");
        }

        if (adjustments.LapDeltaSeconds is { } lapDelta &&
            Math.Abs(lapDelta) > StrategyTrialText.MaxAbsLapDeltaSeconds)
        {
            throw Invalid($"基准圈速调整必须在 ±{StrategyTrialText.MaxAbsLapDeltaSeconds} 秒/圈以内。");
        }

        if (adjustments.PitLaneDeltaSeconds is { } pitDelta &&
            (pitDelta < StrategyTrialText.MinPitLaneDeltaSeconds || pitDelta > StrategyTrialText.MaxPitLaneDeltaSeconds))
        {
            throw Invalid($"进站损失调整必须在 {StrategyTrialText.MinPitLaneDeltaSeconds}～{StrategyTrialText.MaxPitLaneDeltaSeconds} 秒/次以内。");
        }

        if (adjustments.FuelPerLapKg is { } fuel &&
            (fuel < StrategyTrialText.MinFuelPerLapKg || fuel > StrategyTrialText.MaxFuelPerLapKg))
        {
            throw Invalid($"每圈油耗必须在 {StrategyTrialText.MinFuelPerLapKg}～{StrategyTrialText.MaxFuelPerLapKg} kg/圈以内。");
        }

        if (adjustments.ExtraLaps is { } extraLaps &&
            (extraLaps < 1 || extraLaps > StrategyTrialText.MaxExtraLaps))
        {
            throw Invalid($"再跑圈数必须在 1～{StrategyTrialText.MaxExtraLaps} 圈以内。");
        }

        if (adjustments.PitAtLap is { } pitAtLap && pitAtLap < 1)
        {
            throw Invalid("指定首次进站圈必须为正整数。");
        }

        if (adjustments.NextCompound is not null &&
            !StrategyTrialText.CompoundOptions.Contains(adjustments.NextCompound, StringComparer.Ordinal))
        {
            throw Invalid("首停后配方无效。");
        }

        var rateCount = new[]
        {
            adjustments.DegradationSecondsPerLap,
            adjustments.DegradationLow,
            adjustments.DegradationHigh,
        }.Count(value => value.HasValue);
        if (rateCount is not (0 or 3))
        {
            throw Invalid("手动损耗倍率必须同时提供中心值、下限和上限。");
        }

        if (rateCount == 3)
        {
            var central = adjustments.DegradationSecondsPerLap!.Value;
            var low = adjustments.DegradationLow!.Value;
            var high = adjustments.DegradationHigh!.Value;
            if (central < 0 ||
                low < 0 ||
                high > StrategyTrialText.MaxDegradationSeconds ||
                low > central ||
                central > high)
            {
                throw Invalid($"手动损耗倍率必须在 0～{StrategyTrialText.MaxDegradationSeconds} 秒/圈且满足 下限 ≤ 中心值 ≤ 上限。");
            }
        }
    }

    private static StrategyInput ApplyAdjustments(StrategyInput input, StrategyTrialAdjustmentsDto adjustments)
    {
        var risk = input.Risk;
        if (adjustments.Risk is not null)
        {
            risk = Enum.Parse<RiskAppetite>(adjustments.Risk, ignoreCase: false);
        }

        var preference = input.Preference;
        if (adjustments.PreferencePriority is not null)
        {
            preference = preference.WithPriority(adjustments.PreferencePriority);
        }

        var baseLap = input.BaseLapSeconds + (adjustments.LapDeltaSeconds ?? 0m);
        var pitLoss = input.PitLaneLossSeconds + (adjustments.PitLaneDeltaSeconds ?? 0m);
        if (baseLap <= 0)
        {
            throw Invalid("调整后的基准圈速必须为正。");
        }

        if (pitLoss < 0)
        {
            throw Invalid("调整后的进站损失不能为负。");
        }

        var fuel = adjustments.FuelPerLapKg ?? input.FuelPerLapKg;
        var totalLaps = input.TotalLaps + (adjustments.ExtraLaps ?? 0);
        if (adjustments.PitAtLap is { } pitLap && (pitLap < 1 || pitLap >= totalLaps))
        {
            throw Invalid($"指定首次进站圈必须在 1～{totalLaps - 1} 圈之间（以延长后的总圈数为准）。");
        }

        if (adjustments.NextCompound is not null)
        {
            var compound = ParseCompound(adjustments.NextCompound)!.Value;
            var allowed = input.IsWet
                ? compound is TyreCompound.Intermediate or TyreCompound.Wet
                : compound is TyreCompound.Soft or TyreCompound.Medium or TyreCompound.Hard;
            if (!allowed)
            {
                throw Invalid(input.IsWet
                    ? "湿地首停后配方只能使用半雨胎或全雨胎。"
                    : "干地首停后配方只能使用软胎、中性胎或硬胎。");
            }
        }

        var manual = input.ManualDegradation;
        var manualLocked = input.ManualRateLocked;
        if (adjustments.DegradationSecondsPerLap is { } central)
        {
            if (input.ManualRateLocked)
            {
                throw new ApiProblemException(
                    409,
                    "TRIAL_RATE_LOCKED",
                    "手动损耗倍率已锁定，试算不能覆盖。",
                    "请先解除手动倍率锁定，或只调整其他参数。");
            }

            manual = new DegradationRateCandidate(
                central,
                adjustments.DegradationLow!.Value,
                adjustments.DegradationHigh!.Value,
                0,
                0,
                true);
            manualLocked = false;
        }

        return input with
        {
            Risk = risk,
            Preference = preference,
            BaseLapSeconds = baseLap,
            PitLaneLossSeconds = pitLoss,
            FuelPerLapKg = fuel,
            ManualDegradation = manual,
            ManualRateLocked = manualLocked,
            TotalLaps = totalLaps,
        };
    }

    private static StrategyTrialResultDto BuildResult(
        StrategyVersion stored,
        StrategyInput baseline,
        StrategyInput adjusted,
        StrategyVersion trial,
        StrategyTrialAdjustmentsDto adjustments,
        int? forcedPitLap,
        TyreCompound? nextCompound,
        DateTimeOffset now)
    {
        var changes = new List<string>();
        if (adjusted.Risk != baseline.Risk)
        {
            changes.Add($"风险：{RiskLabel(baseline.Risk)} → {RiskLabel(adjusted.Risk)}");
        }

        if (adjusted.Preference.Priority != baseline.Preference.Priority)
        {
            changes.Add($"首要目标：{PriorityLabel(baseline.Preference.Priority)} → {PriorityLabel(adjusted.Preference.Priority)}");
        }

        if (adjusted.BaseLapSeconds != baseline.BaseLapSeconds)
        {
            changes.Add($"基准圈速：{baseline.BaseLapSeconds:0.00} → {adjusted.BaseLapSeconds:0.00} 秒/圈");
        }

        if (adjusted.PitLaneLossSeconds != baseline.PitLaneLossSeconds)
        {
            changes.Add($"进站损失：{baseline.PitLaneLossSeconds:0.00} → {adjusted.PitLaneLossSeconds:0.00} 秒/次");
        }

        if (adjusted.FuelPerLapKg != baseline.FuelPerLapKg)
        {
            changes.Add($"每圈油耗：{(baseline.FuelPerLapKg is { } before ? before.ToString("0.00") : "未知")} → " +
                        $"{(adjusted.FuelPerLapKg is { } after ? after.ToString("0.00") : "未知")} kg/圈");
        }

        if (adjustments.DegradationSecondsPerLap is { } central)
        {
            changes.Add(
                $"手动损耗倍率（试算假设）：{central:0.000}（{adjustments.DegradationLow!.Value:0.000}–{adjustments.DegradationHigh!.Value:0.000}）秒/圈");
        }

        if (adjusted.TotalLaps != baseline.TotalLaps)
        {
            changes.Add(
                $"比赛总圈数：{baseline.TotalLaps} → {adjusted.TotalLaps} 圈（再跑 {adjustments.ExtraLaps} 圈）");
        }

        if (forcedPitLap is { } pitLap && adjustments.PitAtLap is not null)
        {
            changes.Add($"首次进站约束：第 {pitLap} 圈");
        }
        else if (forcedPitLap is { } derivedPitLap && adjustments.NextCompound is not null)
        {
            changes.Add($"首次进站圈（沿用基准主方案首停）：第 {derivedPitLap} 圈");
        }

        if (nextCompound is { } compound)
        {
            changes.Add($"首停后配方（试算假设）：{CompoundLabel(compound)}");
        }

        if (changes.Count == 0)
        {
            throw new ApiProblemException(
                400,
                "TRIAL_NO_CHANGE",
                "这些调整没有改变任何策略输入，无法形成试算。",
                "请修改至少一个会改变结果的参数。");
        }

        var locks = new List<string>();
        if (baseline.ManualRateLocked)
        {
            locks.Add("手动损耗倍率已锁定：试算未覆盖该倍率。");
        }

        var limitations = new List<string>(trial.MissingBasis)
        {
            "当前试算支持静态重规划参数（风险、保胎/省油目标、基准圈速、进站损失、每圈油耗、手动损耗倍率）、“再跑 N 圈”（将总圈数增加 N 后由内置引擎重新生成主/备选方案，1～20 圈）以及“指定首次进站圈位/首停后配方”（按保存的基准策略首段与停站次数重新构造完整分段并估算；只指定配方时沿用基准主方案首停圈，基准主方案无进站时需指定进站圈）；不支持从当前比赛圈继续、后续每次进站逐一指定、降雨开始圈、安全车时点或逐圈天气/安全车模拟，不能给出这些场景的定量结果。以上动态场景只表示试算假设，不代表比赛已发生或已延长，也不能直接采用为正式版本。",
            "试算结果不会保存为版本；只有显式保存或采用提案才会生成新版本。",
        };

        return new StrategyTrialResultDto(
            stored.Id,
            stored.StrategyId,
            stored.VersionNumber,
            stored.Game,
            stored.TrackName,
            adjustments,
            changes,
            StrategyMapping.ToPlanDto(stored.Primary),
            StrategyMapping.ToPlanDto(stored.Backup),
            StrategyMapping.ToPlanDto(trial.Primary),
            StrategyMapping.ToPlanDto(trial.Backup),
            trial.Primary.ExpectedTimeSeconds - stored.Primary.ExpectedTimeSeconds,
            trial.Backup.ExpectedTimeSeconds - stored.Backup.ExpectedTimeSeconds,
            trial.Primary.LowTimeSeconds - stored.Primary.LowTimeSeconds,
            trial.Primary.HighTimeSeconds - stored.Primary.HighTimeSeconds,
            trial.Primary.StopCount != stored.Primary.StopCount,
            trial.Primary.StartingTyre != stored.Primary.StartingTyre,
            trial.Degradation.Reliable,
            trial.Degradation.Source,
            locks,
            limitations,
            StrategyTrialText.CurrentPlanUnchanged,
            StrategyEngine.FixedDisclaimer,
            now);
    }

    private static bool Matches(StrategyVersion generated, StrategyVersion stored) =>
        generated.InputFingerprint == stored.InputFingerprint &&
        generated.Game == stored.Game &&
        generated.TrackName == stored.TrackName &&
        generated.RaceKind == stored.RaceKind &&
        generated.RaceLength == stored.RaceLength &&
        generated.TotalLaps == stored.TotalLaps &&
        generated.IsWet == stored.IsWet &&
        generated.SamePerformance == stored.SamePerformance &&
        generated.PerformanceSnapshotId == stored.PerformanceSnapshotId &&
        generated.Risk == stored.Risk &&
        generated.Degradation == stored.Degradation &&
        PlanSignature(generated.Primary) == PlanSignature(stored.Primary) &&
        PlanSignature(generated.Backup) == PlanSignature(stored.Backup);

    private static string PlanSignature(StrategyPlan plan) => JsonSerializer.Serialize(plan, PitWallJson.Options);

    private static TyreCompound? ParseCompound(string? value) =>
        value is null ? null : Enum.Parse<TyreCompound>(value, ignoreCase: false);

    private static string CompoundLabel(TyreCompound compound) => compound switch
    {
        TyreCompound.Soft => "软胎",
        TyreCompound.Medium => "中性胎",
        TyreCompound.Hard => "硬胎",
        TyreCompound.Intermediate => "半雨胎",
        TyreCompound.Wet => "全雨胎",
        _ => compound.ToString(),
    };

    private static string RiskLabel(RiskAppetite risk) => risk switch
    {
        RiskAppetite.Conservative => "保守",
        RiskAppetite.Aggressive => "激进",
        _ => "均衡",
    };

    private static string PriorityLabel(string priority) => priority switch
    {
        "Tyres" => "保胎",
        "Fuel" => "省油",
        _ => "均衡",
    };

    private static ApiProblemException Invalid(string message) =>
        new(400, "TRIAL_ADJUSTMENT_INVALID", message, "请使用允许的类型化调整范围。");
}
