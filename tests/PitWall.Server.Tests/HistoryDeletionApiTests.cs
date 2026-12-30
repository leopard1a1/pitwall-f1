using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class HistoryDeletionApiTests
{
    private const string Track = "巴林国际赛道";
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Delete_requires_confirmation_host_csrf_and_rejects_active_session()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var sessions = host.Services.GetRequiredService<SessionStore>();
        var kept = sessions.Create(Request(uid: 1, "25%"), Start);
        kept.CommitLap(Lap(kept.Manifest.Id, 1), Start.AddSeconds(10));
        kept.Close(StoredSessionStatus.StoppedIncomplete, Start.AddSeconds(20), "测试停止");
        var active = sessions.Create(Request(uid: 2, "25%"), Start.AddSeconds(30));
        var keptDirectory = kept.DirectoryPath;
        var activeDirectory = active.DirectoryPath;

        using (var activeAttempt = RequestWithBody(host, bootstrap, origin, active.Manifest.Id, confirmed: true))
        {
            var response = await host.Client.SendAsync(activeAttempt);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var error = await HttpTestExtensions.ReadErrorAsync(response);
            Assert.Equal("SESSION_ACTIVE", error.Code);
            Assert.True(Directory.Exists(activeDirectory));
        }

        using (var unconfirmed = RequestWithBody(host, bootstrap, origin, kept.Manifest.Id, confirmed: false))
        {
            var response = await host.Client.SendAsync(unconfirmed);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("DELETE_CONFIRMATION_REQUIRED", (await HttpTestExtensions.ReadErrorAsync(response)).Code);
            Assert.True(Directory.Exists(keptDirectory));
        }

        using (var noCsrf = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Delete,
                   $"/api/v1/history/{kept.Manifest.Id}",
                   new DeleteHistorySessionRequest(true),
                   null,
                   origin))
        {
            var response = await host.Client.SendAsync(noCsrf);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("CSRF_REJECTED", (await HttpTestExtensions.ReadErrorAsync(response)).Code);
            Assert.True(Directory.Exists(keptDirectory));
        }

        using var remoteClient = host.CreateRemoteClient();
        var remoteBootstrap = await host.GetBootstrapAsync(remoteClient);
        using (var remoteDelete = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Delete,
                   $"/api/v1/history/{kept.Manifest.Id}",
                   new DeleteHistorySessionRequest(true),
                   remoteBootstrap.CsrfToken,
                   host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority)))
        {
            var response = await remoteClient.SendAsync(remoteDelete);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("HOST_ONLY", (await HttpTestExtensions.ReadErrorAsync(response)).Code);
            Assert.True(Directory.Exists(keptDirectory));
        }

        var historyResponse = await host.Client.GetAsync("/api/v1/history");
        var history = await historyResponse.Content.ReadFromJsonAsync<SessionHistoryListDto>(PitWallJson.Options);
        Assert.Equal(2, history!.Sessions.Count);
        Assert.Contains(history.Sessions, item => item.Id == kept.Manifest.Id);

        using var unknown = RequestWithBody(host, bootstrap, origin, "does-not-exist", confirmed: true);
        var unknownResponse = await host.Client.SendAsync(unknown);
        Assert.Equal(HttpStatusCode.NotFound, unknownResponse.StatusCode);
        Assert.Equal("SESSION_NOT_FOUND", (await HttpTestExtensions.ReadErrorAsync(unknownResponse)).Code);
    }

    [Fact]
    public async Task Deleting_incomplete_session_removes_only_that_directory_updates_profile_and_writes_audit()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var sessions = host.Services.GetRequiredService<SessionStore>();
        var racePlans = host.Services.GetRequiredService<RacePlanStore>();
        var removed = sessions.Create(Request(uid: 11, "50%"), Start);
        removed.CommitLap(Lap(removed.Manifest.Id, 1), Start.AddSeconds(90));
        removed.CommitLap(Lap(removed.Manifest.Id, 2), Start.AddSeconds(180));
        removed.CommitEvent("LAP", "第 2 圈", Start.AddSeconds(180), simulated: false, Start.AddSeconds(180));
        removed.Close(StoredSessionStatus.StoppedIncomplete, Start.AddSeconds(190), "测试停止");
        var kept = sessions.Create(Request(uid: 12, "25%"), Start.AddSeconds(200));
        kept.CommitLap(Lap(kept.Manifest.Id, 1), Start.AddSeconds(290));
        kept.Close(StoredSessionStatus.Ended, Start.AddSeconds(300), null);
        var removedDirectory = removed.DirectoryPath;
        var keptDirectory = kept.DirectoryPath;
        var removedRacePlanDirectory = racePlans.SessionDirectory(removed.Manifest.Id);
        Directory.CreateDirectory(removedRacePlanDirectory);
        await File.WriteAllTextAsync(Path.Combine(removedRacePlanDirectory, "v0001.json"), "{\"versionNumber\":1}");
        await File.WriteAllTextAsync(Path.Combine(removedRacePlanDirectory, "v0002.json"), "{\"versionNumber\":2}");
        var keptRacePlanDirectory = racePlans.SessionDirectory(kept.Manifest.Id);
        Directory.CreateDirectory(keptRacePlanDirectory);
        var keptRacePlanPath = Path.Combine(keptRacePlanDirectory, "v0001.json");
        await File.WriteAllTextAsync(keptRacePlanPath, "{\"versionNumber\":1}");
        var keptManifestPath = Path.Combine(keptDirectory, "manifest.json");
        var keptManifestBefore = await File.ReadAllBytesAsync(keptManifestPath);
        var settingsPath = Path.Combine(host.DataRoot, "设置", "settings.json");
        var settingsBefore = await File.ReadAllBytesAsync(settingsPath);

        var before = await GetProfileAsync(host);
        Assert.Equal(2, before.SessionCount);
        Assert.Equal(3, before.ValidLapCount);

        using (var delete = RequestWithBody(host, bootstrap, origin, removed.Manifest.Id, confirmed: true))
        {
            var response = await host.Client.SendAsync(delete);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var deleted = await response.Content.ReadFromJsonAsync<SessionDeletedDto>(PitWallJson.Options);
            Assert.NotNull(deleted);
            Assert.Equal(removed.Manifest.Id, deleted!.SessionId);
            Assert.Equal(GameTitle.F1_25, deleted.Game);
            Assert.Equal(Track, deleted.TrackName);
            Assert.Equal("StoppedIncomplete", deleted.Status);
            Assert.Equal(2, deleted.LapsRemoved);
            Assert.Equal(1, deleted.EventsRemoved);
            Assert.True(deleted.RateRecomputed);
            Assert.Contains("扫描", deleted.RateSummary, StringComparison.Ordinal);
            Assert.Equal(2, deleted.RacePlanVersionsRemoved);
            Assert.Contains("已清理 2 个实时计划版本", deleted.RateSummary, StringComparison.Ordinal);
            Assert.EndsWith("history-deletions.jsonl", deleted.AuditLog, StringComparison.Ordinal);
        }

        Assert.False(Directory.Exists(removedDirectory));
        Assert.False(Directory.Exists(removedRacePlanDirectory));
        Assert.True(Directory.Exists(keptDirectory));
        Assert.True(Directory.Exists(keptRacePlanDirectory));
        Assert.Equal("{\"versionNumber\":1}", await File.ReadAllTextAsync(keptRacePlanPath));
        Assert.Equal(keptManifestBefore, await File.ReadAllBytesAsync(keptManifestPath));
        Assert.Equal(settingsBefore, await File.ReadAllBytesAsync(settingsPath));
        var after = await GetProfileAsync(host);
        Assert.Equal(1, after.SessionCount);
        Assert.Equal(1, after.ValidLapCount);

        var history = await host.Client.GetFromJsonAsync<SessionHistoryListDto>("/api/v1/history", PitWallJson.Options);
        Assert.Single(history!.Sessions);
        Assert.Equal(kept.Manifest.Id, history.Sessions[0].Id);
        var keptDetail = await host.Client.GetAsync($"/api/v1/history/{kept.Manifest.Id}");
        Assert.Equal(HttpStatusCode.OK, keptDetail.StatusCode);

        var audit = host.Services.GetRequiredService<SessionDeletionAuditLog>().ReadAll();
        var entry = Assert.Single(audit);
        Assert.Equal("F1_25", entry.Game);
        Assert.Equal(Track, entry.TrackName);
        Assert.Equal(removed.Manifest.Id, entry.SessionId);
        Assert.Equal("StoppedIncomplete", entry.Status);
        Assert.False(entry.Simulated);
        Assert.Equal(2, entry.LapsRemoved);
        Assert.Equal(1, entry.EventsRemoved);
        Assert.Equal(0, entry.SegmentsRemoved);

        using var repeat = RequestWithBody(host, bootstrap, origin, removed.Manifest.Id, confirmed: true);
        var repeatResponse = await host.Client.SendAsync(repeat);
        Assert.Equal(HttpStatusCode.NotFound, repeatResponse.StatusCode);
        Assert.Equal("SESSION_NOT_FOUND", (await HttpTestExtensions.ReadErrorAsync(repeatResponse)).Code);
        Assert.Single(host.Services.GetRequiredService<SessionDeletionAuditLog>().ReadAll());

        using var deleteLast = RequestWithBody(host, bootstrap, origin, kept.Manifest.Id, confirmed: true);
        var lastResponse = await host.Client.SendAsync(deleteLast);
        Assert.Equal(HttpStatusCode.OK, lastResponse.StatusCode);
        var lastDeleted = await lastResponse.Content.ReadFromJsonAsync<SessionDeletedDto>(PitWallJson.Options);
        Assert.Equal(1, lastDeleted!.RacePlanVersionsRemoved);
        Assert.False(Directory.Exists(keptRacePlanDirectory));
        var empty = await host.Client.GetFromJsonAsync<SessionHistoryListDto>("/api/v1/history", PitWallJson.Options);
        Assert.Empty(empty!.Sessions);
        Assert.Equal(2, host.Services.GetRequiredService<SessionDeletionAuditLog>().ReadAll().Count);
    }

    private static async Task<DriverProfileDto> GetProfileAsync(ServerTestHost host)
    {
        var response = await host.Client.GetAsync("/api/v1/profile?game=F1_25&wet=all");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync();
        return System.Text.Json.JsonSerializer.Deserialize<DriverProfileDto>(body, PitWallJson.Options)!;
    }

    private static HttpRequestMessage RequestWithBody(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string sessionId,
        bool confirmed) =>
        HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Delete,
            $"/api/v1/history/{sessionId}",
            new DeleteHistorySessionRequest(confirmed),
            bootstrap.CsrfToken,
            origin);

    private static SessionCreateRequest Request(ulong uid, string raceLength) =>
        new(GameTitle.F1_25, Track, "正赛", raceLength, Start, uid, Simulated: false, WeatherCode: 0);

    private static LapRecord Lap(string sessionId, int lapNumber) =>
        new()
        {
            Id = Guid.CreateVersion7().ToString("N"),
            SessionId = sessionId,
            LapNumber = lapNumber,
            LapTimeMs = 91_000,
            Valid = true,
            ActualTyreCompound = 17,
            TyresAgeLaps = (byte)lapNumber,
            FuelRemainingKg = 20f,
            CompletedAt = Start.AddSeconds(lapNumber * 90),
        };
}
