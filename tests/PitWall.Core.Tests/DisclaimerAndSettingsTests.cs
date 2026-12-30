using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Core.Tests;

public sealed class DisclaimerAndSettingsTests
{
    [Fact]
    public void Full_disclaimer_contains_all_seven_clauses_and_final_notice()
    {
        var full = DisclaimerCatalog.Document.FullText;

        for (var number = 1; number <= 7; number++)
        {
            Assert.Contains($"\n{number}. ", full, StringComparison.Ordinal);
        }

        Assert.Contains("如有雷同，纯属巧合", full, StringComparison.Ordinal);
        Assert.Contains("不会操作游戏", DisclaimerCatalog.Document.ShortText, StringComparison.Ordinal);
        Assert.Contains("首次点击“我已阅读并了解”或继续使用 PitWall", full, StringComparison.Ordinal);
    }

    [Fact]
    public void Disclaimer_hash_is_sha256_of_normalized_full_text_and_changes_with_text()
    {
        var document = DisclaimerCatalog.Document;

        Assert.Equal(64, document.Hash.Length);
        Assert.Equal(Fingerprints.Sha256Hex(document.FullText), document.Hash);
        Assert.NotEqual(document.Hash, Fingerprints.Sha256Hex(document.FullText + "变更"));
        Assert.Equal(4, document.KeyPoints.Count);
    }

    [Fact]
    public void Default_settings_use_documented_ports_and_unconfirmed_gate()
    {
        var settings = new PitWallSettings();

        Assert.Empty(SettingsValidator.Validate(settings));
        Assert.Equal(8710, settings.WebPort);
        Assert.Equal(20777, settings.TelemetryPort);
        Assert.Equal(ListenScope.Loopback, settings.ListenScope);
        Assert.Equal(GameTitle.F1_25, settings.DefaultGame);
        Assert.False(settings.IsDisclaimerConfirmed(DisclaimerCatalog.Version, DisclaimerCatalog.Document.Hash));
    }

    [Theory]
    [InlineData(1023)]
    [InlineData(65536)]
    [InlineData(-1)]
    [InlineData(0)]
    public void Invalid_web_ports_are_rejected(int port)
    {
        var errors = SettingsValidator.Validate(new PitWallSettings { WebPort = port });

        Assert.Contains(errors, error => error.Field == "webPort");
        Assert.Contains(port.ToString(), errors.Single(error => error.Field == "webPort").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Port_boundaries_and_valid_combination_are_accepted()
    {
        var settings = new PitWallSettings { WebPort = 1024, TelemetryPort = 65535 };

        Assert.Empty(SettingsValidator.Validate(settings));
    }

    [Fact]
    public void Partial_disclaimer_confirmation_is_invalid()
    {
        var settings = new PitWallSettings { DisclaimerVersion = "1.0" };

        var error = Assert.Single(SettingsValidator.Validate(settings));
        Assert.Equal("disclaimer", error.Field);
    }

    [Fact]
    public void Unknown_enum_values_are_rejected()
    {
        var errors = SettingsValidator.Validate(new PitWallSettings
        {
            DefaultGame = (GameTitle)999,
            ListenScope = (ListenScope)999,
        });

        Assert.Contains(errors, error => error.Field == "defaultGame");
        Assert.Contains(errors, error => error.Field == "listenScope");
    }

    [Fact]
    public void Confirmation_copies_settings_without_mutating_the_original()
    {
        var original = new PitWallSettings();
        var confirmed = original.ConfirmDisclaimer("1.0", "abc", DateTimeOffset.UnixEpoch);

        Assert.Null(original.DisclaimerVersion);
        Assert.True(confirmed.IsDisclaimerConfirmed("1.0", "abc"));
    }
}

