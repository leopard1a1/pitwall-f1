using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using PitWall.Contracts;

namespace PitWall.Core;

public sealed record NumericRange
{
    [JsonConstructor]
    public NumericRange(decimal low, decimal high)
    {
        if (low > high)
        {
            throw new ArgumentOutOfRangeException(nameof(low), "区间下限不能大于上限。");
        }

        Low = low;
        High = high;
    }

    public decimal Low { get; }

    public decimal High { get; }

    public bool Contains(decimal value) => value >= Low && value <= High;
}

/// <summary>
/// A module-boundary value. Unknown is represented by a null value, never by zero.
/// Predictions must carry an interval, a confidence, or both.
/// </summary>
public sealed record QuantitativeValue
{
    [JsonConstructor]
    public QuantitativeValue(
        decimal? value,
        string unit,
        SourceKind source,
        DateTimeOffset observedAt,
        IReadOnlyList<string>? basis,
        decimal? confidence = null,
        NumericRange? range = null,
        string? staleReason = null)
    {
        if (string.IsNullOrWhiteSpace(unit))
        {
            throw new ArgumentException("单位不能为空。", nameof(unit));
        }

        if (!Enum.IsDefined(source))
        {
            throw new ArgumentOutOfRangeException(nameof(source));
        }

        if (confidence is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(confidence), "可信程度必须在 0 到 1 之间。");
        }

        if (value.HasValue && range is not null && !range.Contains(value.Value))
        {
            throw new ArgumentException("预测值必须位于其区间内。", nameof(value));
        }

        if (source == SourceKind.Estimated && value.HasValue && range is null && !confidence.HasValue)
        {
            throw new ArgumentException("预测值必须同时说明区间或可信程度。", nameof(source));
        }

        if (source == SourceKind.Estimated && (basis is null || basis.Count == 0))
        {
            throw new ArgumentException("推算值必须说明依据。", nameof(basis));
        }

        Value = value;
        Unit = unit.Trim();
        Source = source;
        ObservedAt = observedAt;
        Basis = basis is null ? [] : basis.ToArray();
        Confidence = confidence;
        Range = range;
        StaleReason = string.IsNullOrWhiteSpace(staleReason) ? null : staleReason;
    }

    public decimal? Value { get; }

    public string Unit { get; }

    public SourceKind Source { get; }

    public DateTimeOffset ObservedAt { get; }

    public IReadOnlyList<string> Basis { get; }

    public decimal? Confidence { get; }

    public NumericRange? Range { get; }

    public string? StaleReason { get; }

    public bool IsKnown => Value.HasValue;

    public bool IsStale => StaleReason is not null;

    public static QuantitativeValue Unknown(
        string unit,
        SourceKind source,
        DateTimeOffset observedAt,
        string? reason = null) =>
        new(null, unit, source, observedAt, [], null, null, reason ?? "没有可用数据");

    public static QuantitativeValue GameReading(
        decimal value,
        string unit,
        DateTimeOffset observedAt,
        params string[] basis) =>
        new(value, unit, SourceKind.GameReading, observedAt, basis, null, null, null);

    public static QuantitativeValue Manual(
        decimal value,
        string unit,
        DateTimeOffset observedAt,
        params string[] basis) =>
        new(value, unit, SourceKind.Manual, observedAt, basis, null, null, null);

    public static QuantitativeValue Estimate(
        decimal value,
        string unit,
        DateTimeOffset observedAt,
        NumericRange? range,
        decimal? confidence,
        IReadOnlyList<string> basis) =>
        new(value, unit, SourceKind.Estimated, observedAt, basis, confidence, range, null);
}

public static class Fingerprints
{
    public static string Sha256Hex(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static string Sha256Hex(string text) =>
        Sha256Hex(Encoding.UTF8.GetBytes(text));
}

public interface IDataClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemDataClock : IDataClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
