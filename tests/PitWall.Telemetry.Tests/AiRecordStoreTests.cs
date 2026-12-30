using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Telemetry.Tests;

public sealed class AiRecordStoreTests
{
    [Fact]
    public void Conversation_store_appends_turns_and_decisions_under_month_and_isolates_corrupt_files()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var store = new AiConversationStore(layout, new JsonFileStore(new AtomicFileWriter()));
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var turn = new AiConversationTurnDto(
            0,
            now,
            "第一个问题",
            "备战",
            "回答一",
            ["f1"],
            "model-x",
            false,
            "Available",
            null,
            null,
            null,
            null);

        var first = store.AddTurn("conv-store-0001", now, "第一个问题", turn);
        Assert.Equal(1, Assert.Single(first.Turns).Sequence);
        Assert.Equal("第一个问题", first.Title);
        var second = store.AddTurn(
            "conv-store-0001",
            now.AddMinutes(1),
            "第二个问题",
            turn with { At = now.AddMinutes(1), Question = "第二个问题", Answer = "回答二", UsedFallback = true });
        Assert.Equal(2, second.Turns[^1].Sequence);
        Assert.Equal("回答二", second.Turns[^1].Answer);
        Assert.True(second.Turns[^1].UsedFallback);

        var decided = store.AddDecision("conv-store-0001", now.AddMinutes(2), "proposal-00000001", "Ignored", null, null, "用户忽略。");
        var decision = Assert.Single(decided!.Decisions);
        Assert.Equal(1, decision.Sequence);
        Assert.Equal("Ignored", decision.Decision);

        var path = Path.Combine(layout.ConversationsDirectory, "2026-12", "conv-store-0001.json");
        Assert.True(File.Exists(path));
        Assert.Contains("\"usedFallback\": true", File.ReadAllText(path), StringComparison.Ordinal);
        var reloaded = new AiConversationStore(layout, new JsonFileStore(new AtomicFileWriter())).Get("conv-store-0001");
        Assert.NotNull(reloaded);
        Assert.Equal(2, reloaded!.Turns.Count);
        Assert.Single(reloaded.Decisions);

        Assert.Null(store.Get("../settings"));
        Assert.Throws<ArgumentException>(() =>
            store.AddTurn("../evil", now, "问题", turn with { Question = "问题" }));
        Assert.Null(store.AddDecision("conv-missing-0001", now, "proposal-00000001", "Ignored", null, null, null));

        var created = store.AddTurn("conv-store-0002", now, "新对话问题", turn with { Question = "新对话问题" });
        Assert.Single(created.Turns);
        Assert.Equal("新对话问题", created.Title);
        var adoptedDecision = store.AddDecision(
            "conv-store-0001",
            now.AddMinutes(3),
            "proposal-00000001",
            "Adopted",
            "version-2",
            2,
            "已采用。")!.Decisions[^1];
        Assert.Equal("Adopted", adoptedDecision.Decision);
        Assert.Equal("version-2", adoptedDecision.AdoptedVersionId);
        Assert.Equal(2, adoptedDecision.AdoptedVersionNumber);

        Directory.CreateDirectory(Path.Combine(layout.ConversationsDirectory, "2027-01"));
        File.WriteAllText(
            Path.Combine(layout.ConversationsDirectory, "2027-01", "conv-corrupt-0001.json"),
            "{ not json");
        var list = store.List(out var diagnostics);
        Assert.Equal(2, list.Count);
        Assert.Single(diagnostics);
        Assert.Contains(list, item => item.Id == "conv-store-0001" && item.TurnCount == 2 && item.DecisionCount == 2);
    }

    [Fact]
    public void Proposal_store_roundtrips_rejects_empty_adjustments_and_isolates_corrupt_files()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var store = new ProposalStore(layout, new JsonFileStore(new AtomicFileWriter()));
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var record = new StrategyProposalRecord(
            1,
            "proposal-00000001",
            "strategy-0001",
            "base-version-0001",
            1,
            GameTitle.F1_25,
            "巴林国际赛道",
            "conv-store-0001",
            now,
            now.AddMinutes(30),
            ProposalStatus.Pending,
            new StrategyTrialAdjustmentsDto(LapDeltaSeconds: 0.2m),
            Request(),
            "把圈速提高 0.2 秒。",
            ["strategy.base"],
            "model-x",
            null,
            ["限制"],
            null,
            null,
            null,
            null);

        store.Save(record);
        var loaded = store.Get(record.Id);
        Assert.NotNull(loaded);
        Assert.Equal(record.Id, loaded!.Id);
        Assert.Equal(ProposalStatus.Pending, loaded.Status);
        Assert.Equal(0.2m, loaded.Adjustments.LapDeltaSeconds);
        Assert.Equal("strategy-0001", loaded.BaseRequest.StrategyId);
        Assert.Equal(ProposalStatus.Pending, Assert.Single(store.List(out var noDiagnostics)).Status);
        Assert.Empty(noDiagnostics);

        var path = Path.Combine(layout.ConversationsDirectory, "提案", $"{record.Id}.json");
        Assert.True(File.Exists(path));
        Assert.Throws<CorruptDocumentException>(() =>
            store.Save(record with { Adjustments = new StrategyTrialAdjustmentsDto() }));
        Assert.Null(store.Get("../proposal"));

        File.WriteAllText(
            Path.Combine(layout.ConversationsDirectory, "提案", "proposal-corrupt-1.json"),
            "{ not json");
        var all = store.List(out var diagnostics);
        Assert.Single(all);
        Assert.Equal(record.Id, all[0].Id);
        Assert.Single(diagnostics);
    }

    private static GenerateStrategyRequest Request() =>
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
            90m,
            22m,
            1.8m,
            null,
            null,
            null,
            false,
            "strategy-0001");
}
