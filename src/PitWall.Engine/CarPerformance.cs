using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Engine;

public enum PerformanceComponent
{
    Aerodynamics,
    Chassis,
    PowerUnit,
    Reliability,
}

public sealed record CarPerformanceSnapshot
{
    public int SchemaVersion { get; init; } = 1;
    public required string Id { get; init; }
    public required GameTitle Game { get; init; }
    public required string Season { get; init; }
    public required string Team { get; init; }
    public decimal? Aerodynamics { get; init; }
    public decimal? Chassis { get; init; }
    public decimal? PowerUnit { get; init; }
    public decimal? Reliability { get; init; }
    public decimal? Overall { get; init; }
    public SourceKind Source { get; init; } = SourceKind.Manual;
    public IReadOnlyList<PerformanceComponent> LockedFields { get; init; } = [];
    public required DateTimeOffset CreatedAt { get; init; }
    public int Round { get; init; }
    public string? PreviousSnapshotId { get; init; }
    public int VersionNumber { get; init; }
    public string? StaleReason { get; init; }

    public decimal? Get(PerformanceComponent component) => component switch
    {
        PerformanceComponent.Aerodynamics => Aerodynamics,
        PerformanceComponent.Chassis => Chassis,
        PerformanceComponent.PowerUnit => PowerUnit,
        PerformanceComponent.Reliability => Reliability,
        _ => throw new ArgumentOutOfRangeException(nameof(component)),
    };
}

public sealed class PerformanceValidationException(IReadOnlyList<string> errors)
    : Exception("车辆性能快照未通过校验：" + string.Join("；", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

public static class CarPerformanceValidator
{
    public static void Validate(CarPerformanceSnapshot snapshot)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(snapshot.Id)) errors.Add("缺少快照 ID。");
        if (string.IsNullOrWhiteSpace(snapshot.Season)) errors.Add("缺少赛季。");
        if (string.IsNullOrWhiteSpace(snapshot.Team)) errors.Add("缺少车队。");
        if (snapshot.Round < 0) errors.Add("轮次不能为负数。");
        foreach (var component in Enum.GetValues<PerformanceComponent>())
        {
            var value = snapshot.Get(component);
            if (value is < 0 or > 100)
            {
                errors.Add($"{ComponentNames.Of(component)}必须在 0～100 之间。");
            }
        }

        if (snapshot.Overall is < 0 or > 100)
        {
            errors.Add("综合性能必须在 0～100 之间。");
        }

        if (snapshot.LockedFields.Count != snapshot.LockedFields.Distinct().Count())
        {
            errors.Add("锁定分项存在重复项。");
        }

        if (errors.Count > 0)
        {
            throw new PerformanceValidationException(errors);
        }
    }
}

public static class ComponentNames
{
    public static string Of(PerformanceComponent component) => component switch
    {
        PerformanceComponent.Aerodynamics => "空气动力",
        PerformanceComponent.Chassis => "底盘",
        PerformanceComponent.PowerUnit => "动力单元",
        PerformanceComponent.Reliability => "耐用性",
        _ => component.ToString(),
    };
}

public sealed record PerformanceVector(
    decimal Overall,
    decimal AerodynamicsOffset,
    decimal ChassisOffset,
    decimal PowerUnitOffset,
    decimal ReliabilityOffset,
    decimal Confidence,
    bool ExcludedBySamePerformance,
    string Explanation,
    IReadOnlyList<string> MissingBasis)
{
    /// <summary>
    /// Uses overall as the only absolute performance level; component values only redistribute relative
    /// strength as zero-sum offsets allocated by track demand. They are never added as separate totals.
    /// </summary>
    public decimal RelativeScore(decimal aerodynamicsDemand, decimal chassisDemand, decimal powerDemand, decimal reliabilityDemand)
    {
        var total = aerodynamicsDemand + chassisDemand + powerDemand + reliabilityDemand;
        if (total <= 0)
        {
            return Overall;
        }

        var weighted =
            AerodynamicsOffset * Math.Max(0, aerodynamicsDemand) +
            ChassisOffset * Math.Max(0, chassisDemand) +
            PowerUnitOffset * Math.Max(0, powerDemand) +
            ReliabilityOffset * Math.Max(0, reliabilityDemand);
        return Overall + weighted / total;
    }
}

public sealed class SamePerformanceUnconfirmedException()
    : Exception("同性能状态尚未确认，不能生成依赖车辆性能的调教或策略。");

public static class PerformanceVectorBuilder
{
    private const decimal DefaultOverall = 50m;

    public static PerformanceVector Build(CarPerformanceSnapshot? snapshot, SamePerformanceState state)
    {
        if (state == SamePerformanceState.Unconfirmed)
        {
            throw new SamePerformanceUnconfirmedException();
        }

        if (state == SamePerformanceState.Enabled)
        {
            return new PerformanceVector(
                DefaultOverall,
                0m,
                0m,
                0m,
                0m,
                1m,
                true,
                "本场开启同性能，车辆性能差异不参与计算。",
                []);
        }

        if (snapshot is null)
        {
            throw new PerformanceValidationException(["同性能关闭时必须选择车辆性能快照。"]);
        }

        CarPerformanceValidator.Validate(snapshot);
        var known = Enum.GetValues<PerformanceComponent>()
            .Select(component => (component, value: snapshot.Get(component)))
            .Where(item => item.value.HasValue)
            .ToArray();
        if (known.Length == 0 && snapshot.Overall is null)
        {
            throw new PerformanceValidationException(["车辆性能全部未知，无法计算相对优势。"]);
        }

        var missing = new List<string>();
        var mean = known.Length == 0 ? DefaultOverall : known.Average(item => item.value!.Value);
        var overall = snapshot.Overall ?? mean;
        var confidence = 0.9m;
        if (snapshot.Overall is null)
        {
            missing.Add("缺少综合性能，整体水平由已知分项均值估算。");
            confidence *= 0.6m;
        }

        if (known.Length < 4)
        {
            missing.Add("部分分项未知，相关结构分配按中性处理。");
            confidence *= known.Length switch
            {
                3 => 0.9m,
                2 => 0.78m,
                1 => 0.62m,
                _ => 0.5m,
            };
        }

        decimal Offset(PerformanceComponent component) =>
            snapshot.Get(component) is { } value ? value - mean : 0m;

        return new PerformanceVector(
            overall,
            Offset(PerformanceComponent.Aerodynamics),
            Offset(PerformanceComponent.Chassis),
            Offset(PerformanceComponent.PowerUnit),
            Offset(PerformanceComponent.Reliability),
            Math.Clamp(confidence, 0m, 1m),
            false,
            $"综合性能 {overall:0.##} 提供整体水平，分项只按赛道需求分配相对结构；同性能关闭。",
            missing);
    }
}
