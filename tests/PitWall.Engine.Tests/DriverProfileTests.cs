using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Engine.Tests;

public sealed class DriverProfileTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Insufficient_samples_never_produce_conclusions()
    {
        var profile = DriverProfileCalculator.Build("p1", GameTitle.F1_25, Laps(8, 2, 90_000, 500), Start);

        Assert.Equal(8, profile.ValidLapCount);
        Assert.Equal(0m, profile.OverallConfidence);
        Assert.Equal("样本不足", profile.OverallBand);
        Assert.All(profile.Dimensions.Where(item => item.Dimension is ProfileDimension.LapTimeConsistency or ProfileDimension.SpeedVariation),
            item =>
            {
                Assert.Equal(ProfileDimensionStatus.InsufficientSamples, item.Status);
                Assert.Null(item.Value);
            });
        Assert.All(profile.Dimensions.Where(item => item.Dimension is not (ProfileDimension.LapTimeConsistency or ProfileDimension.SpeedVariation)),
            item => Assert.Equal(ProfileDimensionStatus.UnsupportedByGameData, item.Status));
    }

    [Fact]
    public void Supported_dimensions_need_enough_laps_and_sessions_and_carry_basis_and_limitations()
    {
        var profile = DriverProfileCalculator.Build("p1", GameTitle.F1_25, Laps(12, 2, 90_000, 400), Start);

        var consistency = profile.Dimensions.Single(item => item.Dimension == ProfileDimension.LapTimeConsistency);
        var speed = profile.Dimensions.Single(item => item.Dimension == ProfileDimension.SpeedVariation);
        Assert.Equal(12, profile.ValidLapCount);
        Assert.Equal(2, profile.SessionCount);
        Assert.Equal(ProfileDimensionStatus.Available, consistency.Status);
        Assert.Equal(ProfileDimensionStatus.Available, speed.Status);
        Assert.NotNull(consistency.Value);
        Assert.NotNull(speed.Value);
        Assert.NotEmpty(consistency.Basis);
        Assert.NotEmpty(consistency.Limitations);
        Assert.True(profile.OverallConfidence > 0);
        Assert.Equal(ProfileDimensionStatus.UnsupportedByGameData,
            profile.Dimensions.Single(item => item.Dimension == ProfileDimension.Aggression).Status);
    }

    [Fact]
    public void Stable_laps_score_higher_consistency_and_lower_speed_variation_than_erratic_laps()
    {
        var stable = DriverProfileCalculator.Build("stable", GameTitle.F1_25, Laps(12, 2, 90_000, 80), Start);
        var erratic = DriverProfileCalculator.Build("erratic", GameTitle.F1_25, Laps(12, 2, 90_000, 2_500), Start);
        var stableConsistency = stable.Dimensions.Single(item => item.Dimension == ProfileDimension.LapTimeConsistency).Value!.Value;
        var erraticConsistency = erratic.Dimensions.Single(item => item.Dimension == ProfileDimension.LapTimeConsistency).Value!.Value;
        var stableVariation = stable.Dimensions.Single(item => item.Dimension == ProfileDimension.SpeedVariation).Value!.Value;
        var erraticVariation = erratic.Dimensions.Single(item => item.Dimension == ProfileDimension.SpeedVariation).Value!.Value;

        Assert.True(stableConsistency > erraticConsistency);
        Assert.True(stableVariation < erraticVariation);
    }

    [Fact]
    public void Simulated_invalid_wrong_game_and_pre_clear_laps_never_enter_the_profile()
    {
        var laps = Laps(12, 2, 90_000, 1_000).ToList();
        laps.AddRange(Laps(12, 2, 89_000, 100).Select(lap => lap with { Simulated = true }));
        laps.AddRange(Laps(12, 2, 89_000, 100).Select(lap => lap with { IsValid = false }));
        laps.AddRange(Laps(12, 2, 89_000, 100).Select(lap => lap with { Game = GameTitle.F1_24 }));
        var clearedAt = Start.AddDays(20);
        laps = laps.Select(lap => lap with { CompletedAt = Start.AddDays(1) }).ToList();
        var profileAfterClear = DriverProfileCalculator.Build("p1", GameTitle.F1_25, laps, Start.AddDays(30), clearedAt);
        Assert.Equal(0, profileAfterClear.ValidLapCount);
        Assert.Equal(0m, profileAfterClear.OverallConfidence);

        var fresh = Laps(12, 2, 90_000, 500).Select(lap => lap with { CompletedAt = clearedAt.AddDays(1) }).ToArray();
        var freshSimulated = Laps(12, 2, 89_000, 100).Select(lap => lap with { Simulated = true, CompletedAt = clearedAt.AddDays(1) }).ToArray();
        var rebuilt = DriverProfileCalculator.Build("p1", GameTitle.F1_25, fresh.Concat(freshSimulated).ToArray(), Start.AddDays(30), clearedAt);
        Assert.Equal(12, rebuilt.ValidLapCount);
        Assert.Equal(clearedAt, rebuilt.ClearedAt);
    }

    [Fact]
    public void Wet_filter_uses_only_matching_laps_and_preferences_are_independent_of_profile()
    {
        var dry = Laps(6, 1, 90_000, 200);
        var wet = Laps(6, 1, 100_000, 300).Select(lap => lap with { IsWet = true, SessionId = "wet-" + lap.SessionId }).ToArray();
        var profile = DriverProfileCalculator.Build("p1", GameTitle.F1_25, dry.Concat(wet).ToArray(), Start, wetFilter: true);
        var preference = DriverPreference.Default.WithRisk("Aggressive").WithPriority("Tyres");
        var cleared = DriverProfileCalculator.Build("p2", GameTitle.F1_25, [], Start, clearedAt: Start.AddDays(1));

        Assert.Equal(6, profile.ValidLapCount);
        Assert.Equal(1, profile.SessionCount);
        Assert.Equal(0m, profile.OverallConfidence);
        Assert.Equal("Aggressive", preference.RiskAppetite);
        Assert.Equal("Tyres", preference.Priority);
        Assert.Equal(0, cleared.ValidLapCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => preference.WithRisk("Reckless"));
        Assert.Throws<ArgumentOutOfRangeException>(() => preference.WithPriority("Neither"));
    }

    private static ProfileLap[] Laps(int count, int sessions, uint baseTime, uint increment)
    {
        var result = new List<ProfileLap>();
        for (var index = 0; index < count; index++)
        {
            result.Add(new ProfileLap(
                GameTitle.F1_25,
                $"session-{index % sessions}",
                index + 1,
                Start.AddMinutes(index * 2),
                baseTime + (uint)(index % 3 == 0 ? 0 : increment),
                true,
                false,
                false));
        }

        return result.ToArray();
    }
}
