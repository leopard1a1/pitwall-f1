using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using PitWall.Contracts;
using PitWall.Server.Hosting;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class HostRestartApiTests
{
    [Fact]
    public async Task Host_can_request_restart_with_csrf_while_remote_is_forbidden()
    {
        var restart = new RecordingRestart();
        await using var host = await ServerTestHost.StartAsync(
            lanReachable: true,
            configure: services => services.AddSingleton<IAppRestart>(restart));
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);

        using var request = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/system/restart",
            new { },
            bootstrap.CsrfToken,
            origin);
        var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<RestartResponse>(PitWallJson.Options))!.Accepted);
        Assert.Equal(1, restart.Count);

        var withoutCsrf = await host.Client.PostAsJsonAsync("/api/v1/system/restart", new { });
        Assert.Equal(HttpStatusCode.Forbidden, withoutCsrf.StatusCode);
        Assert.Equal(1, restart.Count);

        using var remote = host.CreateRemoteClient();
        var remoteBootstrap = await host.GetBootstrapAsync(remote);
        using var remoteRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/system/restart",
            new { },
            remoteBootstrap.CsrfToken,
            host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority));
        var remoteResponse = await remote.SendAsync(remoteRequest);

        Assert.Equal(HttpStatusCode.Forbidden, remoteResponse.StatusCode);
        Assert.Equal(1, restart.Count);
    }

    private sealed class RecordingRestart : IAppRestart
    {
        public int Count { get; private set; }

        public void RequestRestart() => Count += 1;
    }
}
