using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S4HistoryApiTests
{
    [Fact]
    public async Task History_lists_newest_first_detail_returns_committed_laps_events_and_corruption_is_explicit()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var store = new SessionStore(new DataDirectoryLayout(host.DataRoot), new AtomicFileWriter());
        var olderStart = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
        var older = store.Create(Request(1, olderStart, weather: 0), olderStart);
        older.CommitLap(Lap(older.Manifest.Id, 1, olderStart.AddSeconds(90)), olderStart.AddSeconds(90));
        older.CommitEvent("LapCompleted", "{\"lap\":1}", olderStart.AddSeconds(90), false, olderStart.AddSeconds(90));
        older.Close(StoredSessionStatus.StoppedIncomplete, olderStart.AddSeconds(100), "用户停止接收");
        var newer = store.Create(Request(2, olderStart.AddMinutes(10), weather: 3), olderStart.AddMinutes(10));
        newer.Close(StoredSessionStatus.Ended, olderStart.AddMinutes(20), null);

        var list = await host.Client.GetFromJsonAsync<SessionHistoryListDto>("/api/v1/history", PitWallJson.Options);
        Assert.Equal(2, list!.Sessions.Count);
        Assert.Equal(newer.Manifest.Id, list.Sessions[0].Id);
        Assert.Equal("Ended", list.Sessions[0].Status);
        Assert.True(list.Sessions[0].Complete);
        Assert.Equal(older.Manifest.Id, list.Sessions[1].Id);
        Assert.Equal("StoppedIncomplete", list.Sessions[1].Status);
        Assert.False(list.Sessions[1].Complete);
        Assert.Equal("用户停止接收", list.Sessions[1].IncompleteReason);
        Assert.Equal(1, list.Sessions[1].CommittedLapCount);
        Assert.Equal((byte)3, list.Sessions[0].WeatherCode);
        Assert.Empty(list.Diagnostics);

        var detailResponse = await host.Client.GetAsync($"/api/v1/history/{older.Manifest.Id}");
        var detail = await detailResponse.Content.ReadFromJsonAsync<SessionHistoryDetailDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        Assert.Single(detail!.Laps);
        Assert.Equal(91_234U, detail.Laps[0].LapTimeMs);
        Assert.Equal(1, detail.Laps[0].LapNumber);
        Assert.Contains(detail.Events, item => item.Type == "LapCompleted");
        Assert.NotNull(detail.Session.IncompleteReason);

        var missing = await host.Client.GetAsync("/api/v1/history/not-a-session");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var lapPath = Path.Combine(store.FindSessionDirectory(older.Manifest.Id)!, "laps", "0001.json");
        File.WriteAllText(lapPath, "{ corrupt");
        var corrupt = await host.Client.GetAsync($"/api/v1/history/{older.Manifest.Id}");
        Assert.Equal(HttpStatusCode.Conflict, corrupt.StatusCode);
        Assert.Equal("SESSION_CORRUPT", (await HttpTestExtensions.ReadErrorAsync(corrupt)).Code);
        Assert.Equal("{ corrupt", File.ReadAllText(lapPath));
    }

    private static SessionCreateRequest Request(ulong uid, DateTimeOffset startedAt, byte weather) =>
        new(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", startedAt, uid, false, weather);

    private static LapRecord Lap(string sessionId, int lapNumber, DateTimeOffset completedAt) =>
        new()
        {
            Id = Guid.CreateVersion7().ToString("N"),
            SessionId = sessionId,
            LapNumber = lapNumber,
            LapTimeMs = 91_234,
            Valid = true,
            CompletedAt = completedAt,
        };
}

