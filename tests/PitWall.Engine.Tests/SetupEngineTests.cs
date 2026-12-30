using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;

namespace PitWall.Engine.Tests;

public sealed class SetupEngineTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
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

    [Fact]
    public void Generated_values_are_deterministic_and_stay_inside_catalog_ranges_and_steps()
    {
        var first = SetupEngine.Generate(GameTitle.F1_25, Input(), Now);
        var second = SetupEngine.Generate(GameTitle.F1_25, Input(), Now.AddMinutes(1));
        var definitions = GameCatalog.For(GameTitle.F1_25).Parameters;

        Assert.Equal(definitions.Count, first.Suggestions.Count);
        Assert.Equal(first.Suggestions.Select(item => item.Value), second.Suggestions.Select(item => item.Value));
        Assert.Equal(first.InputFingerprint, second.InputFingerprint);
        Assert.NotEqual(first.Id, second.Id);
        foreach (var suggestion in first.Suggestions)
        {
            var definition = definitions.Single(item => item.Parameter == suggestion.Parameter);
            Assert.InRange(suggestion.Value, definition.Minimum, definition.Maximum);
            Assert.Equal(0m, (suggestion.Value - definition.Minimum) % definition.Step);
            Assert.True(suggestion.Low <= suggestion.Value && suggestion.Value <= suggestion.High);
            Assert.False(string.IsNullOrWhiteSpace(suggestion.Reason));
            Assert.False(string.IsNullOrWhiteSpace(suggestion.Tradeoff));
            Assert.Equal("辅助估算，不保证游戏内效果。", first.Disclaimer);
        }
    }

    [Fact]
    public void Locked_parameter_keeps_its_value_and_records_the_rejected_direction()
    {
        var input = Input() with { LockedValues = new Dictionary<SetupParameter, decimal> { [SetupParameter.FrontWing] = 1m } };
        var result = SetupEngine.Generate(GameTitle.F1_25, input, Now);
        var locked = result.Suggestions.Single(item => item.Parameter == SetupParameter.FrontWing);

        Assert.True(locked.Locked);
        Assert.Equal(1m, locked.Value);
        Assert.NotNull(locked.WouldHaveBeen);
        Assert.NotEqual(1m, locked.WouldHaveBeen);
        Assert.Contains("未采用变更", locked.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SetupParameter.FrontWing, 51)]
    [InlineData(SetupParameter.BrakeBiasPercent, 50.3)]
    [InlineData(SetupParameter.FrontTyrePressurePsi, 19.9)]
    public void Locked_value_outside_catalog_or_step_is_rejected(SetupParameter parameter, decimal value)
    {
        var input = Input() with { LockedValues = new Dictionary<SetupParameter, decimal> { [parameter] = value } };

        Assert.Throws<ArgumentOutOfRangeException>(() => SetupEngine.Generate(GameTitle.F1_25, input, Now));
    }

    [Fact]
    public void Wet_conditions_and_practice_feedback_change_the_relevant_parameters()
    {
        var dry = SetupEngine.Generate(GameTitle.F1_25, Input(), Now);
        var wet = SetupEngine.Generate(GameTitle.F1_25, Input() with { IsWet = true }, Now);
        var understeer = SetupEngine.Generate(GameTitle.F1_25, Input() with { Feedback = new PracticeFeedback(2, 0, 0, null) }, Now);
        var badTraction = SetupEngine.Generate(GameTitle.F1_25, Input() with { Feedback = new PracticeFeedback(0, 0, -2, null) }, Now);

        Assert.True(Value(wet, SetupParameter.RearWing) > Value(dry, SetupParameter.RearWing));
        Assert.True(Value(wet, SetupParameter.FrontTyrePressurePsi) < Value(dry, SetupParameter.FrontTyrePressurePsi));
        Assert.True(Value(understeer, SetupParameter.FrontWing) > Value(dry, SetupParameter.FrontWing));
        Assert.True(Value(badTraction, SetupParameter.OnThrottleDifferential) > Value(dry, SetupParameter.OnThrottleDifferential));
        Assert.Contains(wet.Suggestions, item => item.Reason.Contains("湿地", StringComparison.Ordinal));
    }

    [Fact]
    public void Unconfirmed_same_performance_blocks_generation_but_enabled_and_disabled_are_distinct()
    {
        Assert.Throws<SamePerformanceUnconfirmedException>(() =>
            SetupEngine.Generate(GameTitle.F1_25, Input() with { SamePerformance = SamePerformanceState.Unconfirmed }, Now));

        var enabled = SetupEngine.Generate(GameTitle.F1_25, Input() with { SamePerformance = SamePerformanceState.Enabled }, Now);
        var disabled = SetupEngine.Generate(GameTitle.F1_25, Input() with { SamePerformance = SamePerformanceState.Disabled }, Now);
        Assert.Equal(SamePerformanceState.Enabled, enabled.SamePerformance);
        Assert.Equal(SamePerformanceState.Disabled, disabled.SamePerformance);
        Assert.Contains(enabled.Suggestions, item => item.Reason.Contains("同性能", StringComparison.Ordinal));
    }

    [Fact]
    public void Unknown_track_or_missing_feedback_lowers_confidence_and_lists_missing_basis_without_inventing_precision()
    {
        var known = SetupEngine.Generate(GameTitle.F1_25, Input(), Now);
        var unknownTrack = SetupEngine.Generate(GameTitle.F1_25, Input() with { TrackName = "未收录测试赛道" }, Now);
        var noFeedback = SetupEngine.Generate(GameTitle.F1_25, Input() with { Feedback = null }, Now);

        Assert.True(unknownTrack.Suggestions[0].Confidence < known.Suggestions[0].Confidence);
        Assert.Contains(unknownTrack.MissingBasis, item => item.Contains("赛道", StringComparison.Ordinal));
        Assert.True(noFeedback.Suggestions[0].Confidence < known.Suggestions[0].Confidence);
        Assert.Contains(noFeedback.MissingBasis, item => item.Contains("练习反馈", StringComparison.Ordinal));
        Assert.True(unknownTrack.Suggestions[0].High - unknownTrack.Suggestions[0].Low >= known.Suggestions[0].High - known.Suggestions[0].Low);
    }

    [Fact]
    public void Current_values_produce_metric_deltas_without_changing_the_model_recommendation()
    {
        var withoutCurrent = SetupEngine.Generate(GameTitle.F1_25, Input(), Now);
        var withCurrent = SetupEngine.Generate(
            GameTitle.F1_25,
            Input() with { CurrentValues = CurrentValues() },
            Now);

        Assert.NotNull(withoutCurrent.Analysis);
        Assert.NotNull(withCurrent.Analysis);
        Assert.All(withoutCurrent.Analysis.Metrics, metric => Assert.Null(metric.Current));
        Assert.All(withoutCurrent.Analysis.Metrics, metric => Assert.Null(metric.Delta));
        Assert.All(withCurrent.Analysis.Metrics, metric =>
        {
            Assert.NotNull(metric.Current);
            Assert.NotNull(metric.Delta);
            Assert.Equal(metric.Recommended - metric.Current.Value, metric.Delta.Value);
        });
        Assert.Equal(
            withoutCurrent.Suggestions.Select(item => item.Value),
            withCurrent.Suggestions.Select(item => item.Value));
        Assert.Equal("setup-model/1", withCurrent.Analysis.ModelVersion);
        Assert.Equal(SetupModelEngine.Version, withCurrent.Analysis.ModelVersion);
    }

    [Fact]
    public void Symptoms_and_locks_change_only_allowed_values_and_are_explained_in_the_diagnosis()
    {
        var baseline = SetupEngine.Generate(
            GameTitle.F1_25,
            Input() with { Symptoms = [SetupSymptom.LowSpeedUndersteer], CurrentValues = CurrentValues() },
            Now);
        var locked = SetupEngine.Generate(
            GameTitle.F1_25,
            Input() with
            {
                Symptoms = [SetupSymptom.LowSpeedUndersteer],
                CurrentValues = CurrentValues(),
                LockedValues = new Dictionary<SetupParameter, decimal> { [SetupParameter.FrontWing] = 25m },
            },
            Now);

        Assert.True(Value(baseline, SetupParameter.FrontWing) > 25m);
        var diagnosis = Assert.Single(baseline.Analysis!.Diagnoses);
        Assert.Equal(SetupSymptom.LowSpeedUndersteer, diagnosis.Symptom);
        Assert.Contains(diagnosis.Actions, action => action.Parameter == "FrontWing" && action.Applied);
        Assert.Contains(diagnosis.Limitations, item => item.Contains("实际练习", StringComparison.Ordinal));
        Assert.Equal(25m, Value(locked, SetupParameter.FrontWing));
        var blocked = Assert.Single(locked.Analysis!.Diagnoses)
            .Actions.Single(action => action.Parameter == "FrontWing");
        Assert.True(blocked.BlockedByLock);
        Assert.False(blocked.Applied);
        Assert.Equal(25m, blocked.ToValue);
        Assert.Equal(25m, blocked.FromValue);
    }

    [Fact]
    public void Objective_changes_tradeoffs_and_bad_or_partial_current_values_are_rejected()
    {
        var qualifying = SetupEngine.Generate(
            GameTitle.F1_25,
            Input() with { Objective = SetupObjective.QualifyingPace },
            Now);
        var tyres = SetupEngine.Generate(
            GameTitle.F1_25,
            Input() with { Objective = SetupObjective.TyreManagement },
            Now);
        var fresh = SetupEngine.Generate(GameTitle.F1_25, Input(), Now);

        Assert.Equal(SetupObjective.QualifyingPace, qualifying.Analysis!.Objective);
        Assert.Equal(SetupObjective.TyreManagement, tyres.Analysis!.Objective);
        Assert.NotEqual(qualifying.InputFingerprint, tyres.InputFingerprint);
        Assert.Equal(SetupObjective.RaceBalance, fresh.Analysis!.Objective);
        var badCurrent = CurrentValues();
        badCurrent[SetupParameter.BrakeBiasPercent] = 50.3m;
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SetupEngine.Generate(
                GameTitle.F1_25,
                Input() with { CurrentValues = new Dictionary<SetupParameter, decimal> { [SetupParameter.FrontWing] = 25m } },
                Now));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SetupEngine.Generate(
                GameTitle.F1_25,
                Input() with
                {
                    CurrentValues = badCurrent,
                },
                Now));
    }

    [Fact]
    public void Three_matching_test_records_only_raise_confidence_and_are_frozen_in_the_version()
    {
        const string setupId = "setup-chain-1";
        var input = Input() with { SamePerformance = SamePerformanceState.Enabled, SetupId = setupId };
        var baseline = SetupEngine.Generate(GameTitle.F1_25, input, Now);
        var samples = Enumerable.Range(1, 3)
            .Select(index => new SetupCalibrationSample(
                $"record-{index}",
                setupId,
                GameTitle.F1_25,
                input.TrackName,
                input.IsWet,
                baseline.Analysis!.Objective,
                baseline.CatalogVersion,
                SetupModelEngine.Version,
                true,
                false))
            .Append(new SetupCalibrationSample(
                "record-simulated",
                setupId,
                GameTitle.F1_25,
                input.TrackName,
                input.IsWet,
                baseline.Analysis!.Objective,
                baseline.CatalogVersion,
                SetupModelEngine.Version,
                true,
                true))
            .ToArray();
        var calibrated = SetupEngine.Generate(
            GameTitle.F1_25,
            input with { CalibrationSamples = samples },
            Now);

        Assert.Equal(new[] { "record-1", "record-2", "record-3" }, calibrated.Analysis!.CalibrationSampleIds);
        Assert.True(calibrated.Analysis.ConfidenceAdjustment > 0m);
        Assert.Contains("不改变参数值", calibrated.Analysis.CalibrationNote);
        Assert.Equal(baseline.Suggestions.Select(item => item.Value), calibrated.Suggestions.Select(item => item.Value));
        Assert.All(calibrated.Suggestions, item => Assert.True(item.Confidence >= baseline.Suggestions
            .Single(source => source.Parameter == item.Parameter).Confidence));

        var insufficient = SetupEngine.Generate(
            GameTitle.F1_25,
            input with { CalibrationSamples = samples.Where(sample => sample.Id is "record-1" or "record-simulated").ToArray() },
            Now);
        Assert.Equal(0m, insufficient.Analysis!.ConfidenceAdjustment);
        Assert.Empty(insufficient.Analysis.CalibrationSampleIds);
        Assert.Equal(baseline.Suggestions.Select(item => item.Value), insufficient.Suggestions.Select(item => item.Value));
    }

    private static decimal Value(SetupVersion version, SetupParameter parameter) =>
        version.Suggestions.Single(item => item.Parameter == parameter).Value;

    private static Dictionary<SetupParameter, decimal> CurrentValues() => new()
    {
        [SetupParameter.FrontWing] = 25m,
        [SetupParameter.RearWing] = 25m,
        [SetupParameter.OnThrottleDifferential] = 55m,
        [SetupParameter.OffThrottleDifferential] = 55m,
        [SetupParameter.FrontAntiRollBar] = 6m,
        [SetupParameter.RearAntiRollBar] = 6m,
        [SetupParameter.FrontRideHeight] = 6m,
        [SetupParameter.RearRideHeight] = 6m,
        [SetupParameter.BrakeBiasPercent] = 56m,
        [SetupParameter.FrontTyrePressurePsi] = 22.8m,
        [SetupParameter.RearTyrePressurePsi] = 22.8m,
    };

    private static SetupInput Input() => new(
        Performance,
        SamePerformanceState.Disabled,
        false,
        "巴林国际赛道",
        "Race",
        "Balanced",
        new PracticeFeedback(0, 0, 0, null),
        new Dictionary<SetupParameter, decimal>());
}
