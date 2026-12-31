using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Storage;

/// <summary>
/// One immutable file per setup version. Saving into an existing setup creates the next version and
/// records its parent; old files are never overwritten. A missing SetupId creates a new setup.
/// </summary>
public sealed class SetupStore(DataDirectoryLayout layout, JsonFileStore files)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;

    public SetupVersion Save(SetupVersion version, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(version.Game.ToString()) || string.IsNullOrWhiteSpace(version.TrackName))
        {
            throw new SessionWriteException("调教版本缺少游戏或赛道。");
        }

        var catalog = GameCatalog.For(version.Game);
        if (version.CatalogVersion != catalog.Version || !MatchesCatalog(version, catalog))
        {
            throw new SessionWriteException("调教版本与游戏调教目录不一致。");
        }

        var existing = string.IsNullOrWhiteSpace(version.SetupId)
            ? []
            : ReadVersions(version.Game, version.TrackName, version.SetupId).Where(item => item.Id != version.Id).ToArray();
        var setupId = string.IsNullOrWhiteSpace(version.SetupId) ? version.Id : version.SetupId;
        var latest = existing.OrderByDescending(item => item.VersionNumber).FirstOrDefault();
        var versionNumber = existing.Length == 0 ? 1 : existing.Max(item => item.VersionNumber) + 1;
        var stored = version with
        {
            SetupId = setupId,
            VersionNumber = versionNumber,
            ParentVersionId = version.ParentVersionId ?? latest?.Id,
            CreatedAt = version.CreatedAt == default ? now : version.CreatedAt,
        };
        if (existing.Any(item => item.Id == stored.Id))
        {
            throw new SessionWriteException("调教版本 ID 已存在，不能覆盖。");
        }

        var directory = SetupDirectory(stored.Game, stored.TrackName, setupId);
        var path = SafeNames.ResolveUnderRoot(directory, $"v{versionNumber:D4}.json");
        if (File.Exists(path))
        {
            throw new SessionWriteException($"调教版本 v{versionNumber:D4} 已存在，不能覆盖。");
        }

        _files.Write(path, stored);
        return stored;
    }

    public IReadOnlyList<SetupVersion> List(GameTitle game, string trackName, out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var problems = new List<SessionDiagnostic>();
        var versions = new List<SetupVersion>();
        var trackDirectory = SafeNames.ResolveUnderRoot(
            _layout.SetupsDirectory,
            SafeNames.SanitizeSegment(GameNames.Display(game)),
            SafeNames.SanitizeSegment(trackName));
        if (Directory.Exists(trackDirectory))
        {
            foreach (var path in Directory.EnumerateFiles(trackDirectory, "v*.json", SearchOption.AllDirectories))
            {
                try
                {
                    var version = _files.Read<SetupVersion>(path);
                    ValidateStored(version);
                    versions.Add(version);
                }
                catch (Exception exception) when (exception is CorruptDocumentException or SessionWriteException)
                {
                    problems.Add(new SessionDiagnostic(path, exception.Message));
                }
            }
        }

        diagnostics = problems;
        return versions.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.VersionNumber).ToArray();
    }

    public string SetupDirectory(GameTitle game, string trackName, string setupId) =>
        SafeNames.ResolveUnderRoot(
            _layout.SetupsDirectory,
            SafeNames.SanitizeSegment(GameNames.Display(game)),
            SafeNames.SanitizeSegment(trackName),
            SafeNames.SanitizeSegment(setupId));

    /// <summary>
    /// Copies one immutable setup version into a brand new setup chain: new setup ID, new version ID,
    /// version 1, and a parent reference to the source version. The source chain is never modified.
    /// </summary>
    public SetupVersion CopyToNewSetup(SetupVersion source, DateTimeOffset now)
    {
        var copy = source with
        {
            Id = Guid.CreateVersion7().ToString("N"),
            SetupId = Guid.CreateVersion7().ToString("N"),
            VersionNumber = 1,
            ParentVersionId = source.Id,
            CreatedAt = now,
        };
        return Save(copy, now);
    }

    /// <summary>
    /// Permanently removes one old version file. The caller is responsible for reference checks,
    /// host/confirmation policy and audit logging. The stored file must still match the target.
    /// </summary>
    public void DeleteVersion(SetupVersion target)
    {
        var directory = SetupDirectory(target.Game, target.TrackName, target.SetupId);
        var path = SafeNames.ResolveUnderRoot(directory, $"v{target.VersionNumber:D4}.json");
        if (!File.Exists(path))
        {
            throw new SessionWriteException("要删除的调教版本文件不存在。");
        }

        var stored = _files.Read<SetupVersion>(path);
        if (stored.Id != target.Id || stored.SetupId != target.SetupId || stored.VersionNumber != target.VersionNumber)
        {
            throw new SessionWriteException("调教版本文件与目标不一致，已拒绝删除。");
        }

        File.Delete(path);
        if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
        {
            Directory.Delete(directory);
        }
    }

    private IReadOnlyList<SetupVersion> ReadVersions(GameTitle game, string trackName, string setupId)
    {
        var directory = SetupDirectory(game, trackName, setupId);
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return Directory.EnumerateFiles(directory, "v*.json")
            .Select(path => _files.Read<SetupVersion>(path))
            .ToArray();
    }

    private static void ValidateStored(SetupVersion version)
    {
        var catalog = GameCatalog.For(version.Game);
        if (version.VersionNumber <= 0 ||
            string.IsNullOrWhiteSpace(version.SetupId) ||
            version.CatalogVersion != catalog.Version ||
            !MatchesCatalog(version, catalog) ||
            version.Disclaimer != SetupEngine.FixedDisclaimer)
        {
            throw new SessionWriteException("调教版本文件缺少必要版本信息或免责声明。");
        }
    }

    private static bool MatchesCatalog(SetupVersion version, GameSetupCatalog catalog)
    {
        if (version.Suggestions.Count != catalog.Parameters.Count)
        {
            return false;
        }

        var byParameter = version.Suggestions.ToDictionary(item => item.Parameter);
        if (byParameter.Count != catalog.Parameters.Count)
        {
            return false;
        }

        foreach (var definition in catalog.Parameters)
        {
            if (!byParameter.TryGetValue(definition.Parameter, out var suggestion))
            {
                return false;
            }

            if (suggestion.Name != definition.Name)
            {
                return false;
            }

            if (suggestion.Value is null)
            {
                if (SetupModelEngine.IsCovered(definition.Parameter))
                {
                    return false;
                }
            }
            else if (!GameSetupCatalog.IsLegal(definition, suggestion.Value.Value))
            {
                return false;
            }
        }

        return true;
    }
}
