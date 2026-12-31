using PitWall.Contracts;

namespace PitWall.Engine;

public sealed record SetupModelInput(
    bool IsWet,
    string Orientation,
    string DriverPreference,
    PracticeFeedback? Feedback,
    SetupObjective? RequestedObjective,
    IReadOnlyDictionary<SetupParameter, decimal>? CurrentValues,
    IReadOnlyList<SetupSymptom>? Symptoms,
    IReadOnlyDictionary<SetupParameter, decimal> LockedValues);

public sealed record SetupModelResult(
    SetupObjective Objective,
    string ObjectiveSource,
    IReadOnlyDictionary<SetupParameter, decimal> Values,
    IReadOnlyDictionary<SetupParameter, decimal> PreferredValues,
    IReadOnlyDictionary<SetupParameter, string> Reasons,
    IReadOnlyList<SetupMetricDto> Metrics,
    IReadOnlyList<SetupSensitivityDto> Sensitivities,
    IReadOnlyList<SetupDiagnosisDto> Diagnoses);

/// <summary>
/// Versioned engineering estimate for setup trade-offs. It is a deterministic, bounded search over the
/// current catalog. Scores and symptom effects are model indices, not lap-time predictions or game physics.
/// </summary>
public static class SetupModelEngine
{
    public const string Version = "setup-model/2";
    public const string FixedDisclaimer = "模型评估是工程估算，不保证圈速、轮胎温度或游戏内驾驶感受。";

    private enum Metric
    {
        Balance,
        CorneringResponse,
        Traction,
        BrakingStability,
        HighSpeedStability,
        TyreThermalControl,
        StraightEfficiency,
    }

    private sealed record MetricDefinition(string Key, string Name, decimal Target, string Note);

    private static readonly Metric[] MetricOrder = Enum.GetValues<Metric>();

    private static readonly IReadOnlyDictionary<Metric, MetricDefinition> MetricDefinitions =
        new Dictionary<Metric, MetricDefinition>
        {
            [Metric.Balance] = new(
                "balance",
                "平衡",
                50m,
                "50 为模型中性；数值越高越偏转向不足。仅工程指数，不是圈速。"),
            [Metric.CorneringResponse] = new(
                "corneringResponse",
                "转向响应",
                100m,
                "0–100 工程指数，越高表示模型认为响应越有利；不是物理测量。"),
            [Metric.Traction] = new(
                "traction",
                "出弯牵引",
                100m,
                "0–100 工程指数，越高表示模型认为牵引越有利；不是物理测量。"),
            [Metric.BrakingStability] = new(
                "brakingStability",
                "制动稳定",
                100m,
                "0–100 工程指数；包含前轮刹车分配偏离模型锚点的惩罚。"),
            [Metric.HighSpeedStability] = new(
                "highSpeedStability",
                "高速稳定",
                100m,
                "0–100 工程指数，越高表示模型认为高速越稳定；不是物理测量。"),
            [Metric.TyreThermalControl] = new(
                "tyreThermalControl",
                "轮胎热负荷控制",
                100m,
                "0–100 工程指数，越高表示模型认为热负荷越可控；不预测具体温度。"),
            [Metric.StraightEfficiency] = new(
                "straightEfficiency",
                "直道效率",
                100m,
                "0–100 工程指数，越高表示模型认为直道阻力代价越小；不预测尾速。"),
        };

    private static readonly IReadOnlyDictionary<SetupParameter, decimal[]> Effects =
        new Dictionary<SetupParameter, decimal[]>
        {
            [SetupParameter.FrontWing] = [10m, 14m, 0m, 0m, -4m, -2m, -16m],
            [SetupParameter.RearWing] = [8m, -2m, 4m, 0m, 16m, -3m, -18m],
            [SetupParameter.OnThrottleDifferential] = [6m, -6m, 14m, 0m, 2m, 0m, 0m],
            [SetupParameter.OffThrottleDifferential] = [8m, -5m, 2m, 0m, 4m, 0m, 0m],
            [SetupParameter.FrontAntiRollBar] = [10m, 5m, 1m, 2m, 3m, -2m, 0m],
            [SetupParameter.RearAntiRollBar] = [-10m, 6m, 2m, 0m, -4m, -2m, 0m],
            [SetupParameter.FrontRideHeight] = [4m, -2m, 0m, 0m, -6m, 4m, 3m],
            [SetupParameter.RearRideHeight] = [-5m, -2m, -3m, 0m, -8m, 3m, 4m],
            [SetupParameter.FrontBrakeDistributionPercent] = [6m, 0m, -2m, -6m, 0m, 0m, 0m],
        };

    /// <summary>
    /// Only parameters with an existing semantic direction remain in the engineering model.
    /// New fields (fuel load, geometry, suspension stiffness, brake pressure and the four
    /// independent tyre pressures) are deliberately reported as "未覆盖" instead of being
    /// filled with invented coefficients.
    /// </summary>
    public static bool IsCovered(SetupParameter parameter) => Effects.ContainsKey(parameter);

    private static readonly IReadOnlyDictionary<SetupObjective, IReadOnlyDictionary<Metric, decimal>> ObjectiveWeights =
        new Dictionary<SetupObjective, IReadOnlyDictionary<Metric, decimal>>
        {
            [SetupObjective.Balanced] = new Dictionary<Metric, decimal>
            {
                [Metric.Balance] = 28m, [Metric.CorneringResponse] = 12m, [Metric.Traction] = 14m,
                [Metric.BrakingStability] = 12m, [Metric.HighSpeedStability] = 14m,
                [Metric.TyreThermalControl] = 12m, [Metric.StraightEfficiency] = 8m,
            },
            [SetupObjective.QualifyingPace] = new Dictionary<Metric, decimal>
            {
                [Metric.Balance] = 22m, [Metric.CorneringResponse] = 18m, [Metric.Traction] = 10m,
                [Metric.BrakingStability] = 10m, [Metric.HighSpeedStability] = 18m,
                [Metric.TyreThermalControl] = 6m, [Metric.StraightEfficiency] = 16m,
            },
            [SetupObjective.RaceBalance] = new Dictionary<Metric, decimal>
            {
                [Metric.Balance] = 24m, [Metric.CorneringResponse] = 10m, [Metric.Traction] = 16m,
                [Metric.BrakingStability] = 12m, [Metric.HighSpeedStability] = 14m,
                [Metric.TyreThermalControl] = 16m, [Metric.StraightEfficiency] = 8m,
            },
            [SetupObjective.TyreManagement] = new Dictionary<Metric, decimal>
            {
                [Metric.Balance] = 20m, [Metric.CorneringResponse] = 8m, [Metric.Traction] = 14m,
                [Metric.BrakingStability] = 10m, [Metric.HighSpeedStability] = 12m,
                [Metric.TyreThermalControl] = 30m, [Metric.StraightEfficiency] = 6m,
            },
            [SetupObjective.WetStability] = new Dictionary<Metric, decimal>
            {
                [Metric.Balance] = 26m, [Metric.CorneringResponse] = 8m, [Metric.Traction] = 18m,
                [Metric.BrakingStability] = 14m, [Metric.HighSpeedStability] = 20m,
                [Metric.TyreThermalControl] = 12m, [Metric.StraightEfficiency] = 2m,
            },
        };

    private static readonly IReadOnlyDictionary<SetupSymptom, string> SymptomNames =
        new Dictionary<SetupSymptom, string>
        {
            [SetupSymptom.LowSpeedUndersteer] = "低速推头",
            [SetupSymptom.HighSpeedUndersteer] = "高速推头",
            [SetupSymptom.EntryOversteer] = "入弯甩尾",
            [SetupSymptom.ExitOversteer] = "出弯甩尾",
            [SetupSymptom.BrakeLockup] = "刹车锁死",
            [SetupSymptom.KerbBounce] = "路肩弹跳",
            [SetupSymptom.LowStraightSpeed] = "直道偏慢",
            [SetupSymptom.TyreOverheating] = "轮胎过热",
            [SetupSymptom.HighSpeedInstability] = "高速不稳",
        };

    private static readonly IReadOnlyDictionary<SetupSymptom, IReadOnlyDictionary<SetupParameter, decimal>> SymptomBiases =
        new Dictionary<SetupSymptom, IReadOnlyDictionary<SetupParameter, decimal>>
        {
            [SetupSymptom.LowSpeedUndersteer] = Bias(
                (SetupParameter.FrontWing, 0.5m),
                (SetupParameter.RearWing, -0.2m),
                (SetupParameter.FrontAntiRollBar, -0.35m),
                (SetupParameter.RearAntiRollBar, 0.25m),
                (SetupParameter.OffThrottleDifferential, -0.15m)),
            [SetupSymptom.HighSpeedUndersteer] = Bias(
                (SetupParameter.FrontWing, 0.35m),
                (SetupParameter.RearWing, -0.35m),
                (SetupParameter.FrontRideHeight, -0.2m),
                (SetupParameter.RearRideHeight, 0.2m)),
            [SetupSymptom.EntryOversteer] = Bias(
                (SetupParameter.OffThrottleDifferential, 0.5m),
                (SetupParameter.RearAntiRollBar, -0.45m),
                (SetupParameter.FrontBrakeDistributionPercent, 0.2m),
                (SetupParameter.FrontWing, 0.15m)),
            [SetupSymptom.ExitOversteer] = Bias(
                (SetupParameter.OnThrottleDifferential, 0.5m),
                (SetupParameter.RearAntiRollBar, -0.4m),
                (SetupParameter.RearWing, 0.3m),
                (SetupParameter.RearRideHeight, 0.15m)),
            [SetupSymptom.BrakeLockup] = Bias(
                (SetupParameter.FrontBrakeDistributionPercent, -0.35m)),
            [SetupSymptom.KerbBounce] = Bias(
                (SetupParameter.FrontRideHeight, 0.35m),
                (SetupParameter.RearRideHeight, 0.35m),
                (SetupParameter.FrontAntiRollBar, -0.2m),
                (SetupParameter.RearAntiRollBar, -0.2m)),
            [SetupSymptom.LowStraightSpeed] = Bias(
                (SetupParameter.FrontWing, -0.5m),
                (SetupParameter.RearWing, -0.5m)),
            [SetupSymptom.TyreOverheating] = Bias(
                (SetupParameter.FrontAntiRollBar, -0.15m),
                (SetupParameter.RearAntiRollBar, -0.15m),
                (SetupParameter.RearWing, -0.1m)),
            [SetupSymptom.HighSpeedInstability] = Bias(
                (SetupParameter.RearWing, 0.5m),
                (SetupParameter.RearAntiRollBar, -0.35m),
                (SetupParameter.OffThrottleDifferential, 0.2m),
                (SetupParameter.RearRideHeight, 0.15m),
                (SetupParameter.FrontWing, -0.15m)),
        };

    private static readonly IReadOnlyDictionary<SetupSymptom, IReadOnlyDictionary<Metric, decimal>> SymptomWeightAdjustments =
        new Dictionary<SetupSymptom, IReadOnlyDictionary<Metric, decimal>>
        {
            [SetupSymptom.BrakeLockup] = new Dictionary<Metric, decimal> { [Metric.BrakingStability] = 8m },
            [SetupSymptom.TyreOverheating] = new Dictionary<Metric, decimal> { [Metric.TyreThermalControl] = 8m },
            [SetupSymptom.LowStraightSpeed] = new Dictionary<Metric, decimal> { [Metric.StraightEfficiency] = 6m },
            [SetupSymptom.HighSpeedInstability] = new Dictionary<Metric, decimal> { [Metric.HighSpeedStability] = 6m },
        };

    public static SetupModelResult Evaluate(GameSetupCatalog catalog, SetupModelInput input)
    {
        var symptoms = (input.Symptoms ?? []).Distinct().ToArray();
        var (objective, objectiveSource) = ResolveObjective(input);
        var weights = BuildWeights(objective, input.Feedback, symptoms);
        var bias = BuildBias(input.Feedback, symptoms);

        var currentMetrics = input.CurrentValues is null
            ? null
            : Measure(catalog, input.CurrentValues, input.IsWet);

        var seed = catalog.Parameters.ToDictionary(
            definition => definition.Parameter,
            definition => input.LockedValues.TryGetValue(definition.Parameter, out var locked)
                ? locked
                : SeedValue(definition, input.IsWet));
        var values = Optimize(catalog, seed, input.LockedValues, input.IsWet, weights, bias);
        var preferred = Optimize(
            catalog,
            catalog.Parameters.ToDictionary(
                definition => definition.Parameter,
                definition => SeedValue(definition, input.IsWet)),
            new Dictionary<SetupParameter, decimal>(),
            input.IsWet,
            weights,
            bias);
        var metrics = Measure(catalog, values, input.IsWet);

        var metricDtos = MetricOrder.Select(metric =>
        {
            var definition = MetricDefinitions[metric];
            var recommended = metrics[metric];
            var current = currentMetrics?[metric];
            return new SetupMetricDto(
                definition.Key,
                definition.Name,
                current,
                recommended,
                current is null ? null : recommended - current.Value,
                definition.Target,
                definition.Note);
        }).ToArray();

        var baseScore = RegularizedScore(catalog, values, input.IsWet, weights);
        var rawSensitivities = catalog.Parameters
            .Where(definition => IsCovered(definition.Parameter))
            .Select(definition =>
                Sensitivity(catalog, values, definition, input.IsWet, weights, baseScore))
            .ToArray();
        var maximumInfluence = rawSensitivities.Length == 0
            ? 0m
            : rawSensitivities.Max(item => item.Delta);
        var sensitivities = rawSensitivities
            .Select(item => new SetupSensitivityDto(
                item.Definition.Parameter.ToString(),
                item.Definition.Name,
                maximumInfluence <= 0m ? 0m : Math.Round(item.Delta / maximumInfluence, 3),
                item.Direction,
                "相对模型综合分的一个步进敏感度；不是圈速秒数，也不代表游戏内收益。"))
            .OrderByDescending(item => item.Influence)
            .ThenBy(item => item.Parameter, StringComparer.Ordinal)
            .ToArray();

        var diagnoses = symptoms.Select(symptom =>
        {
            var actions = BuildDiagnosisActions(symptom, catalog, input, values, preferred);
            var applied = actions.Count(action => action.Applied);
            var blocked = actions.Count(action => action.BlockedByLock);
            var coveredCount = catalog.Parameters.Count(definition => IsCovered(definition.Parameter));
            var conclusion = actions.Length == 0
                ? $"当前 {catalog.Parameters.Count} 项目录中没有可针对该症状调整的模型方向。"
                : applied > 0
                    ? $"模型采用 {applied} 项方向调整；其余项目受锁定、目录步进或综合取舍影响而保持。"
                    : blocked > 0
                        ? "相关方向被锁定值阻止；锁定未被修改。"
                        : "在所选目标与目录步进下未产生净改善，保持模型值。";
            return new SetupDiagnosisDto(
                symptom,
                SymptomNames[symptom],
                $"已记录驾驶感受“{SymptomNames[symptom]}”；这是主观症状，未由游戏遥测数据标定。",
                conclusion,
                actions,
                [
                    $"模型仅覆盖 {coveredCount} 项与旧方向同义的参数；载油量、四轮定位、前后悬挂、刹车压力和四轮胎压共 {catalog.Parameters.Count - coveredCount} 项未覆盖。",
                    "症状权重只影响模型搜索，仍受目录步进、范围与锁定约束。",
                    "轮胎过热只能通过已覆盖的尾翼与防倾杆方向做间接权衡，不能定位或调整单个轮胎的胎压。",
                    "症状与前后变化均需通过实际练习验证，不是车辆物理或成绩保证。",
                    .. input.CurrentValues is null
                        ? ["未提供完整当前调教，方向以模型中性种子值为起点，不是车辆实际基线。"]
                        : Array.Empty<string>(),
                ],
                0.5m);
        }).ToArray();

        var reasons = catalog.Parameters
            .Where(definition => IsCovered(definition.Parameter))
            .ToDictionary(
                definition => definition.Parameter,
                definition => BuildReason(definition, seeds: SeedValue(definition, input.IsWet), values[definition.Parameter], objective, symptoms));

        return new SetupModelResult(
            objective,
            objectiveSource,
            values,
            preferred,
            reasons,
            metricDtos,
            sensitivities,
            diagnoses);
    }

    private static (SetupObjective Objective, string Source) ResolveObjective(SetupModelInput input)
    {
        if (input.RequestedObjective is { } requested)
        {
            return (requested, "用户选择");
        }

        if (input.IsWet)
        {
            return (SetupObjective.WetStability, "湿地条件自动推导");
        }

        if (string.Equals(input.Orientation, "Qualifying", StringComparison.OrdinalIgnoreCase))
        {
            return (SetupObjective.QualifyingPace, "排位取向自动推导");
        }

        return (SetupObjective.RaceBalance, "正赛取向自动推导");
    }

    private static Dictionary<Metric, decimal> BuildWeights(
        SetupObjective objective,
        PracticeFeedback? feedback,
        IReadOnlyList<SetupSymptom> symptoms)
    {
        var weights = ObjectiveWeights[objective].ToDictionary(item => item.Key, item => item.Value);
        if (feedback is not null)
        {
            if (feedback.BrakingStability < 0)
            {
                weights[Metric.BrakingStability] += Math.Abs(feedback.BrakingStability) * 3m;
            }

            if (feedback.Traction < 0)
            {
                weights[Metric.Traction] += Math.Abs(feedback.Traction) * 3m;
            }
        }

        foreach (var symptom in symptoms)
        {
            if (!SymptomWeightAdjustments.TryGetValue(symptom, out var adjustments))
            {
                continue;
            }

            foreach (var (metric, amount) in adjustments)
            {
                weights[metric] += amount;
            }
        }

        var total = weights.Values.Sum();
        return weights.ToDictionary(item => item.Key, item => item.Value * 100m / total);
    }

    private static Dictionary<SetupParameter, decimal> BuildBias(
        PracticeFeedback? feedback,
        IReadOnlyList<SetupSymptom> symptoms)
    {
        var bias = new Dictionary<SetupParameter, decimal>();
        void Add(SetupParameter parameter, decimal amount)
        {
            bias[parameter] = (bias.TryGetValue(parameter, out var existing) ? existing : 0m) + amount;
        }

        foreach (var symptom in symptoms)
        {
            foreach (var (parameter, amount) in SymptomBiases[symptom])
            {
                Add(parameter, amount);
            }
        }

        if (feedback is not null)
        {
            var balance = feedback.Balance;
            if (balance > 0)
            {
                Add(SetupParameter.FrontWing, 0.12m * balance);
                Add(SetupParameter.RearWing, -0.08m * balance);
                Add(SetupParameter.FrontAntiRollBar, -0.08m * balance);
                Add(SetupParameter.RearAntiRollBar, 0.08m * balance);
            }
            else if (balance < 0)
            {
                Add(SetupParameter.FrontWing, 0.12m * balance);
                Add(SetupParameter.RearWing, -0.08m * balance);
                Add(SetupParameter.FrontAntiRollBar, -0.08m * balance);
                Add(SetupParameter.RearAntiRollBar, 0.08m * balance);
            }

            if (feedback.Traction < 0)
            {
                Add(SetupParameter.OnThrottleDifferential, 0.15m * Math.Abs(feedback.Traction));
                Add(SetupParameter.RearAntiRollBar, -0.06m * Math.Abs(feedback.Traction));
                Add(SetupParameter.RearRideHeight, 0.05m * Math.Abs(feedback.Traction));
            }
        }

        return bias.ToDictionary(item => item.Key, item => Math.Clamp(item.Value, -1.8m, 1.8m));
    }

    private static Dictionary<SetupParameter, decimal> Optimize(
        GameSetupCatalog catalog,
        IReadOnlyDictionary<SetupParameter, decimal> seed,
        IReadOnlyDictionary<SetupParameter, decimal> locks,
        bool isWet,
        IReadOnlyDictionary<Metric, decimal> weights,
        IReadOnlyDictionary<SetupParameter, decimal> bias)
    {
        var values = seed.ToDictionary();
        foreach (var (parameter, value) in locks)
        {
            values[parameter] = value;
        }

        for (var sweep = 0; sweep < 32; sweep++)
        {
            var changed = false;
            foreach (var definition in catalog.Parameters)
            {
                if (!IsCovered(definition.Parameter))
                {
                    continue;
                }

                if (locks.ContainsKey(definition.Parameter))
                {
                    continue;
                }

                var current = values[definition.Parameter];
                var currentScore = TotalScore(catalog, values, isWet, weights, bias);
                var best = current;
                var bestScore = currentScore;
                for (var index = 0; index <= StepCount(definition); index++)
                {
                    var candidate = definition.Minimum + definition.Step * index;
                    if (candidate == current)
                    {
                        continue;
                    }

                    values[definition.Parameter] = candidate;
                    var score = TotalScore(catalog, values, isWet, weights, bias);
                    if (score > currentScore + 0.000001m &&
                        (score > bestScore + 0.000001m ||
                         (Math.Abs(score - bestScore) <= 0.000001m &&
                          Math.Abs(candidate - seed[definition.Parameter]) < Math.Abs(best - seed[definition.Parameter]))))
                    {
                        best = candidate;
                        bestScore = score;
                    }
                }

                values[definition.Parameter] = best;
                if (best != current)
                {
                    changed = true;
                }
            }

            if (!changed)
            {
                break;
            }
        }

        return values;
    }

    private static decimal TotalScore(
        GameSetupCatalog catalog,
        IReadOnlyDictionary<SetupParameter, decimal> values,
        bool isWet,
        IReadOnlyDictionary<Metric, decimal> weights,
        IReadOnlyDictionary<SetupParameter, decimal> bias)
    {
        var score = RegularizedScore(catalog, values, isWet, weights);
        foreach (var definition in catalog.Parameters)
        {
            if (!IsCovered(definition.Parameter))
            {
                continue;
            }

            if (!bias.TryGetValue(definition.Parameter, out var amount) || amount == 0m)
            {
                continue;
            }

            score += amount * 5m * Normalize(definition, values[definition.Parameter]);
        }

        return score;
    }

    private static decimal RegularizedScore(
        GameSetupCatalog catalog,
        IReadOnlyDictionary<SetupParameter, decimal> values,
        bool isWet,
        IReadOnlyDictionary<Metric, decimal> weights)
    {
        var score = ObjectiveScore(Measure(catalog, values, isWet), weights);
        foreach (var definition in catalog.Parameters)
        {
            if (!IsCovered(definition.Parameter))
            {
                continue;
            }

            var halfRange = (definition.Maximum - definition.Minimum) / 2m;
            var deviation = halfRange == 0m
                ? 0m
                : (values[definition.Parameter] - SeedValue(definition, isWet)) / halfRange;
            score -= 7m * deviation * deviation;
        }

        return score;
    }

    private static Dictionary<Metric, decimal> Measure(
        GameSetupCatalog catalog,
        IReadOnlyDictionary<SetupParameter, decimal> values,
        bool isWet)
    {
        var metrics = MetricOrder.ToDictionary(metric => metric, _ => 50m);
        foreach (var definition in catalog.Parameters)
        {
            if (!IsCovered(definition.Parameter))
            {
                continue;
            }

            var effects = Effects[definition.Parameter];
            var normalized = Normalize(definition, values[definition.Parameter]);
            for (var index = 0; index < MetricOrder.Length; index++)
            {
                metrics[MetricOrder[index]] += effects[index] * normalized;
            }
        }

        var brake = values[SetupParameter.FrontBrakeDistributionPercent];
        metrics[Metric.BrakingStability] -= 1.2m * Math.Abs(brake - 56m);

        return metrics.ToDictionary(
            item => item.Key,
            item => Math.Round(Math.Clamp(item.Value, 0m, 100m), 1, MidpointRounding.AwayFromZero));
    }

    private static decimal ObjectiveScore(
        IReadOnlyDictionary<Metric, decimal> metrics,
        IReadOnlyDictionary<Metric, decimal> weights)
    {
        decimal score = 0m;
        foreach (var metric in MetricOrder)
        {
            var value = metric == Metric.Balance
                ? BalanceScore(metrics[metric])
                : metrics[metric];
            score += weights[metric] / 100m * value;
        }

        return score;
    }

    private static decimal BalanceScore(decimal balance)
    {
        // A small neutral band avoids treating a one-step change as an immediate handling problem.
        var deviation = Math.Max(0m, Math.Abs(balance - 50m) - 4m);
        return Math.Clamp(100m - 2m * deviation, 0m, 100m);
    }

    private static (SetupParameterDefinition Definition, decimal Delta, string Direction) Sensitivity(
        GameSetupCatalog catalog,
        IReadOnlyDictionary<SetupParameter, decimal> values,
        SetupParameterDefinition definition,
        bool isWet,
        IReadOnlyDictionary<Metric, decimal> weights,
        decimal baseScore)
    {
        var current = values[definition.Parameter];
        decimal? higher = null;
        decimal? lower = null;
        if (current + definition.Step <= definition.Maximum)
        {
            var candidate = values.ToDictionary(item => item.Key, item => item.Value);
            candidate[definition.Parameter] = current + definition.Step;
            higher = Math.Abs(RegularizedScore(catalog, candidate, isWet, weights) - baseScore);
        }

        if (current - definition.Step >= definition.Minimum)
        {
            var candidate = values.ToDictionary(item => item.Key, item => item.Value);
            candidate[definition.Parameter] = current - definition.Step;
            lower = Math.Abs(RegularizedScore(catalog, candidate, isWet, weights) - baseScore);
        }

        var delta = Math.Max(higher ?? 0m, lower ?? 0m);
        var direction = higher is null && lower is null
            ? "维持"
            : (higher ?? 0m) > (lower ?? 0m)
                ? "提高更有利"
                : (lower ?? 0m) > (higher ?? 0m)
                    ? "降低更有利"
                    : "维持附近";
        return (definition, delta, direction);
    }

    private static SetupDiagnosisActionDto[] BuildDiagnosisActions(
        SetupSymptom symptom,
        GameSetupCatalog catalog,
        SetupModelInput input,
        IReadOnlyDictionary<SetupParameter, decimal> generated,
        IReadOnlyDictionary<SetupParameter, decimal> preferred)
    {
        return SymptomBiases[symptom]
            .Where(item => item.Value != 0m)
            .OrderByDescending(item => Math.Abs(item.Value))
            .ThenBy(item => item.Key.ToString(), StringComparer.Ordinal)
            .Select(item =>
            {
                var definition = catalog.Parameters.Single(parameter => parameter.Parameter == item.Key);
                var seed = SeedValue(definition, input.IsWet);
                var from = input.CurrentValues is not null && input.CurrentValues.TryGetValue(item.Key, out var current)
                    ? current
                    : input.LockedValues.TryGetValue(item.Key, out var lockedValue)
                        ? lockedValue
                        : seed;
                var to = generated[item.Key];
                var blocked = input.LockedValues.ContainsKey(item.Key) &&
                    Math.Abs(preferred[item.Key] - to) >= definition.Step / 2m;
                var direction = item.Value > 0m ? "提高" : "降低";
                var note = blocked
                    ? "该项目已锁定；方向未覆盖锁定值。"
                    : from != to
                        ? $"模型综合权衡后从 {from} 调整为 {to}。"
                        : "在当前目标、目录步进与锁定下保持该值。";
                return new SetupDiagnosisActionDto(
                    item.Key.ToString(),
                    definition.Name,
                    direction,
                    from,
                    to,
                    from != to,
                    blocked,
                    note);
            })
            .ToArray();
    }

    private static string BuildReason(
        SetupParameterDefinition definition,
        decimal seeds,
        decimal value,
        SetupObjective objective,
        IReadOnlyList<SetupSymptom> symptoms)
    {
        var action = value > seeds ? "提高" : value < seeds ? "降低" : "维持";
        var symptomText = symptoms.Count == 0
            ? string.Empty
            : $"并计入症状权重：{string.Join("、", symptoms.Select(item => SymptomNames[item]))}。";
        return $"按“{ObjectiveName(objective)}”目标在目录步进内{action}到 {value}；权衡由模型版本 {Version} 计算，{symptomText}";
    }

    private static decimal Normalize(SetupParameterDefinition definition, decimal value)
    {
        var halfRange = (definition.Maximum - definition.Minimum) / 2m;
        var center = (definition.Maximum + definition.Minimum) / 2m;
        return halfRange == 0m ? 0m : (value - center) / halfRange;
    }

    private static decimal SeedValue(SetupParameterDefinition definition, bool isWet)
    {
        return definition.Parameter switch
        {
            SetupParameter.FrontBrakeDistributionPercent => Snap(definition, 56m),
            _ => Snap(definition, (definition.Maximum + definition.Minimum) / 2m),
        };
    }

    private static decimal Snap(SetupParameterDefinition definition, decimal value)
    {
        var clamped = Math.Clamp(value, definition.Minimum, definition.Maximum);
        var steps = Math.Round((clamped - definition.Minimum) / definition.Step, MidpointRounding.AwayFromZero);
        return Math.Clamp(definition.Minimum + steps * definition.Step, definition.Minimum, definition.Maximum);
    }

    private static int StepCount(SetupParameterDefinition definition) =>
        (int)((definition.Maximum - definition.Minimum) / definition.Step);

    private static IReadOnlyDictionary<SetupParameter, decimal> Bias(
        params (SetupParameter Parameter, decimal Amount)[] values) =>
        values.ToDictionary(item => item.Parameter, item => item.Amount);

    public static string ObjectiveName(SetupObjective objective) => objective switch
    {
        SetupObjective.Balanced => "综合平衡",
        SetupObjective.QualifyingPace => "单圈",
        SetupObjective.RaceBalance => "正赛平衡",
        SetupObjective.TyreManagement => "保胎",
        SetupObjective.WetStability => "湿地稳定",
        _ => objective.ToString(),
    };

    public static string SymptomName(SetupSymptom symptom) => SymptomNames[symptom];
}
