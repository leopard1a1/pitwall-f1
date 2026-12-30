using System.Text.Json;
using PitWall.Contracts;

namespace PitWall.Storage;

/// <summary>One immutable JSON document per AI proposal under 对话和汇报记录/提案/.</summary>
public sealed class ProposalStore(DataDirectoryLayout layout, JsonFileStore files)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;

    /// <summary>Held by the proposal service so adopt/ignore/expire read-modify-write is serialized.</summary>
    public object SyncRoot { get; } = new();

    public StrategyProposalRecord Save(StrategyProposalRecord record)
    {
        Validate(record, record.Id);
        lock (SyncRoot)
        {
            _files.Write(PathFor(record.Id), record);
            return record;
        }
    }

    public StrategyProposalRecord? Get(string id)
    {
        if (!AiRecordIds.IsValid(id))
        {
            return null;
        }

        lock (SyncRoot)
        {
            var path = PathFor(id);
            if (!File.Exists(path))
            {
                return null;
            }

            var record = _files.Read<StrategyProposalRecord>(path);
            Validate(record, id);
            return record;
        }
    }

    public IReadOnlyList<StrategyProposalRecord> List(out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var problems = new List<SessionDiagnostic>();
        var records = new List<StrategyProposalRecord>();
        lock (SyncRoot)
        {
            if (Directory.Exists(ProposalDirectory))
            {
                foreach (var path in Directory.EnumerateFiles(ProposalDirectory, "*.json"))
                {
                    try
                    {
                        var record = _files.Read<StrategyProposalRecord>(path);
                        Validate(record, Path.GetFileNameWithoutExtension(path));
                        records.Add(record);
                    }
                    catch (Exception exception) when (exception is CorruptDocumentException or SessionWriteException or JsonException)
                    {
                        problems.Add(new SessionDiagnostic(path, exception.Message));
                    }
                }
            }
        }

        diagnostics = problems;
        return records.OrderByDescending(item => item.CreatedAt).ToArray();
    }

    private static void Validate(StrategyProposalRecord record, string expectedId)
    {
        if (record.SchemaVersion != 1 ||
            record.Id != expectedId ||
            !AiRecordIds.IsValid(record.Id) ||
            string.IsNullOrWhiteSpace(record.StrategyId) ||
            string.IsNullOrWhiteSpace(record.BaseVersionId) ||
            !Enum.IsDefined(record.Status) ||
            record.Adjustments is null ||
            record.Adjustments.IsEmpty ||
            record.BaseRequest is null ||
            string.IsNullOrWhiteSpace(record.Answer) ||
            record.EvidenceIds is null ||
            record.Limitations is null)
        {
            throw new CorruptDocumentException(record.Id, new JsonException("提案记录缺少必要字段。"));
        }
    }

    private string ProposalDirectory => SafeNames.ResolveUnderRoot(_layout.ConversationsDirectory, "提案");

    private string PathFor(string id) => SafeNames.ResolveUnderRoot(ProposalDirectory, $"{id}.json");
}

/// <summary>
/// Conversations live under 对话和汇报记录/{yyyy-MM}/{id}.json. Each write atomically replaces the
/// document after appending one turn or one adoption/ignore/expiry decision; no original recording is stored.
/// </summary>
public sealed class AiConversationStore(DataDirectoryLayout layout, JsonFileStore files)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;
    private readonly object _gate = new();

    public AiConversationRecord AddTurn(
        string conversationId,
        DateTimeOffset now,
        string question,
        AiConversationTurnDto turn)
    {
        if (!AiRecordIds.IsValid(conversationId))
        {
            throw new ArgumentException("对话 ID 格式无效。", nameof(conversationId));
        }

        lock (_gate)
        {
            var existing = ReadUnlocked(conversationId);
            var sequence = (existing?.Turns.Count ?? 0) + 1;
            if (existing is null)
            {
                var title = question.Trim();
                if (title.Length > 60)
                {
                    title = title[..60];
                }

                existing = new AiConversationRecord(1, conversationId, now, now, title, [], []);
            }

            var next = existing with
            {
                UpdatedAt = now,
                Turns = existing.Turns.Append(turn with { Sequence = sequence }).ToArray(),
            };
            Validate(next, conversationId);
            _files.Write(PathFor(next), next);
            return next;
        }
    }

    public AiConversationRecord? AddDecision(
        string conversationId,
        DateTimeOffset now,
        string proposalId,
        string decision,
        string? adoptedVersionId,
        int? adoptedVersionNumber,
        string? reason)
    {
        if (!AiRecordIds.IsValid(conversationId))
        {
            return null;
        }

        lock (_gate)
        {
            var existing = ReadUnlocked(conversationId);
            if (existing is null)
            {
                return null;
            }

            var entry = new AiConversationDecisionDto(
                existing.Decisions.Count + 1,
                now,
                proposalId,
                decision,
                adoptedVersionId,
                adoptedVersionNumber,
                reason);
            var next = existing with
            {
                UpdatedAt = now,
                Decisions = existing.Decisions.Append(entry).ToArray(),
            };
            Validate(next, conversationId);
            _files.Write(PathFor(next), next);
            return next;
        }
    }

    public AiConversationRecord? Get(string id)
    {
        if (!AiRecordIds.IsValid(id))
        {
            return null;
        }

        lock (_gate)
        {
            return ReadUnlocked(id);
        }
    }

    public IReadOnlyList<AiConversationSummaryDto> List(out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var problems = new List<SessionDiagnostic>();
        var summaries = new List<AiConversationSummaryDto>();
        lock (_gate)
        {
            if (Directory.Exists(_layout.ConversationsDirectory))
            {
                foreach (var month in Directory.EnumerateDirectories(_layout.ConversationsDirectory))
                {
                    if (Path.GetFileName(month) is not { Length: 7 } name ||
                        name[4] != '-' ||
                        !name[..4].All(char.IsAsciiDigit) ||
                        !name[5..].All(char.IsAsciiDigit))
                    {
                        continue;
                    }

                    foreach (var path in Directory.EnumerateFiles(month, "*.json"))
                    {
                        try
                        {
                            var record = _files.Read<AiConversationRecord>(path);
                            Validate(record, Path.GetFileNameWithoutExtension(path));
                            summaries.Add(new AiConversationSummaryDto(
                                record.Id,
                                record.StartedAt,
                                record.UpdatedAt,
                                record.Title,
                                record.Turns.Count,
                                record.Decisions.Count));
                        }
                        catch (Exception exception) when (exception is CorruptDocumentException or SessionWriteException or JsonException)
                        {
                            problems.Add(new SessionDiagnostic(path, exception.Message));
                        }
                    }
                }
            }
        }

        diagnostics = problems;
        return summaries.OrderByDescending(item => item.UpdatedAt).ToArray();
    }

    private AiConversationRecord? ReadUnlocked(string id)
    {
        if (!Directory.Exists(_layout.ConversationsDirectory))
        {
            return null;
        }

        foreach (var month in Directory.EnumerateDirectories(_layout.ConversationsDirectory))
        {
            if (Path.GetFileName(month) is not { Length: 7 } name ||
                name[4] != '-' ||
                !name[..4].All(char.IsAsciiDigit) ||
                !name[5..].All(char.IsAsciiDigit))
            {
                continue;
            }

            var path = Path.Combine(month, $"{id}.json");
            if (!File.Exists(path))
            {
                continue;
            }

            var record = _files.Read<AiConversationRecord>(path);
            Validate(record, id);
            return record;
        }

        return null;
    }

    private static void Validate(AiConversationRecord record, string expectedId)
    {
        if (record.SchemaVersion != 1 ||
            record.Id != expectedId ||
            !AiRecordIds.IsValid(record.Id) ||
            record.StartedAt == default ||
            record.UpdatedAt == default ||
            string.IsNullOrWhiteSpace(record.Title) ||
            record.Turns is null ||
            record.Decisions is null)
        {
            throw new CorruptDocumentException(record.Id, new JsonException("对话记录缺少必要字段。"));
        }

        if (record.Turns.Any(turn =>
                turn is null ||
                turn.Sequence <= 0 ||
                string.IsNullOrWhiteSpace(turn.Question) ||
                string.IsNullOrWhiteSpace(turn.Answer) ||
                turn.EvidenceIds is null) ||
            record.Decisions.Any(decision =>
                decision is null ||
                decision.Sequence <= 0 ||
                string.IsNullOrWhiteSpace(decision.ProposalId) ||
                string.IsNullOrWhiteSpace(decision.Decision)))
        {
            throw new CorruptDocumentException(record.Id, new JsonException("对话轮次或决策记录不完整。"));
        }
    }

    private string PathFor(AiConversationRecord record) =>
        SafeNames.ResolveUnderRoot(
            _layout.ConversationsDirectory,
            record.StartedAt.UtcDateTime.ToString("yyyy-MM"),
            $"{record.Id}.json");
}
