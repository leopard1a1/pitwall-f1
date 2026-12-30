using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using PitWall.Contracts;
using PitWall.Engine;
using PitWall.Server.Telemetry;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class HistorySnapshotApiTests
{
    private const string Track = "巴林国际赛道";

    [Fact]
    public async Task Closed_session_embeds_ready_plan_setup_strategy_and_race_plan_copies_that_ignore_later_garage_changes()
    {
        const ulong uid = 1201;
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var performance = await SavePerformanceAsync(host, bootstrap, origin, 72m);
        var setup = await SaveSetupAsync(host, bootstrap, origin, null, performance);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin, null, performance);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(uid));
        var ready = await PostAsync(
            host,
            bootstrap,
            origin,
            "/api/v1/preparation/ready",
            ReadyRequest(setup.Id, strategy.Id, performance));
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);

        var raceState = await WaitForRacePlanAsync(host);
        var sessionId = raceState.SessionId!;
        await SendAsync(udp, link.Port, UdpFrameFactory.Event(uid, "SEND"));
        var sessions = host.Services.GetRequiredService<SessionStore>();
        SessionManifest? closed = null;
        for (var attempt = 0; attempt < 100 && closed is null; attempt++)
        {
            closed = sessions.List(out _).SingleOrDefault(item => item.Id == sessionId && item.Status == StoredSessionStatus.Ended);
            if (closed is null)
            {
                await Task.Delay(60);
            }
        }

        Assert.NotNull(closed);
        var directory = sessions.FindSessionDirectory(sessionId)!;
        var snapshotPath = Path.Combine(directory, "snapshots", "embedded.v1.json");
        for (var attempt = 0; attempt < 100 && !File.Exists(snapshotPath); attempt++)
        {
            await Task.Delay(50);
        }

        Assert.True(File.Exists(snapshotPath));
        var bytesBefore = await File.ReadAllBytesAsync(snapshotPath);

        var detail = await host.Client.GetFromJsonAsync<SessionHistoryDetailDto>(
            $"/api/v1/history/{sessionId}",
            PitWallJson.Options);
        var snapshot = detail!.Snapshots;
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot!.SchemaVersion);
        Assert.Equal(GameTitle.F1_25, snapshot.Game);
        Assert.Equal(Track, snapshot.TrackName);
        Assert.Equal(sessionId, snapshot.SessionId);
        Assert.NotNull(snapshot.ReadyPlan);
        Assert.Equal(1, snapshot.ReadyPlan!.Revision);
        Assert.Equal(setup.Id, snapshot.ReadyPlan.SetupVersionId);
        Assert.Equal(strategy.Id, snapshot.ReadyPlan.StrategyVersionId);
        Assert.Equal(SamePerformanceState.Disabled, snapshot.ReadyPlan.SamePerformance);
        Assert.Equal("2026", snapshot.ReadyPlan.PerformanceSeason);
        Assert.Equal("测试车队", snapshot.ReadyPlan.PerformanceTeam);
        Assert.Equal(performance.Id, snapshot.ReadyPlan.PerformanceSnapshotId);
        Assert.NotNull(snapshot.Performance);
        Assert.Equal(performance.Id, snapshot.Performance!.Id);
        Assert.Equal(1, snapshot.Performance.VersionNumber);
        Assert.Equal("2026", snapshot.Performance.Season);
        Assert.Equal("测试车队", snapshot.Performance.Team);
        Assert.Equal(80m, snapshot.Performance.Aerodynamics);
        Assert.Equal(70m, snapshot.Performance.Chassis);
        Assert.Equal(60m, snapshot.Performance.PowerUnit);
        Assert.Equal(75m, snapshot.Performance.Reliability);
        Assert.Equal(72m, snapshot.Performance.Overall);
        Assert.NotNull(snapshot.Setup);
        Assert.Equal(setup.Id, snapshot.Setup!.Id);
        Assert.Equal(1, snapshot.Setup.VersionNumber);
        Assert.Equal(setup.SetupId, snapshot.Setup.SetupId);
        Assert.NotNull(snapshot.Strategy);
        Assert.Equal(strategy.Id, snapshot.Strategy!.Id);
        Assert.Equal(1, snapshot.Strategy.VersionNumber);
        Assert.Equal(strategy.StrategyId, snapshot.Strategy.StrategyId);
        Assert.NotEmpty(snapshot.RacePlans);
        Assert.All(snapshot.RacePlans, plan => Assert.Equal(sessionId, plan.SessionId));
        Assert.Equal(1, snapshot.RacePlans[0].BasePreparedPlanRevision);
        Assert.Equal(strategy.Id, snapshot.RacePlans[0].BaseStrategyVersionId);
        Assert.Contains(snapshot.RacePlans, plan => plan.Status == RacePlanStatus.Waiting);
        Assert.NotNull(snapshot.Notes);

        // Later garage changes create new versions in the same chains; the embedded copy must not move.
        var setupV2 = await SaveSetupAsync(host, bootstrap, origin, setup.SetupId, performance);
        var strategyV2 = await SaveStrategyAsync(host, bootstrap, origin, strategy.StrategyId, performance);
        var performanceV2 = await SavePerformanceAsync(host, bootstrap, origin, 74m);
        Assert.Equal(2, setupV2.VersionNumber);
        Assert.Equal(2, strategyV2.VersionNumber);
        Assert.Equal(2, performanceV2.VersionNumber);
        Assert.NotEqual(performance.Id, performanceV2.Id);
        var detailAfter = await host.Client.GetFromJsonAsync<SessionHistoryDetailDto>(
            $"/api/v1/history/{sessionId}",
            PitWallJson.Options);
        var snapshotAfter = detailAfter!.Snapshots;
        Assert.NotNull(snapshotAfter);
        Assert.Equal(setup.Id, snapshotAfter!.Setup!.Id);
        Assert.Equal(strategy.Id, snapshotAfter.Strategy!.Id);
        Assert.Equal(1, snapshotAfter.ReadyPlan!.Revision);
        Assert.Equal(1, snapshotAfter.Setup.VersionNumber);
        Assert.Equal(1, snapshotAfter.Strategy.VersionNumber);
        Assert.Equal(performance.Id, snapshotAfter.Performance!.Id);
        Assert.Equal(1, snapshotAfter.Performance.VersionNumber);
        Assert.Equal(72m, snapshotAfter.Performance.Overall);
        Assert.Equal(snapshot.RacePlans.Count, snapshotAfter.RacePlans.Count);
        Assert.Equal(bytesBefore, await File.ReadAllBytesAsync(snapshotPath));

        // The history review copy remains valid even after the session's source files are removed
        // by another path (simulate a garage-maintenance cleanup of the old version file directly).
        var setupDirectory = host.Services.GetRequiredService<SetupStore>().SetupDirectory(GameTitle.F1_25, Track, setup.SetupId);
        File.Delete(Path.Combine(setupDirectory, "v0001.json"));
        var performanceDirectory = host.Services.GetRequiredService<GarageStore>()
            .PerformanceDirectory(GameTitle.F1_25, "2026", "测试车队");
        File.Delete(Path.Combine(performanceDirectory, "snapshots", "v0001.json"));
        var detailAfterFileRemoval = await host.Client.GetFromJsonAsync<SessionHistoryDetailDto>(
            $"/api/v1/history/{sessionId}",
            PitWallJson.Options);
        Assert.Equal(setup.Id, detailAfterFileRemoval!.Snapshots!.Setup!.Id);
        Assert.Equal(setup.Id, detailAfterFileRemoval.Snapshots!.ReadyPlan!.SetupVersionId);
        Assert.Equal(performance.Id, detailAfterFileRemoval.Snapshots.Performance!.Id);
        Assert.Equal(72m, detailAfterFileRemoval.Snapshots.Performance.Overall);
        await StopTelemetryAsync(host, bootstrap, origin);

        // Stopping the receiver after SEND must not reclassify the completed session or recapture
        // its embedded copy at a later time.
        var manifestAfterStop = sessions.List(out _).Single(item => item.Id == sessionId);
        Assert.Equal(StoredSessionStatus.Ended, manifestAfterStop.Status);
        Assert.Equal(bytesBefore, await File.ReadAllBytesAsync(snapshotPath));
        var statusAfterStop = await host.Client.GetFromJsonAsync<TelemetryStatusDto>(
            "/api/v1/telemetry/status",
            PitWallJson.Options);
        Assert.False(statusAfterStop!.Receiving);
        Assert.True(statusAfterStop.Session!.Complete);
        Assert.False(statusAfterStop.Session.HasActiveSession);
    }

    [Fact]
    public async Task Session_closed_without_a_ready_plan_embeds_notes_instead_of_fabricating_copies()
    {
        const ulong uid = 1202;
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(uid));
        var sessions = host.Services.GetRequiredService<SessionStore>();
        var active = false;
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if (sessions.List(out _).Any(item => item.Status == StoredSessionStatus.Active))
            {
                active = true;
                break;
            }

            await Task.Delay(100);
        }

        Assert.True(active, "The session must be active before the SEND event is delivered.");
        await SendAsync(udp, link.Port, UdpFrameFactory.Event(uid, "SEND"));
        SessionManifest? closed = null;
        for (var attempt = 0; attempt < 200 && closed is null; attempt++)
        {
            closed = sessions.List(out _).SingleOrDefault(item => item.Status == StoredSessionStatus.Ended);
            if (closed is null)
            {
                await Task.Delay(100);
            }
        }

        Assert.NotNull(closed);
        var directory = sessions.FindSessionDirectory(closed!.Id)!;
        var snapshotPath = Path.Combine(directory, "snapshots", "embedded.v1.json");
        Assert.True(File.Exists(snapshotPath));
        var raw = await File.ReadAllBytesAsync(snapshotPath);
        var stored = JsonSerializer.Deserialize<SessionEmbeddedSnapshotDto>(raw, PitWallJson.Options);
        Assert.Null(stored!.ReadyPlan);
        Assert.Null(stored.Setup);
        Assert.Null(stored.Strategy);
        Assert.Empty(stored.RacePlans);
        Assert.Contains(stored.Notes, note => note.Contains("没有已保存的就绪方案", StringComparison.Ordinal));
        Assert.Contains(stored.Notes, note => note.Contains("未内嵌实时计划历史", StringComparison.Ordinal));

        var detail = await host.Client.GetFromJsonAsync<SessionHistoryDetailDto>(
            $"/api/v1/history/{closed.Id}",
            PitWallJson.Options);
        Assert.NotNull(detail!.Snapshots);
        Assert.Null(detail.Snapshots!.ReadyPlan);
        Assert.Null(detail.Snapshots.Strategy);
        Assert.Empty(detail.Snapshots.RacePlans);
        await StopTelemetryAsync(host, bootstrap, origin);
    }

    [Fact]
    public async Task Session_with_legacy_ready_plan_missing_performance_season_team_does_not_fabricate_performance_snapshot()
    {
        const ulong uid = 1203;
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var performance = await SavePerformanceAsync(host, bootstrap, origin, 72m);
        var setup = await SaveSetupAsync(host, bootstrap, origin, null, performance);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin, null, performance);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(uid));
        var ready = await PostAsync(
            host,
            bootstrap,
            origin,
            "/api/v1/preparation/ready",
            ReadyRequest(setup.Id, strategy.Id, performance));
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        var readyPlan = await ready.Content.ReadFromJsonAsync<PreparedPlanDto>(PitWallJson.Options);
        Assert.Equal("2026", readyPlan!.PerformanceSeason);

        // Simulate an older ready-plan revision that predates the persisted season/team reference.
        var storedLegacy = host.Services.GetRequiredService<PreparedPlanStore>().Save(
            readyPlan with { Id = string.Empty, PerformanceSeason = null, PerformanceTeam = null },
            DateTimeOffset.UtcNow);
        Assert.Equal(2, storedLegacy.Revision);

        var sessions = host.Services.GetRequiredService<SessionStore>();
        var active = sessions.List(out _).Single(item => item.Status == StoredSessionStatus.Active);
        await SendAsync(udp, link.Port, UdpFrameFactory.Event(uid, "SEND"));
        SessionManifest? closed = null;
        for (var attempt = 0; attempt < 100 && closed is null; attempt++)
        {
            closed = sessions.List(out _).SingleOrDefault(
                item => item.Id == active.Id && item.Status == StoredSessionStatus.Ended);
            if (closed is null)
            {
                await Task.Delay(60);
            }
        }

        Assert.NotNull(closed);
        var detail = await host.Client.GetFromJsonAsync<SessionHistoryDetailDto>(
            $"/api/v1/history/{active.Id}",
            PitWallJson.Options);
        Assert.NotNull(detail!.Snapshots);
        Assert.Equal(2, detail.Snapshots!.ReadyPlan!.Revision);
        Assert.Equal(SamePerformanceState.Disabled, detail.Snapshots.ReadyPlan.SamePerformance);
        Assert.Equal(performance.Id, detail.Snapshots.ReadyPlan.PerformanceSnapshotId);
        Assert.Null(detail.Snapshots.Performance);
        Assert.Contains(
            detail.Snapshots.Notes,
            note => note.Contains("未记录车辆性能快照的赛季/车队", StringComparison.Ordinal));
        await StopTelemetryAsync(host, bootstrap, origin);
    }

    private static async Task StopTelemetryAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin)
    {
        var response = await PostAsync(host, bootstrap, origin, "/api/v1/host/telemetry/stop", new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<RacePlanStateDto> WaitForRacePlanAsync(ServerTestHost host)
    {
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            var state = await host.Client.GetFromJsonAsync<RacePlanStateDto>("/api/v1/race-plan", PitWallJson.Options);
            if (state is { Ready: true, Current: not null, SessionId: not null })
            {
                return state;
            }

            await Task.Delay(80);
        }

        throw new Xunit.Sdk.XunitException("Race plan state did not initialize in time.");
    }

    private static SavePreparedPlanRequest ReadyRequest(
        string setupVersionId,
        string strategyVersionId,
        PerformanceSnapshotDto? performance = null)
    {
        var request = new SavePreparedPlanRequest(
            GameTitle.F1_25,
            Track,
            RaceKind.Race,
            RaceLength.Percent25,
            20,
            false,
            SamePerformanceState.Enabled,
            null,
            null,
            null,
            setupVersionId,
            strategyVersionId,
            true);
        return performance is null
            ? request
            : request with
            {
                SamePerformance = SamePerformanceState.Disabled,
                PerformanceSeason = performance.Season,
                PerformanceTeam = performance.Team,
                PerformanceSnapshotId = performance.Id,
            };
    }

    private static async Task<HttpResponseMessage> PostAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string path,
        object body)
    {
        using var message = HttpTestExtensions.CreateJsonRequest(HttpMethod.Post, path, body, bootstrap.CsrfToken, origin);
        return await host.Client.SendAsync(message);
    }

    private static async Task<SetupVersionDto> SaveSetupAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string? setupId,
        PerformanceSnapshotDto? performance = null)
    {
        var request = new GenerateSetupRequest(
            GameTitle.F1_25,
            Track,
            "Race",
            "Balanced",
            false,
            SamePerformanceState.Enabled,
            null,
            null,
            null,
            0,
            0,
            0,
            null,
            new Dictionary<string, decimal>(),
            setupId);
        if (performance is not null)
        {
            request = request with
            {
                SamePerformance = SamePerformanceState.Disabled,
                PerformanceSeason = performance.Season,
                PerformanceTeam = performance.Team,
                PerformanceSnapshotId = performance.Id,
            };
        }

        using var save = HttpTestExtensions.CreateJsonRequest(HttpMethod.Post, "/api/v1/setups", request, bootstrap.CsrfToken, origin);
        var response = await host.Client.SendAsync(save);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options))!;
    }

    private static async Task<StrategyVersionDto> SaveStrategyAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string? strategyId,
        PerformanceSnapshotDto? performance = null)
    {
        var request = new GenerateStrategyRequest(
            GameTitle.F1_25,
            RaceKind.Race,
            RaceLength.Percent25,
            20,
            false,
            Track,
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
            strategyId);
        if (performance is not null)
        {
            request = request with
            {
                SamePerformance = SamePerformanceState.Disabled,
                PerformanceSeason = performance.Season,
                PerformanceTeam = performance.Team,
                PerformanceSnapshotId = performance.Id,
            };
        }

        using var save = HttpTestExtensions.CreateJsonRequest(HttpMethod.Post, "/api/v1/strategies", request, bootstrap.CsrfToken, origin);
        var response = await host.Client.SendAsync(save);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StrategyVersionDto>(PitWallJson.Options))!;
    }

    private static async Task<PerformanceSnapshotDto> SavePerformanceAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        decimal overall)
    {
        using var save = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/garage/performance",
            new CreatePerformanceSnapshotRequest(
                GameTitle.F1_25,
                "2026",
                "测试车队",
                80m,
                70m,
                60m,
                75m,
                overall,
                1,
                ["Chassis"],
                null),
            bootstrap.CsrfToken,
            origin);
        var response = await host.Client.SendAsync(save);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PerformanceSnapshotDto>(PitWallJson.Options))!;
    }

    private static async Task<(UdpClient Client, int Port)> ConnectTelemetryAsync(ServerTestHost host)
    {
        int port;
        using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
        }

        var runtime = host.Services.GetRequiredService<TelemetryRuntime>();
        await runtime.StartAsync(port, ListenScope.Loopback);
        var client = new UdpClient();
        var frame = UdpFrameFactory.Session(1201);
        for (var attempt = 0; attempt < 80; attempt++)
        {
            await client.SendAsync(frame, frame.Length, "127.0.0.1", port);
            var status = runtime.GetStatus();
            if (status.Receiving && status.ConnectionState == TelemetryConnectionState.Connected)
            {
                return (client, port);
            }

            await Task.Delay(50);
        }

        client.Dispose();
        throw new Xunit.Sdk.XunitException("Telemetry did not reach Connected in time.");
    }

    private static async Task SendAsync(UdpClient client, int port, byte[] frame)
    {
        await client.SendAsync(frame, frame.Length, "127.0.0.1", port);
    }
}
