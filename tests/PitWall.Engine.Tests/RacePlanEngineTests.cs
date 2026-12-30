using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Engine.Tests;

public sealed class RacePlanEngineTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Waiting_on_plan_in_window_and_last_stint_rules()
    {
        var strategy = Strategy();
        var waiting = RacePlanEngine.Evaluate(strategy, Input(lap: 0, age: null), [], null);
        Assert.Equal(RacePlanStatus.Waiting, waiting.Status);
        Assert.Null(waiting.PlannedPitLap);
        Assert.Null(waiting.WindowStart);
        Assert.Contains("等待游戏进入", waiting.Action, StringComparison.Ordinal);
        Assert.Empty(waiting.Triggers);

        var lap3 = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 3), [], null);
        Assert.Equal(RacePlanStatus.OnPlan, lap3.Status);
        Assert.Equal(10, lap3.PlannedPitLap);
        Assert.Equal(9, lap3.WindowStart);
        Assert.Equal(11, lap3.WindowEnd);
        Assert.Equal("中性胎", lap3.TyreCompound);
        Assert.Equal(3, lap3.ExpectedTyreAge);
        Assert.Empty(lap3.BlockedChanges);
        Assert.Empty(lap3.Triggers);
        Assert.Contains("第 10 圈", lap3.Action, StringComparison.Ordinal);

        var lap4 = RacePlanEngine.Evaluate(strategy, Input(lap: 4, age: 4), [], null);
        Assert.Equal(lap3.Headline, lap4.Headline);
        Assert.Equal(lap3.Action, lap4.Action);
        Assert.NotEqual(lap3.Reason, lap4.Reason);

        var lap9 = RacePlanEngine.Evaluate(strategy, Input(lap: 9, age: 9), [], null);
        Assert.Equal(RacePlanStatus.InWindow, lap9.Status);
        Assert.Equal(9, lap9.WindowStart);
        Assert.Equal(11, lap9.WindowEnd);
        Assert.Contains("pit-window", lap9.Triggers);
        Assert.Contains("第 9–11 圈", lap9.Action, StringComparison.Ordinal);

        var lap12 = RacePlanEngine.Evaluate(strategy, Input(lap: 12, compound: 18, age: 2), [], null);
        Assert.Equal(RacePlanStatus.OnPlan, lap12.Status);
        Assert.Null(lap12.PlannedPitLap);
        Assert.Null(lap12.WindowStart);
        Assert.Contains("最后一段", lap12.Action, StringComparison.Ordinal);
        Assert.Contains("无需再进站", lap12.Action, StringComparison.Ordinal);
    }

    [Fact]
    public void Tyre_age_beyond_tolerance_advances_window_and_missing_age_does_not()
    {
        var strategy = Strategy();
        var due = RacePlanEngine.Evaluate(strategy, Input(lap: 5, age: 10), [], null);
        Assert.Equal(RacePlanStatus.PitDue, due.Status);
        Assert.Contains("tyre-age", due.Triggers);
        Assert.Equal(5, due.WindowStart);
        Assert.Equal(6, due.WindowEnd);
        Assert.Equal(10, due.PlannedPitLap);
        Assert.Contains("轮胎年龄超出计划", due.Headline, StringComparison.Ordinal);
        Assert.Contains("实际轮胎年龄 10 圈", due.Action, StringComparison.Ordinal);

        var withinTolerance = RacePlanEngine.Evaluate(strategy, Input(lap: 5, age: 7), [], null);
        Assert.Equal(RacePlanStatus.OnPlan, withinTolerance.Status);
        Assert.DoesNotContain("tyre-age", withinTolerance.Triggers);

        var missingAge = RacePlanEngine.Evaluate(strategy, Input(lap: 5, age: null), [], null);
        Assert.Equal(RacePlanStatus.OnPlan, missingAge.Status);
        Assert.Contains("轮胎年龄读数缺失", missingAge.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("tyre-age", missingAge.Triggers);

        var lastStint = RacePlanEngine.Evaluate(strategy, Input(lap: 15, compound: 18, age: 20), [], null);
        Assert.Equal(RacePlanStatus.PitDue, lastStint.Status);
        Assert.Equal(15, lastStint.WindowStart);
        Assert.Equal(16, lastStint.WindowEnd);
        Assert.Null(lastStint.PlannedPitLap);
        Assert.Contains("评估额外进站", lastStint.Headline, StringComparison.Ordinal);
    }

    [Fact]
    public void Conditions_changed_on_weather_tyre_category_laps_or_session_type()
    {
        var strategy = Strategy();
        var rain = RacePlanEngine.Evaluate(strategy, Input(lap: 5, age: 5, weather: 4), [], null);
        Assert.Equal(RacePlanStatus.ConditionsChanged, rain.Status);
        Assert.Contains("大雨", rain.Reason, StringComparison.Ordinal);
        Assert.Contains("干地", rain.Reason, StringComparison.Ordinal);
        Assert.Contains("conditions", rain.Triggers);
        Assert.Null(rain.WindowStart);
        Assert.Null(rain.PlannedPitLap);

        var wetTyres = RacePlanEngine.Evaluate(strategy, Input(lap: 5, compound: 7, age: 5), [], null);
        Assert.Equal(RacePlanStatus.ConditionsChanged, wetTyres.Status);
        Assert.Contains("雨胎", wetTyres.Reason, StringComparison.Ordinal);

        var laps = RacePlanEngine.Evaluate(strategy, Input(lap: 5, age: 5, total: 15), [], null);
        Assert.Equal(RacePlanStatus.ConditionsChanged, laps.Status);
        Assert.Contains("总圈数", laps.Reason, StringComparison.Ordinal);

        var sprint = RacePlanEngine.Evaluate(strategy, Input(lap: 5, age: 5, type: "冲刺赛"), [], null);
        Assert.Equal(RacePlanStatus.ConditionsChanged, sprint.Status);
        Assert.Contains("冲刺赛", sprint.Reason, StringComparison.Ordinal);

        var wetStrategy = Strategy(isWet: true, compounds: [TyreCompound.Intermediate, TyreCompound.Wet]);
        var wetOk = RacePlanEngine.Evaluate(
            wetStrategy,
            Input(lap: 3, compound: 7, age: 3, weather: 4),
            [],
            null);
        Assert.Equal(RacePlanStatus.OnPlan, wetOk.Status);
        Assert.DoesNotContain("conditions", wetOk.Triggers);
    }

    [Fact]
    public void Locked_pit_window_is_kept_records_blocked_changes_and_manual_decision_when_infeasible()
    {
        var strategy = Strategy();
        var previous = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 3), [], null);
        Assert.Equal((9, 11, 10), (previous.WindowStart!.Value, previous.WindowEnd!.Value, previous.PlannedPitLap!.Value));
        var locks = new[] { RacePlanEngine.PitWindowLock };

        var early = RacePlanEngine.Evaluate(strategy, Input(lap: 5, age: 10), locks, previous);
        Assert.Equal(RacePlanStatus.ManualDecision, early.Status);
        Assert.Equal("锁定导致计划不可行，需人工决策", early.Headline);
        Assert.Equal(9, early.WindowStart);
        Assert.Equal(11, early.WindowEnd);
        Assert.Equal(10, early.PlannedPitLap);
        Assert.Contains(early.BlockedChanges, item => item.Contains("已锁定，保持第 9–11 圈", StringComparison.Ordinal));
        Assert.Contains(early.BlockedChanges, item => item.Contains("锁定未被自动解除", StringComparison.Ordinal));
        Assert.Contains("tyre-age", early.Triggers);
        Assert.Contains("lock-conflict", early.Triggers);

        var insideWindow = RacePlanEngine.Evaluate(strategy, Input(lap: 10, age: 15), locks, previous);
        Assert.Equal(RacePlanStatus.PitDue, insideWindow.Status);
        Assert.Equal(9, insideWindow.WindowStart);
        Assert.Equal(11, insideWindow.WindowEnd);
        Assert.Contains(insideWindow.BlockedChanges, item => item.Contains("已锁定，保持第 9–11 圈", StringComparison.Ordinal));
        Assert.DoesNotContain("lock-conflict", insideWindow.Triggers);

        var missed = RacePlanEngine.Evaluate(strategy, Input(lap: 12, compound: 18, age: 2), locks, previous);
        Assert.Equal(RacePlanStatus.ManualDecision, missed.Status);
        Assert.Equal(9, missed.WindowStart);
        Assert.Equal(11, missed.WindowEnd);
        Assert.Equal(10, missed.PlannedPitLap);
        Assert.Contains(missed.BlockedChanges, item => item.Contains("进站窗口已锁定，保持第 9–11 圈", StringComparison.Ordinal));
        Assert.Contains("lock-conflict", missed.Triggers);

        var unlocked = RacePlanEngine.Evaluate(strategy, Input(lap: 10, age: 15), [], previous);
        Assert.Equal(RacePlanStatus.PitDue, unlocked.Status);
        Assert.Equal(10, unlocked.WindowStart);
        Assert.Equal(11, unlocked.WindowEnd);
        Assert.Empty(unlocked.BlockedChanges);
    }

    [Fact]
    public void Safety_car_advisories_do_not_change_missing_data_rules_and_missing_tyre_age_never_advances_window()
    {
        var strategy = Strategy();
        var sc = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 3, sc: 1), [], null);
        Assert.Equal(RacePlanStatus.OnPlan, sc.Status);
        Assert.Single(sc.Advisories);
        Assert.Contains("安全车出动", sc.Advisories[0], StringComparison.Ordinal);
        Assert.Contains("safety-car", sc.Triggers);
        Assert.Equal(10, sc.PlannedPitLap);

        var vsc = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 3, sc: 2), [], null);
        Assert.Contains("虚拟安全车", vsc.Advisories[0], StringComparison.Ordinal);

        var noTyre = RacePlanEngine.Evaluate(strategy, Input(lap: 20, compound: null, age: null, weather: null), [], null);
        Assert.Equal(RacePlanStatus.OnPlan, noTyre.Status);
        Assert.Contains("最后一段", noTyre.Action, StringComparison.Ordinal);
        Assert.Empty(noTyre.Triggers);
    }

    [Fact]
    public void Player_and_opponent_pit_entries_add_stable_advisories_and_triggers_without_inferring_strategy()
    {
        var strategy = Strategy();
        var player = new TelemetryPitEntryDto(0, 1, 1);
        var opponent = new TelemetryPitEntryDto(5, 1, 1);
        var result = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with
            {
                PlayerPitEntries = [player],
                OpponentPitEntries = [opponent],
            },
            [],
            null);
        Assert.Equal(RacePlanStatus.OnPlan, result.Status);
        Assert.Equal(10, result.PlannedPitLap);
        Assert.Contains("player-pit", result.Triggers);
        Assert.Contains("opponent-pit", result.Triggers);
        Assert.Contains(
            result.Advisories,
            item => item.Contains("玩家进入维修区状态事件（记录 1 次）", StringComparison.Ordinal));
        Assert.Contains(
            result.Advisories,
            item => item.Contains("1 次对手进入维修区状态事件", StringComparison.Ordinal) &&
                    item.Contains("不推断对手策略", StringComparison.Ordinal));

        var morePlayerPits = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with
            {
                PlayerPitEntries = [player, new TelemetryPitEntryDto(0, 2, 2)],
                OpponentPitEntries = [opponent],
            },
            [],
            null);
        Assert.Contains(
            morePlayerPits.Advisories,
            item => item.Contains("玩家进入维修区状态事件（记录 2 次）", StringComparison.Ordinal));
        Assert.Contains("player-pit", morePlayerPits.Triggers);

        var noPits = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 3), [], null);
        Assert.DoesNotContain("player-pit", noPits.Triggers);
        Assert.DoesNotContain("opponent-pit", noPits.Triggers);
    }

    [Fact]
    public void Lap_completion_trigger_requires_a_known_previous_lap_and_is_absent_for_same_or_earlier_laps()
    {
        var strategy = Strategy();
        var waiting = RacePlanEngine.Evaluate(strategy, Input(lap: 0), [], null);
        var firstReading = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 3), [], waiting);
        Assert.DoesNotContain("lap-complete", firstReading.Triggers);

        var lap3 = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 3), [], null);
        var lap4 = RacePlanEngine.Evaluate(strategy, Input(lap: 4, age: 4), [], lap3);
        Assert.Equal(RacePlanStatus.OnPlan, lap4.Status);
        Assert.Contains("lap-complete", lap4.Triggers);
        Assert.Empty(lap4.Advisories);
        Assert.Equal(10, lap4.PlannedPitLap);
        Assert.Equal(9, lap4.WindowStart);
        Assert.Equal(11, lap4.WindowEnd);

        var sameLap = RacePlanEngine.Evaluate(strategy, Input(lap: 4, age: 4), [], lap4);
        Assert.DoesNotContain("lap-complete", sameLap.Triggers);

        var skippedLap = RacePlanEngine.Evaluate(strategy, Input(lap: 6, age: 6), [], lap4);
        Assert.Contains("lap-complete", skippedLap.Triggers);

        var earlierLap = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 3), [], lap4);
        Assert.DoesNotContain("lap-complete", earlierLap.Triggers);
    }

    [Fact]
    public void Retirement_events_add_nonblocking_player_and_opponent_advisories_and_triggers()
    {
        var strategy = Strategy();
        var both = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with
            {
                Retirements =
                [
                    new TelemetryRetirementDto(5, false, 1, 1),
                    new TelemetryRetirementDto(0, true, 2, 2),
                ],
            },
            [],
            null);
        Assert.Equal(RacePlanStatus.OnPlan, both.Status);
        Assert.Equal(10, both.PlannedPitLap);
        Assert.Equal(9, both.WindowStart);
        Assert.Equal(11, both.WindowEnd);
        Assert.Contains("player-retirement", both.Triggers);
        Assert.Contains("opponent-retirement", both.Triggers);
        Assert.Contains(
            both.Advisories,
            item => item.Contains("玩家退赛事件（记录 1 次）", StringComparison.Ordinal) &&
                    item.Contains("不自动更改最终策略", StringComparison.Ordinal));
        Assert.Contains(
            both.Advisories,
            item => item.Contains("1 次对手退赛事件", StringComparison.Ordinal) &&
                    item.Contains("不推断对手策略", StringComparison.Ordinal));

        var opponentOnly = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with
            {
                Retirements = [new TelemetryRetirementDto(5, false, 1, 1)],
            },
            [],
            null);
        Assert.Contains("opponent-retirement", opponentOnly.Triggers);
        Assert.DoesNotContain("player-retirement", opponentOnly.Triggers);
        Assert.DoesNotContain(
            opponentOnly.Advisories,
            item => item.Contains("玩家退赛事件", StringComparison.Ordinal));

        var none = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 3), [], null);
        Assert.DoesNotContain("player-retirement", none.Triggers);
        Assert.DoesNotContain("opponent-retirement", none.Triggers);
    }

    [Fact]
    public void Fuel_margin_advisory_requires_saved_rate_reading_remaining_laps_and_threshold()
    {
        var strategy = Strategy() with { FuelPerLapKg = 1.8m };
        var low = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with { FuelKg = 30.9f },
            [],
            null);
        Assert.Equal(RacePlanStatus.OnPlan, low.Status);
        Assert.Equal(10, low.PlannedPitLap);
        Assert.Equal(9, low.WindowStart);
        Assert.Equal(11, low.WindowEnd);
        Assert.Contains("fuel-margin", low.Triggers);
        Assert.Contains(
            low.Advisories,
            item => item.Contains("燃油余量低于策略计划的工程估算", StringComparison.Ordinal) &&
                    item.Contains("未按实际单圈消耗校正", StringComparison.Ordinal));

        var enough = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with { FuelKg = 31.2f },
            [],
            null);
        Assert.DoesNotContain("fuel-margin", enough.Triggers);
        Assert.Empty(enough.Advisories);

        var withoutRate = RacePlanEngine.Evaluate(
            Strategy(),
            Input(lap: 3, age: 3) with { FuelKg = 30.9f },
            [],
            null);
        Assert.DoesNotContain("fuel-margin", withoutRate.Triggers);
        Assert.Empty(withoutRate.Advisories);

        var withoutReading = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with { FuelKg = null },
            [],
            null);
        Assert.DoesNotContain("fuel-margin", withoutReading.Triggers);
        Assert.Empty(withoutReading.Advisories);

        var finalLap = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 20, age: 2) with { FuelKg = 1.0f },
            [],
            null);
        Assert.DoesNotContain("fuel-margin", finalLap.Triggers);
    }

    [Fact]
    public void Actual_fuel_sample_median_precedes_planned_rate_and_falls_back_below_two_samples()
    {
        var strategy = Strategy() with { FuelPerLapKg = 1.8m };
        var lowConsumption = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with
            {
                FuelKg = 30.0f,
                RecentFuelSamplesKgPerLap = [1.6m, 1.7m, 1.8m],
            },
            [],
            null);
        Assert.DoesNotContain("fuel-margin", lowConsumption.Triggers);
        Assert.Empty(lowConsumption.Advisories);

        var highConsumption = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with
            {
                FuelKg = 35.0f,
                RecentFuelSamplesKgPerLap = [2.0m, 2.1m, 2.2m],
            },
            [],
            null);
        Assert.Equal(RacePlanStatus.OnPlan, highConsumption.Status);
        Assert.Equal(10, highConsumption.PlannedPitLap);
        Assert.Contains("fuel-margin", highConsumption.Triggers);
        Assert.Contains(
            highConsumption.Advisories,
            item => item.Contains("燃油余量低于最近实际单圈消耗的工程估算", StringComparison.Ordinal) &&
                    item.Contains("中位数 2.10 kg/圈", StringComparison.Ordinal) &&
                    item.Contains("约需 36.2 kg", StringComparison.Ordinal) &&
                    item.Contains("未校正安全车/节油模式/交通", StringComparison.Ordinal));

        var oneSampleFallsBack = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with
            {
                FuelKg = 30.9f,
                RecentFuelSamplesKgPerLap = [2.1m],
            },
            [],
            null);
        Assert.Contains("fuel-margin", oneSampleFallsBack.Triggers);
        Assert.Contains(
            oneSampleFallsBack.Advisories,
            item => item.Contains("燃油余量低于策略计划的工程估算", StringComparison.Ordinal));
    }

    [Fact]
    public void Pace_deviation_uses_last_three_valid_laps_and_saved_base_when_significantly_slower()
    {
        var strategy = Strategy() with { BaseLapSeconds = 90m };
        var slow = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 6, age: 6) with { RecentValidLapTimesMs = [90_700, 90_800, 90_900] },
            [],
            null);
        Assert.Equal(RacePlanStatus.OnPlan, slow.Status);
        Assert.Equal(10, slow.PlannedPitLap);
        Assert.Equal(9, slow.WindowStart);
        Assert.Equal(11, slow.WindowEnd);
        Assert.Contains("pace-deviation", slow.Triggers);
        Assert.Contains(
            slow.Advisories,
            item => item.Contains("最近 3 个有效圈平均 90.80 秒", StringComparison.Ordinal) &&
                    item.Contains("慢于策略基准圈速 90.00 秒约 0.80 秒", StringComparison.Ordinal) &&
                    item.Contains("未剔除交通/安全车/天气", StringComparison.Ordinal));

        var within = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 6, age: 6) with { RecentValidLapTimesMs = [90_500, 90_600, 90_700] },
            [],
            null);
        Assert.DoesNotContain("pace-deviation", within.Triggers);
        Assert.Empty(within.Advisories);

        var tooFew = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 6, age: 6) with { RecentValidLapTimesMs = [90_900, 90_900] },
            [],
            null);
        Assert.DoesNotContain("pace-deviation", tooFew.Triggers);
        Assert.Empty(tooFew.Advisories);

        var withoutBase = RacePlanEngine.Evaluate(
            Strategy(),
            Input(lap: 6, age: 6) with { RecentValidLapTimesMs = [90_900, 90_900, 90_900] },
            [],
            null);
        Assert.DoesNotContain("pace-deviation", withoutBase.Triggers);
        Assert.Empty(withoutBase.Advisories);

        var withoutSamples = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 6, age: 6),
            [],
            null);
        Assert.DoesNotContain("pace-deviation", withoutSamples.Triggers);
    }

    [Fact]
    public void Configured_thresholds_change_tyre_window_fuel_and_pace_rules()
    {
        var strategy = Strategy() with { FuelPerLapKg = 1.8m, BaseLapSeconds = 90m };
        var custom = new RacePlanThresholds(
            TyreAgeTolerance: 1,
            PitWindowMargin: 0,
            FuelReserveMarginKg: 2.0m,
            PaceDeviationMinSamples: 2,
            PaceDeviationToleranceSeconds: 0.2m);

        var defaultTyre = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 5), [], null);
        Assert.DoesNotContain("tyre-age", defaultTyre.Triggers);
        var customTyre = RacePlanEngine.Evaluate(strategy, Input(lap: 3, age: 5), [], null, custom);
        Assert.Equal(RacePlanStatus.PitDue, customTyre.Status);
        Assert.Contains("tyre-age", customTyre.Triggers);

        var customWindow = RacePlanEngine.Evaluate(strategy, Input(lap: 10, age: 3), [], null, custom);
        Assert.Equal(RacePlanStatus.InWindow, customWindow.Status);
        Assert.Equal(10, customWindow.WindowStart);
        Assert.Equal(10, customWindow.WindowEnd);

        var defaultFuel = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with { FuelKg = 32.5f },
            [],
            null);
        Assert.DoesNotContain("fuel-margin", defaultFuel.Triggers);
        var customFuel = RacePlanEngine.Evaluate(
            strategy,
            Input(lap: 3, age: 3) with { FuelKg = 32.5f },
            [],
            null,
            custom);
        Assert.Contains("fuel-margin", customFuel.Triggers);

        var twoSlowLaps = Input(lap: 6, age: 3) with { RecentValidLapTimesMs = [90_300, 90_300] };
        var defaultPace = RacePlanEngine.Evaluate(strategy, twoSlowLaps, [], null);
        Assert.DoesNotContain("pace-deviation", defaultPace.Triggers);
        var customPace = RacePlanEngine.Evaluate(strategy, twoSlowLaps, [], null, custom);
        Assert.Contains("pace-deviation", customPace.Triggers);

        var sampleRules = new RacePlanThresholds(
            FuelMinSamples: 3,
            FuelSampleWindow: 3,
            FuelSampleMaxKgPerLap: 10m);
        var twoSamples = Input(lap: 3, age: 3) with
        {
            FuelKg = 35.0f,
            RecentFuelSamplesKgPerLap = [2.0m, 2.1m],
        };
        var defaultSamples = RacePlanEngine.Evaluate(strategy, twoSamples, [], null);
        Assert.Contains("fuel-margin", defaultSamples.Triggers);
        var requiresThree = RacePlanEngine.Evaluate(strategy, twoSamples, [], null, sampleRules);
        Assert.DoesNotContain("fuel-margin", requiresThree.Triggers);

        var narrowWindow = new RacePlanThresholds(
            FuelMinSamples: 2,
            FuelSampleWindow: 2,
            FuelSampleMaxKgPerLap: 10m);
        var fourSamples = Input(lap: 3, age: 3) with
        {
            FuelKg = 40.0f,
            RecentFuelSamplesKgPerLap = [1.0m, 1.0m, 2.5m, 2.5m],
        };
        var wideDefault = RacePlanEngine.Evaluate(strategy, fourSamples, [], null);
        Assert.DoesNotContain("fuel-margin", wideDefault.Triggers);
        var narrow = RacePlanEngine.Evaluate(strategy, fourSamples, [], null, narrowWindow);
        Assert.Contains("fuel-margin", narrow.Triggers);
    }

    private static RacePlanInput Input(
        int lap,
        byte? compound = 17,
        byte? age = null,
        byte? weather = 0,
        byte? sc = 0,
        string type = "正赛",
        int total = 20) =>
        new(lap, total, compound, age, 20f, weather, sc, type);

    private static StrategyVersion Strategy(
        bool isWet = false,
        TyreCompound[]? compounds = null)
    {
        var planCompounds = compounds ?? [TyreCompound.Medium, TyreCompound.Hard];
        var stints = new List<StintPlan>();
        var start = 1;
        foreach (var (compound, index) in planCompounds.Select((compound, index) => (compound, index)))
        {
            var end = index == planCompounds.Length - 1 ? 20 : 10;
            stints.Add(new StintPlan(start, end, compound));
            start = end + 1;
        }

        var primary = new StrategyPlan(
            "主方案",
            stints.Count - 1,
            stints,
            1800m,
            1790m,
            1815m,
            0.5m,
            planCompounds[0].ToString(),
            "计划窗口",
            "中性胎 → 硬胎",
            "约 1.80 kg/圈",
            "降雨预案",
            "安全车预案",
            "干地正赛以至少一次停站作为规则基线",
            "按预计总时间排序。");
        var backup = primary with { Role = "备选方案" };
        return new StrategyVersion
        {
            Id = "strategy-version-7",
            StrategyId = "strategy-chain-1",
            VersionNumber = 3,
            Game = GameTitle.F1_25,
            RaceKind = RaceKind.Race,
            RaceLength = RaceLength.Percent25,
            TotalLaps = 20,
            IsWet = isWet,
            TrackName = "巴林国际赛道",
            CreatedAt = Start,
            SamePerformance = SamePerformanceState.Enabled,
            Risk = RiskAppetite.Balanced,
            Degradation = DegradationResolution.Unreliable(),
            InputFingerprint = "fingerprint",
            Primary = primary,
            Backup = backup,
            Explanation = "按预计总时间排序。",
            Disclaimer = StrategyEngine.FixedDisclaimer,
            MissingBasis = [],
        };
    }
}
