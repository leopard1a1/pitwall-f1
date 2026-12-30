using System.Text;
using System.Text.Json;

namespace PitWall.Storage;

/// <summary>One line per completed destructive garage deletion. No business copy is kept.</summary>
public sealed record DeletionAuditEntry(
    DateTimeOffset At,
    string Kind,
    string Game,
    string TrackName,
    string ChainId,
    string VersionId,
    int VersionNumber);

/// <summary>Append-only diagnostic log under data/日志和备份/logs for host-confirmed deletions.</summary>
public sealed class DeletionAuditLog(DataDirectoryLayout layout)
{
    private readonly DataDirectoryLayout _layout = layout;

    public string LogPath => SafeNames.ResolveUnderRoot(_layout.LogsDirectory, "garage-deletions.jsonl");

    public void Append(DeletionAuditEntry entry)
    {
        Directory.CreateDirectory(_layout.LogsDirectory);
        var line = JsonSerializer.Serialize(entry, PitWallJson.Create(indented: false));
        File.AppendAllText(LogPath, line + Environment.NewLine, new UTF8Encoding(false));
    }

    public IReadOnlyList<DeletionAuditEntry> ReadAll()
    {
        if (!File.Exists(LogPath))
        {
            return [];
        }

        return File.ReadAllLines(LogPath)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => JsonSerializer.Deserialize<DeletionAuditEntry>(line, PitWallJson.Options)!)
            .ToArray();
    }
}

/// <summary>One line per completed host-confirmed history deletion. No business copy is kept.</summary>
public sealed record SessionDeletionAuditEntry(
    DateTimeOffset At,
    string Game,
    string TrackName,
    string SessionId,
    string Status,
    bool Simulated,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int LapsRemoved,
    int EventsRemoved,
    int SegmentsRemoved);

/// <summary>Append-only diagnostic log under data/日志和备份/logs for deleted session records.</summary>
public sealed class SessionDeletionAuditLog(DataDirectoryLayout layout)
{
    private readonly DataDirectoryLayout _layout = layout;

    public string LogPath => SafeNames.ResolveUnderRoot(_layout.LogsDirectory, "history-deletions.jsonl");

    public void Append(SessionDeletionAuditEntry entry)
    {
        Directory.CreateDirectory(_layout.LogsDirectory);
        var line = JsonSerializer.Serialize(entry, PitWallJson.Create(indented: false));
        File.AppendAllText(LogPath, line + Environment.NewLine, new UTF8Encoding(false));
    }

    public IReadOnlyList<SessionDeletionAuditEntry> ReadAll()
    {
        if (!File.Exists(LogPath))
        {
            return [];
        }

        return File.ReadAllLines(LogPath)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => JsonSerializer.Deserialize<SessionDeletionAuditEntry>(line, PitWallJson.Options)!)
            .ToArray();
    }
}
