using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Storage;

public sealed record PerformancePointer(int VersionNumber, string SnapshotId);

/// <summary>
/// Append-only garage storage. Each performance update creates a new immutable snapshot file and only
/// then moves the current pointer atomically; a failed pointer write leaves the previous pointer valid.
/// </summary>
public sealed class GarageStore(DataDirectoryLayout layout, JsonFileStore files, AtomicFileWriter writer)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;
    private readonly AtomicFileWriter _writer = writer;

    public CarPerformanceSnapshot SavePerformance(CarPerformanceSnapshot snapshot, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(snapshot.Id))
        {
            throw new PerformanceValidationException(["缺少快照 ID。"]);
        }

        var directory = PerformanceDirectory(snapshot.Game, snapshot.Season, snapshot.Team);
        var snapshotsDirectory = SafeNames.ResolveUnderRoot(directory, "snapshots");
        Directory.CreateDirectory(snapshotsDirectory);
        var previous = ReadCurrent(snapshot.Game, snapshot.Season, snapshot.Team);
        var nextVersion = previous?.VersionNumber + 1 ?? 1;
        var existing = Directory.EnumerateFiles(snapshotsDirectory, "v*.json")
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .Select(name => int.TryParse(name.AsSpan(1), out var version) ? version : 0)
            .DefaultIfEmpty(0)
            .Max();
        nextVersion = Math.Max(nextVersion, existing + 1);
        var stored = snapshot with
        {
            VersionNumber = nextVersion,
            PreviousSnapshotId = snapshot.PreviousSnapshotId ?? previous?.Id,
            CreatedAt = snapshot.CreatedAt == default ? now : snapshot.CreatedAt,
            Source = SourceKind.Manual,
        };
        CarPerformanceValidator.Validate(stored);
        var fileName = $"v{nextVersion:D4}.json";
        var path = SafeNames.ResolveUnderRoot(snapshotsDirectory, fileName);
        if (File.Exists(path))
        {
            throw new SessionWriteException($"性能快照 {fileName} 已存在，不能覆盖。");
        }

        _files.Write(path, stored);
        var pointer = new PerformancePointer(nextVersion, stored.Id);
        _writer.Write(PointerPath(snapshot.Game, snapshot.Season, snapshot.Team), System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(pointer, PitWallJson.Options));
        return stored;
    }

    public CarPerformanceSnapshot? ReadCurrent(GameTitle game, string season, string team)
    {
        var pointerPath = PointerPath(game, season, team);
        if (!File.Exists(pointerPath))
        {
            return null;
        }

        var pointer = _files.Read<PerformancePointer>(pointerPath);
        var snapshotPath = SafeNames.ResolveUnderRoot(
            PerformanceDirectory(game, season, team),
            "snapshots",
            $"v{pointer.VersionNumber:D4}.json");
        var snapshot = _files.Read<CarPerformanceSnapshot>(snapshotPath);
        CarPerformanceValidator.Validate(snapshot);
        return snapshot.Id == pointer.SnapshotId
            ? snapshot
            : throw new CorruptDocumentException(snapshotPath, new InvalidDataException("当前性能指针与快照 ID 不一致。"));
    }

    public IReadOnlyList<CarPerformanceSnapshot> ReadPerformanceHistory(
        GameTitle game,
        string season,
        string team,
        out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var problems = new List<SessionDiagnostic>();
        var snapshots = new List<CarPerformanceSnapshot>();
        var directory = PerformanceDirectory(game, season, team);
        var snapshotsDirectory = SafeNames.ResolveUnderRoot(directory, "snapshots");
        if (!Directory.Exists(snapshotsDirectory))
        {
            diagnostics = problems;
            return snapshots;
        }

        foreach (var path in Directory.EnumerateFiles(snapshotsDirectory, "v*.json").OrderBy(path => path, StringComparer.Ordinal))
        {
            try
            {
                var snapshot = _files.Read<CarPerformanceSnapshot>(path);
                CarPerformanceValidator.Validate(snapshot);
                snapshots.Add(snapshot);
            }
            catch (Exception exception) when (exception is CorruptDocumentException or PerformanceValidationException)
            {
                problems.Add(new SessionDiagnostic(path, exception.Message));
            }
        }

        diagnostics = problems;
        return snapshots.OrderBy(item => item.VersionNumber).ToArray();
    }

    public string PerformanceDirectory(GameTitle game, string season, string team) =>
        SafeNames.ResolveUnderRoot(
            _layout.PerformanceDirectory,
            SafeNames.SanitizeSegment(GameNames.Display(game)),
            SafeNames.SanitizeSegment(season),
            SafeNames.SanitizeSegment(team));

    private string PointerPath(GameTitle game, string season, string team) =>
        SafeNames.ResolveUnderRoot(PerformanceDirectory(game, season, team), "current.json");
}

