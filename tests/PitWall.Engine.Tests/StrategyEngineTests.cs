using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Engine.Tests;

public sealed class StrategyEngineTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly CarPerformanceSnapshot Performance = new()
    {
        Id = "perf-1",
        Game = GameTitle.F1_25,
        Season = "2026",
        Team = "测试车队",
        Aerodynamics = 80m,
        Chassis = 70m,
        PowerUnit = 60m,
        Reliability = 75m,
        Overall = 72m,
        CreatedAt = Now,
    };

    [Theory]
    [InlineData(RaceKind.Sprint, RaceLength.FiveLaps, 5)]
    [InlineData(RaceKind.Sprint, RaceLength.Percent25, 20)]
    [InlineData(RaceKind.Sprint, RaceLength.Percent50, 40)]
    [InlineData(RaceKind.Sprint, RaceLength.Percent100, 80)]
    [InlineData(RaceKind.Race, RaceLength.FiveLaps, 5)]
    [InlineData(RaceKind.Race, RaceLength.Percent25, 20)]
    [InlineData(RaceKind.Race, RaceLength.Percent50, 40)]
    [InlineData(RaceKind.Race, RaceLength.Percent100, 80)]
    public void All_eight_combinations_produce_primary_and_backup_with_contiguous_stints(
        RaceKind raceKind,
        RaceLength length,
        int totalLaps)
    {
        var version = StrategyEngine.Generate(Input(raceKind, length, totalLaps), Now);

        Assert.Equal("主方案", version.Primary.Role);
        Assert.Equal("备选方案", version.Backup.Role);
        Assert.Equal(StrategyEngine.FixedDisclaimer, version.Disclaimer);
        Assert.True(version.Primary.ExpectedTimeSeconds <= version.Backup.ExpectedTimeSeconds);
        Assert.True(version.Primary.LowTimeSeconds <= version.Primary.ExpectedTimeSeconds);
        Assert.True(version.Primary.HighTimeSeconds >= version.Primary.ExpectedTimeSeconds);
        foreach (var plan in new[] { version.Primary, version.Backup })
        {
            Assert.Equal(totalLaps, plan.Stints.Count == 0 ? 0 : plan.Stints[^1].EndLap);
            Assert.Equal(1, plan.Stints[0].StartLap);
            for (var index = 1; index < plan.Stints.Count; index++)
            {
                Assert.Equal(plan.Stints[index - 1].EndLap + 1, plan.Stints[index].StartLap);
            }

            Assert.Equal(plan.StopCount, plan.Stints.Count - 1);
            Assert.False(string.IsNullOrWhiteSpace(plan.RuleNotes));
            Assert.False(string.IsNullOrWhiteSpace(plan.RainPlan));
            Assert.False(string.IsNullOrWhiteSpace(plan.SafetyCarPlan));
            Assert.False(string.IsNullOrWhiteSpace(plan.FuelTarget));
            Assert.True(plan.Confidence is >= 0.2m and <= 0.9m);
        }

        if (raceKind == RaceKind.Sprint)
        {
            Assert.Contains("冲刺赛不强制进站", version.Primary.RuleNotes, StringComparison.Ordinal);
        }

        if (length == RaceLength.FiveLaps)
        {
            Assert.Equal(0, version.Primary.StopCount);
            Assert.Contains("不预设必然进站", version.Primary.RuleNotes, StringComparison.Ordinal);
        }

        if (raceKind == RaceKind.Race && length != RaceLength.FiveLaps && !version.IsWet)
        {
            Assert.True(version.Primary.StopCount >= 1);
            Assert.True(version.Backup.StopCount >= 1);
        }
    }

    [Fact]
    public void Degradation_resolver_prefers_manual_lock_and_refuses_unreliable_automatic_samples()
    {
        var manual = new DegradationRateCandidate(0.045m, 0.035m, 0.055m, 0, 0, true);
        var automatic = new DegradationRateCandidate(0.12m, 0.09m, 0.15m, 2, 8, false);
        var unlockedManual = manual with { Manual = false };

        var manualResult = DegradationRateResolver.Resolve(unlockedManual, automatic, manualLocked: true);
        Assert.True(manualResult.Reliable);
        Assert.Equal(0.045m, manualResult.SecondsPerLap);
        Assert.Contains("已锁定", manualResult.Reason, StringComparison.Ordinal);

        var insufficient = DegradationRateResolver.Resolve(null, automatic, false);
        Assert.False(insufficient.Reliable);
        Assert.Equal("暂无可靠数据", insufficient.Source);
        Assert.Null(insufficient.SecondsPerLap);
        Assert.Contains("3 个可比 stint", insufficient.Reason, StringComparison.Ordinal);

        var automaticEnough = DegradationRateResolver.Resolve(
            null,
            new DegradationRateCandidate(0.06m, 0.05m, 0.08m, 3, 12, false),
            false);
        Assert.True(automaticEnough.Reliable);
        Assert.Equal("自动学习", automaticEnough.Source);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DegradationRateResolver.Resolve(new DegradationRateCandidate(0.8m, 0.7m, 0.9m, 0, 0, true), null, false));
    }

    [Fact]
    public void Missing_reliable_rate_widens_interval_and_lowers_confidence_and_is_disclosed()
    {
        var reliableInput = Input(RaceKind.Race, RaceLength.Percent25, 20) with
        {
            ManualDegradation = new DegradationRateCandidate(0.055m, 0.04m, 0.07m, 0, 0, true),
        };
        var reliable = StrategyEngine.Generate(reliableInput, Now);
        var unreliable = StrategyEngine.Generate(Input(RaceKind.Race, RaceLength.Percent25, 20), Now);

        Assert.True(reliable.Degradation.Reliable);
        Assert.False(unreliable.Degradation.Reliable);
        Assert.Contains(unreliable.MissingBasis, item => item.Contains("暂无可靠数据", StringComparison.Ordinal));
        Assert.True(unreliable.Primary.Confidence < reliable.Primary.Confidence);
        Assert.True(unreliable.Primary.HighTimeSeconds - unreliable.Primary.LowTimeSeconds >
                    reliable.Primary.HighTimeSeconds - reliable.Primary.LowTimeSeconds);
        Assert.Contains("暂无可靠数据", unreliable.Explanation, StringComparison.Ordinal);
    }

    [Fact]
    public void Risk_tyre_fuel_targets_and_same_performance_materially_affect_the_strategy()
    {
        var aggressive = StrategyEngine.Generate(Input(RaceKind.Sprint, RaceLength.Percent50, 40) with { Risk = RiskAppetite.Aggressive }, Now);
        var conservative = StrategyEngine.Generate(Input(RaceKind.Sprint, RaceLength.Percent50, 40) with { Risk = RiskAppetite.Conservative }, Now);
        Assert.NotEqual(aggressive.Primary.StopCount, conservative.Primary.StopCount);
        Assert.NotEqual(aggressive.Primary.ExpectedTimeSeconds, conservative.Primary.ExpectedTimeSeconds);

        var fasterCar = Performance with { Id = "perf-2", Overall = 82m };
        var enabledA = StrategyEngine.Generate(Input(RaceKind.Race, RaceLength.Percent25, 20) with { SamePerformance = SamePerformanceState.Enabled, Performance = Performance }, Now);
        var enabledB = StrategyEngine.Generate(Input(RaceKind.Race, RaceLength.Percent25, 20) with { SamePerformance = SamePerformanceState.Enabled, Performance = fasterCar }, Now);
        var disabledA = StrategyEngine.Generate(Input(RaceKind.Race, RaceLength.Percent25, 20), Now);
        var disabledB = StrategyEngine.Generate(Input(RaceKind.Race, RaceLength.Percent25, 20) with { Performance = fasterCar }, Now);

        Assert.Equal(enabledA.Primary.ExpectedTimeSeconds, enabledB.Primary.ExpectedTimeSeconds);
        Assert.Contains("同性能", enabledA.Explanation, StringComparison.Ordinal);
        Assert.True(disabledB.Primary.ExpectedTimeSeconds < disabledA.Primary.ExpectedTimeSeconds);
        Assert.Matches("约 .*kg/圈", aggressive.Primary.FuelTarget);

        Assert.Throws<SamePerformanceUnconfirmedException>(() =>
            StrategyEngine.Generate(Input(RaceKind.Race, RaceLength.Percent25, 20) with { SamePerformance = SamePerformanceState.Unconfirmed }, Now));
    }

    [Fact]
    public void Wet_conditions_use_only_wet_tyres_and_mark_low_confidence_windows_and_fingerprints_are_stable()
    {
        var input = Input(RaceKind.Race, RaceLength.Percent25, 20) with { IsWet = true };
        var first = StrategyEngine.Generate(input, Now);
        var second = StrategyEngine.Generate(input, Now.AddMinutes(5));

        Assert.Contains(first.Primary.Stints, item => item.Compound is TyreCompound.Intermediate or TyreCompound.Wet);
        Assert.All(first.Primary.Stints, item => Assert.Contains(item.Compound, new[] { TyreCompound.Intermediate, TyreCompound.Wet }));
        Assert.Contains("湿地", first.Primary.RuleNotes, StringComparison.Ordinal);
        Assert.Equal(first.InputFingerprint, second.InputFingerprint);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(first.Primary.ExpectedTimeSeconds, second.Primary.ExpectedTimeSeconds);
        Assert.Contains(first.MissingBasis, item => item.Contains("暂无可靠数据", StringComparison.Ordinal));
    }

    private static StrategyInput Input(RaceKind kind, RaceLength length, int totalLaps) =>
        new(
            GameTitle.F1_25,
            kind,
            length,
            totalLaps,
            false,
            "巴林国际赛道",
            SamePerformanceState.Disabled,
            Performance,
            RiskAppetite.Balanced,
            DriverPreference.Default,
            90m,
            22m,
            1.8m,
            null,
            null,
            false);
}
