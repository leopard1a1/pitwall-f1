using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S4RateLearningApiTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 19, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task Recompute_learns_auto_rate_manual_lock_wins_and_clear_returns_to_auto()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var sessionStore = new SessionStore(new DataDirectoryLayout(host.DataRoot), new AtomicFileWriter());
        SeedSession(host, sessionStore, 1, simulated: false, StoredSessionStatus.Ended, Start);
        SeedSession(host, sessionStore, 2, simulated: true, StoredSessionStatus.Ended, Start.AddHours(1));
        SeedSession(host, sessionStore, 3, simulated: false, StoredSessionStatus.StoppedIncomplete, Start.AddHours(2));

        var recomputed = await PostAsync<RecomputeRatesResultDto>(
            host.Client,
            "/api/v1/host/rates/recompute",
            new RecomputeRatesRequest(GameTitle.F1_25, "巴林国际赛道"),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(3, recomputed.SessionsScanned);
        Assert.Equal(1, recomputed.SessionsEligible);
        var overall = recomputed.Learned.Single(item => item.Compound is null && !item.IsWet);
        Assert.True(overall.Reliable);
        Assert.Equal(0.046m, overall.SecondsPerLap);
        Assert.Equal(0.04m, overall.Low);
        Assert.Equal(0.05m, overall.High);
        Assert.Equal(3, overall.SampleStints);
        Assert.Equal(13, overall.SampleLaps);
        Assert.Equal("stint-ols-v1", overall.MethodVersion);
        Assert.Contains(recomputed.Diagnostics, item => item.Contains("模拟/回放", StringComparison.Ordinal));
        Assert.Contains(recomputed.Diagnostics, item => item.Contains("未完成", StringComparison.Ordinal));

        var ratesUrl = "/api/v1/rates?game=F1_25&track=" + Uri.EscapeDataString("巴林国际赛道");
        var rates = (await host.Client.GetFromJsonAsync<TrackRatesDto>(ratesUrl, PitWallJson.Options))!;
        Assert.Null(rates.Manual);
        Assert.Empty(rates.Diagnostics);
        Assert.Contains(rates.Automatic, item => item.ScopeKey == overall.ScopeKey && item.Reliable);
        Assert.Contains(rates.Automatic, item => item.Compound == "Medium" && !item.Reliable);

        var automatic = await GenerateAsync(host, bootstrap, origin);
        Assert.True(automatic.DegradationReliable);
        Assert.Equal("自动学习", automatic.DegradationSource);
        Assert.Equal(0.046m, automatic.DegradationSecondsPerLap);
        Assert.Contains("3 个可比 stint、13 个干净绿旗圈", automatic.DegradationReason, StringComparison.Ordinal);

        using var remote = host.CreateRemoteClient();
        var remoteBootstrap = await host.GetBootstrapAsync(remote);
        var remoteOrigin = host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority);
        var remoteRates = await remote.GetAsync(ratesUrl);
        Assert.Equal(HttpStatusCode.OK, remoteRates.StatusCode);
        using (var remoteManual = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/rates/manual",
            new UpdateManualRateRequest(GameTitle.F1_25, "巴林国际赛道", 0, 0.08m, 0.06m, 0.10m, true),
            remoteBootstrap.CsrfToken,
            remoteOrigin))
        {
            var response = await remote.SendAsync(remoteManual);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("HOST_ONLY", (await HttpTestExtensions.ReadErrorAsync(response)).Code);
        }

        var locked = await SendJsonAsync<TrackRatesDto>(
            host.Client,
            HttpMethod.Put,
            "/api/v1/host/rates/manual",
            new UpdateManualRateRequest(GameTitle.F1_25, "巴林国际赛道", 0, 0.08m, 0.06m, 0.10m, true),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(1, locked.Revision);
        Assert.True(locked.Manual!.Locked);
        Assert.Equal(0.08m, locked.Manual.SecondsPerLap);
        Assert.Contains(locked.Automatic, item => item.ScopeKey == overall.ScopeKey);

        var manual = await GenerateAsync(host, bootstrap, origin);
        Assert.True(manual.DegradationReliable);
        Assert.Equal("手动倍率", manual.DegradationSource);
        Assert.Equal(0.08m, manual.DegradationSecondsPerLap);
        Assert.Contains("已锁定", manual.DegradationReason, StringComparison.Ordinal);

        var bad = await SendJsonAsyncRaw(
            host.Client,
            HttpMethod.Put,
            "/api/v1/host/rates/manual",
            new UpdateManualRateRequest(GameTitle.F1_25, "巴林国际赛道", 1, 0.9m, 0.8m, 1m, false),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("RATE_INVALID", (await HttpTestExtensions.ReadErrorAsync(bad)).Code);
        var conflict = await SendJsonAsyncRaw(
            host.Client,
            HttpMethod.Put,
            "/api/v1/host/rates/manual",
            new UpdateManualRateRequest(GameTitle.F1_25, "巴林国际赛道", 0, 0.07m, 0.06m, 0.08m, false),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("RATE_CONFLICT", (await HttpTestExtensions.ReadErrorAsync(conflict)).Code);

        var recomputedAgain = await PostAsync<RecomputeRatesResultDto>(
            host.Client,
            "/api/v1/host/rates/recompute",
            new RecomputeRatesRequest(GameTitle.F1_25, "巴林国际赛道"),
            bootstrap.CsrfToken,
            origin);
        Assert.True(recomputedAgain.Learned.Single(item => item.Compound is null).Reliable);
        var afterRecompute = (await host.Client.GetFromJsonAsync<TrackRatesDto>(ratesUrl, PitWallJson.Options))!;
        Assert.Equal(1, afterRecompute.Revision);
        Assert.True(afterRecompute.Manual!.Locked);
        Assert.Equal(0.08m, afterRecompute.Manual.SecondsPerLap);
        var stillManual = await GenerateAsync(host, bootstrap, origin);
        Assert.Equal("手动倍率", stillManual.DegradationSource);
        Assert.Equal(0.08m, stillManual.DegradationSecondsPerLap);

        var cleared = await PostAsync<TrackRatesDto>(
            host.Client,
            "/api/v1/host/rates/manual/clear",
            new ClearManualRateRequest(GameTitle.F1_25, "巴林国际赛道", 1),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(2, cleared.Revision);
        Assert.Null(cleared.Manual);
        Assert.Contains(cleared.Automatic, item => item.ScopeKey == overall.ScopeKey);
        var backToAutomatic = await GenerateAsync(host, bootstrap, origin);
        Assert.Equal("自动学习", backToAutomatic.DegradationSource);
        Assert.Equal(0.046m, backToAutomatic.DegradationSecondsPerLap);
    }

    [Fact]
    public async Task Simulated_and_incomplete_sessions_never_produce_a_reliable_rate()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var sessionStore = new SessionStore(new DataDirectoryLayout(host.DataRoot), new AtomicFileWriter());
        SeedSession(host, sessionStore, 11, simulated: true, StoredSessionStatus.Ended, Start);
        SeedSession(host, sessionStore, 12, simulated: false, StoredSessionStatus.StoppedIncomplete, Start.AddHours(1));

        var recomputed = await PostAsync<RecomputeRatesResultDto>(
            host.Client,
            "/api/v1/host/rates/recompute",
            new RecomputeRatesRequest(GameTitle.F1_25, "巴林国际赛道"),
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(2, recomputed.SessionsScanned);
        Assert.Equal(0, recomputed.SessionsEligible);
        Assert.Empty(recomputed.Learned);

        var rates = (await host.Client.GetFromJsonAsync<TrackRatesDto>(
            "/api/v1/rates?game=F1_25&track=" + Uri.EscapeDataString("巴林国际赛道"),
            PitWallJson.Options))!;
        Assert.Empty(rates.Automatic);
        var strategy = await GenerateAsync(host, bootstrap, origin);
        Assert.False(strategy.DegradationReliable);
        Assert.Null(strategy.DegradationSecondsPerLap);
        Assert.Equal("暂无可靠数据", strategy.DegradationSource);
        Assert.Contains("暂无可靠数据", strategy.DegradationReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Closing_a_real_session_triggers_background_learning_and_strategy_uses_it()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var store = host.Services.GetRequiredService<SessionStore>();
        var start = Start.AddDays(1);
        var session = store.Create(
            new SessionCreateRequest(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", start, 99, false, 0),
            start);
        foreach (var lap in RaceLaps(start, simulated: false))
        {
            session.CommitLap(lap with { SessionId = session.Manifest.Id }, start.AddMinutes(lap.LapNumber));
        }

        session.Close(StoredSessionStatus.Ended, start.AddMinutes(30), null);

        var ratesUrl = "/api/v1/rates?game=F1_25&track=" + Uri.EscapeDataString("巴林国际赛道");
        TrackRatesDto? rates = null;
        for (var attempt = 0; attempt < 60; attempt++)
        {
            rates = await host.Client.GetFromJsonAsync<TrackRatesDto>(ratesUrl, PitWallJson.Options);
            if (rates!.Automatic.Any(item => item.Compound is null && item.Reliable))
            {
                break;
            }

            await Task.Delay(100);
        }

        Assert.NotNull(rates);
        Assert.DoesNotContain(rates!.Diagnostics, item => item.Contains("Unexpected", StringComparison.Ordinal));
        var overall = Assert.Single(rates.Automatic, item => item.Compound is null && item.Reliable);
        Assert.Equal(3, overall.SampleStints);
        Assert.Equal(13, overall.SampleLaps);
        Assert.Equal(0.046m, overall.SecondsPerLap);
        var strategy = await GenerateAsync(host, bootstrap, origin);
        Assert.True(strategy.DegradationReliable);
        Assert.Equal("自动学习", strategy.DegradationSource);
        Assert.Equal(0.046m, strategy.DegradationSecondsPerLap);
    }

    private static async Task<StrategyVersionDto> GenerateAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin)
    {
        var response = await SendJsonAsyncRaw(
            host.Client,
            HttpMethod.Post,
            "/api/v1/strategies/generate",
            Request(),
            bootstrap.CsrfToken,
            origin);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return System.Text.Json.JsonSerializer.Deserialize<StrategyVersionDto>(body, PitWallJson.Options)!;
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
            null);

    private static void SeedSession(
        ServerTestHost host,
        SessionStore store,
        ulong uid,
        bool simulated,
        StoredSessionStatus status,
        DateTimeOffset start)
    {
        var session = store.Create(
            new SessionCreateRequest(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", start, uid, simulated, 0),
            start);
        foreach (var lap in RaceLaps(start, simulated))
        {
            session.CommitLap(lap with { SessionId = session.Manifest.Id }, start.AddMinutes(lap.LapNumber));
        }

        session.Close(status, start.AddMinutes(30), status == StoredSessionStatus.Ended ? null : "测试停止");
    }

    private static IReadOnlyList<LapRecord> RaceLaps(DateTimeOffset start, bool simulated)
    {
        var laps = new List<LapRecord>();
        for (var lap = 1; lap <= 7; lap++)
        {
            var time = lap == 5 ? 120_000U : (uint)(90_000 + lap * 50);
            laps.Add(Lap(start, lap, lap, 17, time, simulated: simulated, valid: lap != 4));
        }

        for (var lap = 8; lap <= 14; lap++)
        {
            laps.Add(Lap(start, lap, lap - 7, 18, (uint)(90_500 + (lap - 7) * 40), simulated: simulated));
        }

        for (var lap = 15; lap <= 20; lap++)
        {
            laps.Add(Lap(start, lap, lap - 14, 17, (uint)(90_000 + (lap - 14) * 50), simulated: simulated));
        }

        return laps;
    }

    private static LapRecord Lap(
        DateTimeOffset start,
        int lapNumber,
        int age,
        byte compound,
        uint timeMs,
        bool simulated,
        bool valid = true) =>
        new()
        {
            Id = Guid.CreateVersion7().ToString("N"),
            SessionId = "pending",
            LapNumber = lapNumber,
            LapTimeMs = timeMs,
            Valid = valid,
            ActualTyreCompound = compound,
            TyresAgeLaps = (byte)age,
            FuelRemainingKg = 50f - lapNumber,
            CompletedAt = start.AddMinutes(lapNumber),
            Simulated = simulated,
        };

    private static async Task<T> PostAsync<T>(
        HttpClient client,
        string path,
        object body,
        string csrf,
        string origin)
    {
        var response = await SendJsonAsyncRaw(client, HttpMethod.Post, path, body, csrf, origin);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
        return System.Text.Json.JsonSerializer.Deserialize<T>(text, PitWallJson.Options)!;
    }

    private static async Task<T> SendJsonAsync<T>(
        HttpClient client,
        HttpMethod method,
        string path,
        object body,
        string csrf,
        string origin)
    {
        var response = await SendJsonAsyncRaw(client, method, path, body, csrf, origin);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
        return System.Text.Json.JsonSerializer.Deserialize<T>(text, PitWallJson.Options)!;
    }

    private static async Task<HttpResponseMessage> SendJsonAsyncRaw(
        HttpClient client,
        HttpMethod method,
        string path,
        object body,
        string csrf,
        string origin)
    {
        using var request = HttpTestExtensions.CreateJsonRequest(method, path, body, csrf, origin);
        return await client.SendAsync(request);
    }
}
