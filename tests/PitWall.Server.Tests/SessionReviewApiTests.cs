using System.Net;
using System.Net.Http.Json;
using PitWall.Ai;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class SessionReviewApiTests
{
    [Fact]
    public async Task History_summary_falls_back_to_builtin_facts_without_ai_and_persists_in_session()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var store = new SessionStore(new DataDirectoryLayout(host.DataRoot), new AtomicFileWriter());
        var start = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
        var writer = store.Create(
            new SessionCreateRequest(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", start, 7, false, 1),
            start);
        var sessionId = writer.Manifest.Id;
        writer.CommitLap(
            new LapRecord
            {
                Id = Guid.CreateVersion7().ToString("N"),
                SessionId = sessionId,
                LapNumber = 1,
                LapTimeMs = 91_234,
                Valid = true,
                CompletedAt = start.AddSeconds(91),
            },
            start.AddSeconds(91));
        writer.CommitEvent(
            "PlayerPitEntry",
            "{\"lap\":1,\"pitStops\":1,\"from\":0,\"to\":1}",
            start.AddSeconds(92),
            false,
            start.AddSeconds(92));
        writer.Close(StoredSessionStatus.Ended, start.AddSeconds(100), null);

        var response = await PostSummaryAsync(host, bootstrap, origin, sessionId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await response.Content.ReadFromJsonAsync<SessionReviewSummaryDto>(PitWallJson.Options);
        Assert.NotNull(summary);
        Assert.True(summary!.UsedFallback);
        Assert.Equal("Unconfigured", summary.State);
        Assert.StartsWith("内置规则摘要（非 AI）：", summary.Answer, StringComparison.Ordinal);
        Assert.Contains("laps:summary", summary.EvidenceIds);
        Assert.Contains("events:pits", summary.EvidenceIds);
        Assert.Contains(
            summary.Evidence,
            item => item.Id == "laps:summary" && item.Text.Contains("最快有效圈", StringComparison.Ordinal));
        Assert.Contains(
            summary.Evidence,
            item => item.Id == "events:pits" && item.Text.Contains("第 1 圈", StringComparison.Ordinal));
        Assert.NotEmpty(summary.Limitations);
        Assert.Equal("内置算法继续工作；未连接工程师 AI。", summary.Error);
        var summaryPath = Path.Combine(
            store.FindSessionDirectory(sessionId)!,
            "snapshots",
            "review.v1.json");
        Assert.True(File.Exists(summaryPath));

        var detail = await host.Client.GetFromJsonAsync<SessionHistoryDetailDto>(
            $"/api/v1/history/{sessionId}",
            PitWallJson.Options);
        Assert.Equal(summary.Answer, detail!.ReviewSummary!.Answer);
        Assert.Equal(summary.GeneratedAt, detail.ReviewSummary.GeneratedAt);
        Assert.Single(detail.Laps);
    }

    [Fact]
    public async Task History_summary_uses_configured_ai_with_verified_evidence_and_persists()
    {
        var fake = new QueueChatClient(
            "{\"answer\":\"AI 赛后总结：本场已记录一个有效圈，且记录到玩家进入维修区。\",\"evidenceIds\":[\"session:status\",\"laps:summary\",\"events:pits\"]}");
        await using var host = await ServerTestHost.StartAsync(
            configure: services => services.AddSingleton<IAiChatClient>(fake));
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        using (var configRequest = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Put,
                   "/api/v1/host/ai/config",
                   new UpdateAiConfigRequest(0, "Local", "http://127.0.0.1:9/v1", "fake-model", 10, null, false),
                   bootstrap.CsrfToken,
                   origin))
        {
            var configResponse = await host.Client.SendAsync(configRequest);
            Assert.True(
                configResponse.IsSuccessStatusCode,
                await configResponse.Content.ReadAsStringAsync());
        }

        var store = new SessionStore(new DataDirectoryLayout(host.DataRoot), new AtomicFileWriter());
        var start = new DateTimeOffset(2026, 12, 29, 11, 0, 0, TimeSpan.Zero);
        var writer = store.Create(
            new SessionCreateRequest(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", start, 8, false, 1),
            start);
        var sessionId = writer.Manifest.Id;
        writer.CommitLap(
            new LapRecord
            {
                Id = Guid.CreateVersion7().ToString("N"),
                SessionId = sessionId,
                LapNumber = 1,
                LapTimeMs = 90_500,
                Valid = true,
                CompletedAt = start.AddSeconds(91),
            },
            start.AddSeconds(91));
        writer.CommitEvent(
            "PlayerPitEntry",
            "{\"lap\":1,\"pitStops\":1,\"from\":0,\"to\":1}",
            start.AddSeconds(92),
            false,
            start.AddSeconds(92));
        writer.Close(StoredSessionStatus.Ended, start.AddMinutes(2), null);

        var response = await PostSummaryAsync(host, bootstrap, origin, sessionId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await response.Content.ReadFromJsonAsync<SessionReviewSummaryDto>(PitWallJson.Options);
        Assert.NotNull(summary);
        Assert.False(summary!.UsedFallback);
        Assert.Equal("Available", summary.State);
        Assert.Equal("fake-model", summary.Model);
        Assert.StartsWith("AI 赛后总结：", summary.Answer, StringComparison.Ordinal);
        Assert.Equal(
            ["session:status", "laps:summary", "events:pits"],
            summary.EvidenceIds);
        Assert.Equal(summary.EvidenceIds.Count, summary.Evidence.Count);
        Assert.Equal(1, fake.Calls);

        var detail = await host.Client.GetFromJsonAsync<SessionHistoryDetailDto>(
            $"/api/v1/history/{sessionId}",
            PitWallJson.Options);
        Assert.False(detail!.ReviewSummary!.UsedFallback);
        Assert.Equal("fake-model", detail.ReviewSummary.Model);
        Assert.Equal(summary.Answer, detail.ReviewSummary.Answer);
    }

    private static async Task<HttpResponseMessage> PostSummaryAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string sessionId)
    {
        using var request = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            $"/api/v1/history/{sessionId}/ai-summary",
            new { },
            bootstrap.CsrfToken,
            origin);
        return await host.Client.SendAsync(request);
    }

    private sealed class QueueChatClient(params string[] responses) : IAiChatClient
    {
        private readonly Queue<string> _responses = new(responses);

        public int Calls { get; private set; }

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
}
