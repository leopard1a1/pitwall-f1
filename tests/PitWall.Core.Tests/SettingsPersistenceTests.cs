using PitWall.Contracts;
using PitWall.Core;
using PitWall.Storage;

namespace PitWall.Core.Tests;

public sealed class SettingsPersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Settings_are_not_persisted_until_a_change_is_saved()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var service = CreateService(layout, out _);

        Assert.Empty(SettingsValidator.Validate(service.Snapshot));
        Assert.False(File.Exists(layout.SettingsFile));
    }

    [Fact]
    public void Confirm_disclaimer_persists_hash_version_time_and_increments_revision()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var service = CreateService(layout, out _);
        var document = DisclaimerCatalog.Document;

        var confirmed = service.ConfirmDisclaimer(document.Version, document.Hash);
        var reloaded = CreateService(layout, out _).Snapshot;

        Assert.True(confirmed.IsDisclaimerConfirmed(document.Version, document.Hash));
        Assert.Equal(Now, confirmed.DisclaimerAcceptedAt);
        Assert.Equal(1, confirmed.Revision);
        Assert.Equal(confirmed, reloaded);
        Assert.Contains(document.Hash, File.ReadAllText(layout.SettingsFile), StringComparison.Ordinal);
    }

    [Fact]
    public void Confirmation_is_idempotent_and_wrong_hash_is_rejected_without_a_write()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var service = CreateService(layout, out _);
        var document = DisclaimerCatalog.Document;
        service.ConfirmDisclaimer(document.Version, document.Hash);
        var bytes = File.ReadAllBytes(layout.SettingsFile);

        var again = service.ConfirmDisclaimer(document.Version, document.Hash);
        Assert.Equal(1, again.Revision);
        Assert.Throws<DisclaimerChangedException>(() => service.ConfirmDisclaimer(document.Version, "different"));
        Assert.Equal(bytes, File.ReadAllBytes(layout.SettingsFile));
    }

    [Fact]
    public void Connection_settings_update_requires_current_revision_and_preserves_confirmation()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var service = CreateService(layout, out _);
        var document = DisclaimerCatalog.Document;
        service.ConfirmDisclaimer(document.Version, document.Hash);

        var updated = service.UpdateConnectionSettings(
            1, GameTitle.F1_24, 8720, 20779, ListenScope.Lan, autoSwitchToLive: false, lastReceiveEnabled: true);

        Assert.Equal(2, updated.Revision);
        Assert.Equal(GameTitle.F1_24, updated.DefaultGame);
        Assert.Equal(8720, updated.WebPort);
        Assert.Equal(20779, updated.TelemetryPort);
        Assert.Equal(ListenScope.Lan, updated.ListenScope);
        Assert.False(updated.AutoSwitchToLive);
        Assert.True(updated.LastReceiveEnabled);
        Assert.True(updated.IsDisclaimerConfirmed(document.Version, document.Hash));
        Assert.Equal(updated, CreateService(layout, out _).Snapshot);
        Assert.Throws<SettingsConflictException>(() => service.UpdateConnectionSettings(
            1, GameTitle.F1_23, 8720, 20779, ListenScope.Lan, true, false));
    }

    [Fact]
    public void Invalid_update_is_rejected_without_changing_memory_or_disk()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var service = CreateService(layout, out _);
        var original = service.Snapshot;

        var exception = Assert.Throws<SettingsValidationException>(() =>
            service.UpdateConnectionSettings(0, GameTitle.F1_25, 80, 20778, ListenScope.Loopback, true, false));

        Assert.Contains(exception.Errors, error => error.Field == "webPort");
        Assert.Equal(original, service.Snapshot);
        Assert.False(File.Exists(layout.SettingsFile));
    }

    [Fact]
    public void Corrupt_settings_are_not_silently_replaced_by_defaults()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        Directory.CreateDirectory(Path.GetDirectoryName(layout.SettingsFile)!);
        var bytes = System.Text.Encoding.UTF8.GetBytes("{ bad");
        File.WriteAllBytes(layout.SettingsFile, bytes);

        Assert.Throws<CorruptDocumentException>(() => CreateService(layout, out _));
        Assert.Equal(bytes, File.ReadAllBytes(layout.SettingsFile));
    }

    private static SettingsService CreateService(DataDirectoryLayout layout, out SettingsRepository repository)
    {
        repository = new SettingsRepository(layout, new JsonFileStore(new AtomicFileWriter()));
        return new SettingsService(repository, new FixedClock());
    }

    private sealed class FixedClock : IDataClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}

