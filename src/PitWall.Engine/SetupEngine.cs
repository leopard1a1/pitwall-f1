using System.Security.Cryptography;
using System.Text;
using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Engine;

public sealed record PracticeFeedback(
    int Balance, // -2 = strong oversteer, 0 = neutral, +2 = strong understeer
    int BrakingStability, // -2 = poor, +2 = excellent
    int Traction, // -2 = poor, +2 = excellent
    string? Note);

public sealed record SetupCalibrationSample(
    string Id,
    string SetupId,
    GameTitle Game,
    string TrackName,
    bool IsWet,
    SetupObjective Objective,
    string CatalogVersion,
    string? ModelVersion,
    bool IncludeInCalibration,
    bool Simulated);

public sealed record SetupInput(
    CarPerformanceSnapshot? Performance,
    SamePerformanceState SamePerformance,
    bool IsWet,
    string TrackName,
    string Orientation, // Qualifying or Race
    string DriverPreference, // Conservative, Balanced, Aggressive
    PracticeFeedback? Feedback,
    IReadOnlyDictionary<SetupParameter, decimal> LockedValues,
    SetupObjective? Objective = null,
    IReadOnlyDictionary<SetupParameter, decimal>? CurrentValues = null,
    IReadOnlyList<SetupSymptom>? Symptoms = null,
    IReadOnlyList<SetupCalibrationSample>? CalibrationSamples = null,
    string? SetupId = null);

public sealed record SetupParameterSuggestion(
    SetupParameter Parameter,
    string Name,
    decimal? Value,
    decimal? Low,
    decimal? High,
    decimal? Confidence,
    bool Locked,
    decimal? WouldHaveBeen,
    string Reason,
    string Tradeoff,
    string Source);

public sealed record SetupVersion
{
    public int SchemaVersion { get; init; } = 1;
    public required string Id { get; init; }
    public string SetupId { get; init; } = string.Empty;
    public int VersionNumber { get; init; }
    public string? ParentVersionId { get; init; }
    public required GameTitle Game { get; init; }
    public required string TrackName { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required string Orientation { get; init; }
    public required bool IsWet { get; init; }
    public required SamePerformanceState SamePerformance { get; init; }
    public string? PerformanceSnapshotId { get; init; }
    public required string CatalogVersion { get; init; }
    public required string InputFingerprint { get; init; }
    public required IReadOnlyList<SetupParameterSuggestion> Suggestions { get; init; }
    public required string TradeoffSummary { get; init; }
    public required string ConfidenceNote { get; init; }
    public required string Disclaimer { get; init; }
    public IReadOnlyList<string> MissingBasis { get; init; } = [];
    public SetupAnalysisDto? Analysis { get; init; }
}

/// <summary>
/// Deterministic constrained setup generator. It works only within the versioned catalog ranges and
/// never changes a locked field, including when its calculated preferred value would differ.
/// </summary>
public static class SetupEngine
{
    public const string FixedDisclaimer = "辅助估算，不保证游戏内效果。";

    public static SetupVersion Generate(GameTitle game, SetupInput input, DateTimeOffset createdAt)
    {
        var catalog = GameCatalog.For(game);
        foreach (var (parameter, value) in input.LockedValues)
        {
            var definition = Definition(catalog, parameter);
            if (!GameSetupCatalog.IsLegal(definition, value))
            {
                throw new ArgumentOutOfRangeException(nameof(input), $"{definition.Name} 的锁定值 {value} 不在目录范围或步进内。");
            }
        }

        if (input.CurrentValues is not null)
        {
            if (input.CurrentValues.Count != catalog.Parameters.Count ||
                catalog.Parameters.Any(definition => !input.CurrentValues.ContainsKey(definition.Parameter)))
            {
                throw new ArgumentOutOfRangeException(nameof(input), "当前调教必须提供目录中的全部参数。");
            }

            foreach (var (parameter, value) in input.CurrentValues)
            {
                var definition = Definition(catalog, parameter);
                if (!GameSetupCatalog.IsLegal(definition, value))
                {
                    throw new ArgumentOutOfRangeException(nameof(input), $"{definition.Name} 的当前值 {value} 不在目录范围或步进内。");
                }
            }
        }

        var vector = PerformanceVectorBuilder.Build(input.Performance, input.SamePerformance);
        var model = SetupModelEngine.Evaluate(
            catalog,
            new SetupModelInput(
                input.IsWet,
                input.Orientation,
                input.DriverPreference,
                input.Feedback,
                input.Objective,
                input.CurrentValues,
                input.Symptoms,
                input.LockedValues));
        var suggestions = new List<SetupParameterSuggestion>(catalog.Parameters.Count);
        var missing = new List<string>(vector.MissingBasis);
        if (TrackCatalog.Find(input.TrackName) is null)
        {
            missing.Add("该赛道没有版本化工程资料，使用通用基线并降低置信度。");
        }

        if (input.SamePerformance == SamePerformanceState.Disabled && input.Performance?.Overall is null)
        {
            missing.Add("车辆综合性能由分项估算，性能对调教的影响确定性较低。");
        }

        var baseConfidence = vector.Confidence * (TrackCatalog.Find(input.TrackName) is null ? 0.78m : 0.92m);
        if (input.IsWet)
        {
            baseConfidence *= 0.86m;
            missing.Add("湿地调教窗口较宽，需以实际练习反馈校正。");
        }

        if (input.Feedback is null)
        {
            baseConfidence *= 0.9m;
            missing.Add("尚未填写练习反馈。");
        }

        if (input.CurrentValues is null)
        {
            missing.Add("未提供当前调教值，无法计算相对车辆现状的变化；对照值为模型中性种子。");
        }

        if (!catalog.VerifiedByGameUi)
        {
            missing.Add(catalog.VerificationNote);
        }

        var uncoveredCount = catalog.Parameters.Count(definition => !SetupModelEngine.IsCovered(definition.Parameter));
        missing.Add($"模型仅对 {catalog.Parameters.Count - uncoveredCount} 项有既有语义的工程方向；其余 {uncoveredCount} 项（载油量、四轮定位、前后悬挂、刹车压力、四轮胎压）没有该系列的模型依据，手动生成的推荐值为“未覆盖”。");

        var calibrationSamples = SelectCalibrationSamples(game, input, catalog, model.Objective);
        var calibrationAdjustment = calibrationSamples.Length >= 3
            ? Math.Min(0.06m, calibrationSamples.Length * 0.015m)
            : 0m;
        baseConfidence = Math.Min(0.95m, baseConfidence + calibrationAdjustment);
        var calibrationNote = calibrationSamples.Length switch
        {
            >= 3 => $"{calibrationSamples.Length} 条可比测试记录仅用于提高模型置信度（+{calibrationAdjustment:0.###}），不改变参数值、目标或锁定；圈速受交通、天气和驾驶影响，不作因果证明。",
            > 0 => $"仅 {calibrationSamples.Length} 条可比测试记录；至少需要 3 条才调整置信度，本次未调整。",
            _ => "没有同一版本链、条件与模型版本可比的测试记录；本次未校准置信度。",
        };

        foreach (var definition in catalog.Parameters)
        {
            var locked = input.LockedValues.TryGetValue(definition.Parameter, out var lockedValue);
            if (!SetupModelEngine.IsCovered(definition.Parameter))
            {
                suggestions.Add(new SetupParameterSuggestion(
                    definition.Parameter,
                    definition.Name,
                    null,
                    null,
                    null,
                    null,
                    locked,
                    null,
                    $"当前模型没有“{definition.Name}”的调校依据，手动生成不给出推荐值，标记为未覆盖。{(locked ? "该项已锁定；锁定不会使未覆盖字段产生推荐值。" : string.Empty)}",
                    definition.Tradeoff,
                    "未覆盖 · 无模型依据"));
                continue;
            }

            var preferred = model.PreferredValues[definition.Parameter];
            var value = model.Values[definition.Parameter];
            var confidence = Math.Clamp(baseConfidence, 0.2m, 0.95m);
            var spread = StepSpanFor(definition, confidence);
            var low = Math.Max(definition.Minimum, value - spread);
            var high = Math.Min(definition.Maximum, value + spread);
            var wouldHaveBeen = locked && Math.Abs(preferred - value) >= definition.Step / 2m ? preferred : (decimal?)null;
            var reason = BuildReason(definition, input, model, locked, wouldHaveBeen);
            var tradeoff = definition.Tradeoff;
            if (locked && wouldHaveBeen is null)
            {
                tradeoff = "当前锁定值与生成方向一致；锁定仍会保留。";
            }

            if (vector.ExcludedBySamePerformance && definition.Parameter is SetupParameter.FrontWing or SetupParameter.RearWing or SetupParameter.FrontRideHeight or SetupParameter.RearRideHeight)
            {
                reason += " 本场同性能已开启，不依据车辆性能差异调整该项。";
            }

            suggestions.Add(new SetupParameterSuggestion(
                definition.Parameter,
                definition.Name,
                value,
                low,
                high,
                confidence,
                locked,
                wouldHaveBeen,
                reason,
                tradeoff,
                $"推算 · {catalog.Version} · {SetupModelEngine.Version}"));
        }

        var analysis = new SetupAnalysisDto(
            SetupModelEngine.Version,
            model.Objective,
            model.ObjectiveSource,
            model.Metrics,
            model.Sensitivities,
            model.Diagnoses
                .Select(item => item with { Confidence = Math.Clamp(baseConfidence, 0.2m, 0.95m) })
                .ToArray(),
            calibrationSamples.Length >= 3
                ? calibrationSamples.Select(item => item.Id).ToArray()
                : [],
            [
                "模型使用固定工程系数，在当前目录范围与步进内做确定性搜索；不是游戏物理模拟。",
                "指标为 0–100 相对工程分，不是圈速、温度或成绩保证；当前调教缺失时不给出变化值。",
                "模型仅覆盖 9 项与旧方向同义的参数；载油量、四轮定位、前后悬挂、刹车压力和四轮胎压共 12 项未覆盖，不参与雷达与参数推荐。",
                "目录的名称、单位、范围与显示精度按产品口径；合法离散步进尚未取得 F1 系列实机核对证据，当前为临时步进。",
                "症状与练习反馈会改变模型权重；它们不能替代真实圈速、轮胎磨损与驾驶验证。",
            ],
            calibrationNote,
            calibrationAdjustment);
        var id = Guid.CreateVersion7().ToString("N");
        return new SetupVersion
        {
            Id = id,
            SetupId = id,
            Game = game,
            TrackName = input.TrackName,
            CreatedAt = createdAt,
            Orientation = input.Orientation,
            IsWet = input.IsWet,
            SamePerformance = input.SamePerformance,
            PerformanceSnapshotId = input.Performance?.Id,
            CatalogVersion = catalog.Version,
            InputFingerprint = Fingerprint(game, input, model.Objective),
            Suggestions = suggestions,
            TradeoffSummary = "模型在目录范围内按目标做确定性权衡：转向响应、稳定性、热负荷与直道效率互相制约。请把锁定项、当前调教与练习反馈结合判断。",
            ConfidenceNote = "置信度由性能依据、赛道资料、天气窗口、同性能状态与练习反馈共同降低；测试记录只能小幅提高置信度，它不是成绩保证。",
            Disclaimer = FixedDisclaimer,
            MissingBasis = missing,
            Analysis = analysis,
        };
    }

    private static string BuildReason(
        SetupParameterDefinition definition,
        SetupInput input,
        SetupModelResult model,
        bool locked,
        decimal? wouldHaveBeen)
    {
        var modelReason = model.Reasons[definition.Parameter];
        if (wouldHaveBeen is not null)
        {
            return $"{definition.Reason} {modelReason} 生成方向为 {wouldHaveBeen}，但该项已锁定，保留 {input.LockedValues[definition.Parameter]}，未采用变更。";
        }

        var conditions = $"{(input.IsWet ? "湿地" : "干地")}、{input.Orientation} 取向、{input.DriverPreference} 偏好";
        if (input.Feedback is not null)
        {
            conditions += "，并已计入练习反馈";
        }

        if (input.SamePerformance == SamePerformanceState.Enabled)
        {
            conditions += "；同性能开启，不采用车辆性能优势";
        }

        return $"{definition.Reason} {modelReason} 适用条件：{conditions}。{(locked ? "该项已锁定。" : string.Empty)}";
    }

    private static decimal StepSpanFor(SetupParameterDefinition definition, decimal confidence)
    {
        var spanSteps = confidence >= 0.8m ? 0m : confidence >= 0.6m ? 1m : 2m;
        return definition.Step * spanSteps;
    }

    private static SetupParameterDefinition Definition(GameSetupCatalog catalog, SetupParameter parameter) =>
        catalog.Parameters.Single(item => item.Parameter == parameter);

    private static SetupCalibrationSample[] SelectCalibrationSamples(
        GameTitle game,
        SetupInput input,
        GameSetupCatalog catalog,
        SetupObjective objective)
    {
        if (string.IsNullOrWhiteSpace(input.SetupId) || input.CalibrationSamples is null)
        {
            return [];
        }

        return input.CalibrationSamples
            .Where(sample =>
                sample.SetupId == input.SetupId &&
                sample.Game == game &&
                string.Equals(sample.TrackName, input.TrackName, StringComparison.Ordinal) &&
                sample.IsWet == input.IsWet &&
                sample.Objective == objective &&
                sample.CatalogVersion == catalog.Version &&
                sample.ModelVersion == SetupModelEngine.Version &&
                sample.IncludeInCalibration &&
                !sample.Simulated)
            .GroupBy(sample => sample.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderBy(sample => sample.Id, StringComparer.Ordinal)
            .Take(20)
            .ToArray();
    }

    private static string Fingerprint(GameTitle game, SetupInput input, SetupObjective objective)
    {
        var text = new StringBuilder()
            .Append(game)
            .Append('|').Append(input.TrackName)
            .Append('|').Append(input.Orientation)
            .Append('|').Append(input.IsWet)
            .Append('|').Append(input.DriverPreference)
            .Append('|').Append(input.SamePerformance)
            .Append('|').Append(input.Performance?.Id)
            .Append('|').Append(input.Feedback?.Balance)
            .Append('|').Append(input.Feedback?.BrakingStability)
            .Append('|').Append(input.Feedback?.Traction)
            .Append('|').Append(objective);
        foreach (var symptom in (input.Symptoms ?? []).Distinct().OrderBy(item => item))
        {
            text.Append("|symptom=").Append(symptom);
        }

        foreach (var pair in input.LockedValues.OrderBy(item => item.Key))
        {
            text.Append('|').Append(pair.Key).Append('=').Append(pair.Value);
        }

        foreach (var pair in (input.CurrentValues ?? new Dictionary<SetupParameter, decimal>()).OrderBy(item => item.Key))
        {
            text.Append("|current=").Append(pair.Key).Append('=').Append(pair.Value);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))).ToLowerInvariant();
    }
}
