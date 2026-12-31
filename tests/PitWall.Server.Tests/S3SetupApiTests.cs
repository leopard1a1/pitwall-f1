using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S3SetupApiTests
{
    [Fact]
    public async Task Preview_and_save_keep_locks_append_versions_and_require_confirmed_same_performance()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var request = Request(SamePerformanceState.Enabled) with
        {
            LockedValues = new Dictionary<string, decimal> { ["FrontWing"] = 1m },
        };

        var previewResponse = await PostAsync(host, bootstrap, origin, "/api/v1/setups/generate", request);
        var preview = await previewResponse.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        Assert.Equal(0, preview!.VersionNumber);
        Assert.Equal("辅助估算，不保证游戏内效果。", preview.Disclaimer);
        Assert.Equal(21, preview.Suggestions.Count);
        Assert.Equal(12, preview.Suggestions.Count(item => item.Value is null));
        Assert.Equal(9, preview.Suggestions.Count(item => item.Value is not null));
        var frontWing = preview.Suggestions.Single(item => item.Parameter == "FrontWing");
        Assert.True(frontWing.Locked);
        Assert.Equal(1m, frontWing.Value);
        Assert.NotNull(frontWing.WouldHaveBeen);
        Assert.Contains("未采用变更", frontWing.Reason, StringComparison.Ordinal);
        Assert.Contains("推算", frontWing.Source, StringComparison.Ordinal);

        var unconfirmed = await PostAsync(host, bootstrap, origin, "/api/v1/setups/generate", Request(SamePerformanceState.Unconfirmed));
        Assert.Equal(HttpStatusCode.Conflict, unconfirmed.StatusCode);
        Assert.Equal("SAME_PERFORMANCE_UNCONFIRMED", (await HttpTestExtensions.ReadErrorAsync(unconfirmed)).Code);

        var firstResponse = await PostAsync(host, bootstrap, origin, "/api/v1/setups", request);
        var first = await firstResponse.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(1, first!.VersionNumber);
        Assert.Null(first.ParentVersionId);
        Assert.NotEmpty(first.SetupId);

        var secondResponse = await PostAsync(host, bootstrap, origin, "/api/v1/setups", request with { SetupId = first.SetupId });
        var second = await secondResponse.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options);
        Assert.Equal(2, second!.VersionNumber);
        Assert.Equal(first.Id, second.ParentVersionId);
        Assert.Equal(first.SetupId, second.SetupId);

        var history = await host.Client.GetFromJsonAsync<SetupHistoryDto>(
            "/api/v1/setups?game=F1_25&track=%E5%B7%B4%E6%9E%97%E5%9B%BD%E9%99%85%E8%B5%9B%E9%81%93",
            PitWallJson.Options);
        Assert.Equal(2, history!.Versions.Count);
        Assert.Empty(history.Diagnostics);
    }

    [Fact]
    public async Task Disabled_same_performance_requires_a_real_performance_snapshot_and_bad_locks_are_rejected()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);

        var missingPerformance = await PostAsync(host, bootstrap, origin, "/api/v1/setups/generate", Request(SamePerformanceState.Disabled));
        Assert.Equal(HttpStatusCode.BadRequest, missingPerformance.StatusCode);
        Assert.Equal("PERFORMANCE_REQUIRED", (await HttpTestExtensions.ReadErrorAsync(missingPerformance)).Code);

        var badName = Request(SamePerformanceState.Enabled) with
        {
            LockedValues = new Dictionary<string, decimal> { ["Tyres"] = 1m },
        };
        var badNameResponse = await PostAsync(host, bootstrap, origin, "/api/v1/setups/generate", badName);
        Assert.Equal("SETUP_PARAMETER_INVALID", (await HttpTestExtensions.ReadErrorAsync(badNameResponse)).Code);

        var badValue = Request(SamePerformanceState.Enabled) with
        {
            LockedValues = new Dictionary<string, decimal> { ["FrontWing"] = 51m },
        };
        var badValueResponse = await PostAsync(host, bootstrap, origin, "/api/v1/setups/generate", badValue);
        Assert.Equal(HttpStatusCode.BadRequest, badValueResponse.StatusCode);
        Assert.Equal("SETUP_LOCK_INVALID", (await HttpTestExtensions.ReadErrorAsync(badValueResponse)).Code);

        using var performanceRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/garage/performance",
            new CreatePerformanceSnapshotRequest(
                GameTitle.F1_25, "2026", "测试车队", 80m, 70m, 60m, 75m, 72m, 1, [], null),
            bootstrap.CsrfToken,
            origin);
        var performanceResponse = await host.Client.SendAsync(performanceRequest);
        var performance = await performanceResponse.Content.ReadFromJsonAsync<PerformanceSnapshotDto>(PitWallJson.Options);
        var withPerformance = Request(SamePerformanceState.Disabled) with
        {
            PerformanceSeason = "2026",
            PerformanceTeam = "测试车队",
            PerformanceSnapshotId = performance!.Id,
        };
        var generated = await PostAsync(host, bootstrap, origin, "/api/v1/setups/generate", withPerformance);
        var setup = await generated.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, generated.StatusCode);
        Assert.Equal(performance.Id, setup!.PerformanceSnapshotId);
        Assert.DoesNotContain(setup.Suggestions, item => item.Reason.Contains("同性能开启，不采用", StringComparison.Ordinal));
        Assert.All(setup.Suggestions.Where(item => item.Confidence is not null), item => Assert.True(item.Confidence > 0));
        Assert.All(setup.Suggestions.Where(item => item.Value is null), item => Assert.Null(item.Confidence));
    }

    [Fact]
    public async Task Catalog_is_the_same_21_item_catalog_for_all_f1_games_and_is_explicitly_unverified()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();

        var catalogs = new List<SetupCatalogDto>();
        foreach (var game in new[] { "F1_23", "F1_24", "F1_25" })
        {
            var catalog = await host.Client.GetFromJsonAsync<SetupCatalogDto>(
                $"/api/v1/setups/catalog?game={game}",
                PitWallJson.Options);
            Assert.NotNull(catalog);
            Assert.Equal(21, catalog.Parameters.Count);
            Assert.False(catalog.StepsVerified);
            Assert.Contains("临时步进", catalog.VerificationNote, StringComparison.Ordinal);
            Assert.Contains(catalog.Parameters, item => item.Name == "右前胎压" && item.Unit == "psi");
            Assert.Contains(catalog.Parameters, item => item.Name == "前轮垂直倾角" && item.Unit == "°" && item.Decimals == 2);
            Assert.Contains(catalog.Parameters, item => item.Name == "载油量" && item.Unit == "公斤");
            Assert.All(catalog.Parameters, item => Assert.False(item.StepsVerified));
            catalogs.Add(catalog);
        }

        Assert.Equal(
            catalogs[0].Parameters.Select(item => (item.Parameter, item.Name, item.Unit, item.Minimum, item.Maximum, item.Step)),
            catalogs[1].Parameters.Select(item => (item.Parameter, item.Name, item.Unit, item.Minimum, item.Maximum, item.Step)));
        Assert.Equal(
            catalogs[0].Parameters.Select(item => (item.Parameter, item.Name, item.Unit, item.Minimum, item.Maximum, item.Step)),
            catalogs[2].Parameters.Select(item => (item.Parameter, item.Name, item.Unit, item.Minimum, item.Maximum, item.Step)));
    }

    [Fact]
    public async Task Server_rejects_illegal_step_values_and_reports_field_and_range()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);

        var badLock = Request(SamePerformanceState.Enabled) with
        {
            LockedValues = new Dictionary<string, decimal> { ["RearSuspension"] = 42m },
        };
        var response = await PostAsync(host, bootstrap, origin, "/api/v1/setups/generate", badLock);
        var error = await HttpTestExtensions.ReadErrorAsync(response);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("SETUP_LOCK_INVALID", error.Code);
        Assert.Contains("后悬挂", error.Message, StringComparison.Ordinal);
        Assert.Contains("42", error.Message, StringComparison.Ordinal);

        var badCamber = Request(SamePerformanceState.Enabled) with
        {
            LockedValues = new Dictionary<string, decimal> { ["FrontCamber"] = -3.005m },
        };
        var camberResponse = await PostAsync(host, bootstrap, origin, "/api/v1/setups/generate", badCamber);
        Assert.Equal("SETUP_LOCK_INVALID", (await HttpTestExtensions.ReadErrorAsync(camberResponse)).Code);
    }

    private static GenerateSetupRequest Request(SamePerformanceState state) =>
        new(
            GameTitle.F1_25,
            "巴林国际赛道",
            "Race",
            "Balanced",
            false,
            state,
            null,
            null,
            null,
            0,
            0,
            0,
            null,
            new Dictionary<string, decimal>(),
            null);

    private static async Task<HttpResponseMessage> PostAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string path,
        object body)
    {
        using var request = HttpTestExtensions.CreateJsonRequest(HttpMethod.Post, path, body, bootstrap.CsrfToken, origin);
        return await host.Client.SendAsync(request);
    }
}
