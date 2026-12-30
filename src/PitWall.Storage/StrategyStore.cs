using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Storage;

/// <summary>
/// Immutable strategy versions under data/比赛策略/{game}/{track}/{strategyId}/. Saving into the
/// same strategy appends a new version and parent reference; old plan files are never rewritten.
/// </summary>
public sealed class StrategyStore(DataDirectoryLayout layout, JsonFileStore files)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;

    public StrategyVersion Save(StrategyVersion version, DateTimeOffset now)
    {
        if (version.Primary.Role != "主方案" ||
            version.Backup.Role != "备选方案" ||
            version.Disclaimer != StrategyEngine.FixedDisclaimer ||
            version.Primary.ExpectedTimeSeconds > version.Backup.ExpectedTimeSeconds)
        {
            throw new SessionWriteException("策略版本缺少主/备选方案、排序或固定免责声明。");
        }

        var strategyId = string.IsNullOrWhiteSpace(version.StrategyId) ? version.Id : version.StrategyId;
        var existing = ReadVersions(version.Game, version.TrackName, strategyId)
            .Where(item => item.Id != version.Id)
            .ToArray();
        var latest = existing.OrderByDescending(item => item.VersionNumber).FirstOrDefault();
        var stored = version with
        {
            StrategyId = strategyId,
            VersionNumber = existing.Length == 0 ? 1 : existing.Max(item => item.VersionNumber) + 1,
            ParentVersionId = version.ParentVersionId ?? latest?.Id,
            CreatedAt = version.CreatedAt == default ? now : version.CreatedAt,
        };
        if (existing.Any(item => item.Id == stored.Id))
        {
            throw new SessionWriteException("策略版本 ID 已存在，不能覆盖。");
        }

        var directory = StrategyDirectory(stored.Game, stored.TrackName, strategyId);
        var path = SafeNames.ResolveUnderRoot(directory, $"v{stored.VersionNumber:D4}.json");
        if (File.Exists(path))
        {
            throw new SessionWriteException($"策略版本 v{stored.VersionNumber:D4} 已存在，不能覆盖。");
        }

        _files.Write(path, stored);
        return stored;
    }

    public IReadOnlyList<StrategyVersion> List(GameTitle game, string trackName, out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var problems = new List<SessionDiagnostic>();
        var versions = new List<StrategyVersion>();
        var trackDirectory = SafeNames.ResolveUnderRoot(
            _layout.StrategiesDirectory,
            SafeNames.SanitizeSegment(GameNames.Display(game)),
            SafeNames.SanitizeSegment(trackName));
        if (Directory.Exists(trackDirectory))
        {
            foreach (var path in Directory.EnumerateFiles(trackDirectory, "v*.json", SearchOption.AllDirectories))
            {
                try
                {
                    var version = _files.Read<StrategyVersion>(path);
                    if (version.VersionNumber <= 0 ||
                        string.IsNullOrWhiteSpace(version.StrategyId) ||
                        version.Disclaimer != StrategyEngine.FixedDisclaimer ||
                        version.Primary.Role != "主方案" ||
                        version.Backup.Role != "备选方案")
                    {
                        throw new SessionWriteException("策略版本文件缺少必要版本信息或免责声明。");
                    }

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

    public string StrategyDirectory(GameTitle game, string trackName, string strategyId) =>
        SafeNames.ResolveUnderRoot(
            _layout.StrategiesDirectory,
            SafeNames.SanitizeSegment(GameNames.Display(game)),
            SafeNames.SanitizeSegment(trackName),
            SafeNames.SanitizeSegment(strategyId));

    /// <summary>
    /// Copies one immutable version into a brand new strategy chain: new strategy ID, new version ID,
    /// version 1, and a parent reference to the source version. The source chain is never modified.
    /// </summary>
    public StrategyVersion CopyToNewStrategy(StrategyVersion source, DateTimeOffset now)
    {
        var copy = source with
        {
            Id = Guid.CreateVersion7().ToString("N"),
            StrategyId = Guid.CreateVersion7().ToString("N"),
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
    public void DeleteVersion(StrategyVersion target)
    {
        var directory = StrategyDirectory(target.Game, target.TrackName, target.StrategyId);
        var path = SafeNames.ResolveUnderRoot(directory, $"v{target.VersionNumber:D4}.json");
        if (!File.Exists(path))
        {
            throw new SessionWriteException("要删除的策略版本文件不存在。");
        }

        var stored = _files.Read<StrategyVersion>(path);
        if (stored.Id != target.Id || stored.StrategyId != target.StrategyId || stored.VersionNumber != target.VersionNumber)
        {
            throw new SessionWriteException("策略版本文件与目标不一致，已拒绝删除。");
        }

        File.Delete(path);
        if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
        {
            Directory.Delete(directory);
        }
    }

    /// <summary>All immutable versions of one strategy chain, oldest first. Corrupt files throw and are never rewritten.</summary>
    public IReadOnlyList<StrategyVersion> ListChain(GameTitle game, string trackName, string strategyId)
    {
        var directory = StrategyDirectory(game, trackName, strategyId);
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "v*.json")
                .Select(path => _files.Read<StrategyVersion>(path))
                .OrderBy(item => item.VersionNumber)
                .ToArray()
            : [];
    }

    private IReadOnlyList<StrategyVersion> ReadVersions(GameTitle game, string trackName, string strategyId)
    {
        return ListChain(game, trackName, strategyId);
    }
}
