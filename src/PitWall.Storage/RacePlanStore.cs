using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Storage;

/// <summary>
/// Append-only race-plan versions under data/比赛计划/{sessionId}/vNNNN.json. Saving always appends
/// the next version; existing files are never rewritten. "Current" is the highest version number.
/// </summary>
public sealed class RacePlanStore(DataDirectoryLayout layout, JsonFileStore files)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;

    public RacePlanVersionDto Save(RacePlanVersionDto version, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(version.SessionId))
        {
            throw new SessionWriteException("实时计划缺少场次 ID。");
        }

        var existing = List(version.SessionId, out _);
        var nextVersion = existing.Count == 0 ? 1 : existing.Max(item => item.VersionNumber) + 1;
        var stored = version with
        {
            VersionNumber = nextVersion,
            CreatedAt = version.CreatedAt == default ? now : version.CreatedAt,
        };
        var path = SafeNames.ResolveUnderRoot(SessionDirectory(version.SessionId), $"v{nextVersion:D4}.json");
        if (File.Exists(path))
        {
            throw new SessionWriteException($"实时计划版本 v{nextVersion:D4} 已存在，不能覆盖。");
        }

        _files.Write(path, stored);
        return stored;
    }

    public IReadOnlyList<RacePlanVersionDto> List(
        string sessionId,
        out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var problems = new List<SessionDiagnostic>();
        var versions = new List<RacePlanVersionDto>();
        var directory = SessionDirectory(sessionId);
        if (Directory.Exists(directory))
        {
            foreach (var path in Directory.EnumerateFiles(directory, "v*.json").OrderBy(path => path, StringComparer.Ordinal))
            {
                try
                {
                    var version = _files.Read<RacePlanVersionDto>(path);
                    if (version.VersionNumber <= 0 ||
                        !string.Equals(version.SessionId, sessionId, StringComparison.Ordinal) ||
                        version.Disclaimer != RacePlanEngine.FixedDisclaimer ||
                        version.TotalLaps < 2)
                    {
                        throw new SessionWriteException("实时计划版本缺少必要信息或场次不一致。");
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
        return versions.OrderBy(item => item.VersionNumber).ToArray();
    }

    public string SessionDirectory(string sessionId) =>
        SafeNames.ResolveUnderRoot(_layout.RacePlansDirectory, SafeNames.SanitizeSegment(sessionId));

    /// <summary>
    /// Removes every live-plan version belonging to one deleted session. The caller owns host policy,
    /// confirmation and audit; the path is revalidated under the race-plan root before recursive delete.
    /// </summary>
    public int DeleteSession(string sessionId)
    {
        var root = _layout.RacePlansDirectory;
        var directory = SessionDirectory(sessionId);
        var fullRoot = Path.GetFullPath(root);
        var fullDirectory = Path.GetFullPath(directory);
        if (!fullDirectory.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new SessionWriteException("实时计划目录不在比赛计划根目录下，已拒绝清理。");
        }

        if (!Directory.Exists(fullDirectory))
        {
            return 0;
        }

        try
        {
            var removed = Directory
                .EnumerateFiles(fullDirectory, "v*.json", SearchOption.TopDirectoryOnly)
                .Count();
            Directory.Delete(fullDirectory, recursive: true);
            return removed;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SessionWriteException("清理实时计划文件失败，请关闭占用文件的程序后重试。", exception);
        }
    }
}
