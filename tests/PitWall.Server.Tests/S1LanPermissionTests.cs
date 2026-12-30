using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S1LanPermissionTests
{
    [Fact]
    public void Loopback_mapped_ipv6_is_host_but_other_addresses_and_missing_peer_are_not()
    {
        var policy = new AccessPolicy();

        Assert.True(policy.IsHost(ContextWith(IPAddress.Parse("127.0.0.1"))));
        Assert.True(policy.IsHost(ContextWith(IPAddress.Parse("::1"))));
        Assert.True(policy.IsHost(ContextWith(IPAddress.Parse("::ffff:127.0.0.1"))));
        Assert.False(policy.IsHost(ContextWith(IPAddress.Parse("192.168.2.42"))));
        Assert.False(policy.IsHost(ContextWith(IPAddress.Parse("::ffff:192.168.2.42"))));
        Assert.False(policy.IsHost(ContextWith(null)));
    }

    [Fact]
    public async Task Real_lan_connection_is_remote_hides_host_actions_and_ignores_forwarded_headers()
    {
        var shutdown = new RecordingShutdown();
        await using var host = await ServerTestHost.StartAsync(lanReachable: true, configure: services =>
            services.AddSingleton<PitWall.Server.Hosting.IAppShutdown>(shutdown));
        using var remote = host.CreateRemoteClient();
        var remoteBase = host.RemoteBaseUri!;

        var bootstrap = await host.GetBootstrapAsync(remote);
        Assert.False(bootstrap.IsHost);
        Assert.True(bootstrap.Confirmation.Required);
        var origin = remoteBase.GetLeftPart(UriPartial.Authority);

        using var confirm = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/system/disclaimer/confirm",
            new ConfirmDisclaimerRequest(DisclaimerCatalog.Version, DisclaimerCatalog.Document.Hash),
            bootstrap.CsrfToken,
            origin);
        var confirmResponse = await remote.SendAsync(confirm);
        Assert.Equal(HttpStatusCode.Forbidden, confirmResponse.StatusCode);
        Assert.Equal("HOST_ONLY", (await HttpTestExtensions.ReadErrorAsync(confirmResponse)).Code);

        using var settings = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Get,
            "/api/v1/host/settings",
            null);
        settings.Headers.Add("X-Forwarded-For", "127.0.0.1");
        settings.Headers.Add("X-Real-IP", "127.0.0.1");
        var settingsResponse = await remote.SendAsync(settings);
        Assert.Equal(HttpStatusCode.Forbidden, settingsResponse.StatusCode);
        Assert.Equal("HOST_ONLY", (await HttpTestExtensions.ReadErrorAsync(settingsResponse)).Code);

        using var exit = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/system/exit",
            new { },
            bootstrap.CsrfToken,
            origin);
        var exitResponse = await remote.SendAsync(exit);
        Assert.Equal(HttpStatusCode.Forbidden, exitResponse.StatusCode);
        Assert.Equal(0, shutdown.Requests);

        var disclaimer = await remote.GetAsync("/api/v1/disclaimer");
        Assert.Equal(HttpStatusCode.OK, disclaimer.StatusCode);
    }

    [Fact]
    public async Task After_host_confirmation_remote_can_read_but_still_cannot_call_host_controls()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        using var remote = host.CreateRemoteClient();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync(remote);
        Assert.False(bootstrap.IsHost);
        Assert.True(bootstrap.Confirmation.Confirmed);

        var disclaimer = await remote.GetAsync("/api/v1/disclaimer");
        Assert.Equal(HttpStatusCode.OK, disclaimer.StatusCode);

        var settings = await remote.GetAsync("/api/v1/host/settings");
        Assert.Equal(HttpStatusCode.Forbidden, settings.StatusCode);
        Assert.Equal("HOST_ONLY", (await HttpTestExtensions.ReadErrorAsync(settings)).Code);

        var info = await remote.GetAsync("/api/v1/host/system/info");
        Assert.Equal(HttpStatusCode.Forbidden, info.StatusCode);

        using var update = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/settings",
            new UpdateSettingsRequest(1, GameTitle.F1_23, 9999, 9999, ListenScope.Lan, true, true),
            bootstrap.CsrfToken,
            host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority));
        var updateResponse = await remote.SendAsync(update);
        Assert.Equal(HttpStatusCode.Forbidden, updateResponse.StatusCode);
        Assert.Equal("HOST_ONLY", (await HttpTestExtensions.ReadErrorAsync(updateResponse)).Code);
    }

    [Fact]
    public async Task Forwarded_loopback_header_cannot_promote_a_real_lan_request()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        using var remote = host.CreateRemoteClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/bootstrap");
        request.Headers.Add("X-Forwarded-For", "127.0.0.1");
        request.Headers.Add("Forwarded", "for=127.0.0.1;proto=https");

        var response = await remote.SendAsync(request);
        var bootstrap = await response.Content.ReadFromJsonAsync<BootstrapResponse>(PitWallJson.Options);

        Assert.False(bootstrap!.IsHost);
    }

    private static DefaultHttpContext ContextWith(IPAddress? address)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = address;
        return context;
    }
}
