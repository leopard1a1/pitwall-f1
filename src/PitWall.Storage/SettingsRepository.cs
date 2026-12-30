using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Storage;

public sealed class SettingsRepository(DataDirectoryLayout layout, JsonFileStore files)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;

    public PitWallSettings Load()
    {
        if (!File.Exists(_layout.SettingsFile))
        {
            var defaults = new PitWallSettings();
            SettingsValidator.ThrowIfInvalid(defaults);
            return defaults;
        }

        var settings = _files.Read<PitWallSettings>(_layout.SettingsFile);
        if (settings.SchemaVersion != PitWallSettings.CurrentSchemaVersion)
        {
            throw new DataFormatException(
                DataFormatErrorKind.NewerFormat,
                $"设置格式版本 {settings.SchemaVersion} 与当前程序不兼容；原设置未修改。");
        }

        SettingsValidator.ThrowIfInvalid(settings);
        return settings;
    }

    public void Save(PitWallSettings settings)
    {
        SettingsValidator.ThrowIfInvalid(settings);
        _files.Write(_layout.SettingsFile, settings);
    }
}

public sealed class SettingsConflictException(PitWallSettings current)
    : Exception("设置已被其他操作修改，请刷新后重试。")
{
    public PitWallSettings Current { get; } = current;
}

public sealed class DisclaimerChangedException(string message) : Exception(message);

public sealed class SettingsService(
    SettingsRepository repository,
    IDataClock clock)
{
    private readonly object _gate = new();
    private readonly SettingsRepository _repository = repository;
    private readonly IDataClock _clock = clock;
    private PitWallSettings _current = repository.Load();

    public PitWallSettings Snapshot
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public PitWallSettings ConfirmDisclaimer(string version, string hash)
    {
        lock (_gate)
        {
            var document = DisclaimerCatalog.Document;
            if (!string.Equals(version, document.Version, StringComparison.Ordinal) ||
                !string.Equals(hash, document.Hash, StringComparison.Ordinal))
            {
                throw new DisclaimerChangedException("免责声明已更新，请重新完整阅读后确认。");
            }

            if (_current.IsDisclaimerConfirmed(version, hash))
            {
                return _current;
            }

            var next = _current.ConfirmDisclaimer(version, hash, _clock.UtcNow) with
            {
                Revision = _current.Revision + 1,
            };
            SaveAndPublish(next);
            return next;
        }
    }

    public PitWallSettings UpdateConnectionSettings(
        long expectedRevision,
        GameTitle defaultGame,
        int webPort,
        int telemetryPort,
        ListenScope listenScope,
        bool autoSwitchToLive,
        bool lastReceiveEnabled,
        RacePlanThresholds? racePlanThresholds = null)
    {
        lock (_gate)
        {
            if (expectedRevision != _current.Revision)
            {
                throw new SettingsConflictException(_current);
            }

            var next = _current with
            {
                Revision = _current.Revision + 1,
                DefaultGame = defaultGame,
                WebPort = webPort,
                TelemetryPort = telemetryPort,
                ListenScope = listenScope,
                AutoSwitchToLive = autoSwitchToLive,
                LastReceiveEnabled = lastReceiveEnabled,
                RacePlanThresholds = racePlanThresholds ?? _current.RacePlanThresholds,
            };
            SettingsValidator.ThrowIfInvalid(next);
            SaveAndPublish(next);
            return next;
        }
    }

    public PitWallSettings SetReceiveEnabled(bool enabled)
    {
        lock (_gate)
        {
            if (_current.LastReceiveEnabled == enabled)
            {
                return _current;
            }

            var next = _current with
            {
                Revision = _current.Revision + 1,
                LastReceiveEnabled = enabled,
            };
            SaveAndPublish(next);
            return next;
        }
    }

    private void SaveAndPublish(PitWallSettings next)
    {
        _repository.Save(next);
        _current = next;
    }
}
