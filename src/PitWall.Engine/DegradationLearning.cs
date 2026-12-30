using PitWall.Contracts;

namespace PitWall.Engine;

/// <summary>
/// Estimates per-lap degradation from comparable clean stints. The slope of lap time against tyre
/// age is computed per stint with ordinary least squares, then pooled only inside the same
/// game/track/session-type/race-length/weather scope. Compound scopes and a cross-compound
/// "All" scope are both emitted; insufficient or invalid samples never produce a precise value.
/// </summary>
public static class DegradationLearner
{
    public const string MethodVersion = "stint-ols-v1";
    public const int MinimumStints = 3;
    public const int MinimumCleanLaps = 10;
    public const int MinimumLapsPerStint = 3;

    public static IReadOnlyList<LearnedDegradationRate> Learn(
        IEnumerable<ComparableStint> stints,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(stints);
        var samples = stints.ToArray();
        var results = new List<LearnedDegradationRate>();
        foreach (var group in samples.GroupBy(stint => StintScope(stint)))
        {
            results.Add(Build(group.Key, group.ToArray(), now));
        }

        foreach (var group in samples.GroupBy(stint => OverallScope(stint)))
        {
            results.Add(Build(group.Key, group.ToArray(), now));
        }

        return results
            .OrderBy(item => item.ScopeKey, StringComparer.Ordinal)
            .ToArray();
    }

    private static LearnedDegradationRate Build(
        Scope scope,
        IReadOnlyList<ComparableStint> stints,
        DateTimeOffset now)
    {
        var evidence = new List<StintRateEvidence>();
        var slopes = new List<(decimal Slope, int Laps)>();
        var excluded = 0;
        foreach (var stint in stints)
        {
            var clean = RemoveOutliers(stint.Laps);
            if (clean.Count < MinimumLapsPerStint)
            {
                excluded++;
                continue;
            }

            var slope = Slope(clean);
            if (slope is null ||
                slope.Value < 0 ||
                slope.Value > DegradationRateRules.MaxSecondsPerLap)
            {
                excluded++;
                continue;
            }

            slopes.Add((slope.Value, clean.Count));
            evidence.Add(new StintRateEvidence(
                stint.SessionId,
                stint.StintIndex,
                stint.StartLap,
                stint.EndLap,
                clean.Select(lap => lap.LapNumber).ToArray(),
                Math.Round(slope.Value, 4, MidpointRounding.AwayFromZero)));
        }

        var sampleStints = slopes.Count;
        var sampleLaps = slopes.Sum(item => item.Laps);
        var limitations = new List<string>
        {
            "倍率是 stint 内圈速对轮胎年龄的线性斜率（秒/圈）估计；未控制燃油负载、赛道演化和驾驶风格差异。",
            "仅使用完整、非模拟的正赛类场次；不完整场次、排位/练习与模拟数据不参与；每个 stint 内剔除偏离中位圈速超过 ±10% 的圈。",
            "按游戏、赛道、场次类型、赛程长度、干湿与轮胎配方分组；场次内天气突变与冲刺/正赛赛制细节尚未逐圈或逐类识别。",
        };
        if (excluded > 0)
        {
            limitations.Add($"已排除 {excluded} 个干净圈不足、负斜率或超出范围的 stint。");
        }

        if (sampleStints < MinimumStints || sampleLaps < MinimumCleanLaps)
        {
            return new LearnedDegradationRate(
                1,
                scope.Key,
                scope.Game,
                scope.TrackName,
                scope.SessionType,
                scope.RaceLength,
                scope.IsWet,
                scope.Compound,
                false,
                null,
                0m,
                0m,
                sampleStints,
                sampleLaps,
                MethodVersion,
                now,
                limitations,
                evidence,
                $"暂无可靠数据：需要至少 {MinimumStints} 个可比 stint 且 {MinimumCleanLaps} 个干净圈；当前 {sampleStints} 个 stint、{sampleLaps} 个干净圈。");
        }

        var central = slopes.Sum(item => item.Slope * item.Laps) / sampleLaps;
        var low = slopes.Min(item => item.Slope);
        var high = slopes.Max(item => item.Slope);
        var roundedCentral = Math.Round(central, 3, MidpointRounding.AwayFromZero);
        var roundedLow = Math.Round(low, 3, MidpointRounding.AwayFromZero);
        var roundedHigh = Math.Round(high, 3, MidpointRounding.AwayFromZero);
        roundedLow = Math.Min(roundedLow, roundedCentral);
        roundedHigh = Math.Max(roundedHigh, roundedCentral);
        if (!DegradationRateRules.IsValid(roundedCentral, roundedLow, roundedHigh))
        {
            return new LearnedDegradationRate(
                1,
                scope.Key,
                scope.Game,
                scope.TrackName,
                scope.SessionType,
                scope.RaceLength,
                scope.IsWet,
                scope.Compound,
                false,
                null,
                0m,
                0m,
                sampleStints,
                sampleLaps,
                MethodVersion,
                now,
                limitations,
                evidence,
                "样本斜率取整后越界，无法给出可靠倍率；请补充更多可比数据。");
        }

        return new LearnedDegradationRate(
            1,
            scope.Key,
            scope.Game,
            scope.TrackName,
            scope.SessionType,
            scope.RaceLength,
            scope.IsWet,
            scope.Compound,
            true,
            roundedCentral,
            roundedLow,
            roundedHigh,
            sampleStints,
            sampleLaps,
            MethodVersion,
            now,
            limitations,
            evidence,
            $"来自 {sampleStints} 个可比 stint、{sampleLaps} 个干净绿旗圈（方法 {MethodVersion}）。");
    }

    private static IReadOnlyList<ComparableLap> RemoveOutliers(IReadOnlyList<ComparableLap> laps)
    {
        if (laps.Count == 0)
        {
            return [];
        }

        var ordered = laps.OrderBy(lap => lap.LapTimeSeconds).ToArray();
        var median = ordered[ordered.Length / 2].LapTimeSeconds;
        return laps
            .Where(lap =>
                lap.LapTimeSeconds >= median * 0.9m &&
                lap.LapTimeSeconds <= median * 1.1m)
            .ToArray();
    }

    private static decimal? Slope(IReadOnlyList<ComparableLap> laps)
    {
        var count = laps.Count;
        var meanAge = laps.Average(lap => (decimal)lap.TyreAgeLaps);
        var meanTime = laps.Average(lap => lap.LapTimeSeconds);
        var numerator = 0m;
        var denominator = 0m;
        foreach (var lap in laps)
        {
            var ageDelta = lap.TyreAgeLaps - meanAge;
            numerator += ageDelta * (lap.LapTimeSeconds - meanTime);
            denominator += ageDelta * ageDelta;
        }

        return denominator == 0 ? null : numerator / denominator;
    }

    private static Scope StintScope(ComparableStint stint) =>
        new(
            stint.Game,
            stint.TrackName,
            stint.SessionType,
            stint.RaceLength,
            stint.IsWet,
            stint.Compound,
            RateScopeKeys.Build(
                stint.Game,
                stint.TrackName,
                stint.SessionType,
                stint.RaceLength,
                stint.IsWet,
                stint.Compound));

    private static Scope OverallScope(ComparableStint stint) =>
        new(
            stint.Game,
            stint.TrackName,
            stint.SessionType,
            stint.RaceLength,
            stint.IsWet,
            null,
            RateScopeKeys.Build(
                stint.Game,
                stint.TrackName,
                stint.SessionType,
                stint.RaceLength,
                stint.IsWet,
                null));

    private sealed record Scope(
        GameTitle Game,
        string TrackName,
        string SessionType,
        string RaceLength,
        bool IsWet,
        string? Compound,
        string Key);
}
