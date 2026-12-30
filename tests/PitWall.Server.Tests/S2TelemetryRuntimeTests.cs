using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server.Realtime;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S2TelemetryRuntimeTests
{
    [Fact]
    public async Task Host_starts_real_udp_receiver_accepts_valid_frame_rejects_bad_and_closes_session_on_stop()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var initial = await host.Client.GetFromJsonAsync<SettingsDto>("/api/v1/host/settings", PitWallJson.Options);
        var port = ReserveUdpPort();
        var changed = await PutSettingsAsync(host, bootstrap, origin, initial!, settings => settings with
        {
            TelemetryPort = port,
        });

        using var start = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/host/telemetry/start",
            new { },
            bootstrap.CsrfToken,
            origin);
        var startResponse = await host.Client.SendAsync(start);
        var started = await startResponse.Content.ReadFromJsonAsync<TelemetryStatusDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        Assert.True(started!.Receiving);
        Assert.Equal(TelemetryConnectionState.Waiting, started.ConnectionState);
        Assert.Equal(port, started.Port);
        Assert.Equal("127.0.0.1", started.ListenAddress);
        Assert.True(started.Simulated);
        Assert.Equal(0, started.AcceptedFrames);

        using (var udp = new UdpClient())
        {
            await udp.SendAsync([1, 2, 3, 4], 4, "127.0.0.1", port);
            await WaitUntilAsync(async () => (await GetStatusAsync(host)) is { RejectedFrames: >= 1 } bad, "bad frame count");
            var afterBad = await GetStatusAsync(host);
            Assert.Equal(0, afterBad.AcceptedFrames);
            Assert.Equal(1, afterBad.RejectedFrames);
            Assert.NotNull(afterBad.LastError);

            var valid = UdpFrameFactory.Session();
            await udp.SendAsync(valid, valid.Length, "127.0.0.1", port);
            await udp.SendAsync(valid, valid.Length, "127.0.0.1", port);
            await WaitUntilAsync(async () => (await GetStatusAsync(host)) is { AcceptedFrames: >= 2, Session: not null }, "valid frame processing");
        }

        var live = await GetStatusAsync(host);
        Assert.Equal(TelemetryConnectionState.Connected, live.ConnectionState);
        Assert.NotNull(live.LastValidAt);
        Assert.Null(live.LastError);
        Assert.Equal("巴林国际赛道", live.Session!.TrackName);
        Assert.Equal("正赛", live.Session.SessionType);
        Assert.Equal(20, live.Session.TotalLaps);

        using var activeSettings = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/settings",
            new UpdateSettingsRequest(changed.Revision, GameTitle.F1_25, 8710, port + 1, ListenScope.Loopback, true, true),
            bootstrap.CsrfToken,
            origin);
        var activeResponse = await host.Client.SendAsync(activeSettings);
        Assert.Equal(HttpStatusCode.Conflict, activeResponse.StatusCode);
        Assert.Equal("RECEIVER_ACTIVE", (await HttpTestExtensions.ReadErrorAsync(activeResponse)).Code);

        using var stop = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/host/telemetry/stop",
            new { },
            bootstrap.CsrfToken,
            origin);
        var stopResponse = await host.Client.SendAsync(stop);
        var stopped = await stopResponse.Content.ReadFromJsonAsync<TelemetryStatusDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, stopResponse.StatusCode);
        Assert.False(stopped!.Receiving);
        Assert.Equal(TelemetryConnectionState.Stopped, stopped.ConnectionState);
        Assert.False(stopped.Session!.HasActiveSession);
        Assert.False(stopped.Session.Complete);

        var persisted = await host.Client.GetFromJsonAsync<SettingsDto>("/api/v1/host/settings", PitWallJson.Options);
        Assert.False(persisted!.LastReceiveEnabled);
        var store = new SessionStore(new DataDirectoryLayout(host.DataRoot), new AtomicFileWriter());
        var manifest = store.List(out var diagnostics).Single();
        Assert.Empty(diagnostics);
        Assert.Equal(StoredSessionStatus.StoppedIncomplete, manifest.Status);
        Assert.True(manifest.Simulated);
        Assert.False(manifest.IsComplete);
        Assert.Equal("巴林国际赛道", manifest.TrackName);
    }

    [Fact]
    public async Task Occupied_udp_port_returns_explicit_error_and_keeps_previous_stopped_state()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var initial = await host.Client.GetFromJsonAsync<SettingsDto>("/api/v1/host/settings", PitWallJson.Options);
        using var occupied = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)occupied.Client.LocalEndPoint!).Port;
        await PutSettingsAsync(host, bootstrap, origin, initial!, settings => settings with { TelemetryPort = port });

        using var start = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/host/telemetry/start",
            new { },
            bootstrap.CsrfToken,
            origin);
        var response = await host.Client.SendAsync(start);
        var error = await HttpTestExtensions.ReadErrorAsync(response);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("UDP_PORT_UNAVAILABLE", error.Code);
        Assert.Contains("UDP", error.Message, StringComparison.Ordinal);
        Assert.Contains(port.ToString(), error.Message, StringComparison.Ordinal);
        var status = await GetStatusAsync(host);
        Assert.False(status.Receiving);
        Assert.Equal(0, status.AcceptedFrames);
    }

    [Fact]
    public async Task Remote_device_can_view_status_but_cannot_start_or_stop_receiver()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        using var remote = host.CreateRemoteClient();
        var bootstrap = await host.GetBootstrapAsync(remote);
        var origin = host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority);

        var statusResponse = await remote.GetAsync("/api/v1/telemetry/status");
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        var status = await statusResponse.Content.ReadFromJsonAsync<TelemetryStatusDto>(PitWallJson.Options);
        Assert.False(status!.Receiving);

        using var start = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/host/telemetry/start",
            new { },
            bootstrap.CsrfToken,
            origin);
        var startResponse = await remote.SendAsync(start);
        Assert.Equal(HttpStatusCode.Forbidden, startResponse.StatusCode);
        Assert.Equal("HOST_ONLY", (await HttpTestExtensions.ReadErrorAsync(startResponse)).Code);
    }

    [Fact]
    public async Task Live_ticket_is_required_on_hub_upgrade_and_is_single_use()
    {
        var clock = new FixedClock();
        var tickets = new LiveTicketService(clock);
        var issued = tickets.Issue();

        Assert.True(tickets.TryConsume(issued.Ticket));
        Assert.False(tickets.TryConsume(issued.Ticket));
        Assert.False(tickets.TryConsume("not-a-ticket"));
        var expired = tickets.Issue();
        clock.Advance(TimeSpan.FromSeconds(31));
        Assert.False(tickets.TryConsume(expired.Ticket));

        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/hub/live?access_token=invalid");
        request.Headers.Add("Origin", host.BaseUri.GetLeftPart(UriPartial.Authority));
        var response = await host.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("LIVE_TICKET_REQUIRED", (await HttpTestExtensions.ReadErrorAsync(response)).Code);
    }

    [Fact]
    public async Task Ticket_endpoint_requires_csrf_and_confirmed_host_and_returns_a_ticket()
    {
        await using var host = await ServerTestHost.StartAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        using var unconfirmed = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/live/ticket",
            new { },
            bootstrap.CsrfToken,
            origin);
        Assert.Equal((HttpStatusCode)428, (await host.Client.SendAsync(unconfirmed)).StatusCode);
        await host.ConfirmAsync();
        bootstrap = await host.GetBootstrapAsync();
        using var valid = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/live/ticket",
            new { },
            bootstrap.CsrfToken,
            origin);
        var response = await host.Client.SendAsync(valid);
        var ticket = await response.Content.ReadFromJsonAsync<LiveTicketResponse>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(ticket);
        Assert.False(string.IsNullOrWhiteSpace(ticket.Ticket));
    }

    private static async Task<SettingsDto> PutSettingsAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        SettingsDto current,
        Func<SettingsDto, SettingsDto> change)
    {
        var next = change(current);
        using var request = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/settings",
            new UpdateSettingsRequest(
                current.Revision,
                next.DefaultGame,
                next.WebPort,
                next.TelemetryPort,
                next.ListenScope,
                next.AutoSwitchToLive,
                next.LastReceiveEnabled),
            bootstrap.CsrfToken,
            origin);
        var response = await host.Client.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<SettingsDto>(PitWallJson.Options))!;
    }

    private static async Task<TelemetryStatusDto> GetStatusAsync(ServerTestHost host)
    {
        var response = await host.Client.GetAsync("/api/v1/telemetry/status");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TelemetryStatusDto>(PitWallJson.Options))!;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string description)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(40);
        }

        throw new Xunit.Sdk.XunitException($"Timed out waiting for {description}.");
    }

    private static int ReserveUdpPort()
    {
        using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
    }

    private sealed class FixedClock : IDataClock
    {
        private DateTimeOffset _now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        public DateTimeOffset UtcNow => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}

