using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S4StrategyLibraryApiTests
{
    private const string Track = "巴林国际赛道";

    [Fact]
    public async Task Copy_creates_new_chain_and_version_one_with_parent_reference_and_keeps_source()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var request = Request();
        var v1 = await SaveAsync(host, bootstrap, origin, request, null);
        var v2 = await SaveAsync(host, bootstrap, origin, request, v1.StrategyId);
        var store = host.Services.GetRequiredService<StrategyStore>();
        var sourcePath = Path.Combine(store.StrategyDirectory(GameTitle.F1_25, Track, v1.StrategyId), "v0001.json");
        var sourceBefore = await File.ReadAllBytesAsync(sourcePath);

        using var copyRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            $"/api/v1/strategies/{v1.Id}/copy?game=F1_25&track={Uri.EscapeDataString(Track)}",
            new { },
            bootstrap.CsrfToken,
            origin);
        var copyResponse = await host.Client.SendAsync(copyRequest);
        Assert.Equal(HttpStatusCode.OK, copyResponse.StatusCode);
        var copy = await copyResponse.Content.ReadFromJsonAsync<StrategyVersionDto>(PitWallJson.Options);
        Assert.NotNull(copy);
        Assert.NotEqual(v1.Id, copy!.Id);
        Assert.NotEqual(v1.StrategyId, copy.StrategyId);
        Assert.Equal(1, copy.VersionNumber);
        Assert.Equal(v1.Id, copy.ParentVersionId);
        Assert.Equal(v1.InputFingerprint, copy.InputFingerprint);
        Assert.Equal(v1.Primary.StopCount, copy.Primary.StopCount);
        Assert.Equal(v1.Primary.ExpectedTimeSeconds, copy.Primary.ExpectedTimeSeconds);
        Assert.Equal(v1.Backup.ExpectedTimeSeconds, copy.Backup.ExpectedTimeSeconds);
        Assert.Equal(v1.Primary.StartingTyre, copy.Primary.StartingTyre);
        Assert.Equal(v1.Disclaimer, copy.Disclaimer);

        var history = await GetHistoryAsync(host);
        Assert.Equal(3, history.Versions.Count);
        Assert.Equal(2, history.Versions.Count(item => item.StrategyId == v1.StrategyId));
        Assert.Single(history.Versions, item => item.Id == copy.Id && item.StrategyId == copy.StrategyId);
        Assert.Contains(history.Versions, item => item.Id == v2.Id && item.VersionNumber == 2);
        Assert.Equal(sourceBefore, await File.ReadAllBytesAsync(sourcePath));

        using var missing = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            $"/api/v1/strategies/does-not-exist/copy?game=F1_25&track={Uri.EscapeDataString(Track)}",
            new { },
            bootstrap.CsrfToken,
            origin);
        var missingResponse = await host.Client.SendAsync(missing);
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
        Assert.Equal("STRATEGY_VERSION_NOT_FOUND", (await HttpTestExtensions.ReadErrorAsync(missingResponse)).Code);
    }

    [Fact]
    public async Task Latest_version_is_protected_and_deleting_old_version_is_host_only_csrf_protected_and_audited()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var request = Request();
        var v1 = await SaveAsync(host, bootstrap, origin, request, null);
        var v2 = await SaveAsync(host, bootstrap, origin, request, v1.StrategyId);
        var store = host.Services.GetRequiredService<StrategyStore>();
        var directory = store.StrategyDirectory(GameTitle.F1_25, Track, v1.StrategyId);
        var v1Path = Path.Combine(directory, "v0001.json");
        var v2Path = Path.Combine(directory, "v0002.json");
        Assert.True(File.Exists(v1Path));
        Assert.True(File.Exists(v2Path));

        using (var blocked = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Delete,
                   DeletePath(v2.Id),
                   new { },
                   bootstrap.CsrfToken,
                   origin))
        {
            var blockedResponse = await host.Client.SendAsync(blocked);
            Assert.Equal(HttpStatusCode.Conflict, blockedResponse.StatusCode);
            var error = await HttpTestExtensions.ReadErrorAsync(blockedResponse);
            Assert.Equal("STRATEGY_VERSION_REFERENCED", error.Code);
            Assert.Contains("当前版本引用", error.Message, StringComparison.Ordinal);
            Assert.Contains($"v{v2.VersionNumber}", error.Message, StringComparison.Ordinal);
            Assert.True(File.Exists(v2Path));
        }

        using (var noCsrf = HttpTestExtensions.CreateJsonRequest(HttpMethod.Delete, DeletePath(v1.Id), new { }, null, origin))
        {
            var noCsrfResponse = await host.Client.SendAsync(noCsrf);
            Assert.Equal(HttpStatusCode.Forbidden, noCsrfResponse.StatusCode);
            Assert.Equal("CSRF_REJECTED", (await HttpTestExtensions.ReadErrorAsync(noCsrfResponse)).Code);
            Assert.True(File.Exists(v1Path));
        }

        using var remoteClient = host.CreateRemoteClient();
        var remoteBootstrap = await host.GetBootstrapAsync(remoteClient);
        using (var remoteDelete = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Delete,
                   DeletePath(v1.Id),
                   new { },
                   remoteBootstrap.CsrfToken,
                   host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority)))
        {
            var remoteResponse = await remoteClient.SendAsync(remoteDelete);
            Assert.Equal(HttpStatusCode.Forbidden, remoteResponse.StatusCode);
            Assert.Equal("HOST_ONLY", (await HttpTestExtensions.ReadErrorAsync(remoteResponse)).Code);
            Assert.True(File.Exists(v1Path));
        }

        using (var delete = HttpTestExtensions.CreateJsonRequest(HttpMethod.Delete, DeletePath(v1.Id), new { }, bootstrap.CsrfToken, origin))
        {
            var deleteResponse = await host.Client.SendAsync(delete);
            Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);
            var deleted = await deleteResponse.Content.ReadFromJsonAsync<StrategyVersionDeletedDto>(PitWallJson.Options);
            Assert.NotNull(deleted);
            Assert.Equal(v1.Id, deleted!.VersionId);
            Assert.Equal(v1.StrategyId, deleted.StrategyId);
            Assert.Equal(1, deleted.VersionNumber);
            Assert.Equal(Track, deleted.TrackName);
            Assert.EndsWith("garage-deletions.jsonl", deleted.AuditLog, StringComparison.Ordinal);
        }

        Assert.False(File.Exists(v1Path));
        Assert.True(File.Exists(v2Path));
        var audit = host.Services.GetRequiredService<DeletionAuditLog>().ReadAll();
        var entry = Assert.Single(audit);
        Assert.Equal("strategy", entry.Kind);
        Assert.Equal("F1_25", entry.Game);
        Assert.Equal(Track, entry.TrackName);
        Assert.Equal(v1.StrategyId, entry.ChainId);
        Assert.Equal(v1.Id, entry.VersionId);
        Assert.Equal(1, entry.VersionNumber);

        var history = await GetHistoryAsync(host);
        Assert.Single(history.Versions);
        Assert.Equal(v2.Id, history.Versions[0].Id);
        Assert.Equal(2, history.Versions[0].VersionNumber);
        Assert.Empty(history.Diagnostics);

        using var repeat = HttpTestExtensions.CreateJsonRequest(HttpMethod.Delete, DeletePath(v1.Id), new { }, bootstrap.CsrfToken, origin);
        var repeatResponse = await host.Client.SendAsync(repeat);
        Assert.Equal(HttpStatusCode.NotFound, repeatResponse.StatusCode);
        Assert.Equal("STRATEGY_VERSION_NOT_FOUND", (await HttpTestExtensions.ReadErrorAsync(repeatResponse)).Code);
        Assert.Single(host.Services.GetRequiredService<DeletionAuditLog>().ReadAll());
    }

    private static string DeletePath(string versionId) =>
        $"/api/v1/strategies/{versionId}?game=F1_25&track={Uri.EscapeDataString(Track)}";

    private static async Task<StrategyHistoryDto> GetHistoryAsync(ServerTestHost host) =>
        (await host.Client.GetFromJsonAsync<StrategyHistoryDto>(
            $"/api/v1/strategies?game=F1_25&track={Uri.EscapeDataString(Track)}",
            PitWallJson.Options))!;

    private static async Task<StrategyVersionDto> SaveAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        GenerateStrategyRequest request,
        string? strategyId)
    {
        using var save = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/strategies",
            request with { StrategyId = strategyId },
            bootstrap.CsrfToken,
            origin);
        var response = await host.Client.SendAsync(save);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StrategyVersionDto>(PitWallJson.Options))!;
    }

    private static GenerateStrategyRequest Request() =>
        new(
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
            null);
}
