using PitWall.Contracts;

namespace PitWall.Core.Tests;

public sealed class TelemetrySupportCatalogTests
{
    [Fact]
    public void Default_catalog_promotes_signed_f1_23_and_keeps_f1_24_local()
    {
        var catalog = TelemetrySupportCatalog.Default;

        Assert.Equal([GameTitle.F1_25, GameTitle.F1_24, GameTitle.F1_23], catalog.Games.Select(item => item.Game));
        Assert.Equal("F1 25 · 实时遥测", catalog.DescribeOption(GameTitle.F1_25));
        Assert.Equal("F1 24 · 本地方案", catalog.DescribeOption(GameTitle.F1_24));
        Assert.Equal("F1 23 · 实时遥测", catalog.DescribeOption(GameTitle.F1_23));
        Assert.True(catalog.LiveTelemetryEnabled(GameTitle.F1_25));
        Assert.False(catalog.LiveTelemetryEnabled(GameTitle.F1_24));
        Assert.True(catalog.LiveTelemetryEnabled(GameTitle.F1_23));

        var f125 = catalog.Resolve(GameTitle.F1_25);
        Assert.True(f125.IsBaselineException);
        Assert.True(f125.SyntheticFrameVerified);
        Assert.False(f125.RealCaptureSigned);
        var f124 = catalog.Resolve(GameTitle.F1_24);
        Assert.False(f124.IsBaselineException);
        Assert.True(f124.SyntheticFrameVerified);
        Assert.False(f124.RealCaptureSigned);
        Assert.NotEmpty(f124.EvidenceReference);
        Assert.Contains("本地方案", catalog.DescribeHint(GameTitle.F1_24), StringComparison.Ordinal);

        var f123 = catalog.Resolve(GameTitle.F1_23);
        Assert.False(f123.IsBaselineException);
        Assert.True(f123.SyntheticFrameVerified);
        Assert.True(f123.RealCaptureSigned);
        Assert.Equal("docs/verification/1.0.1/f1-23.md", f123.EvidenceReference);
        Assert.Contains("签收", catalog.DescribeHint(GameTitle.F1_23), StringComparison.Ordinal);
        Assert.Contains("未覆盖完整圈、进站与最终分类", catalog.DescribeHint(GameTitle.F1_23), StringComparison.Ordinal);

        Assert.Equal(0, catalog.IndexOf(GameTitle.F1_25));
        Assert.Equal(1, catalog.IndexOf(GameTitle.F1_24));
        Assert.Equal(2, catalog.IndexOf(GameTitle.F1_23));
        Assert.Equal(GameTitle.F1_23, catalog.GameAt(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.GameAt(3));
    }

    [Theory]
    [InlineData(false, false, "docs/verification/1.0.1/f1-24.md", TelemetrySupportKind.LocalPlan, true)]
    [InlineData(true, false, "docs/verification/1.0.1/f1-24.md", TelemetrySupportKind.LocalPlan, true)]
    [InlineData(false, true, "docs/verification/1.0.1/f1-24.md", TelemetrySupportKind.LocalPlan, true)]
    [InlineData(true, true, "", TelemetrySupportKind.LocalPlan, true)]
    [InlineData(true, true, "docs/verification/1.0.1/f1-24.md", TelemetrySupportKind.LiveTelemetry, true)]
    public void New_game_promotion_requires_both_facts_and_evidence(
        bool synthetic,
        bool real,
        string evidence,
        TelemetrySupportKind label,
        bool constructible)
    {
        var entries = TelemetrySupportCatalog.Default.Games.Select(entry =>
            entry.Game == GameTitle.F1_24
                ? entry with
                {
                    SupportKind = label,
                    SyntheticFrameVerified = synthetic,
                    RealCaptureSigned = real,
                    EvidenceReference = evidence,
                }
                : entry);

        if (constructible)
        {
            var catalog = new TelemetrySupportCatalog(entries);
            var resolved = catalog.Resolve(GameTitle.F1_24);
            Assert.Equal(label, resolved.SupportKind);
            Assert.Equal(label == TelemetrySupportKind.LiveTelemetry, catalog.LiveTelemetryEnabled(GameTitle.F1_24));
            Assert.True(catalog.LiveTelemetryEnabled(GameTitle.F1_23));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => new TelemetrySupportCatalog(entries));
        }
    }

    [Theory]
    [InlineData(TelemetrySupportKind.LiveTelemetry, true, false)]
    [InlineData(TelemetrySupportKind.LiveTelemetry, false, true)]
    [InlineData(TelemetrySupportKind.LiveTelemetry, false, false)]
    [InlineData(TelemetrySupportKind.LocalPlan, true, true)]
    public void Invalid_combinations_and_claiming_live_with_both_facts_but_local_label_are_rejected(
        TelemetrySupportKind label,
        bool synthetic,
        bool real)
    {
        var entries = TelemetrySupportCatalog.Default.Games.Select(entry =>
            entry.Game == GameTitle.F1_23
                ? entry with
                {
                    SupportKind = label,
                    SyntheticFrameVerified = synthetic,
                    RealCaptureSigned = real,
                    EvidenceReference = "docs/verification/1.0.1/f1-23.md",
                }
                : entry);

        Assert.Throws<InvalidOperationException>(() => new TelemetrySupportCatalog(entries));
    }

    [Fact]
    public void Baseline_exception_is_unique_to_f1_25_and_catalog_has_exactly_three_games()
    {
        var withForeignBaseline = TelemetrySupportCatalog.Default.Games.Select(entry =>
            entry.Game == GameTitle.F1_24
                ? entry with { IsBaselineException = true }
                : entry);
        Assert.Throws<InvalidOperationException>(() => new TelemetrySupportCatalog(withForeignBaseline));

        var withoutF125Baseline = TelemetrySupportCatalog.Default.Games.Select(entry =>
            entry.Game == GameTitle.F1_25
                ? entry with { IsBaselineException = false }
                : entry);
        Assert.Throws<InvalidOperationException>(() => new TelemetrySupportCatalog(withoutF125Baseline));

        Assert.Throws<InvalidOperationException>(() =>
            new TelemetrySupportCatalog(TelemetrySupportCatalog.Default.Games.Take(2)));
        Assert.Throws<InvalidOperationException>(() =>
            new TelemetrySupportCatalog([.. TelemetrySupportCatalog.Default.Games, TelemetrySupportCatalog.Default.Resolve(GameTitle.F1_25)]));
    }

    [Fact]
    public void Dto_is_projected_from_the_same_catalog_without_changing_support()
    {
        var dto = TelemetrySupportCatalog.Default.ToDto();

        Assert.Equal(3, dto.Count);
        Assert.True(dto.Single(item => item.Game == GameTitle.F1_25).LiveTelemetryEnabled);
        Assert.False(dto.Single(item => item.Game == GameTitle.F1_24).LiveTelemetryEnabled);
        Assert.True(dto.Single(item => item.Game == GameTitle.F1_23).LiveTelemetryEnabled);
        Assert.Equal("F1 24 · 本地方案", dto.Single(item => item.Game == GameTitle.F1_24).OptionLabel);
        Assert.Equal("F1 23 · 实时遥测", dto.Single(item => item.Game == GameTitle.F1_23).OptionLabel);
        Assert.True(dto.Single(item => item.Game == GameTitle.F1_23).RealCaptureSigned);
        Assert.All(dto, item => Assert.False(string.IsNullOrWhiteSpace(item.CodecVersion)));
        Assert.All(dto, item => Assert.False(string.IsNullOrWhiteSpace(item.ProtocolSource)));
    }
}
