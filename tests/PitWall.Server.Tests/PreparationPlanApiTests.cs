using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using PitWall.Contracts;
using PitWall.Server.Telemetry;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class PreparationPlanApiTests
{
    private const string Track = "巴林国际赛道";

    [Fact]
    public async Task Ready_plan_requires_connected_data_confirmation_latest_consistent_versions_and_appends_revisions()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var setup = await SaveSetupAsync(host, bootstrap, origin, null);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin, null);
        var request = ReadyRequest(setup.Id, strategy.Id);

        var notConnected = await PostAsync(host, bootstrap, origin, request);
        Assert.Equal(HttpStatusCode.Conflict, notConnected.StatusCode);
        Assert.Equal("TELEMETRY_NOT_CONNECTED", (await HttpTestExtensions.ReadErrorAsync(notConnected)).Code);

        using var udp = await ConnectTelemetryAsync(host);
        var unconfirmed = await PostAsync(host, bootstrap, origin, request with { Confirmed = false });
        Assert.Equal(HttpStatusCode.BadRequest, unconfirmed.StatusCode);
        Assert.Equal("PREPARATION_CONFIRM_REQUIRED", (await HttpTestExtensions.ReadErrorAsync(unconfirmed)).Code);
        var unconfirmedPerformance = await PostAsync(
            host,
            bootstrap,
            origin,
            request with { SamePerformance = SamePerformanceState.Unconfirmed });
        Assert.Equal(HttpStatusCode.Conflict, unconfirmedPerformance.StatusCode);
        Assert.Equal("SAME_PERFORMANCE_UNCONFIRMED", (await HttpTestExtensions.ReadErrorAsync(unconfirmedPerformance)).Code);
        var mismatch = await PostAsync(host, bootstrap, origin, request with { RaceKind = RaceKind.Sprint, TotalLaps = 40 });
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        var mismatchError = await HttpTestExtensions.ReadErrorAsync(mismatch);
        Assert.Equal("PREPARATION_CONDITION_MISMATCH", mismatchError.Code);
        Assert.Contains("赛制不一致", mismatchError.Message, StringComparison.Ordinal);
        Assert.Contains("总圈数不一致", mismatchError.Message, StringComparison.Ordinal);
        var missingSetup = await PostAsync(host, bootstrap, origin, request with { SetupVersionId = "missing" });
        Assert.Equal(HttpStatusCode.NotFound, missingSetup.StatusCode);
        Assert.Equal("SETUP_VERSION_NOT_FOUND", (await HttpTestExtensions.ReadErrorAsync(missingSetup)).Code);

        var firstResponse = await PostAsync(host, bootstrap, origin, request);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var first = await firstResponse.Content.ReadFromJsonAsync<PreparedPlanDto>(PitWallJson.Options);
        Assert.NotNull(first);
        Assert.Equal(1, first!.Revision);
        Assert.Equal(GameTitle.F1_25, first.Game);
        Assert.Equal(Track, first.TrackName);
        Assert.Equal(RaceKind.Race, first.RaceKind);
        Assert.Equal(RaceLength.Percent25, first.RaceLength);
        Assert.Equal(20, first.TotalLaps);
        Assert.False(first.IsWet);
        Assert.Equal(SamePerformanceState.Enabled, first.SamePerformance);
        Assert.Null(first.PerformanceSnapshotId);
        Assert.Equal(setup.Id, first.SetupVersionId);
        Assert.Equal(strategy.Id, first.StrategyVersionId);
        Assert.Equal(setup.SetupId, first.SetupId);
        Assert.Equal(setup.VersionNumber, first.SetupVersionNumber);
        Assert.Equal(strategy.StrategyId, first.StrategyId);
        Assert.Equal(strategy.VersionNumber, first.StrategyVersionNumber);
        Assert.Equal(5, first.Checks.Count);
        Assert.Contains(first.Checks, item => item.Contains("游戏数据已连接", StringComparison.Ordinal));
        Assert.Contains(first.Checks, item => item.Contains("同性能：开启", StringComparison.Ordinal));
        Assert.Equal(3, first.NonBlocking.Count);

        var state = await host.Client.GetFromJsonAsync<PreparedPlanStateDto>(
            $"/api/v1/preparation?game=F1_25&track={Uri.EscapeDataString(Track)}",
            PitWallJson.Options);
        Assert.NotNull(state!.Current);
        Assert.Equal(1, state.Current!.Revision);
        Assert.Single(state.History);
        Assert.Empty(state.Diagnostics);

        var setupV2 = await SaveSetupAsync(host, bootstrap, origin, setup.SetupId);
        var supersededSetup = await PostAsync(host, bootstrap, origin, request);
        Assert.Equal(HttpStatusCode.Conflict, supersededSetup.StatusCode);
        Assert.Equal("SETUP_VERSION_SUPERSEDED", (await HttpTestExtensions.ReadErrorAsync(supersededSetup)).Code);
        var strategyV2 = await SaveStrategyAsync(host, bootstrap, origin, strategy.StrategyId);
        var supersededStrategy = await PostAsync(host, bootstrap, origin, request with { SetupVersionId = setupV2.Id });
        Assert.Equal(HttpStatusCode.Conflict, supersededStrategy.StatusCode);
        Assert.Equal("STRATEGY_VERSION_SUPERSEDED", (await HttpTestExtensions.ReadErrorAsync(supersededStrategy)).Code);

        var secondResponse = await PostAsync(host, bootstrap, origin, ReadyRequest(setupV2.Id, strategyV2.Id));
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var second = await secondResponse.Content.ReadFromJsonAsync<PreparedPlanDto>(PitWallJson.Options);
        Assert.Equal(2, second!.Revision);
        Assert.Equal(setupV2.Id, second.SetupVersionId);
        Assert.Equal(strategyV2.Id, second.StrategyVersionId);
        var stateAfter = await host.Client.GetFromJsonAsync<PreparedPlanStateDto>(
            $"/api/v1/preparation?game=F1_25&track={Uri.EscapeDataString(Track)}",
            PitWallJson.Options);
        Assert.Equal(2, stateAfter!.Current!.Revision);
        Assert.Equal(2, stateAfter.History.Count);
        Assert.Equal(1, stateAfter.History[1].Revision);
        Assert.Equal(first.Id, stateAfter.History[1].Id);
    }

    [Fact]
    public async Task Confirmed_lan_device_can_mark_ready_and_ready_references_protect_old_garage_versions()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var setup = await SaveSetupAsync(host, bootstrap, origin, null);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin, null);
        using var udp = await ConnectTelemetryAsync(host);

        using var remoteClient = host.CreateRemoteClient();
        var remoteBootstrap = await host.GetBootstrapAsync(remoteClient);
        using var remoteRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/preparation/ready",
            ReadyRequest(setup.Id, strategy.Id),
            remoteBootstrap.CsrfToken,
            host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority));
        var remoteResponse = await remoteClient.SendAsync(remoteRequest);
        Assert.Equal(HttpStatusCode.OK, remoteResponse.StatusCode);
        var plan = await remoteResponse.Content.ReadFromJsonAsync<PreparedPlanDto>(PitWallJson.Options);
        Assert.Equal(1, plan!.Revision);

        var setupV2 = await SaveSetupAsync(host, bootstrap, origin, setup.SetupId);
        var strategyV2 = await SaveStrategyAsync(host, bootstrap, origin, strategy.StrategyId);
        Assert.Equal(2, setupV2.VersionNumber);
        Assert.Equal(2, strategyV2.VersionNumber);

        using (var deleteSetup = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Delete,
                   $"/api/v1/setups/{setup.Id}?game=F1_25&track={Uri.EscapeDataString(Track)}",
                   new { },
                   bootstrap.CsrfToken,
                   origin))
        {
            var response = await host.Client.SendAsync(deleteSetup);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var error = await HttpTestExtensions.ReadErrorAsync(response);
            Assert.Equal("SETUP_VERSION_REFERENCED", error.Code);
            Assert.Contains("已标就绪方案引用", error.Message, StringComparison.Ordinal);
        }

        using (var deleteStrategy = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Delete,
                   $"/api/v1/strategies/{strategy.Id}?game=F1_25&track={Uri.EscapeDataString(Track)}",
                   new { },
                   bootstrap.CsrfToken,
                   origin))
        {
            var response = await host.Client.SendAsync(deleteStrategy);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var error = await HttpTestExtensions.ReadErrorAsync(response);
            Assert.Equal("STRATEGY_VERSION_REFERENCED", error.Code);
            Assert.Contains("已标就绪方案引用", error.Message, StringComparison.Ordinal);
        }

        var secondResponse = await PostAsync(host, bootstrap, origin, ReadyRequest(setupV2.Id, strategyV2.Id));
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var second = await secondResponse.Content.ReadFromJsonAsync<PreparedPlanDto>(PitWallJson.Options);
        Assert.Equal(2, second!.Revision);
    }

    private static SavePreparedPlanRequest ReadyRequest(string setupVersionId, string strategyVersionId) =>
        new(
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

    private static async Task<SetupVersionDto> SaveSetupAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string? setupId)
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
        using var save = HttpTestExtensions.CreateJsonRequest(HttpMethod.Post, "/api/v1/setups", request, bootstrap.CsrfToken, origin);
        var response = await host.Client.SendAsync(save);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options))!;
    }

    private static async Task<StrategyVersionDto> SaveStrategyAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string? strategyId)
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
        using var save = HttpTestExtensions.CreateJsonRequest(HttpMethod.Post, "/api/v1/strategies", request, bootstrap.CsrfToken, origin);
        var response = await host.Client.SendAsync(save);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StrategyVersionDto>(PitWallJson.Options))!;
    }

    private static async Task<HttpResponseMessage> PostAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        SavePreparedPlanRequest request)
    {
        using var message = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/preparation/ready",
            request,
            bootstrap.CsrfToken,
            origin);
        return await host.Client.SendAsync(message);
    }

    private static async Task<UdpClient> ConnectTelemetryAsync(ServerTestHost host)
    {
        int port;
        using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
        }

        var runtime = host.Services.GetRequiredService<TelemetryRuntime>();
        await runtime.StartAsync(port, ListenScope.Loopback);
        var client = new UdpClient();
        var frame = UdpFrameFactory.Session();
        for (var attempt = 0; attempt < 80; attempt++)
        {
            await client.SendAsync(frame, frame.Length, "127.0.0.1", port);
            var status = runtime.GetStatus();
            if (status.Receiving &&
                status.ConnectionState == TelemetryConnectionState.Connected &&
                status.Session is not null)
            {
                return client;
            }

            await Task.Delay(50);
        }

        client.Dispose();
        throw new Xunit.Sdk.XunitException("Telemetry did not reach Connected in time.");
    }
}
