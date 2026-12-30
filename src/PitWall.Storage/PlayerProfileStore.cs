using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Storage;

public sealed record ProfileState
{
    public int SchemaVersion { get; init; } = 1;
    public required GameTitle Game { get; init; }
    public DateTimeOffset? ClearedAt { get; init; }
}

public sealed record StoredDriverPreference
{
    public int SchemaVersion { get; init; } = 1;
    public required GameTitle Game { get; init; }
    public long Revision { get; init; }
    public string RiskAppetite { get; init; } = "Balanced";
    public string Priority { get; init; } = "Balanced";
    public DateTimeOffset UpdatedAt { get; init; }
}

public sealed class PreferenceConflictException(long currentRevision)
    : Exception("驾驶偏好已被其他操作修改，请刷新后重试。")
{
    public long CurrentRevision { get; } = currentRevision;
}

/// <summary>
/// Profile clearing state and preferences live independently. Clearing only advances the epoch;
/// it never touches history, garage records or the separately stored preference document.
/// </summary>
public sealed class PlayerProfileStore(DataDirectoryLayout layout, JsonFileStore files)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;

    public ProfileState LoadState(GameTitle game)
    {
        var path = StatePath(game);
        return File.Exists(path) ? _files.Read<ProfileState>(path) : new ProfileState { Game = game };
    }

    public ProfileState Clear(GameTitle game, DateTimeOffset now)
    {
        var state = new ProfileState { Game = game, ClearedAt = now };
        _files.Write(StatePath(game), state);
        return state;
    }

    public StoredDriverPreference LoadPreference(GameTitle game)
    {
        var path = PreferencePath(game);
        if (!File.Exists(path))
        {
            return new StoredDriverPreference { Game = game };
        }

        var stored = _files.Read<StoredDriverPreference>(path);
        DriverPreference.Default.WithRisk(stored.RiskAppetite).WithPriority(stored.Priority);
        return stored;
    }

    public StoredDriverPreference SavePreference(GameTitle game, long expectedRevision, DriverPreference preference, DateTimeOffset now)
    {
        var current = LoadPreference(game);
        if (current.Revision != expectedRevision)
        {
            throw new PreferenceConflictException(current.Revision);
        }

        var stored = new StoredDriverPreference
        {
            Game = game,
            Revision = current.Revision + 1,
            RiskAppetite = preference.RiskAppetite,
            Priority = preference.Priority,
            UpdatedAt = now,
        };
        _files.Write(PreferencePath(game), stored);
        return stored;
    }

    private string GameDirectory(GameTitle game) =>
        SafeNames.ResolveUnderRoot(_layout.ProfilesDirectory, SafeNames.SanitizeSegment(GameNames.Display(game)));

    private string StatePath(GameTitle game) => SafeNames.ResolveUnderRoot(GameDirectory(game), "profile-state.json");

    private string PreferencePath(GameTitle game) => SafeNames.ResolveUnderRoot(GameDirectory(game), "preferences.json");
}

