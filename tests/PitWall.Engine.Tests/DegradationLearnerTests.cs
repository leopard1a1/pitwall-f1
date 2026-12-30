using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Engine.Tests;

public sealed class DegradationLearnerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Three_comparable_stints_produce_weighted_overall_and_compound_scopes()
    {
        var stints = new[]
        {
            Stint("s1", 1, "Medium", 0.04m),
            Stint("s2", 2, "Medium", 0.05m),
            Stint("s3", 3, "Medium", 0.06m),
        };

        var learned = DegradationLearner.Learn(stints, Now);
        var compound = learned.Single(item => item.Compound == "Medium");
        var overall = learned.Single(item => item.Compound is null);

        foreach (var scope in new[] { compound, overall })
        {
            Assert.True(scope.Reliable);
            Assert.Equal(0.05m, scope.SecondsPerLap);
            Assert.Equal(0.04m, scope.Low);
            Assert.Equal(0.06m, scope.High);
            Assert.Equal(3, scope.SampleStints);
            Assert.Equal(12, scope.SampleLaps);
            Assert.Equal(3, scope.Evidence.Count);
            Assert.Equal(DegradationLearner.MethodVersion, scope.MethodVersion);
            Assert.Equal(Now, scope.ComputedAt);
            Assert.Contains("来自 3 个可比 stint、12 个干净绿旗圈", scope.Reason, StringComparison.Ordinal);
            Assert.Contains(scope.Limitations, item => item.Contains("未控制燃油负载", StringComparison.Ordinal));
        }

        Assert.Equal(RateScopeKeys.Build(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", false, "Medium"), compound.ScopeKey);
        Assert.Equal(RateScopeKeys.Build(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", false, null), overall.ScopeKey);
        Assert.All(compound.Evidence, evidence => Assert.Equal(4, evidence.CleanLaps.Count));
        Assert.Contains(compound.Evidence, evidence => evidence.SecondsPerLap == 0.06m && evidence.Laps(2, 3, 4, 5));
    }

    [Fact]
    public void Insufficient_samples_or_clean_laps_never_produce_a_precise_rate()
    {
        var twoStints = DegradationLearner.Learn(
            [Stint("s1", 1, "Medium", 0.05m), Stint("s2", 2, "Medium", 0.05m)],
            Now);
        var twoStintOverall = twoStints.Single(item => item.Compound is null);
        Assert.False(twoStintOverall.Reliable);
        Assert.Null(twoStintOverall.SecondsPerLap);
        Assert.Equal(2, twoStintOverall.SampleStints);
        Assert.Equal(8, twoStintOverall.SampleLaps);
        Assert.StartsWith("暂无可靠数据", twoStintOverall.Reason, StringComparison.Ordinal);
        Assert.Contains("当前 2 个 stint、8 个干净圈", twoStintOverall.Reason, StringComparison.Ordinal);

        var shortStints = DegradationLearner.Learn(
            [Stint("s1", 1, "Medium", 0.05m, 3), Stint("s2", 2, "Medium", 0.05m, 3), Stint("s3", 3, "Medium", 0.05m, 3)],
            Now);
        var shortOverall = shortStints.Single(item => item.Compound is null);
        Assert.False(shortOverall.Reliable);
        Assert.Null(shortOverall.SecondsPerLap);
        Assert.Equal(3, shortOverall.SampleStints);
        Assert.Equal(9, shortOverall.SampleLaps);
        Assert.StartsWith("暂无可靠数据", shortOverall.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_slopes_are_excluded_and_weather_scopes_are_separate()
    {
        var stints = new[]
        {
            Stint("dry-1", 1, "Medium", 0.05m),
            Stint("dry-2", 2, "Medium", 0.05m),
            Stint("dry-bad", 3, "Medium", -0.05m),
            Stint("wet-1", 1, "Wet", 0.12m, isWet: true),
        };

        var learned = DegradationLearner.Learn(stints, Now);
        var dryOverall = learned.Single(item =>
            item.Compound is null && !item.IsWet && item.ScopeKey == RateScopeKeys.Build(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", false, null));
        var wetOverall = learned.Single(item =>
            item.Compound is null && item.IsWet && item.ScopeKey == RateScopeKeys.Build(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", true, null));

        Assert.False(dryOverall.Reliable);
        Assert.Null(dryOverall.SecondsPerLap);
        Assert.Equal(2, dryOverall.SampleStints);
        Assert.Equal(8, dryOverall.SampleLaps);
        Assert.Contains(dryOverall.Limitations, item => item.Contains("已排除 1 个", StringComparison.Ordinal));
        Assert.False(wetOverall.Reliable);
        Assert.Equal(1, wetOverall.SampleStints);
        Assert.Equal(4, wetOverall.SampleLaps);

        var reliable = DegradationLearner.Learn(stints.Append(Stint("dry-3", 3, "Medium", 0.05m)), Now)
            .Single(item => item.ScopeKey == dryOverall.ScopeKey);
        Assert.True(reliable.Reliable);
        Assert.Equal(0.05m, reliable.SecondsPerLap);
        Assert.Equal(0.05m, reliable.Low);
        Assert.Equal(0.05m, reliable.High);
        Assert.Equal(3, reliable.SampleStints);
        Assert.Equal(12, reliable.SampleLaps);
    }

    [Fact]
    public void A_slow_outlier_lap_is_removed_before_the_slope_is_computed()
    {
        var baseStint = Stint("s-outlier", 1, "Medium", 0.05m, 5);
        var outlier = baseStint with
        {
            Laps = baseStint.Laps.Append(new ComparableLap(7, 7, 120.00m, 95f)).ToArray(),
        };
        var stints = new[]
        {
            outlier,
            Stint("s2", 2, "Medium", 0.05m),
            Stint("s3", 3, "Medium", 0.05m),
        };

        var overall = DegradationLearner.Learn(stints, Now)
            .Single(item => item.Compound is null);
        Assert.True(overall.Reliable);
        Assert.Equal(0.05m, overall.SecondsPerLap);
        var evidence = overall.Evidence.Single(item => item.SessionId == "s-outlier");
        Assert.Equal(5, evidence.CleanLaps.Count);
        Assert.DoesNotContain(7, evidence.CleanLaps);
        Assert.Equal(0.05m, evidence.SecondsPerLap);
    }

    private static ComparableStint Stint(
        string sessionId,
        int index,
        string compound,
        decimal slope,
        int cleanLaps = 4,
        bool isWet = false)
    {
        var laps = Enumerable.Range(0, cleanLaps)
            .Select(i =>
            {
                var age = i + 2;
                return new ComparableLap(age, age, 90m + slope * age, 100f - i);
            })
            .ToArray();
        return new ComparableStint(
            GameTitle.F1_25,
            "巴林国际赛道",
            "正赛",
            "25%",
            isWet,
            compound,
            sessionId,
            index,
            1,
            10,
            laps);
    }
}

internal static class EvidenceExtensions
{
    public static bool Laps(this StintRateEvidence evidence, params int[] expected) =>
        evidence.CleanLaps.SequenceEqual(expected);
}
