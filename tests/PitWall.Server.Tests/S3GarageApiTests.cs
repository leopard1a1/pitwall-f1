using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S3GarageApiTests
{
    [Fact]
    public async Task Performance_snapshots_are_append_only_inherit_previous_and_keep_unknown_null()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);

        using var firstRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/garage/performance",
            new CreatePerformanceSnapshotRequest(
                GameTitle.F1_25,
                "2026",
                "测试车队",
                80m,
                71m,
                null,
                null,
                null,
                1,
                ["Chassis"],
                null),
            bootstrap.CsrfToken,
            origin);
        var firstResponse = await host.Client.SendAsync(firstRequest);
        var first = await firstResponse.Content.ReadFromJsonAsync<PerformanceSnapshotDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(1, first!.VersionNumber);
        Assert.Null(first.PreviousSnapshotId);
        Assert.Null(first.PowerUnit);
        Assert.Equal("Manual", first.Source);
        Assert.Equal(["Chassis"], first.LockedFields);

        using var secondRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/garage/performance",
            new CreatePerformanceSnapshotRequest(
                GameTitle.F1_25,
                "2026",
                "测试车队",
                82m,
                71m,
                70m,
                null,
                75m,
                2,
                ["PowerUnit", "PowerUnit"],
                null),
            bootstrap.CsrfToken,
            origin);
        var secondResponse = await host.Client.SendAsync(secondRequest);
        var second = await secondResponse.Content.ReadFromJsonAsync<PerformanceSnapshotDto>(PitWallJson.Options);
        Assert.Equal(2, second!.VersionNumber);
        Assert.Equal(first.Id, second.PreviousSnapshotId);
        Assert.Equal(["PowerUnit"], second.LockedFields);

        var history = await host.Client.GetFromJsonAsync<PerformanceHistoryDto>(
            "/api/v1/garage/performance?game=F1_25&season=2026&team=%E6%B5%8B%E8%AF%95%E8%BD%A6%E9%98%9F",
            PitWallJson.Options);
        Assert.Equal(2, history!.Snapshots.Count);
        Assert.Equal(first.Id, history.Snapshots[0].Id);
        Assert.Equal(second.Id, history.Snapshots[1].Id);
        Assert.Empty(history.Diagnostics);
    }

    [Fact]
    public async Task Invalid_performance_values_and_lock_names_are_rejected_without_changing_history()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        using var invalidValue = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/garage/performance",
            new CreatePerformanceSnapshotRequest(
                GameTitle.F1_25, "2026", "测试车队", 101m, null, null, null, 70m, 1, [], null),
            bootstrap.CsrfToken,
            origin);
        var invalidResponse = await host.Client.SendAsync(invalidValue);
        Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
        Assert.Equal("PERFORMANCE_INVALID", (await HttpTestExtensions.ReadErrorAsync(invalidResponse)).Code);

        using var invalidLock = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/garage/performance",
            new CreatePerformanceSnapshotRequest(
                GameTitle.F1_25, "2026", "测试车队", 80m, null, null, null, 70m, 1, ["Tyres"], null),
            bootstrap.CsrfToken,
            origin);
        var lockResponse = await host.Client.SendAsync(invalidLock);
        Assert.Equal(HttpStatusCode.BadRequest, lockResponse.StatusCode);
        Assert.Equal("PERFORMANCE_FIELD_INVALID", (await HttpTestExtensions.ReadErrorAsync(lockResponse)).Code);

        var history = await host.Client.GetFromJsonAsync<PerformanceHistoryDto>(
            "/api/v1/garage/performance?game=F1_25&season=2026&team=%E6%B5%8B%E8%AF%95%E8%BD%A6%E9%98%9F",
            PitWallJson.Options);
        Assert.Empty(history!.Snapshots);
    }
}
