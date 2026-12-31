using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class G3TrackCatalogApiTests
{
    [Fact]
    public async Task F1_23_track_catalog_returns_26_tracks_characteristics_and_no_unverified_baselines()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();

        var catalog = await host.Client.GetFromJsonAsync<TrackCatalogDto>(
            "/api/v1/tracks/catalog?game=F1_23",
            PitWallJson.Options);

        Assert.NotNull(catalog);
        Assert.Equal(GameTitle.F1_23, catalog!.Game);
        Assert.Equal("f1-23-tracks/1", catalog.Version);
        Assert.Equal(26, catalog.Tracks.Count);
        Assert.Equal(3, catalog.Tracks.Count(track => track.IsAdditional));
        Assert.Equal(["上海国际赛车场", "保罗·里卡德赛道", "阿尔加维国际赛道"],
            catalog.Tracks.Where(track => track.IsAdditional).Select(track => track.Name).ToArray());
        Assert.Equal(0, catalog.DryBaselineCount);
        Assert.Equal(0, catalog.WetBaselineCount);
        Assert.All(catalog.Tracks, track =>
        {
            Assert.True(track.CharacteristicsComplete);
            Assert.Equal(12, track.Characteristics.Count(track => track.IsModelValue));
            Assert.Null(track.DryBaseline);
            Assert.Null(track.WetBaseline);
            Assert.Equal("暂无经核对的干地基准", track.DryBaselineNote);
            Assert.Equal("暂无经核对的湿地基准", track.WetBaselineNote);
            Assert.Contains("未做游戏内逐项核对", catalog.VerificationNote, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Track_catalog_keeps_other_games_on_their_legacy_lists_for_host_and_remote_reads()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        using var remote = host.CreateRemoteClient();

        foreach (var client in new[] { host.Client, remote })
        {
            var f1_25 = await client.GetFromJsonAsync<TrackCatalogDto>(
                "/api/v1/tracks/catalog?game=F1_25",
                PitWallJson.Options);
            Assert.Equal(6, f1_25!.Tracks.Count);
            Assert.Equal("legacy-tracks/1", f1_25.Version);
            Assert.Equal(
                ["巴林国际赛道", "上海国际赛车场", "银石", "蒙扎", "新加坡滨海湾", "未收录测试赛道"],
                f1_25.Tracks.Select(track => track.Name).ToArray());
            Assert.All(f1_25.Tracks, track => Assert.Empty(track.Characteristics));

            var f1_24 = await client.GetFromJsonAsync<TrackCatalogDto>(
                "/api/v1/tracks/catalog?game=F1_24",
                PitWallJson.Options);
            Assert.Equal(6, f1_24!.Tracks.Count);
        }

        var badGame = await host.Client.GetAsync("/api/v1/tracks/catalog?game=F1_22");
        Assert.Equal(HttpStatusCode.BadRequest, badGame.StatusCode);
    }

    [Fact]
    public async Task Setup_generation_rejects_a_track_from_another_game_and_accepts_the_f1_23_catalog()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);

        var legacyName = Request(GameTitle.F1_23, "银石");
        using var rejected = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/setups/generate",
            legacyName,
            bootstrap.CsrfToken,
            origin);
        var rejectedResponse = await host.Client.SendAsync(rejected);
        Assert.Equal(HttpStatusCode.BadRequest, rejectedResponse.StatusCode);
        Assert.Equal("TRACK_NOT_IN_CATALOG", (await HttpTestExtensions.ReadErrorAsync(rejectedResponse)).Code);

        var catalogTrack = Request(GameTitle.F1_23, "上海国际赛车场");
        using var accepted = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/setups/generate",
            catalogTrack,
            bootstrap.CsrfToken,
            origin);
        var acceptedResponse = await host.Client.SendAsync(accepted);
        Assert.Equal(HttpStatusCode.OK, acceptedResponse.StatusCode);
    }

    private static GenerateSetupRequest Request(GameTitle game, string trackName) =>
        new(
            game,
            trackName,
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
            null);
}
