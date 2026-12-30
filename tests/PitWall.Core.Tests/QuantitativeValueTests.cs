using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Core.Tests;

public sealed class QuantitativeValueTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Unknown_has_null_value_not_zero()
    {
        var value = QuantitativeValue.Unknown("圈", SourceKind.GameReading, Now);

        Assert.Null(value.Value);
        Assert.False(value.IsKnown);
        Assert.True(value.IsStale);
        Assert.Equal("没有可用数据", value.StaleReason);
    }

    [Fact]
    public void Game_reading_preserves_source_and_basis()
    {
        var value = QuantitativeValue.GameReading(91.234m, "秒", Now, "逐圈包");

        Assert.Equal(91.234m, value.Value);
        Assert.Equal(SourceKind.GameReading, value.Source);
        Assert.Equal(["逐圈包"], value.Basis);
        Assert.False(value.IsStale);
    }

    [Fact]
    public void Estimate_without_interval_or_confidence_is_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            QuantitativeValue.Estimate(1.5m, "秒", Now, null, null, ["公式"]));
    }

    [Fact]
    public void Estimate_with_interval_is_accepted()
    {
        var value = QuantitativeValue.Estimate(1.5m, "秒", Now, new NumericRange(1.2m, 1.8m), null, ["公式 v1"]);

        Assert.Equal(1.5m, value.Value);
        Assert.Equal(new NumericRange(1.2m, 1.8m), value.Range);
        Assert.Equal(SourceKind.Estimated, value.Source);
    }

    [Fact]
    public void Value_must_be_inside_range_and_confidence_between_zero_and_one()
    {
        Assert.Throws<ArgumentException>(() =>
            QuantitativeValue.Estimate(2m, "秒", Now, new NumericRange(1m, 1.5m), 0.6m, ["公式"]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            QuantitativeValue.Estimate(1.2m, "秒", Now, new NumericRange(1m, 1.5m), 1.1m, ["公式"]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericRange(2m, 1m));
    }

    [Fact]
    public void Estimated_value_requires_basis()
    {
        Assert.Throws<ArgumentException>(() =>
            QuantitativeValue.Estimate(1.2m, "秒", Now, new NumericRange(1m, 1.5m), 0.5m, []));
    }
}

