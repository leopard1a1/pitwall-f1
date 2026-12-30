using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PitWall.Ai;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server.Tests;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S5AiTrialProposalTests
{
    [Fact]
    public async Task Typed_trial_reruns_engine_without_writing_and_rejects_stale_mismatch_invalid_or_noop_input()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var request = Request();
        var saved = await SaveStrategyAsync(host, bootstrap, origin, request);
        var withId = request with { StrategyId = saved.StrategyId };

        var lapTrial = await ReadAsync<StrategyTrialResultDto>(await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(saved.Id, withId, new StrategyTrialAdjustmentsDto(LapDeltaSeconds: 0.5m)),
            bootstrap.CsrfToken,
            origin));
        Assert.Equal(1, lapTrial.BaseVersionNumber);
        Assert.Equal(saved.Id, lapTrial.BaseVersionId);
        Assert.Equal(10m, lapTrial.PrimaryDeltaSeconds);
        Assert.Equal(10m, lapTrial.BackupDeltaSeconds);
        Assert.Equal(saved.Primary.ExpectedTimeSeconds + 10m, lapTrial.TrialPrimary.ExpectedTimeSeconds);
        Assert.Equal(saved.Primary.StopCount, lapTrial.TrialPrimary.StopCount);
        Assert.Contains(lapTrial.AppliedChanges, change => change.Contains("基准圈速：90.00 → 90.50", StringComparison.Ordinal));
        Assert.Equal(StrategyTrialText.CurrentPlanUnchanged, lapTrial.Notice);
        Assert.Equal("辅助估算，不保证游戏内效果。", lapTrial.Disclaimer);
        Assert.Contains(lapTrial.Limitations, item => item.Contains("不支持从当前比赛圈继续", StringComparison.Ordinal));

        var riskTrial = await ReadAsync<StrategyTrialResultDto>(await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(saved.Id, withId, new StrategyTrialAdjustmentsDto(Risk: "Conservative", PreferencePriority: "Tyres")),
            bootstrap.CsrfToken,
            origin));
        Assert.Contains(riskTrial.AppliedChanges, item => item.Contains("风险：均衡 → 保守", StringComparison.Ordinal));
        Assert.Contains(riskTrial.AppliedChanges, item => item.Contains("首要目标：均衡 → 保胎", StringComparison.Ordinal));

        var extraLapsTrial = await ReadAsync<StrategyTrialResultDto>(await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(saved.Id, withId, new StrategyTrialAdjustmentsDto(ExtraLaps: 5)),
            bootstrap.CsrfToken,
            origin));
        Assert.Equal(5, extraLapsTrial.Adjustments.ExtraLaps);
        Assert.Equal(saved.Primary.Stints[^1].EndLap + 5, extraLapsTrial.TrialPrimary.Stints[^1].EndLap);
        Assert.Equal(saved.Backup.Stints[^1].EndLap + 5, extraLapsTrial.TrialBackup.Stints[^1].EndLap);
        Assert.Contains(
            extraLapsTrial.AppliedChanges,
            item => item.Contains("比赛总圈数：20 → 25 圈（再跑 5 圈）", StringComparison.Ordinal));
        Assert.Contains(
            extraLapsTrial.Limitations,
            item => item.Contains("不能直接采用为正式版本", StringComparison.Ordinal));
        Assert.Equal(StrategyTrialText.CurrentPlanUnchanged, extraLapsTrial.Notice);

        var forcedPit = await ReadAsync<StrategyTrialResultDto>(await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(saved.Id, withId, new StrategyTrialAdjustmentsDto(PitAtLap: 4, NextCompound: "Hard")),
            bootstrap.CsrfToken,
            origin));
        Assert.Equal(4, forcedPit.Adjustments.PitAtLap);
        Assert.Equal("Hard", forcedPit.Adjustments.NextCompound);
        Assert.Equal(4, forcedPit.TrialPrimary.Stints[0].EndLap);
        Assert.Equal("Hard", forcedPit.TrialPrimary.Stints[1].Compound);
        Assert.Equal(saved.Primary.Stints[0].Compound.ToString(), forcedPit.TrialPrimary.Stints[0].Compound);
        Assert.Equal(20, forcedPit.TrialPrimary.Stints[^1].EndLap);
        Assert.Contains(forcedPit.AppliedChanges, item => item.Contains("首次进站约束：第 4 圈", StringComparison.Ordinal));
        Assert.Contains(forcedPit.AppliedChanges, item => item.Contains("首停后配方（试算假设）：硬胎", StringComparison.Ordinal));
        Assert.Equal(StrategyTrialText.CurrentPlanUnchanged, forcedPit.Notice);

        var compoundOnly = await ReadAsync<StrategyTrialResultDto>(await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(saved.Id, withId, new StrategyTrialAdjustmentsDto(NextCompound: "Soft")),
            bootstrap.CsrfToken,
            origin));
        Assert.Equal(saved.Primary.Stints[0].EndLap, compoundOnly.TrialPrimary.Stints[0].EndLap);
        Assert.Equal("Soft", compoundOnly.TrialPrimary.Stints[1].Compound);
        Assert.Contains(
            compoundOnly.AppliedChanges,
            item => item.Contains("首次进站圈（沿用基准主方案首停）", StringComparison.Ordinal));
        Assert.Contains(
            compoundOnly.AppliedChanges,
            item => item.Contains("首停后配方（试算假设）：软胎", StringComparison.Ordinal));

        var firstHistory = await GetHistoryAsync(host);
        Assert.Single(firstHistory.Versions);
        Assert.Empty(Directory.EnumerateFiles(host.DataRoot, "v0002.json", SearchOption.AllDirectories));

        var mismatch = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(saved.Id, withId with { BaseLapSeconds = 91m }, new StrategyTrialAdjustmentsDto(LapDeltaSeconds: 0.5m)),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal("TRIAL_BASE_MISMATCH", (await HttpTestExtensions.ReadErrorAsync(mismatch)).Code);

        var second = await SaveStrategyAsync(host, bootstrap, origin, withId);
        Assert.Equal(2, second.VersionNumber);
        var stale = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(saved.Id, withId, new StrategyTrialAdjustmentsDto(LapDeltaSeconds: 0.5m)),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("TRIAL_BASE_NOT_LATEST", (await HttpTestExtensions.ReadErrorAsync(stale)).Code);
        var fresh = await ReadAsync<StrategyTrialResultDto>(await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(second.Id, withId, new StrategyTrialAdjustmentsDto(LapDeltaSeconds: 0.5m)),
            bootstrap.CsrfToken,
            origin));
        Assert.Equal(2, fresh.BaseVersionNumber);

        var empty = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(second.Id, withId, new StrategyTrialAdjustmentsDto()),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal("TRIAL_ADJUSTMENTS_REQUIRED", (await HttpTestExtensions.ReadErrorAsync(empty)).Code);
        var outOfRange = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(second.Id, withId, new StrategyTrialAdjustmentsDto(LapDeltaSeconds: 4m)),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.BadRequest, outOfRange.StatusCode);
        Assert.Equal("TRIAL_ADJUSTMENT_INVALID", (await HttpTestExtensions.ReadErrorAsync(outOfRange)).Code);
        var extraLapsOutOfRange = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(second.Id, withId, new StrategyTrialAdjustmentsDto(ExtraLaps: 21)),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.BadRequest, extraLapsOutOfRange.StatusCode);
        Assert.Equal("TRIAL_ADJUSTMENT_INVALID", (await HttpTestExtensions.ReadErrorAsync(extraLapsOutOfRange)).Code);
        var pitLapOutOfRange = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(second.Id, withId, new StrategyTrialAdjustmentsDto(PitAtLap: 20)),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.BadRequest, pitLapOutOfRange.StatusCode);
        Assert.Equal("TRIAL_ADJUSTMENT_INVALID", (await HttpTestExtensions.ReadErrorAsync(pitLapOutOfRange)).Code);
        var wrongCompound = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(second.Id, withId, new StrategyTrialAdjustmentsDto(NextCompound: "Intermediate")),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.BadRequest, wrongCompound.StatusCode);
        Assert.Equal("TRIAL_ADJUSTMENT_INVALID", (await HttpTestExtensions.ReadErrorAsync(wrongCompound)).Code);
        var partialRate = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(second.Id, withId, new StrategyTrialAdjustmentsDto(DegradationSecondsPerLap: 0.05m)),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal("TRIAL_ADJUSTMENT_INVALID", (await HttpTestExtensions.ReadErrorAsync(partialRate)).Code);
        var noChange = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(second.Id, withId, new StrategyTrialAdjustmentsDto(LapDeltaSeconds: 0m)),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.BadRequest, noChange.StatusCode);
        Assert.Equal("TRIAL_NO_CHANGE", (await HttpTestExtensions.ReadErrorAsync(noChange)).Code);
        Assert.Equal(2, (await GetHistoryAsync(host)).Versions.Count);
    }

    [Fact]
    public async Task Ai_dynamic_trial_fields_run_builtin_trial_without_creating_adoptable_proposal()
    {
        var fake = new QueueChatClient(DynamicProposalJson());
        await using var host = await ServerTestHost.StartAsync(configure: services =>
        {
            services.AddSingleton<IAiChatClient>(fake);
        });
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        await ConfigureAiAsync(host, bootstrap, origin);
        var request = Request();
        var saved = await SaveStrategyAsync(host, bootstrap, origin, request);
        var withId = request with { StrategyId = saved.StrategyId };

        var reply = await ChatAsync(
            host.Client,
            bootstrap.CsrfToken,
            origin,
            new AiChatRequest(
                "如果比赛再跑 5 圈并且第 4 圈进站换硬胎会怎样？",
                "备战",
                "conv-dynamic-0001",
                new StrategyTrialChatContext(saved.Id, withId)));
        Assert.Null(reply.Proposal);
        Assert.NotNull(reply.Trial);
        Assert.Equal(5, reply.Trial!.Adjustments.ExtraLaps);
        Assert.Equal(4, reply.Trial.Adjustments.PitAtLap);
        Assert.Equal("Hard", reply.Trial.Adjustments.NextCompound);
        Assert.Equal(4, reply.Trial.TrialPrimary.Stints[0].EndLap);
        Assert.Equal("Hard", reply.Trial.TrialPrimary.Stints[1].Compound);
        Assert.Equal(saved.Primary.Stints[^1].EndLap + 5, reply.Trial.TrialPrimary.Stints[^1].EndLap);
        Assert.Contains(
            reply.Trial.AppliedChanges,
            item => item.Contains("比赛总圈数：20 → 25 圈", StringComparison.Ordinal));
        Assert.Equal(1, fake.Calls);

        var proposals = await host.Client.GetFromJsonAsync<StrategyProposalListDto>(
            "/api/v1/host/ai/proposals",
            PitWallJson.Options);
        Assert.Empty(proposals!.Proposals);
        Assert.Single((await GetHistoryAsync(host)).Versions);
    }

    [Fact]
    public async Task Locked_manual_rate_is_kept_by_trial_and_rate_override_is_rejected()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var request = Request(rate: 0.05m, locked: true);
        var saved = await SaveStrategyAsync(host, bootstrap, origin, request);
        var withId = request with { StrategyId = saved.StrategyId };
        Assert.Equal("手动倍率", saved.DegradationSource);
        Assert.Contains("已锁定", saved.DegradationReason, StringComparison.Ordinal);

        var blocked = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(
                saved.Id,
                withId,
                new StrategyTrialAdjustmentsDto(DegradationSecondsPerLap: 0.08m, DegradationLow: 0.06m, DegradationHigh: 0.1m)),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("TRIAL_RATE_LOCKED", (await HttpTestExtensions.ReadErrorAsync(blocked)).Code);

        var allowed = await ReadAsync<StrategyTrialResultDto>(await SendJsonAsync(
            host.Client,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(saved.Id, withId, new StrategyTrialAdjustmentsDto(LapDeltaSeconds: 0.2m)),
            bootstrap.CsrfToken,
            origin));
        Assert.Contains(allowed.LocksApplied, item => item.Contains("已锁定", StringComparison.Ordinal));
        Assert.Equal("手动倍率", allowed.DegradationSource);
        Assert.Equal(4m, allowed.PrimaryDeltaSeconds);
        Assert.Single((await GetHistoryAsync(host)).Versions);
    }

    [Fact]
    public async Task Ai_proposal_is_pending_until_explicit_adoption_creates_next_version_and_records_decision()
    {
        var clock = new MutableClock();
        var fake = new QueueChatClient(ProposalJson(0.5m));
        await using var host = await ServerTestHost.StartAsync(configure: services =>
        {
            services.AddSingleton<IAiChatClient>(fake);
            services.AddSingleton<IDataClock>(clock);
        });
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        await ConfigureAiAsync(host, bootstrap, origin);
        var request = Request();
        var saved = await SaveStrategyAsync(host, bootstrap, origin, request);
        var withId = request with { StrategyId = saved.StrategyId };
        var basePath = Directory.EnumerateFiles(host.DataRoot, "v0001.json", SearchOption.AllDirectories).Single();
        var baseBytes = File.ReadAllBytes(basePath);

        var chat = await ChatAsync(
            host.Client,
            bootstrap.CsrfToken,
            origin,
            new AiChatRequest("如果圈速慢 0.5 秒会怎样？", "备战", "conv-ai-trial-0001", new StrategyTrialChatContext(saved.Id, withId)));
        Assert.False(chat.UsedFallback);
        Assert.Equal("fake-model", chat.Model);
        Assert.Equal("conv-ai-trial-0001", chat.ConversationId);
        Assert.NotNull(chat.Proposal);
        Assert.NotNull(chat.Trial);
        Assert.Equal(1, fake.Calls);
        Assert.Equal(ProposalStatus.Pending, chat.Proposal!.Status);
        Assert.Equal(saved.Id, chat.Proposal.BaseVersionId);
        Assert.Equal(0.5m, chat.Proposal.Adjustments.LapDeltaSeconds);
        Assert.Equal(10m, chat.Proposal.Trial!.PrimaryDeltaSeconds);
        Assert.Equal(10m, chat.Trial!.PrimaryDeltaSeconds);
        Assert.Contains("strategy.base", chat.Proposal.EvidenceIds);
        Assert.Equal(StrategyTrialText.CurrentPlanUnchanged, chat.Trial.Notice);

        Assert.Single((await GetHistoryAsync(host)).Versions);
        var proposalPath = Directory.EnumerateFiles(
            Path.Combine(host.DataRoot, "对话和汇报记录"),
            $"{chat.Proposal.Id}.json",
            SearchOption.AllDirectories).Single();
        Assert.Contains("提案", proposalPath, StringComparison.Ordinal);
        var proposalText = File.ReadAllText(proposalPath);
        Assert.Contains(saved.StrategyId, proposalText, StringComparison.Ordinal);
        Assert.Contains("lapDeltaSeconds", proposalText, StringComparison.Ordinal);
        Assert.DoesNotContain("apiKey", proposalText, StringComparison.OrdinalIgnoreCase);

        var conversation = await host.Client.GetFromJsonAsync<AiConversationRecord>(
            "/api/v1/host/ai/conversations/conv-ai-trial-0001",
            PitWallJson.Options);
        Assert.Single(conversation!.Turns);
        Assert.Equal(chat.Proposal.Id, conversation.Turns[0].ProposalId);
        Assert.Equal(ProposalStatus.Pending, conversation.Turns[0].ProposalStatus);
        Assert.Empty(conversation.Decisions);

        var adopted = await ReadAsync<StrategyProposalAdoptionDto>(await SendJsonAsync(
            host.Client,
            $"/api/v1/ai/proposals/{chat.Proposal.Id}/adopt",
            new { },
            bootstrap.CsrfToken,
            origin));
        Assert.Equal(ProposalStatus.Adopted, adopted.Proposal.Status);
        Assert.Equal(2, adopted.Version.VersionNumber);
        Assert.Equal(saved.Id, adopted.Version.ParentVersionId);
        Assert.Equal(saved.StrategyId, adopted.Version.StrategyId);
        Assert.Equal(saved.Primary.ExpectedTimeSeconds + 10m, adopted.Version.Primary.ExpectedTimeSeconds);
        Assert.Equal(adopted.Version.Id, adopted.Proposal.AdoptedVersionId);
        Assert.Equal(2, adopted.Proposal.AdoptedVersionNumber);
        Assert.Equal(clock.UtcNow, adopted.Proposal.DecidedAt);
        Assert.Equal(baseBytes, File.ReadAllBytes(basePath));
        Assert.Contains(
            "比赛策略",
            Directory.EnumerateFiles(host.DataRoot, "v0002.json", SearchOption.AllDirectories).Single(),
            StringComparison.Ordinal);
        Assert.Equal(2, (await GetHistoryAsync(host)).Versions.Count);

        var afterAdopt = await host.Client.GetFromJsonAsync<AiConversationRecord>(
            "/api/v1/host/ai/conversations/conv-ai-trial-0001",
            PitWallJson.Options);
        var decision = Assert.Single(afterAdopt!.Decisions);
        Assert.Equal("Adopted", decision.Decision);
        Assert.Equal(chat.Proposal.Id, decision.ProposalId);
        Assert.Equal(adopted.Version.Id, decision.AdoptedVersionId);
        Assert.Equal(2, decision.AdoptedVersionNumber);

        var adoptAgain = await SendJsonAsync(
            host.Client,
            $"/api/v1/ai/proposals/{chat.Proposal.Id}/adopt",
            new { },
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, adoptAgain.StatusCode);
        Assert.Equal("PROPOSAL_NOT_PENDING", (await HttpTestExtensions.ReadErrorAsync(adoptAgain)).Code);
        var ignoreAfterAdopt = await SendJsonAsync(
            host.Client,
            $"/api/v1/ai/proposals/{chat.Proposal.Id}/ignore",
            new { },
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, ignoreAfterAdopt.StatusCode);

        var list = await host.Client.GetFromJsonAsync<StrategyProposalListDto>("/api/v1/host/ai/proposals", PitWallJson.Options);
        Assert.Equal(ProposalStatus.Adopted, Assert.Single(list!.Proposals).Status);
        Assert.Equal(2, (await GetHistoryAsync(host)).Versions.Count);
    }

    [Fact]
    public async Task Ignore_is_idempotent_and_stale_or_timed_out_proposals_expire_without_writing_versions()
    {
        var clock = new MutableClock();
        var fake = new QueueChatClient(ProposalJson(0.2m), ProposalJson(0.3m), ProposalJson(0.4m));
        await using var host = await ServerTestHost.StartAsync(configure: services =>
        {
            services.AddSingleton<IAiChatClient>(fake);
            services.AddSingleton<IDataClock>(clock);
        });
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        await ConfigureAiAsync(host, bootstrap, origin);
        var request = Request();
        var saved = await SaveStrategyAsync(host, bootstrap, origin, request);
        var withId = request with { StrategyId = saved.StrategyId };
        var context = new StrategyTrialChatContext(saved.Id, withId);

        var chat1 = await ChatAsync(
            host.Client,
            bootstrap.CsrfToken,
            origin,
            new AiChatRequest("把圈速加 0.2 秒会怎样？", "备战", "conv-ignore-0001", context));
        var firstProposal = chat1.Proposal!;
        var ignored = await ReadAsync<StrategyProposalDto>(await SendJsonAsync(
            host.Client,
            $"/api/v1/ai/proposals/{firstProposal.Id}/ignore",
            new { },
            bootstrap.CsrfToken,
            origin));
        Assert.Equal(ProposalStatus.Ignored, ignored.Status);
        Assert.NotNull(ignored.DecidedAt);
        Assert.Contains("当前方案未变", ignored.Reason, StringComparison.Ordinal);
        var conversation1 = await host.Client.GetFromJsonAsync<AiConversationRecord>(
            "/api/v1/host/ai/conversations/conv-ignore-0001",
            PitWallJson.Options);
        Assert.Equal("Ignored", Assert.Single(conversation1!.Decisions).Decision);

        var adoptIgnored = await SendJsonAsync(
            host.Client,
            $"/api/v1/ai/proposals/{firstProposal.Id}/adopt",
            new { },
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, adoptIgnored.StatusCode);
        Assert.Equal("PROPOSAL_NOT_PENDING", (await HttpTestExtensions.ReadErrorAsync(adoptIgnored)).Code);
        var ignoreAgain = await ReadAsync<StrategyProposalDto>(await SendJsonAsync(
            host.Client,
            $"/api/v1/ai/proposals/{firstProposal.Id}/ignore",
            new { },
            bootstrap.CsrfToken,
            origin));
        Assert.Equal(ProposalStatus.Ignored, ignoreAgain.Status);
        var conversation1Again = await host.Client.GetFromJsonAsync<AiConversationRecord>(
            "/api/v1/host/ai/conversations/conv-ignore-0001",
            PitWallJson.Options);
        Assert.Single(conversation1Again!.Decisions);
        Assert.Single((await GetHistoryAsync(host)).Versions);

        var chat2 = await ChatAsync(
            host.Client,
            bootstrap.CsrfToken,
            origin,
            new AiChatRequest("把圈速加 0.3 秒会怎样？", "备战", "conv-ignore-0002", context));
        var secondProposal = chat2.Proposal!;
        var manualSecond = await SaveStrategyAsync(host, bootstrap, origin, withId);
        Assert.Equal(2, manualSecond.VersionNumber);
        var listed = await host.Client.GetFromJsonAsync<StrategyProposalListDto>("/api/v1/host/ai/proposals", PitWallJson.Options);
        var expiredByBase = listed!.Proposals.Single(item => item.Id == secondProposal.Id);
        Assert.Equal(ProposalStatus.Expired, expiredByBase.Status);
        Assert.Contains("新版本", expiredByBase.Reason, StringComparison.Ordinal);
        var adoptStale = await SendJsonAsync(
            host.Client,
            $"/api/v1/ai/proposals/{secondProposal.Id}/adopt",
            new { },
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, adoptStale.StatusCode);
        Assert.Equal("PROPOSAL_EXPIRED", (await HttpTestExtensions.ReadErrorAsync(adoptStale)).Code);
        var conversation2 = await host.Client.GetFromJsonAsync<AiConversationRecord>(
            "/api/v1/host/ai/conversations/conv-ignore-0002",
            PitWallJson.Options);
        Assert.Equal("Expired", Assert.Single(conversation2!.Decisions).Decision);
        Assert.False(Directory.EnumerateFiles(host.DataRoot, "v0003.json", SearchOption.AllDirectories).Any());

        var chat3 = await ChatAsync(
            host.Client,
            bootstrap.CsrfToken,
            origin,
            new AiChatRequest("把圈速加 0.4 秒会怎样？", "备战", "conv-ignore-0003", new StrategyTrialChatContext(manualSecond.Id, withId)));
        var thirdProposal = chat3.Proposal!;
        Assert.Equal(ProposalStatus.Pending, thirdProposal.Status);
        clock.UtcNow = clock.UtcNow.AddMinutes(31);
        var expiredList = await host.Client.GetFromJsonAsync<StrategyProposalListDto>("/api/v1/host/ai/proposals", PitWallJson.Options);
        var expiredByTime = expiredList!.Proposals.Single(item => item.Id == thirdProposal.Id);
        Assert.Equal(ProposalStatus.Expired, expiredByTime.Status);
        Assert.Contains("已过期", expiredByTime.Reason, StringComparison.Ordinal);
        var adoptExpired = await SendJsonAsync(
            host.Client,
            $"/api/v1/ai/proposals/{thirdProposal.Id}/adopt",
            new { },
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, adoptExpired.StatusCode);
        Assert.Equal("PROPOSAL_EXPIRED", (await HttpTestExtensions.ReadErrorAsync(adoptExpired)).Code);
        var conversation3 = await host.Client.GetFromJsonAsync<AiConversationRecord>(
            "/api/v1/host/ai/conversations/conv-ignore-0003",
            PitWallJson.Options);
        Assert.Equal("Expired", Assert.Single(conversation3!.Decisions).Decision);
        Assert.Equal(2, (await GetHistoryAsync(host)).Versions.Count);
        Assert.False(Directory.EnumerateFiles(host.DataRoot, "v0003.json", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public async Task Invalid_ai_proposal_is_retried_once_then_falls_back_without_creating_a_proposal()
    {
        var fake = new QueueChatClient(
            "{\"answer\":\"只改倍率\",\"evidenceIds\":[\"strategy.base\"],\"proposal\":{\"degradationSecondsPerLap\":0.05}}",
            "{\"answer\":\"把圈速提高 0.25 秒试算。\",\"evidenceIds\":[\"strategy.base\",\"strategy.trial.scope\"],\"proposal\":{\"lapDeltaSeconds\":0.25}}");
        await using var host = await ServerTestHost.StartAsync(configure: services => services.AddSingleton<IAiChatClient>(fake));
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        await ConfigureAiAsync(host, bootstrap, origin);
        var request = Request();
        var saved = await SaveStrategyAsync(host, bootstrap, origin, request);
        var context = new StrategyTrialChatContext(saved.Id, request with { StrategyId = saved.StrategyId });

        var retried = await ChatAsync(
            host.Client,
            bootstrap.CsrfToken,
            origin,
            new AiChatRequest("把圈速加 0.25 秒会怎样？", "备战", "conv-retry-0001", context));
        Assert.Equal(2, fake.Calls);
        Assert.False(retried.UsedFallback);
        Assert.NotNull(retried.Proposal);
        Assert.Equal(0.25m, retried.Proposal!.Adjustments.LapDeltaSeconds);
        Assert.Equal(5m, retried.Trial!.PrimaryDeltaSeconds);
        Assert.Single((await GetHistoryAsync(host)).Versions);

        fake.Add(
            "{\"answer\":\"越界调整\",\"evidenceIds\":[\"strategy.base\"],\"proposal\":{\"lapDeltaSeconds\":6}}",
            "{\"answer\":\"未知字段\",\"evidenceIds\":[\"strategy.base\"],\"proposal\":{\"teamOrder\":\"swap\"}}");
        var fallback = await ChatAsync(
            host.Client,
            bootstrap.CsrfToken,
            origin,
            new AiChatRequest("换胎会怎样？", "备战", "conv-retry-0002", context));
        Assert.Equal(4, fake.Calls);
        Assert.True(fallback.UsedFallback);
        Assert.Null(fallback.Proposal);
        Assert.Null(fallback.Trial);
        Assert.StartsWith("内置规则摘要（非 AI）", fallback.Answer, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(fallback.Error));
        Assert.Contains("strategy.base", fallback.EvidenceIds);
        var conversation = await host.Client.GetFromJsonAsync<AiConversationRecord>(
            "/api/v1/host/ai/conversations/conv-retry-0002",
            PitWallJson.Options);
        var turn = Assert.Single(conversation!.Turns);
        Assert.True(turn.UsedFallback);
        Assert.Null(turn.ProposalId);
        Assert.Null(turn.Trial);
        var invalidConversation = await SendJsonAsync(
            host.Client,
            "/api/v1/ai/chat",
            new AiChatRequest("问题", "备战", "bad/id"),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.BadRequest, invalidConversation.StatusCode);
        Assert.Equal("CONVERSATION_ID_INVALID", (await HttpTestExtensions.ReadErrorAsync(invalidConversation)).Code);
        var proposalFiles = Directory.EnumerateFiles(
                Path.Combine(host.DataRoot, "对话和汇报记录"),
                "*.json",
                SearchOption.AllDirectories)
            .Where(path => path.Contains("提案", StringComparison.Ordinal))
            .ToArray();
        Assert.Single(proposalFiles);
    }

    [Fact]
    public async Task Proposal_against_locked_rate_is_recorded_as_rejected_without_trial_or_version()
    {
        var fake = new QueueChatClient(
            "{\"answer\":\"可以把损耗倍率改为 0.08。\",\"evidenceIds\":[\"strategy.base\",\"strategy.lock\"],\"proposal\":{\"degradationSecondsPerLap\":0.08,\"degradationLow\":0.06,\"degradationHigh\":0.1}}");
        await using var host = await ServerTestHost.StartAsync(configure: services => services.AddSingleton<IAiChatClient>(fake));
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        await ConfigureAiAsync(host, bootstrap, origin);
        var request = Request(rate: 0.05m, locked: true);
        var saved = await SaveStrategyAsync(host, bootstrap, origin, request);
        var chat = await ChatAsync(
            host.Client,
            bootstrap.CsrfToken,
            origin,
            new AiChatRequest("把损耗倍率调高会怎样？", "备战", "conv-lock-0001", new StrategyTrialChatContext(saved.Id, request with { StrategyId = saved.StrategyId })));
        Assert.False(chat.UsedFallback);
        Assert.NotNull(chat.Proposal);
        Assert.Equal(ProposalStatus.Rejected, chat.Proposal!.Status);
        Assert.Null(chat.Trial);
        Assert.Contains("锁定", chat.Proposal.Reason, StringComparison.Ordinal);
        Assert.NotNull(chat.Proposal.DecidedAt);
        Assert.Equal(0.08m, chat.Proposal.Adjustments.DegradationSecondsPerLap);
        Assert.Single((await GetHistoryAsync(host)).Versions);
        var conversation = await host.Client.GetFromJsonAsync<AiConversationRecord>(
            "/api/v1/host/ai/conversations/conv-lock-0001",
            PitWallJson.Options);
        Assert.Equal("Rejected", Assert.Single(conversation!.Decisions).Decision);
        var adopt = await SendJsonAsync(
            host.Client,
            $"/api/v1/ai/proposals/{chat.Proposal.Id}/adopt",
            new { },
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, adopt.StatusCode);
        Assert.Equal("PROPOSAL_NOT_PENDING", (await HttpTestExtensions.ReadErrorAsync(adopt)).Code);
        Assert.Single((await GetHistoryAsync(host)).Versions);
    }

    [Fact]
    public async Task Two_concurrent_adoptions_of_one_proposal_create_exactly_one_new_version()
    {
        var fake = new QueueChatClient(ProposalJson(0.25m));
        await using var host = await ServerTestHost.StartAsync(configure: services => services.AddSingleton<IAiChatClient>(fake));
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        await ConfigureAiAsync(host, bootstrap, origin);
        var request = Request();
        var saved = await SaveStrategyAsync(host, bootstrap, origin, request);
        var chat = await ChatAsync(
            host.Client,
            bootstrap.CsrfToken,
            origin,
            new AiChatRequest("把圈速加 0.25 秒会怎样？", "备战", "conv-race-0001", new StrategyTrialChatContext(saved.Id, request with { StrategyId = saved.StrategyId })));
        var id = chat.Proposal!.Id;

        async Task<HttpResponseMessage> AdoptOnceAsync()
        {
            using var message = HttpTestExtensions.CreateJsonRequest(
                HttpMethod.Post,
                $"/api/v1/ai/proposals/{id}/adopt",
                new { },
                bootstrap.CsrfToken,
                origin);
            return await host.Client.SendAsync(message);
        }

        var responses = await Task.WhenAll(AdoptOnceAsync(), AdoptOnceAsync());
        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(2, (await GetHistoryAsync(host)).Versions.Count);
        Assert.Single(Directory.EnumerateFiles(host.DataRoot, "v0002.json", SearchOption.AllDirectories));
        Assert.False(Directory.EnumerateFiles(host.DataRoot, "v0003.json", SearchOption.AllDirectories).Any());
        var conflict = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("PROPOSAL_NOT_PENDING", (await HttpTestExtensions.ReadErrorAsync(conflict)).Code);
    }

    [Fact]
    public async Task Remote_device_can_trial_and_adopt_but_cannot_read_host_ai_records_or_configure_ai()
    {
        var fake = new QueueChatClient(ProposalJson(0.25m));
        await using var host = await ServerTestHost.StartAsync(
            lanReachable: true,
            configure: services => services.AddSingleton<IAiChatClient>(fake));
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var hostOrigin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        await ConfigureAiAsync(host, bootstrap, hostOrigin);
        var request = Request();
        var saved = await SaveStrategyAsync(host, bootstrap, hostOrigin, request);
        var withId = request with { StrategyId = saved.StrategyId };
        var hostChat = await ChatAsync(
            host.Client,
            bootstrap.CsrfToken,
            hostOrigin,
            new AiChatRequest("把圈速加 0.25 秒会怎样？", "备战", "conv-remote-0001", new StrategyTrialChatContext(saved.Id, withId)));
        var id = hostChat.Proposal!.Id;

        using var remote = host.CreateRemoteClient();
        var remoteBootstrap = await host.GetBootstrapAsync(remote);
        var remoteOrigin = host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority);
        var hostProposals = await remote.GetAsync("/api/v1/host/ai/proposals");
        Assert.Equal(HttpStatusCode.Forbidden, hostProposals.StatusCode);
        Assert.Equal("HOST_ONLY", (await HttpTestExtensions.ReadErrorAsync(hostProposals)).Code);
        var hostConversations = await remote.GetAsync("/api/v1/host/ai/conversations");
        Assert.Equal(HttpStatusCode.Forbidden, hostConversations.StatusCode);
        using (var configAttempt = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/ai/config",
            new UpdateAiConfigRequest(1, "Unconnected", null, null, 10, null, true),
            remoteBootstrap.CsrfToken,
            remoteOrigin))
        {
            var response = await remote.SendAsync(configAttempt);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        var remoteTrial = await ReadAsync<StrategyTrialResultDto>(await SendJsonAsync(
            remote,
            "/api/v1/ai/trials",
            new StrategyTrialRequest(saved.Id, withId, new StrategyTrialAdjustmentsDto(LapDeltaSeconds: 0.5m)),
            remoteBootstrap.CsrfToken,
            remoteOrigin));
        Assert.Equal(10m, remoteTrial.PrimaryDeltaSeconds);
        var adopted = await ReadAsync<StrategyProposalAdoptionDto>(await SendJsonAsync(
            remote,
            $"/api/v1/ai/proposals/{id}/adopt",
            new { },
            remoteBootstrap.CsrfToken,
            remoteOrigin));
        Assert.Equal(ProposalStatus.Adopted, adopted.Proposal.Status);
        Assert.Equal(2, adopted.Version.VersionNumber);
        Assert.Equal(saved.Id, adopted.Version.ParentVersionId);
        Assert.Equal(2, (await GetHistoryAsync(host)).Versions.Count);
    }

    private static GenerateStrategyRequest Request(decimal baseLap = 90m, decimal? rate = null, bool locked = false) =>
        new(
            GameTitle.F1_25,
            RaceKind.Race,
            RaceLength.Percent25,
            20,
            false,
            "巴林国际赛道",
            SamePerformanceState.Enabled,
            null,
            null,
            null,
            "Balanced",
            "Balanced",
            "Balanced",
            baseLap,
            22m,
            1.8m,
            rate,
            rate is null ? null : rate - 0.01m,
            rate is null ? null : rate + 0.01m,
            locked,
            null);

    private static string ProposalJson(decimal lapDelta) =>
        JsonSerializer.Serialize(new
        {
            answer = "可以把基准圈速调整后做试算，结果由内置算法给出。",
            evidenceIds = new[] { "strategy.base", "strategy.trial.scope" },
            proposal = new { lapDeltaSeconds = lapDelta },
        });

    private static string DynamicProposalJson() =>
        JsonSerializer.Serialize(new
        {
            answer = "可以按再跑 5 圈并在第 4 圈进站换硬胎做内置试算；结果由内置算法给出，该动态场景不可直接采用。",
            evidenceIds = new[] { "strategy.base", "strategy.trial.scope" },
            proposal = new { extraLaps = 5, pitAtLap = 4, nextCompound = "Hard" },
        });

    private static async Task ConfigureAiAsync(ServerTestHost host, BootstrapResponse bootstrap, string origin)
    {
        using var request = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/ai/config",
            new UpdateAiConfigRequest(0, "Local", "http://127.0.0.1:9/v1", "fake-model", 10, null, false),
            bootstrap.CsrfToken,
            origin);
        var response = await host.Client.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<StrategyVersionDto> SaveStrategyAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        GenerateStrategyRequest request)
    {
        var response = await SendJsonAsync(host.Client, "/api/v1/strategies", request, bootstrap.CsrfToken, origin);
        return await ReadAsync<StrategyVersionDto>(response);
    }

    private static async Task<AiChatResponseDto> ChatAsync(
        HttpClient client,
        string csrf,
        string origin,
        AiChatRequest request)
    {
        var response = await SendJsonAsync(client, "/api/v1/ai/chat", request, csrf, origin);
        return await ReadAsync<AiChatResponseDto>(response);
    }

    private static async Task<StrategyHistoryDto> GetHistoryAsync(ServerTestHost host) =>
        (await host.Client.GetFromJsonAsync<StrategyHistoryDto>(
            "/api/v1/strategies?game=F1_25&track=%E5%B7%B4%E6%9E%97%E5%9B%BD%E9%99%85%E8%B5%9B%E9%81%93",
            PitWallJson.Options))!;

    private static async Task<HttpResponseMessage> SendJsonAsync(
        HttpClient client,
        string path,
        object body,
        string csrf,
        string origin)
    {
        using var request = HttpTestExtensions.CreateJsonRequest(HttpMethod.Post, path, body, csrf, origin);
        return await client.SendAsync(request);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonSerializer.Deserialize<T>(body, PitWallJson.Options)!;
    }

    private sealed class QueueChatClient : IAiChatClient
    {
        private readonly Queue<string> _responses;

        public QueueChatClient(params string[] responses) => _responses = new Queue<string>(responses);

        public int Calls { get; private set; }

        public void Add(params string[] responses)
        {
            foreach (var response in responses)
            {
                _responses.Enqueue(response);
            }
        }

        public Task<string> CompleteAsync(
            AiModelConfig config,
            string? apiKey,
            IReadOnlyList<AiMessage> messages,
            CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_responses.Dequeue());
        }
    }

    private sealed class MutableClock : IDataClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    }
}
