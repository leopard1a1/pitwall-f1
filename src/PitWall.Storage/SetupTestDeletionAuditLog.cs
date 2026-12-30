using System.Text;
using System.Text.Json;

namespace PitWall.Storage;

public sealed record SetupTestDeletionAuditEntry(
    DateTimeOffset At,
    string RecordId,
    string Game,
    string TrackName,
    string SetupId,
    string SetupVersionId,
    uint LapTimeMs,
    bool IncludeInCalibration);

/// <summary>Append-only log for host-confirmed setup test record deletions.</summary>
public sealed class SetupTestDeletionAuditLog(DataDirectoryLayout layout)
{
    private readonly DataDirectoryLayout _layout = layout;

    public string LogPath => SafeNames.ResolveUnderRoot(_layout.LogsDirectory, "setup-test-deletions.jsonl");

    public void Append(SetupTestDeletionAuditEntry entry)
    {
        Directory.CreateDirectory(_layout.LogsDirectory);
        var line = JsonSerializer.Serialize(entry, PitWallJson.Create(indented: false));
        File.AppendAllText(LogPath, line + Environment.NewLine, new UTF8Encoding(false));
    }

    public IReadOnlyList<SetupTestDeletionAuditEntry> ReadAll()
    {
        if (!File.Exists(LogPath))
        {
            return [];
        }

        return File.ReadAllLines(LogPath)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => JsonSerializer.Deserialize<SetupTestDeletionAuditEntry>(line, PitWallJson.Options)!)
            .ToArray();
    }
}
