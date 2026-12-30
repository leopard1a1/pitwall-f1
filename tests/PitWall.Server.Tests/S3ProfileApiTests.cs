using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S3ProfileApiTests
{
    [Fact]
    public async Task Profile_uses_only_real_valid_filtered_laps_and_clear_preserves_history_and_preferences()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var empty = await GetProfileAsync(host, "all");
        Assert.Equal(0, empty.ValidLapCount);
        Assert.Equal("样本不足", empty.OverallBand);
        Assert.Equal("InsufficientSamples",
            empty.Dimensions.Single(item => item.Dimension == "LapTimeConsistency").Status);

        var store = NewStore(host);
        CreateLaps(store, uid: 1, weather: 0, laps: 6, simulated: false, completedAt: DateTimeOffset.UtcNow.AddMinutes(-30));
        CreateLaps(store, uid: 2, weather: 1, laps: 6, simulated: false, completedAt: DateTimeOffset.UtcNow.AddMinutes(-29));
        CreateLaps(store, uid: 3, weather: 3, laps: 6, simulated: false, completedAt: DateTimeOffset.UtcNow.AddMinutes(-28));
        CreateLaps(store, uid: 4, weather: 0, laps: 12, simulated: true, completedAt: DateTimeOffset.UtcNow.AddMinutes(-27));

        var all = await GetProfileAsync(host, "all");
        var dry = await GetProfileAsync(host, "dry");
        var wet = await GetProfileAsync(host, "wet");
        Assert.Equal(18, all.ValidLapCount);
        Assert.Equal(3, all.SessionCount);
        Assert.Equal(12, dry.ValidLapCount);
        Assert.Equal(6, wet.ValidLapCount);
        Assert.Equal(2, dry.SessionCount);
        Assert.Equal(1, wet.SessionCount);
        var consistency = all.Dimensions.Single(item => item.Dimension == "LapTimeConsistency");
        Assert.Equal("Available", consistency.Status);
        Assert.NotEmpty(consistency.Basis);
        Assert.NotEmpty(consistency.Limitations);
        Assert.Equal("UnsupportedByGameData",
            all.Dimensions.Single(item => item.Dimension == "Aggression").Status);

        var initialPreference = await host.Client.GetFromJsonAsync<DriverPreferenceDto>(
            "/api/v1/profile/preferences?game=F1_25", PitWallJson.Options);
        Assert.Equal(0, initialPreference!.Revision);
        Assert.Equal("Balanced", initialPreference.RiskAppetite);
        using var preferenceRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/profile/preferences",
            new UpdateDriverPreferenceRequest(GameTitle.F1_25, 0, "Aggressive", "Tyres"),
            bootstrap.CsrfToken,
            origin);
        var preferenceResponse = await host.Client.SendAsync(preferenceRequest);
        var preference = await preferenceResponse.Content.ReadFromJsonAsync<DriverPreferenceDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, preferenceResponse.StatusCode);
        Assert.Equal(1, preference!.Revision);
        using var conflictRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/profile/preferences",
            new UpdateDriverPreferenceRequest(GameTitle.F1_25, 0, "Conservative", "Fuel"),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, (await host.Client.SendAsync(conflictRequest)).StatusCode);

        using var unconfirmed = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/profile/clear",
            new ClearDriverProfileRequest(GameTitle.F1_25, false),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.SendAsync(unconfirmed)).StatusCode);
        using var clear = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/profile/clear",
            new ClearDriverProfileRequest(GameTitle.F1_25, true),
            bootstrap.CsrfToken,
            origin);
        var clearResponse = await host.Client.SendAsync(clear);
        var cleared = await clearResponse.Content.ReadFromJsonAsync<DriverProfileDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, clearResponse.StatusCode);
        Assert.Equal(0, cleared!.ValidLapCount);
        Assert.NotNull(cleared.ClearedAt);
        var historyAfterClear = NewStore(host).List(out _);
        Assert.Equal(4, historyAfterClear.Count);
        var remainingPreference = await host.Client.GetFromJsonAsync<DriverPreferenceDto>(
            "/api/v1/profile/preferences?game=F1_25", PitWallJson.Options);
        Assert.Equal("Aggressive", remainingPreference!.RiskAppetite);
        Assert.Equal(1, remainingPreference.Revision);

        CreateLaps(store, uid: 5, weather: 0, laps: 6, simulated: false, completedAt: DateTimeOffset.UtcNow.AddSeconds(1));
        CreateLaps(store, uid: 6, weather: 0, laps: 6, simulated: false, completedAt: DateTimeOffset.UtcNow.AddSeconds(2));
        var rebuilt = await GetProfileAsync(host, "all");
        Assert.Equal(12, rebuilt.ValidLapCount);
        Assert.Equal(2, rebuilt.SessionCount);
    }

    [Fact]
    public async Task Remote_can_view_profile_and_update_preferences_but_cannot_clear_profile()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        using var remote = host.CreateRemoteClient();
        var bootstrap = await host.GetBootstrapAsync(remote);
        var origin = host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority);

        var profileResponse = await remote.GetAsync("/api/v1/profile?game=F1_25&wet=all");
        Assert.Equal(HttpStatusCode.OK, profileResponse.StatusCode);

        using var preference = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/profile/preferences",
            new UpdateDriverPreferenceRequest(GameTitle.F1_25, 0, "Conservative", "Fuel"),
            bootstrap.CsrfToken,
            origin);
        var preferenceResponse = await remote.SendAsync(preference);
        Assert.Equal(HttpStatusCode.OK, preferenceResponse.StatusCode);

        using var clear = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/profile/clear",
            new ClearDriverProfileRequest(GameTitle.F1_25, true),
            bootstrap.CsrfToken,
            origin);
        var clearResponse = await remote.SendAsync(clear);
        Assert.Equal(HttpStatusCode.Forbidden, clearResponse.StatusCode);
        Assert.Equal("HOST_ONLY", (await HttpTestExtensions.ReadErrorAsync(clearResponse)).Code);
        var profile = await remote.GetFromJsonAsync<DriverProfileDto>("/api/v1/profile?game=F1_25&wet=all", PitWallJson.Options);
        Assert.Null(profile!.ClearedAt);
    }

    private static async Task<DriverProfileDto> GetProfileAsync(ServerTestHost host, string wet) =>
        (await host.Client.GetFromJsonAsync<DriverProfileDto>($"/api/v1/profile?game=F1_25&wet={wet}", PitWallJson.Options))!;

    private static SessionStore NewStore(ServerTestHost host)
    {
        var writer = new AtomicFileWriter();
        return new SessionStore(new DataDirectoryLayout(host.DataRoot), writer);
    }

    private static void CreateLaps(SessionStore store, ulong uid, byte weather, int laps, bool simulated, DateTimeOffset completedAt)
    {
        var writer = store.Create(
            new SessionCreateRequest(
                GameTitle.F1_25,
                "巴林国际赛道",
                "正赛",
                "25%",
                completedAt.AddMinutes(-20),
                uid,
                simulated,
                weather),
            completedAt);
        for (var lapNumber = 1; lapNumber <= laps; lapNumber++)
        {
            writer.CommitLap(
                new LapRecord
                {
                    Id = Guid.CreateVersion7().ToString("N"),
                    SessionId = writer.Manifest.Id,
                    LapNumber = lapNumber,
                    LapTimeMs = (uint)(90_000 + lapNumber * 120 + (lapNumber % 2 == 0 ? 300 : 0)),
                    Valid = true,
                    CompletedAt = completedAt.AddSeconds(lapNumber),
                    Simulated = simulated,
                },
                completedAt.AddSeconds(lapNumber));
        }
    }
}

