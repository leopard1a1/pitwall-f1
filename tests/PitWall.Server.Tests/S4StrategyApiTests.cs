using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S4StrategyApiTests
{
    [Fact]
    public async Task Eight_combinations_generate_with_primary_backup_rules_and_rate_gate()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var cases = new (RaceKind Kind, RaceLength Length, int Laps)[]
        {
            (RaceKind.Sprint, RaceLength.FiveLaps, 5),
            (RaceKind.Sprint, RaceLength.Percent25, 20),
            (RaceKind.Sprint, RaceLength.Percent50, 40),
            (RaceKind.Sprint, RaceLength.Percent100, 80),
            (RaceKind.Race, RaceLength.FiveLaps, 5),
            (RaceKind.Race, RaceLength.Percent25, 20),
            (RaceKind.Race, RaceLength.Percent50, 40),
            (RaceKind.Race, RaceLength.Percent100, 80),
        };
        foreach (var (kind, length, laps) in cases)
        {
            var response = await PostAsync(host, bootstrap, origin, "/api/v1/strategies/generate", Request(kind, length, laps));
            var strategy = await response.Content.ReadFromJsonAsync<StrategyVersionDto>(PitWallJson.Options);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("主方案", strategy!.Primary.Role);
            Assert.Equal("备选方案", strategy.Backup.Role);
            Assert.Equal(laps, strategy.Primary.Stints[^1].EndLap);
            Assert.False(strategy.DegradationReliable);
            Assert.Equal("暂无可靠数据", strategy.DegradationSource);
            Assert.NotEmpty(strategy.MissingBasis);
            Assert.Equal("辅助估算，不保证游戏内效果。", strategy.Disclaimer);
            if (kind == RaceKind.Sprint) Assert.Contains("冲刺赛不强制进站", strategy.Primary.RuleNotes, StringComparison.Ordinal);
            if (laps == 5) Assert.Equal(0, strategy.Primary.StopCount);
            if (kind == RaceKind.Race && laps > 5) Assert.True(strategy.Primary.StopCount >= 1);
        }
    }

    [Fact]
    public async Task Manual_rate_is_reliable_and_strategies_append_versions_while_bad_inputs_are_rejected()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var request = Request(RaceKind.Race, RaceLength.Percent25, 20) with
        {
            ManualRateSeconds = 0.05m,
            ManualRateLow = 0.04m,
            ManualRateHigh = 0.06m,
            ManualRateLocked = true,
        };
        var previewResponse = await PostAsync(host, bootstrap, origin, "/api/v1/strategies/generate", request);
        var preview = await previewResponse.Content.ReadFromJsonAsync<StrategyVersionDto>(PitWallJson.Options);
        Assert.True(preview!.DegradationReliable);
        Assert.Equal(0.05m, preview.DegradationSecondsPerLap);
        Assert.Equal("手动倍率", preview.DegradationSource);
        Assert.Contains("已锁定", preview.DegradationReason, StringComparison.Ordinal);
        Assert.Equal(0, preview.VersionNumber);

        var unconfirmed = await PostAsync(host, bootstrap, origin, "/api/v1/strategies/generate",
            Request(RaceKind.Race, RaceLength.Percent25, 20) with { SamePerformance = SamePerformanceState.Unconfirmed });
        Assert.Equal(HttpStatusCode.Conflict, unconfirmed.StatusCode);
        Assert.Equal("SAME_PERFORMANCE_UNCONFIRMED", (await HttpTestExtensions.ReadErrorAsync(unconfirmed)).Code);
        var noPerformance = await PostAsync(host, bootstrap, origin, "/api/v1/strategies/generate",
            Request(RaceKind.Race, RaceLength.Percent25, 20) with { SamePerformance = SamePerformanceState.Disabled });
        Assert.Equal("PERFORMANCE_REQUIRED", (await HttpTestExtensions.ReadErrorAsync(noPerformance)).Code);
        var partialRate = await PostAsync(host, bootstrap, origin, "/api/v1/strategies/generate",
            request with { ManualRateHigh = null });
        Assert.Equal("RATE_INVALID", (await HttpTestExtensions.ReadErrorAsync(partialRate)).Code);
        var badRate = await PostAsync(host, bootstrap, origin, "/api/v1/strategies/generate",
            request with { ManualRateSeconds = 0.9m, ManualRateLow = 0.8m, ManualRateHigh = 1m });
        Assert.Equal(HttpStatusCode.BadRequest, badRate.StatusCode);

        var firstResponse = await PostAsync(host, bootstrap, origin, "/api/v1/strategies", request);
        var first = await firstResponse.Content.ReadFromJsonAsync<StrategyVersionDto>(PitWallJson.Options);
        Assert.Equal(1, first!.VersionNumber);
        Assert.Null(first.ParentVersionId);
        var secondResponse = await PostAsync(host, bootstrap, origin, "/api/v1/strategies", request with { StrategyId = first.StrategyId });
        var second = await secondResponse.Content.ReadFromJsonAsync<StrategyVersionDto>(PitWallJson.Options);
        Assert.Equal(2, second!.VersionNumber);
        Assert.Equal(first.Id, second.ParentVersionId);
        var history = await host.Client.GetFromJsonAsync<StrategyHistoryDto>(
            "/api/v1/strategies?game=F1_25&track=%E5%B7%B4%E6%9E%97%E5%9B%BD%E9%99%85%E8%B5%9B%E9%81%93",
            PitWallJson.Options);
        Assert.Equal(2, history!.Versions.Count);
        Assert.Empty(history.Diagnostics);
    }

    private static GenerateStrategyRequest Request(RaceKind kind, RaceLength length, int totalLaps) =>
        new(
            GameTitle.F1_25,
            kind,
            length,
            totalLaps,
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

