using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Endpoints;
using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.Ai;

/// <summary>
/// Owns the AI proposal lifecycle. A proposal is only a record: it can never write by itself. Adopt
/// revalidates permission (endpoint capability), base version, input fingerprint, typed ranges and
/// locks, then calls the same StrategyStore.Save path as a manual save to append the next version.
/// </summary>
internal sealed class ProposalService(
    ProposalStore proposals,
    AiConversationStore conversations,
    StrategyStore strategies,
    StrategyTrialService trials,
    IDataClock clock)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    private readonly ProposalStore _proposals = proposals;
    private readonly AiConversationStore _conversations = conversations;
    private readonly StrategyStore _strategies = strategies;
    private readonly StrategyTrialService _trials = trials;
    private readonly IDataClock _clock = clock;

    public StrategyProposalDto Create(
        ResolvedStrategyBase resolved,
        StrategyTrialAdjustmentsDto adjustments,
        StrategyTrialResultDto? trial,
        string answer,
        IReadOnlyList<string> evidenceIds,
        string? model,
        string? conversationId,
        ProposalStatus initialStatus = ProposalStatus.Pending,
        string? initialReason = null)
    {
        if (initialStatus is not (ProposalStatus.Pending or ProposalStatus.Rejected))
        {
            throw new ArgumentOutOfRangeException(nameof(initialStatus), "新提案只能是待定或被拒绝。");
        }

        var now = _clock.UtcNow;
        var record = new StrategyProposalRecord(
            1,
            Guid.CreateVersion7().ToString("N"),
            resolved.Stored.StrategyId,
            resolved.Stored.Id,
            resolved.Stored.VersionNumber,
            resolved.Stored.Game,
            resolved.Stored.TrackName,
            conversationId,
            now,
            now.Add(Lifetime),
            initialStatus,
            adjustments,
            resolved.Request,
            answer,
            evidenceIds.ToArray(),
            model,
            trial,
            trial?.Limitations ?? [],
            null,
            null,
            initialStatus == ProposalStatus.Pending ? null : now,
            initialReason);

        lock (_proposals.SyncRoot)
        {
            _proposals.Save(record);
            return ToDto(record);
        }
    }

    public StrategyProposalListDto List()
    {
        var now = _clock.UtcNow;
        lock (_proposals.SyncRoot)
        {
            var records = _proposals.List(out var diagnostics);
            var views = new List<StrategyProposalDto>(records.Count);
            foreach (var record in records)
            {
                var current = record;
                if (record.Status == ProposalStatus.Pending)
                {
                    if (now > record.ExpiresAt)
                    {
                        current = Decide(record, ProposalStatus.Expired, now, null, null, "提案已过期。");
                    }
                    else
                    {
                        try
                        {
                            var chain = _strategies.ListChain(record.Game, record.TrackName, record.StrategyId);
                            if (chain.Count == 0 || chain[^1].Id != record.BaseVersionId)
                            {
                                current = Decide(record, ProposalStatus.Expired, now, null, null, "基准策略已有新版本，提案已过期。");
                            }
                        }
                        catch (CorruptDocumentException)
                        {
                            // The proposal stays pending; the diagnostic is surfaced when strategy history is read.
                        }
                    }
                }

                views.Add(ToDto(current));
            }

            return new StrategyProposalListDto(views, diagnostics.Select(item => item.Message).ToArray());
        }
    }

    public StrategyProposalAdoptionDto Adopt(string id)
    {
        var now = _clock.UtcNow;
        lock (_proposals.SyncRoot)
        {
            var record = Require(id);
            if (record.Status == ProposalStatus.Expired)
            {
                throw new ApiProblemException(409, "PROPOSAL_EXPIRED", "提案已过期，未生成任何版本。", "请重新发起试算并生成新提案。");
            }

            if (record.Status != ProposalStatus.Pending)
            {
                throw NotPending(record);
            }

            if (now > record.ExpiresAt)
            {
                _ = Decide(record, ProposalStatus.Expired, now, null, null, "提案已过期。");
                throw new ApiProblemException(409, "PROPOSAL_EXPIRED", "提案已过期，未生成任何版本。", "请重新发起试算并生成新提案。");
            }

            IReadOnlyList<StrategyVersion> chain;
            try
            {
                chain = _strategies.ListChain(record.Game, record.TrackName, record.StrategyId);
            }
            catch (CorruptDocumentException exception)
            {
                throw new ApiProblemException(
                    409,
                    "STRATEGY_HISTORY_CORRUPT",
                    "策略历史中存在损坏版本，无法重新校验提案基准。",
                    "当前方案未变；请先处理策略历史诊断：" + exception.Message);
            }

            if (chain.Count == 0 || chain[^1].Id != record.BaseVersionId)
            {
                _ = Decide(record, ProposalStatus.Expired, now, null, null, "基准策略已有新版本，提案已过期。");
                throw new ApiProblemException(409, "PROPOSAL_EXPIRED", "提案基准已有新版本，未生成任何版本。", "当前方案未变；请基于最新策略版本重新发起试算。");
            }

            StrategyVersion newVersion;
            try
            {
                _ = _trials.ResolveBaseline(record.BaseVersionId, record.BaseRequest);
                newVersion = _trials.CreateAdjustedVersion(record.BaseRequest, record.Adjustments, record.StrategyId, now);
            }
            catch (ApiProblemException exception)
            {
                var reason = "采用前重新校验失败：" + exception.Message;
                _ = Decide(record, ProposalStatus.Rejected, now, null, null, reason);
                throw new ApiProblemException(409, "PROPOSAL_REJECTED", reason + " 未生成任何版本。", "当前方案未变；请重新发起试算并生成新提案。");
            }

            StrategyVersion saved;
            try
            {
                saved = _strategies.Save(newVersion, now);
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(
                    409,
                    "PROPOSAL_SAVE_CONFLICT",
                    "无法追加新的策略版本：" + exception.Message,
                    "当前方案未变；请重新生成提案或重试。");
            }

            var adopted = record with
            {
                Status = ProposalStatus.Adopted,
                AdoptedVersionId = saved.Id,
                AdoptedVersionNumber = saved.VersionNumber,
                DecidedAt = now,
                Reason = "用户确认采用，已生成新策略版本。",
            };
            _proposals.Save(adopted);
            AppendDecision(adopted, "Adopted", now);
            return new StrategyProposalAdoptionDto(ToDto(adopted), StrategyMapping.ToDto(saved));
        }
    }

    public StrategyProposalDto Ignore(string id)
    {
        var now = _clock.UtcNow;
        lock (_proposals.SyncRoot)
        {
            var record = Require(id);
            if (record.Status == ProposalStatus.Ignored)
            {
                return ToDto(record);
            }

            if (record.Status == ProposalStatus.Expired)
            {
                throw new ApiProblemException(409, "PROPOSAL_EXPIRED", "提案已过期，请刷新记录。", "请重新发起试算并生成新提案。");
            }

            if (record.Status != ProposalStatus.Pending)
            {
                throw NotPending(record);
            }

            if (now > record.ExpiresAt)
            {
                _ = Decide(record, ProposalStatus.Expired, now, null, null, "提案已过期。");
                throw new ApiProblemException(409, "PROPOSAL_EXPIRED", "提案已过期，请刷新记录。", "请重新发起试算并生成新提案。");
            }

            var ignored = Decide(record, ProposalStatus.Ignored, now, null, null, "用户忽略提案；当前方案未变。");
            return ToDto(ignored);
        }
    }

    private StrategyProposalRecord Decide(
        StrategyProposalRecord record,
        ProposalStatus status,
        DateTimeOffset now,
        string? adoptedVersionId,
        int? adoptedVersionNumber,
        string? reason)
    {
        var decided = record with
        {
            Status = status,
            AdoptedVersionId = adoptedVersionId,
            AdoptedVersionNumber = adoptedVersionNumber,
            DecidedAt = now,
            Reason = reason,
        };
        _proposals.Save(decided);
        AppendDecision(decided, status.ToString(), now);
        return decided;
    }

    private void AppendDecision(StrategyProposalRecord record, string decision, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(record.ConversationId))
        {
            return;
        }

        _conversations.AddDecision(
            record.ConversationId,
            now,
            record.Id,
            decision,
            record.AdoptedVersionId,
            record.AdoptedVersionNumber,
            record.Reason);
    }

    private StrategyProposalRecord Require(string id) =>
        _proposals.Get(id)
        ?? throw new ApiProblemException(404, "PROPOSAL_NOT_FOUND", "未找到该提案。", "请刷新对话或提案列表后重试。");

    private static ApiProblemException NotPending(StrategyProposalRecord record) =>
        new(
            409,
            "PROPOSAL_NOT_PENDING",
            record.Status switch
            {
                ProposalStatus.Adopted => "提案已经被采用。",
                ProposalStatus.Ignored => "提案已经被忽略。",
                ProposalStatus.Expired => "提案已经过期。",
                ProposalStatus.Rejected => "提案已被拒绝。",
                _ => "提案已不在待定状态。",
            },
            "只有待定提案可以操作；请重新发起试算并生成新提案。");

    private static StrategyProposalDto ToDto(StrategyProposalRecord record) =>
        new(
            record.Id,
            record.StrategyId,
            record.BaseVersionId,
            record.BaseVersionNumber,
            record.Game,
            record.TrackName,
            record.CreatedAt,
            record.ExpiresAt,
            record.Status,
            record.Adjustments,
            record.Answer,
            record.EvidenceIds,
            record.Model,
            record.Trial,
            record.Limitations,
            record.AdoptedVersionId,
            record.AdoptedVersionNumber,
            record.DecidedAt,
            record.Reason);
}
