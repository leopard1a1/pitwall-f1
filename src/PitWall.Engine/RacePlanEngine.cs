using System.Globalization;
using PitWall.Contracts;

namespace PitWall.Engine;

public sealed record RacePlanInput(
    int CurrentLap,
    int SessionTotalLaps,
    byte? TyreCompound,
    byte? TyreAgeLaps,
    float? FuelKg,
    byte? Weather,
    byte? SafetyCarStatus,
    string? SessionType,
    IReadOnlyList<TelemetryPitEntryDto>? OpponentPitEntries = null,
    IReadOnlyList<TelemetryPitEntryDto>? PlayerPitEntries = null,
    IReadOnlyList<TelemetryRetirementDto>? Retirements = null,
    IReadOnlyList<uint>? RecentValidLapTimesMs = null,
    IReadOnlyList<decimal>? RecentFuelSamplesKgPerLap = null);

public sealed record RacePlanRecommendation(
    RacePlanStatus Status,
    string Headline,
    string Action,
    string Reason,
    int? PlannedPitLap,
    int? WindowStart,
    int? WindowEnd,
    string? TyreCompound,
    int CurrentLap,
    int TotalLaps,
    int? ExpectedTyreAge,
    IReadOnlyList<string> Advisories,
    IReadOnlyList<string> BlockedChanges,
    IReadOnlyList<string> Triggers);

/// <summary>
/// Deterministic live-plan rule engine (race-plan-v1). It reinterprets the primary stint plan of the
/// ready plan's base strategy against current lap, tyre-age, wet/dry and safety-car state. Missing
/// readings never produce a numeric recommendation. Material-change detection (when a new version
/// is appended) lives in the server service, which also resolves base versions and persistence.
/// </summary>
public static class RacePlanEngine
{
    public const string RuleVersion = "race-plan-v1";
    public const string PitWindowLock = "pitWindow";
    public const int TyreAgeTolerance = 3;
    public const int PitWindowMargin = 1;
    public const decimal FuelReserveMarginKg = 0.5m;
    public const int PaceDeviationMinSamples = 3;
    public const decimal PaceDeviationToleranceSeconds = 0.75m;
    public const string FixedDisclaimer = "辅助估算，不保证游戏内效果。";
    public static readonly IReadOnlyList<string> SupportedLocks = [PitWindowLock];

    public static RacePlanRecommendation Evaluate(
        StrategyVersion baseStrategy,
        RacePlanInput input,
        IReadOnlyList<string> lockedFields,
        RacePlanRecommendation? previous,
        RacePlanThresholds? thresholds = null)
    {
        ArgumentNullException.ThrowIfNull(baseStrategy);
        var primary = baseStrategy.Primary;
        var stints = primary.Stints.OrderBy(item => item.StartLap).ToArray();
        if (stints.Length == 0)
        {
            throw new InvalidOperationException("策略版本主方案缺少 stint，不能用于实时计划。");
        }

        var limits = thresholds ?? new RacePlanThresholds();
        var totalLaps = input.SessionTotalLaps > 0 ? input.SessionTotalLaps : baseStrategy.TotalLaps;
        var currentLap = Math.Max(0, input.CurrentLap);
        var advisories = new List<string>();
        var blocked = new List<string>();
        var triggers = new List<string>();

        var mismatches = new List<string>();
        if (input.SessionTotalLaps > 0 && input.SessionTotalLaps != baseStrategy.TotalLaps)
        {
            mismatches.Add($"比赛总圈数（{input.SessionTotalLaps}）与就绪方案（{baseStrategy.TotalLaps}）不一致");
        }

        if (!string.IsNullOrWhiteSpace(input.SessionType))
        {
            var sprint = input.SessionType.Contains("冲刺", StringComparison.Ordinal);
            if (sprint && !input.SessionType.Contains("排位", StringComparison.Ordinal) && baseStrategy.RaceKind == RaceKind.Race)
            {
                mismatches.Add("当前为冲刺赛，就绪方案按正赛制定");
            }
            else if (!sprint && input.SessionType.Contains("正赛", StringComparison.Ordinal) && baseStrategy.RaceKind == RaceKind.Sprint)
            {
                mismatches.Add("当前为正赛，就绪方案按冲刺赛制定");
            }
        }

        if (input.Weather is { } weather)
        {
            var rainy = weather >= 3;
            if (rainy != baseStrategy.IsWet)
            {
                mismatches.Add($"当前天气为 {WeatherName(weather)}（代码 {weather}），就绪方案按{(baseStrategy.IsWet ? "湿地" : "干地")}制定");
            }
        }

        bool? tyreWet = input.TyreCompound is { } compoundCode && compoundCode != 0
            ? compoundCode is 7 or 8
            : null;
        if (tyreWet is { } wetCategory && wetCategory != baseStrategy.IsWet)
        {
            mismatches.Add($"当前使用{(wetCategory ? "雨胎" : "干胎")}，与就绪方案的{(baseStrategy.IsWet ? "湿地" : "干地")}设定不一致");
        }

        RacePlanStatus status;
        string headline;
        string action;
        string reason;
        int? plannedPitLap = null;
        int? windowStart = null;
        int? windowEnd = null;
        int? expectedTyreAge = null;
        string? tyreCompound = null;
        var tyreAgeTrigger = false;

        if (mismatches.Count > 0)
        {
            status = RacePlanStatus.ConditionsChanged;
            headline = "条件已变化：当前就绪方案不再适用";
            action = "请在备战页按当前条件重新生成并保存调教与策略，再重新标记就绪；在此之前仅显示条件变化与原始数据，不给出定量实时建议。";
            reason = "条件与就绪方案不一致：" + string.Join("；", mismatches) + "。";
            triggers.Add("conditions");
        }
        else if (currentLap <= 0)
        {
            status = RacePlanStatus.Waiting;
            headline = "等待比赛圈数数据";
            action = "等待游戏进入冲刺赛或正赛并提交圈数；在收到圈数前不虚构实时建议。";
            reason = $"已连接就绪方案的策略版本 v{baseStrategy.VersionNumber}；尚未收到当前圈数读数。";
        }
        else
        {
            var stintIndex = FindStintIndex(stints, currentLap);
            var stint = stints[stintIndex];
            tyreCompound = CompoundName(stint.Compound);
            expectedTyreAge = Math.Max(1, currentLap - stint.StartLap + 1);
            var hasNextStint = stintIndex < stints.Length - 1;
            if (hasNextStint)
            {
                plannedPitLap = Math.Min(stint.EndLap, totalLaps);
                windowStart = Math.Max(1, plannedPitLap.Value - limits.PitWindowMargin);
                windowEnd = Math.Min(totalLaps, Math.Max(windowStart.Value, plannedPitLap.Value + limits.PitWindowMargin));
            }

            var tyreAge = input.TyreAgeLaps is { } age && age <= 200 ? (int?)age : null;
            var expected = expectedTyreAge.Value;
            if (tyreAge is { } actual && actual >= 2 && actual >= expected + limits.TyreAgeTolerance)
            {
                status = RacePlanStatus.PitDue;
                tyreAgeTrigger = true;
                triggers.Add("tyre-age");
                windowStart = Math.Min(currentLap, totalLaps);
                windowEnd = Math.Min(totalLaps, currentLap + 1);
                if (hasNextStint)
                {
                    headline = "轮胎年龄超出计划：建议提前进站";
                    action = $"实际轮胎年龄 {actual} 圈，本段计划年龄约 {expected} 圈（超出 {actual - expected} 圈）；建议在第 {windowStart}–{windowEnd} 圈评估进站（人工确认，PitWall 不发出指令）。";
                    reason = $"策略版本 v{baseStrategy.VersionNumber} 主方案本段 {tyreCompound} 计划第 {stint.StartLap}–{stint.EndLap} 圈；当前第 {currentLap} 圈轮胎年龄 {actual} 圈，超出本段计划约 {expected} 圈的容差（{limits.TyreAgeTolerance} 圈）。";
                }
                else
                {
                    headline = "轮胎年龄超出计划：评估额外进站";
                    action = $"当前为最后一段，但实际轮胎年龄 {actual} 圈超出本段计划约 {expected} 圈；建议在第 {windowStart}–{windowEnd} 圈评估是否额外进站（人工确认，PitWall 不发出指令）。";
                    reason = $"策略版本 v{baseStrategy.VersionNumber} 主方案最后一段 {tyreCompound} 计划第 {stint.StartLap}–{stint.EndLap} 圈；当前第 {currentLap} 圈轮胎年龄 {actual} 圈，超出本段计划约 {expected} 圈的容差（{limits.TyreAgeTolerance} 圈）。";
                    plannedPitLap = null;
                }
            }
            else if (hasNextStint)
            {
                if (currentLap >= windowStart && currentLap <= windowEnd)
                {
                    status = RacePlanStatus.InWindow;
                    headline = "进入计划进站窗口";
                    action = $"进入本段计划进站窗口（第 {windowStart}–{windowEnd} 圈，计划进站点 {plannedPitLap}）；请结合交通与轮胎状态人工决定进站时机。";
                    triggers.Add("pit-window");
                }
                else
                {
                    status = RacePlanStatus.OnPlan;
                    headline = "按计划继续";
                    action = $"按计划继续，目标进站圈：第 {plannedPitLap} 圈（本段 {tyreCompound}，第 {stint.StartLap}–{stint.EndLap} 圈；计划窗口第 {windowStart}–{windowEnd} 圈）。";
                }

                reason = $"策略版本 v{baseStrategy.VersionNumber} 主方案本段 {tyreCompound} 计划第 {stint.StartLap}–{stint.EndLap} 圈；当前第 {currentLap} 圈，" +
                         (tyreAge is { } observed ? $"实际轮胎年龄 {observed} 圈（本段计划年龄约 {expected} 圈）。" : "轮胎年龄读数缺失，不据此触发提前进站。");
            }
            else
            {
                status = RacePlanStatus.OnPlan;
                headline = "按计划继续";
                action = $"当前为最后一段（{tyreCompound}，第 {stint.StartLap}–{stint.EndLap} 圈），无需再进站，按计划完赛。";
                reason = $"策略版本 v{baseStrategy.VersionNumber} 主方案最后一段 {tyreCompound} 计划第 {stint.StartLap}–{stint.EndLap} 圈；当前第 {currentLap} 圈，按计划完赛。";
            }
        }

        // Locks are merged after the open-field calculation; a locked pit window is never changed.
        var locks = lockedFields
            .Where(item => string.Equals(item, PitWindowLock, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (locks.Length > 0 &&
            previous is not null &&
            previous.WindowStart is { } lockedStart &&
            previous.WindowEnd is { } lockedEnd &&
            previous.PlannedPitLap is { } lockedPit)
        {
            var differs = windowStart != lockedStart || windowEnd != lockedEnd || plannedPitLap != lockedPit;
            if (differs)
            {
                blocked.Add(windowStart is { } desiredStart && windowEnd is { } desiredEnd
                    ? $"引擎建议进站窗口为第 {desiredStart}–{desiredEnd} 圈（{headline}）；进站窗口已锁定，保持第 {lockedStart}–{lockedEnd} 圈。"
                    : $"引擎在当前条件下不再给出进站窗口（{headline}）；进站窗口已锁定，保持第 {lockedStart}–{lockedEnd} 圈。");
            }

            plannedPitLap = lockedPit;
            windowStart = lockedStart;
            windowEnd = lockedEnd;
            if (status is not (RacePlanStatus.ConditionsChanged or RacePlanStatus.Waiting))
            {
                var infeasible = currentLap > lockedEnd || (tyreAgeTrigger && currentLap < lockedStart);
                if (infeasible)
                {
                    status = RacePlanStatus.ManualDecision;
                    headline = "锁定导致计划不可行，需人工决策";
                    action = $"当前第 {currentLap} 圈与锁定的进站窗口（第 {lockedStart}–{lockedEnd} 圈）冲突；锁定保持不变，请人工决定并明确解除或调整锁定。";
                    blocked.Add("锁定的进站窗口与当前圈数/轮胎状态冲突，计划不可行；锁定未被自动解除。");
                    triggers.Add("lock-conflict");
                }
            }
        }

        if (input.SafetyCarStatus is 1 or 2)
        {
            advisories.Add(input.SafetyCarStatus == 1
                ? "安全车出动：进站损失通常较低，请评估进站窗口（PitWall 不发出指令）。"
                : "虚拟安全车：考虑进站窗口（PitWall 不发出指令）。");
            triggers.Add("safety-car");
        }

        if (input.PlayerPitEntries is { Count: > 0 } playerPits)
        {
            advisories.Add(
                $"检测到玩家进入维修区状态事件（记录 {playerPits.Count} 次）：原分段/轮胎假设可能已变化，请人工核对最新数据与计划。");
            triggers.Add("player-pit");
        }

        if (input.OpponentPitEntries is { Count: > 0 } opponentPits)
        {
            advisories.Add(
                $"已记录 {opponentPits.Count} 次对手进入维修区状态事件；请结合交通与进站窗口人工判断，PitWall 不推断对手策略。");
            triggers.Add("opponent-pit");
        }

        if (input.Retirements is { Count: > 0 } retirements)
        {
            var playerRetirements = retirements.Count(item => item.IsPlayer);
            var opponentRetirements = retirements.Count - playerRetirements;
            if (playerRetirements > 0)
            {
                advisories.Add(
                    $"检测到玩家退赛事件（记录 {playerRetirements} 次）：请人工核对游戏状态与赛事控制；PitWall 不自动更改最终策略或发送指令。");
                triggers.Add("player-retirement");
            }

            if (opponentRetirements > 0)
            {
                advisories.Add(
                    $"已记录 {opponentRetirements} 次对手退赛事件；请结合赛道状态人工判断，PitWall 不推断对手策略。");
                triggers.Add("opponent-retirement");
            }
        }

        if (mismatches.Count == 0 &&
            currentLap > 0 &&
            totalLaps > currentLap &&
            input.FuelKg is { } fuelReading &&
            fuelReading > 0)
        {
            var remainingLaps = totalLaps - currentLap;
            var actualMedian = ActualFuelMedian(input.RecentFuelSamplesKgPerLap, limits);
            if (actualMedian is { } median)
            {
                var requiredFuelKg = median * remainingLaps + limits.FuelReserveMarginKg;
                if ((decimal)fuelReading < requiredFuelKg)
                {
                    var medianText = median.ToString("0.00", CultureInfo.InvariantCulture);
                    var requiredText = requiredFuelKg.ToString("0.0", CultureInfo.InvariantCulture);
                    advisories.Add(
                        $"燃油余量低于最近实际单圈消耗的工程估算：最近实际单圈消耗样本中位数 {medianText} kg/圈，按剩余 {remainingLaps} 圈估算约需 {requiredText} kg（含 0.5 kg 工程余量）。请核对当前燃油与节油目标；单圈消耗取相邻完整圈燃油下降值的中位数，未校正安全车/节油模式/交通/不同赛道，PitWall 不发出指令。");
                    triggers.Add("fuel-margin");
                }
            }
            else if (baseStrategy.FuelPerLapKg is > 0m)
            {
                var requiredFuelKg = baseStrategy.FuelPerLapKg.Value * remainingLaps + limits.FuelReserveMarginKg;
                if ((decimal)fuelReading < requiredFuelKg)
                {
                    advisories.Add(
                        "燃油余量低于策略计划的工程估算（按保存的每圈油耗、剩余圈数与 0.5 kg 工程余量）：请核对当前燃油与节油目标；该估算未按实际单圈消耗校正，PitWall 不发出指令。");
                    triggers.Add("fuel-margin");
                }
            }
        }

        if (mismatches.Count == 0 &&
            input.RecentValidLapTimesMs is { Count: >= 2 } recentLapTimes &&
            recentLapTimes.Count >= limits.PaceDeviationMinSamples &&
            baseStrategy.BaseLapSeconds is > 0m)
        {
            var sampleCount = limits.PaceDeviationMinSamples;
            long totalMilliseconds = 0;
            for (var index = recentLapTimes.Count - sampleCount; index < recentLapTimes.Count; index++)
            {
                totalMilliseconds += recentLapTimes[index];
            }

            var averageSeconds = (decimal)totalMilliseconds / sampleCount / 1000m;
            var baseLapSeconds = baseStrategy.BaseLapSeconds.Value;
            var deltaSeconds = averageSeconds - baseLapSeconds;
            if (deltaSeconds >= limits.PaceDeviationToleranceSeconds)
            {
                var averageText = averageSeconds.ToString("0.00", CultureInfo.InvariantCulture);
                var baseText = baseLapSeconds.ToString("0.00", CultureInfo.InvariantCulture);
                var deltaText = deltaSeconds.ToString("0.00", CultureInfo.InvariantCulture);
                var toleranceText = limits.PaceDeviationToleranceSeconds.ToString("0.00", CultureInfo.InvariantCulture);
                advisories.Add(
                    $"最近 {sampleCount} 个有效圈平均 {averageText} 秒，慢于策略基准圈速 {baseText} 秒约 {deltaText} 秒（工程阈值 {toleranceText} 秒）：请结合轮胎、燃油、交通、天气与安全车人工判断；PitWall 不改变计划窗口，且未剔除交通/安全车/天气等慢圈因素。");
                triggers.Add("pace-deviation");
            }
        }

        if (previous is not null &&
            previous.CurrentLap > 0 &&
            currentLap > previous.CurrentLap)
        {
            triggers.Add("lap-complete");
        }

        return new RacePlanRecommendation(
            status,
            headline,
            action,
            reason,
            plannedPitLap,
            windowStart,
            windowEnd,
            tyreCompound,
            currentLap,
            totalLaps,
            expectedTyreAge,
            advisories,
            blocked,
            triggers);
    }

    private static decimal? ActualFuelMedian(
        IReadOnlyList<decimal>? samples,
        RacePlanThresholds thresholds)
    {
        if (samples is null)
        {
            return null;
        }

        var recent = samples
            .Where(item => item > 0m)
            .TakeLast(thresholds.FuelSampleWindow)
            .OrderBy(item => item)
            .ToArray();
        if (recent.Length < thresholds.FuelMinSamples)
        {
            return null;
        }

        return recent.Length % 2 == 1
            ? recent[recent.Length / 2]
            : (recent[recent.Length / 2 - 1] + recent[recent.Length / 2]) / 2m;
    }

    private static int FindStintIndex(StintPlan[] stints, int currentLap)
    {
        for (var index = 0; index < stints.Length; index++)
        {
            if (currentLap <= stints[index].EndLap)
            {
                return index;
            }
        }

        return stints.Length - 1;
    }

    private static string WeatherName(byte weather) => weather switch
    {
        0 => "晴朗",
        1 => "少云",
        2 => "阴天",
        3 => "小雨",
        4 => "大雨",
        5 => "暴雨",
        _ => $"未知天气（代码 {weather}）",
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
}
