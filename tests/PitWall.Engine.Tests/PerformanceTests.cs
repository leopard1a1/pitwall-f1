using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Engine.Tests;

public sealed class PerformanceTests
{
    private static CarPerformanceSnapshot Snapshot(
        decimal? aero = 80m,
        decimal? chassis = 70m,
        decimal? power = 60m,
        decimal? reliability = 75m,
        decimal? overall = 72m,
        IReadOnlyList<PerformanceComponent>? locked = null) =>
        new()
        {
            Id = "perf-1",
            Game = GameTitle.F1_25,
            Season = "2026",
            Team = "测试车队",
            Aerodynamics = aero,
            Chassis = chassis,
            PowerUnit = power,
            Reliability = reliability,
            Overall = overall,
            CreatedAt = DateTimeOffset.UnixEpoch,
            LockedFields = locked ?? [],
        };

    [Fact]
    public void Unconfirmed_same_performance_blocks_dependency_on_vehicle_performance()
    {
        Assert.Throws<SamePerformanceUnconfirmedException>(() =>
            PerformanceVectorBuilder.Build(Snapshot(), SamePerformanceState.Unconfirmed));
    }

    [Fact]
    public void Enabled_same_performance_zeros_all_offsets_and_excludes_snapshot_differences()
    {
        var first = PerformanceVectorBuilder.Build(Snapshot(aero: 95m, power: 40m, overall: 85m), SamePerformanceState.Enabled);
        var second = PerformanceVectorBuilder.Build(Snapshot(aero: 20m, power: 90m, overall: 65m), SamePerformanceState.Enabled);

        Assert.True(first.ExcludedBySamePerformance);
        Assert.Equal(0m, first.AerodynamicsOffset);
        Assert.Equal(0m, first.PowerUnitOffset);
        Assert.Equal(first.RelativeScore(1, 1, 1, 1), second.RelativeScore(1, 1, 1, 1));
        Assert.Equal(first.RelativeScore(1, 0, 0, 0), second.RelativeScore(1, 0, 0, 0));
        Assert.Contains("同性能", first.Explanation, StringComparison.Ordinal);
    }

    [Fact]
    public void Overall_is_the_only_absolute_level_and_components_redistribute_zero_sum_structure()
    {
        var baseline = PerformanceVectorBuilder.Build(Snapshot(overall: 70m), SamePerformanceState.Disabled);
        var quickerOverall = PerformanceVectorBuilder.Build(Snapshot(overall: 80m), SamePerformanceState.Disabled);
        var equalDemand = baseline.RelativeScore(1, 1, 1, 1);
        var aeroTrack = baseline.RelativeScore(3, 0, 0, 0);
        var powerTrack = baseline.RelativeScore(0, 0, 3, 0);

        Assert.Equal(70m, equalDemand);
        Assert.Equal(80m, quickerOverall.RelativeScore(1, 1, 1, 1));
        Assert.Equal(10m, quickerOverall.RelativeScore(0, 1, 3, 0) - baseline.RelativeScore(0, 1, 3, 0));
        Assert.True(aeroTrack > powerTrack);
        Assert.Equal(0m, baseline.AerodynamicsOffset + baseline.ChassisOffset + baseline.PowerUnitOffset + baseline.ReliabilityOffset);
        Assert.DoesNotContain("同性能开启", baseline.Explanation, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_overall_or_components_lower_confidence_and_record_limitations()
    {
        var estimated = PerformanceVectorBuilder.Build(
            Snapshot(aero: 80m, chassis: 70m, power: null, reliability: 90m, overall: null),
            SamePerformanceState.Disabled);
        var complete = PerformanceVectorBuilder.Build(Snapshot(), SamePerformanceState.Disabled);

        Assert.Equal(80m, estimated.Overall);
        Assert.True(estimated.Confidence < complete.Confidence);
        Assert.Contains(estimated.MissingBasis, item => item.Contains("综合性能", StringComparison.Ordinal));
        Assert.Contains(estimated.MissingBasis, item => item.Contains("分项", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_all_performance_values_is_rejected_and_invalid_ranges_fail_validation()
    {
        Assert.Throws<PerformanceValidationException>(() =>
            PerformanceVectorBuilder.Build(Snapshot(null, null, null, null, null), SamePerformanceState.Disabled));
        Assert.Throws<PerformanceValidationException>(() =>
            CarPerformanceValidator.Validate(Snapshot(aero: 120m)));
    }

    [Fact]
    public void Validator_rejects_duplicate_locks_and_accepts_unknown_fields_as_null()
    {
        Assert.Throws<PerformanceValidationException>(() =>
            CarPerformanceValidator.Validate(Snapshot(locked: [PerformanceComponent.Chassis, PerformanceComponent.Chassis])));
        var unknown = Snapshot(power: null);
        Assert.Null(unknown.PowerUnit);
        CarPerformanceValidator.Validate(unknown);
    }
}
