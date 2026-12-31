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

        Assert.Equal(21, definitions.Count);
        Assert.Equal(definitions.Count, first.Suggestions.Count);
        Assert.Equal(first.Suggestions.Select(item => item.Value), second.Suggestions.Select(item => item.Value));
        Assert.Equal(first.InputFingerprint, second.InputFingerprint);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(9, first.Suggestions.Count(item => item.Value is not null));
        Assert.Equal(12, first.Suggestions.Count(item => item.Value is null));
        foreach (var suggestion in first.Suggestions)
        {
            var definition = definitions.Single(item => item.Parameter == suggestion.Parameter);
            Assert.False(string.IsNullOrWhiteSpace(suggestion.Reason));
            Assert.False(string.IsNullOrWhiteSpace(suggestion.Tradeoff));
            Assert.Equal("辅助估算，不保证游戏内效果。", first.Disclaimer);
            if (suggestion.Value is null)
            {
                Assert.Null(suggestion.Low);
                Assert.Null(suggestion.High);
                Assert.Null(suggestion.Confidence);
                Assert.Contains("未覆盖", suggestion.Source, StringComparison.Ordinal);
                continue;
            }

            Assert.True(GameSetupCatalog.IsLegal(definition, suggestion.Value.Value));
            Assert.NotNull(suggestion.Low);
            Assert.NotNull(suggestion.High);
            Assert.NotNull(suggestion.Confidence);
            Assert.True(suggestion.Low <= suggestion.Value && suggestion.Value <= suggestion.High);
            Assert.Equal(0m, (suggestion.Value.Value - definition.Minimum) % definition.Step);
        }
    }

    [Fact]
    public void Catalog_is_unified_for_every_f1_game_with_21_fields_and_explicit_units()
    {
        var games = Enum.GetValues<GameTitle>();
        var catalogs = games.Select(GameCatalog.For).ToArray();
        Assert.All(catalogs, catalog =>
        {
            Assert.Equal(GameCatalog.UnifiedCatalogVersion, catalog.Version);
            Assert.False(catalog.VerifiedByGameUi);
            Assert.Equal(21, catalog.Parameters.Count);
            Assert.Equal(catalogs[0].Parameters.Select(item => item.Name), catalog.Parameters.Select(item => item.Name));
            Assert.Equal(catalogs[0].Parameters.Select(item => item.Parameter), catalog.Parameters.Select(item => item.Parameter));
            Assert.Equal(7, catalog.Parameters.Select(item => item.Group).Distinct().Count());
            Assert.All(catalog.Parameters, definition => Assert.False(definition.StepsVerified));
        });

        var f1 = GameCatalog.For(GameTitle.F1_23);
        Assert.Equal("前翼气动设置", f1.Definition(SetupParameter.FrontWing).Name);
        Assert.Equal("尾翼气动设置", f1.Definition(SetupParameter.RearWing).Name);
        Assert.Equal("油门差速器调节", f1.Definition(SetupParameter.OnThrottleDifferential).Name);
        Assert.Equal("非油门差速器调节", f1.Definition(SetupParameter.OffThrottleDifferential).Name);
        Assert.Equal("前轮垂直倾角", f1.Definition(SetupParameter.FrontCamber).Name);
        Assert.Equal("后轮垂直倾角", f1.Definition(SetupParameter.RearCamber).Name);
        Assert.Equal("前轮前束", f1.Definition(SetupParameter.FrontToe).Name);
        Assert.Equal("后轮前束", f1.Definition(SetupParameter.RearToe).Name);
        Assert.Equal("前悬挂", f1.Definition(SetupParameter.FrontSuspension).Name);
        Assert.Equal("后悬挂", f1.Definition(SetupParameter.RearSuspension).Name);
        Assert.Equal("前防倾杆", f1.Definition(SetupParameter.FrontAntiRollBar).Name);
        Assert.Equal("后防倾杆", f1.Definition(SetupParameter.RearAntiRollBar).Name);
        Assert.Equal("前轮车身高度", f1.Definition(SetupParameter.FrontRideHeight).Name);
        Assert.Equal("后轮车身高度", f1.Definition(SetupParameter.RearRideHeight).Name);
        Assert.Equal("刹车压力", f1.Definition(SetupParameter.BrakePressure).Name);
        Assert.Equal("前轮刹车分配", f1.Definition(SetupParameter.FrontBrakeDistributionPercent).Name);
        Assert.Equal("右前胎压", f1.Definition(SetupParameter.FrontRightTyrePressurePsi).Name);
        Assert.Equal("左前胎压", f1.Definition(SetupParameter.FrontLeftTyrePressurePsi).Name);
        Assert.Equal("右后胎压", f1.Definition(SetupParameter.RearRightTyrePressurePsi).Name);
        Assert.Equal("左后胎压", f1.Definition(SetupParameter.RearLeftTyrePressurePsi).Name);
        Assert.Equal("载油量", f1.Definition(SetupParameter.FuelLoadKg).Name);

        Assert.Equal("公斤", f1.Definition(SetupParameter.FuelLoadKg).Unit);
        Assert.Equal("%", f1.Definition(SetupParameter.FrontBrakeDistributionPercent).Unit);
        Assert.Equal("°", f1.Definition(SetupParameter.FrontCamber).Unit);
        Assert.Equal("psi", f1.Definition(SetupParameter.FrontRightTyrePressurePsi).Unit);
        Assert.Equal("软 1", f1.Definition(SetupParameter.FrontSuspension).MinimumLabel);
        Assert.Equal("硬 41", f1.Definition(SetupParameter.FrontSuspension).MaximumLabel);
        Assert.Equal(22.0m, f1.Definition(SetupParameter.FrontLeftTyrePressurePsi).Minimum);
        Assert.Equal(25.0m, f1.Definition(SetupParameter.FrontLeftTyrePressurePsi).Maximum);
        Assert.Equal(20.0m, f1.Definition(SetupParameter.RearRightTyrePressurePsi).Minimum);
        Assert.Equal(23.0m, f1.Definition(SetupParameter.RearRightTyrePressurePsi).Maximum);
        Assert.Equal(5m, f1.Definition(SetupParameter.FuelLoadKg).Minimum);
        Assert.Equal(110m, f1.Definition(SetupParameter.FuelLoadKg).Maximum);

        var names = Enum.GetNames<SetupParameter>();
        Assert.DoesNotContain("BrakeBiasPercent", names);
        Assert.DoesNotContain("FrontTyrePressurePsi", names);
        Assert.DoesNotContain("RearTyrePressurePsi", names);
    }

    [Theory]
    [InlineData(SetupParameter.RearSuspension, 41, true)]
    [InlineData(SetupParameter.RearSuspension, 42, false)]
    [InlineData(SetupParameter.RearToe, 0.30, true)]
    [InlineData(SetupParameter.RearToe, 0.31, false)]
    [InlineData(SetupParameter.RearRightTyrePressurePsi, 20.0, true)]
    [InlineData(SetupParameter.RearRightTyrePressurePsi, 23.0, true)]
    [InlineData(SetupParameter.RearRightTyrePressurePsi, 24.0, false)]
    [InlineData(SetupParameter.FrontCamber, -3.50, true)]
    [InlineData(SetupParameter.FrontCamber, -3.51, false)]
    [InlineData(SetupParameter.FrontCamber, -3.005, false)]
    [InlineData(SetupParameter.FuelLoadKg, 5, true)]
    [InlineData(SetupParameter.FuelLoadKg, 110, true)]
    [InlineData(SetupParameter.FuelLoadKg, 4, false)]
    [InlineData(SetupParameter.BrakePressure, 80, true)]
    [InlineData(SetupParameter.BrakePressure, 100, true)]
    [InlineData(SetupParameter.BrakePressure, 101, false)]
    [InlineData(SetupParameter.FrontToe, 0.00, true)]
    [InlineData(SetupParameter.FrontToe, 0.10, true)]
    [InlineData(SetupParameter.FrontToe, 0.11, false)]
    public void Unified_catalog_boundaries_follow_legal_step_values(SetupParameter parameter, decimal value, bool legal)
    {
        var definition = GameCatalog.For(GameTitle.F1_23).Definition(parameter);
        Assert.Equal(legal, GameSetupCatalog.IsLegal(definition, value));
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

    [Fact]
    public void Multiple_locks_are_preserved_independently_in_the_same_generation()
    {
        var locks = new Dictionary<SetupParameter, decimal>
        {
            [SetupParameter.FrontWing] = 1m,
            [SetupParameter.RearWing] = 2m,
            [SetupParameter.RearRideHeight] = 31m,
            [SetupParameter.RearRightTyrePressurePsi] = 20.0m,
        };
        var result = SetupEngine.Generate(GameTitle.F1_25, Input() with { LockedValues = locks }, Now);

        Assert.Equal(1m, result.Suggestions.Single(item => item.Parameter == SetupParameter.FrontWing).Value);
        Assert.Equal(2m, result.Suggestions.Single(item => item.Parameter == SetupParameter.RearWing).Value);
        Assert.Equal(31m, result.Suggestions.Single(item => item.Parameter == SetupParameter.RearRideHeight).Value);
        var tyre = result.Suggestions.Single(item => item.Parameter == SetupParameter.RearRightTyrePressurePsi);
        Assert.True(tyre.Locked);
        Assert.Null(tyre.Value);
    }

    [Theory]
    [InlineData(SetupParameter.FrontWing, 51)]
    [InlineData(SetupParameter.FrontBrakeDistributionPercent, 50.3)]
    [InlineData(SetupParameter.FrontRightTyrePressurePsi, 19.9)]
    [InlineData(SetupParameter.RearSuspension, 42)]
    [InlineData(SetupParameter.RearToe, 0.31)]
    [InlineData(SetupParameter.FrontCamber, -3.51)]
    [InlineData(SetupParameter.FuelLoadKg, 4)]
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
        Assert.Null(RawValue(wet, SetupParameter.FrontRightTyrePressurePsi));
        Assert.True(Value(understeer, SetupParameter.FrontWing) > Value(dry, SetupParameter.FrontWing));
        Assert.True(Value(badTraction, SetupParameter.OnThrottleDifferential) > Value(dry, SetupParameter.OnThrottleDifferential));
        Assert.Contains(wet.Suggestions, item => item.Reason.Contains("湿地", StringComparison.Ordinal));
    }

    [Fact]
    public void New_fields_are_explicitly_uncovered_and_the_ui_never_receives_invented_values()
    {
        var result = SetupEngine.Generate(GameTitle.F1_25, Input(), Now);
        foreach (var parameter in new[]
                 {
                     SetupParameter.FuelLoadKg, SetupParameter.FrontCamber, SetupParameter.RearCamber,
                     SetupParameter.FrontToe, SetupParameter.RearToe, SetupParameter.FrontSuspension,
                     SetupParameter.RearSuspension, SetupParameter.BrakePressure,
                     SetupParameter.FrontRightTyrePressurePsi, SetupParameter.FrontLeftTyrePressurePsi,
                     SetupParameter.RearRightTyrePressurePsi, SetupParameter.RearLeftTyrePressurePsi,
                 })
        {
            var suggestion = result.Suggestions.Single(item => item.Parameter == parameter);
            Assert.Null(suggestion.Value);
            Assert.Null(suggestion.Low);
            Assert.Null(suggestion.High);
            Assert.Null(suggestion.Confidence);
            Assert.Contains("未覆盖", suggestion.Source, StringComparison.Ordinal);
        }

        Assert.Contains(result.MissingBasis, item => item.Contains("临时步进", StringComparison.Ordinal));
        Assert.Contains(result.Analysis!.Assumptions, item => item.Contains("9 项", StringComparison.Ordinal));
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

        var knownWing = Suggestion(known, SetupParameter.FrontWing);
        var unknownWing = Suggestion(unknownTrack, SetupParameter.FrontWing);
        var noFeedbackWing = Suggestion(noFeedback, SetupParameter.FrontWing);
        Assert.True(unknownWing.Confidence < knownWing.Confidence);
        Assert.Contains(unknownTrack.MissingBasis, item => item.Contains("赛道", StringComparison.Ordinal));
        Assert.True(noFeedbackWing.Confidence < knownWing.Confidence);
        Assert.Contains(noFeedback.MissingBasis, item => item.Contains("练习反馈", StringComparison.Ordinal));
        Assert.True(unknownWing.High - unknownWing.Low >= knownWing.High - knownWing.Low);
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
        Assert.Equal(SetupModelEngine.Version, withCurrent.Analysis.ModelVersion);
        Assert.Equal("setup-model/2", withCurrent.Analysis.ModelVersion);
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
        badCurrent[SetupParameter.FrontBrakeDistributionPercent] = 50.3m;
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
        Assert.All(
            calibrated.Suggestions.Where(item => item.Confidence is not null),
            item => Assert.True(item.Confidence!.Value >= baseline.Suggestions
                .Single(source => source.Parameter == item.Parameter).Confidence!.Value));

        var insufficient = SetupEngine.Generate(
            GameTitle.F1_25,
            input with { CalibrationSamples = samples.Where(sample => sample.Id is "record-1" or "record-simulated").ToArray() },
            Now);
        Assert.Equal(0m, insufficient.Analysis!.ConfidenceAdjustment);
        Assert.Empty(insufficient.Analysis.CalibrationSampleIds);
        Assert.Equal(baseline.Suggestions.Select(item => item.Value), insufficient.Suggestions.Select(item => item.Value));
    }

    private static SetupParameterSuggestion Suggestion(SetupVersion version, SetupParameter parameter) =>
        version.Suggestions.Single(item => item.Parameter == parameter);

    private static decimal? RawValue(SetupVersion version, SetupParameter parameter) =>
        version.Suggestions.Single(item => item.Parameter == parameter).Value;

    private static decimal Value(SetupVersion version, SetupParameter parameter) =>
        RawValue(version, parameter) ?? throw new InvalidOperationException($"{parameter} 未覆盖，不应作为有值推荐读取。");

    private static Dictionary<SetupParameter, decimal> CurrentValues() => new()
    {
        [SetupParameter.FrontWing] = 25m,
        [SetupParameter.RearWing] = 25m,
        [SetupParameter.OnThrottleDifferential] = 55m,
        [SetupParameter.OffThrottleDifferential] = 55m,
        [SetupParameter.FrontCamber] = -3.00m,
        [SetupParameter.RearCamber] = -1.50m,
        [SetupParameter.FrontToe] = 0.05m,
        [SetupParameter.RearToe] = 0.25m,
        [SetupParameter.FrontSuspension] = 40m,
        [SetupParameter.RearSuspension] = 13m,
        [SetupParameter.FrontAntiRollBar] = 6m,
        [SetupParameter.RearAntiRollBar] = 6m,
        [SetupParameter.FrontRideHeight] = 40m,
        [SetupParameter.RearRideHeight] = 40m,
        [SetupParameter.BrakePressure] = 100m,
        [SetupParameter.FrontBrakeDistributionPercent] = 56m,
        [SetupParameter.FrontRightTyrePressurePsi] = 22.7m,
        [SetupParameter.FrontLeftTyrePressurePsi] = 22.7m,
        [SetupParameter.RearRightTyrePressurePsi] = 20.3m,
        [SetupParameter.RearLeftTyrePressurePsi] = 20.3m,
        [SetupParameter.FuelLoadKg] = 20m,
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
