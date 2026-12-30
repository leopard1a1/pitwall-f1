using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class RemindersApiTests
{
    [Fact]
    public async Task Reminders_endpoint_exposes_offline_list_and_ack_unknown_is_404_for_host_and_remote()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);

        var list = await host.Client.GetFromJsonAsync<ReminderListDto>("/api/v1/reminders", PitWallJson.Options);
        Assert.NotNull(list);
        Assert.Empty(list!.Reminders);
        Assert.Equal("reminders-v1", list.RuleVersion);

        using var ack = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/reminders/does-not-exist/ack",
            new { },
            bootstrap.CsrfToken,
            origin);
        var response = await host.Client.SendAsync(ack);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("REMINDER_NOT_FOUND", (await HttpTestExtensions.ReadErrorAsync(response)).Code);

        using var remote = host.CreateRemoteClient();
        var remoteList = await remote.GetAsync("/api/v1/reminders");
        Assert.Equal(HttpStatusCode.OK, remoteList.StatusCode);
        var remoteBootstrap = await host.GetBootstrapAsync(remote);
        using var remoteAck = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/reminders/does-not-exist/ack",
            new { },
            remoteBootstrap.CsrfToken,
            host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority));
        var remoteAckResponse = await remote.SendAsync(remoteAck);
        Assert.Equal(HttpStatusCode.NotFound, remoteAckResponse.StatusCode);
    }
}
