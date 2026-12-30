using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class TelemetrySupportIntegrationTests
{
    [Fact]
    public async Task Default_host_rejects_local_plan_frames_before_any_codec_and_creates_no_session()
    {
        var game = GameTitle.F1_24;
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        Assert.True(bootstrap.TelemetryGames.Single(item => item.Game == GameTitle.F1_25).LiveTelemetryEnabled);
        Assert.EndsWith("本地方案", bootstrap.TelemetryGames.Single(item => item.Game == game).OptionLabel, StringComparison.Ordinal);
        var port = ReserveUdpPort();
        await SwitchGameAndPortAsync(host, bootstrap, game, port);
        await StartAsync(host, bootstrap);

        using var udp = new UdpClient();
        foreach (var frame in SessionFrames(game, uid: 7001))
        {
            await udp.SendAsync(frame, frame.Length, "127.0.0.1", port);
        }

        await WaitUntilAsync(
            async () => (await GetStatusAsync(host)).RejectedFrames >= 3,
            "three local-plan rejections");
        var status = await GetStatusAsync(host);
        Assert.True(status.Receiving);
        Assert.Equal(0, status.AcceptedFrames);
        Assert.Null(status.LastValidAt);
        Assert.Null(status.Session);
        Assert.NotEqual(TelemetryConnectionState.Connected, status.ConnectionState);
        Assert.Contains("本地方案", status.LastError, StringComparison.Ordinal);
        Assert.Contains("F1 24", status.LastError, StringComparison.Ordinal);
        Assert.DoesNotContain("F1 25 数据", status.LastError, StringComparison.Ordinal);
        Assert.Empty(ReadManifests(host));
    }

    [Fact]
    public async Task Promoted_f124_receives_own_frames_archives_with_f124_identity_and_rejects_other_games()
    {
        await using var host = await ServerTestHost.StartAsync(telemetrySupport: Promoted(GameTitle.F1_24));
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var support = bootstrap.TelemetryGames.Single(item => item.Game == GameTitle.F1_24);
        Assert.True(support.LiveTelemetryEnabled);
        Assert.Equal("F1 24 · 实时遥测", support.OptionLabel);
        Assert.True(bootstrap.TelemetryGames.Single(item => item.Game == GameTitle.F1_23).LiveTelemetryEnabled);
        var port = ReserveUdpPort();
        await SwitchGameAndPortAsync(host, bootstrap, GameTitle.F1_24, port);
        await StartAsync(host, bootstrap);

        using var udp = new UdpClient();
        var foreign = UdpFrameFactory.Session(uid: 8801);
        await udp.SendAsync(foreign, foreign.Length, "127.0.0.1", port);
        await WaitUntilAsync(async () => (await GetStatusAsync(host)).RejectedFrames >= 1, "foreign F1 25 rejection");
        var afterForeign = await GetStatusAsync(host);
        Assert.Equal(0, afterForeign.AcceptedFrames);
        Assert.Null(afterForeign.Session);

        const ulong uid = 8802;
        foreach (var frame in
            new[]
            {
                F124UdpFrames.Session(uid),
                F124UdpFrames.Status(uid, compound: 17, age: 3, fuel: 20f),
                F124UdpFrames.Laps(uid, currentLap: 2, lastLapMs: 90_500),
                F124UdpFrames.Laps(uid, currentLap: 3, lastLapMs: 91_234),
                F124UdpFrames.Classification(uid),
            })
        {
            await udp.SendAsync(frame, frame.Length, "127.0.0.1", port);
            await Task.Delay(20);
        }

        await WaitUntilAsync(async () => (await GetStatusAsync(host)).Session is { Complete: true }, "F1 24 completion");
        var status = await GetStatusAsync(host);
        Assert.Equal(5, status.AcceptedFrames);
        Assert.Equal(1, status.RejectedFrames);
        Assert.Equal("F1_24", status.Game.ToString());
        Assert.Equal("巴林国际赛道", status.Session!.TrackName);
        Assert.Equal("未确认场次（Race/Sprint）", status.Session.SessionType);
        Assert.Equal("中赛程（Medium）", status.Session.RaceLength);
        Assert.Equal((byte)17, status.Session.TyreCompound);
        Assert.Equal("C4", status.Session.TyreCompoundName);

        var manifest = Assert.Single(ReadManifests(host));
        Assert.Equal("F1_24", manifest.Game);
        Assert.Equal("巴林国际赛道", manifest.TrackName);
        Assert.Equal("未确认场次（Race/Sprint）", manifest.SessionType);
        Assert.Equal(StoredSessionStatus.Ended, manifest.Status);
        Assert.True(manifest.Simulated);
        Assert.Single(manifest.Laps);
        Assert.Contains(manifest.Events, item => item.Type == "FinalClassification");

        var detail = await host.Client.GetFromJsonAsync<SessionHistoryDetailDto>(
            $"/api/v1/history/{manifest.Id}",
            PitWallJson.Options);
        Assert.NotNull(detail);
        Assert.Equal(GameTitle.F1_24, detail.Session.Game);
        Assert.Equal("C4", Assert.Single(detail.Laps).TyreCompoundName);
    }

    [Fact]
    public async Task Promoted_f123_receives_own_frames_archives_with_f123_identity_and_rejects_other_games()
    {
        await using var host = await ServerTestHost.StartAsync(telemetrySupport: Promoted(GameTitle.F1_23));
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var support = bootstrap.TelemetryGames.Single(item => item.Game == GameTitle.F1_23);
        Assert.True(support.LiveTelemetryEnabled);
        Assert.Equal("F1 23 · 实时遥测", support.OptionLabel);
        Assert.False(bootstrap.TelemetryGames.Single(item => item.Game == GameTitle.F1_24).LiveTelemetryEnabled);
        var port = ReserveUdpPort();
        await SwitchGameAndPortAsync(host, bootstrap, GameTitle.F1_23, port);
        await StartAsync(host, bootstrap);

        using var udp = new UdpClient();
        var foreign = F124UdpFrames.Session(8803);
        await udp.SendAsync(foreign, foreign.Length, "127.0.0.1", port);
        await WaitUntilAsync(async () => (await GetStatusAsync(host)).RejectedFrames >= 1, "foreign F1 24 rejection");
        var afterForeign = await GetStatusAsync(host);
        Assert.Equal(0, afterForeign.AcceptedFrames);
        Assert.Null(afterForeign.Session);

        const ulong uid = 8804;
        foreach (var frame in
            new[]
            {
                F123UdpFrames.Session(uid),
                F123UdpFrames.Status(uid, compound: 18, age: 2, fuel: 19f),
                F123UdpFrames.Laps(uid, currentLap: 1, lastLapMs: 0),
                F123UdpFrames.Laps(uid, currentLap: 2, lastLapMs: 92_000),
                F123UdpFrames.Classification(uid),
            })
        {
            await udp.SendAsync(frame, frame.Length, "127.0.0.1", port);
            await Task.Delay(20);
        }

        await WaitUntilAsync(async () => (await GetStatusAsync(host)).Session is { Complete: true }, "F1 23 completion");
        var status = await GetStatusAsync(host);
        Assert.Equal(5, status.AcceptedFrames);
        Assert.Equal(1, status.RejectedFrames);
        Assert.Equal("保罗·里卡德", status.Session!.TrackName);
        Assert.Equal("未确认场次（R/R2/R3）", status.Session.SessionType);
        Assert.Equal("短赛程（Short）", status.Session.RaceLength);
        Assert.Equal("C3", status.Session.TyreCompoundName);

        var manifest = Assert.Single(ReadManifests(host));
        Assert.Equal("F1_23", manifest.Game);
        Assert.Equal("保罗·里卡德", manifest.TrackName);
        Assert.Equal("未确认场次（R/R2/R3）", manifest.SessionType);
        Assert.Equal("短赛程（Short）", manifest.RaceLength);
        Assert.Equal(StoredSessionStatus.Ended, manifest.Status);
        Assert.True(manifest.Simulated);
        Assert.Single(manifest.Laps);
        Assert.Contains(manifest.Events, item => item.Type == "FinalClassification");
    }

    [Fact]
    public async Task Both_promoted_games_keep_history_ownership_separate_and_f125_remains_unchanged()
    {
        await using var host = await ServerTestHost.StartAsync(
            telemetrySupport: Promoted(GameTitle.F1_24, GameTitle.F1_23));
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var port = ReserveUdpPort();
        using var udp = new UdpClient();

        await SwitchGameAndPortAsync(host, bootstrap, GameTitle.F1_24, port);
        await StartAsync(host, bootstrap);
        foreach (var frame in new[]
        {
            F124UdpFrames.Session(9101),
            F124UdpFrames.Laps(9101, 3, 91_234),
            F124UdpFrames.Classification(9101),
        })
        {
            await udp.SendAsync(frame, frame.Length, "127.0.0.1", port);
        }

        await WaitUntilAsync(async () => (await GetStatusAsync(host)).Session is { Complete: true }, "F1 24 archive");
        await StopAsync(host, bootstrap);

        await SwitchGameAndPortAsync(host, bootstrap, GameTitle.F1_23, port);
        await StartAsync(host, bootstrap);
        foreach (var frame in new[]
        {
            F123UdpFrames.Session(9102),
            F123UdpFrames.Laps(9102, 2, 92_000),
            F123UdpFrames.Classification(9102),
        })
        {
            await udp.SendAsync(frame, frame.Length, "127.0.0.1", port);
        }

        await WaitUntilAsync(async () => (await GetStatusAsync(host)).Session is { Complete: true }, "F1 23 archive");
        await StopAsync(host, bootstrap);

        var manifests = ReadManifests(host).OrderBy(item => item.Game).ToArray();
        Assert.Equal(2, manifests.Length);
        Assert.Equal(["F1_23", "F1_24"], manifests.Select(item => item.Game));
        Assert.Equal("保罗·里卡德", manifests[0].TrackName);
        Assert.Equal("巴林国际赛道", manifests[1].TrackName);
        Assert.All(manifests, item => Assert.True(item.Simulated));
        Assert.All(manifests, item => Assert.NotEqual("F1_25", item.Game));
    }

    [Fact]
    public async Task Rolled_back_new_game_stays_local_plan_even_when_a_real_capture_flag_remains()
    {
        var rolledBack = new TelemetrySupportCatalog(TelemetrySupportCatalog.Default.Games.Select(entry =>
            entry.Game == GameTitle.F1_24
                ? entry with
                {
                    SupportKind = TelemetrySupportKind.LocalPlan,
                    SyntheticFrameVerified = false,
                    RealCaptureSigned = true,
                    EvidenceReference = "docs/verification/1.0.1/f1-24.md",
                }
                : entry));
        await using var host = await ServerTestHost.StartAsync(telemetrySupport: rolledBack);
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var support = bootstrap.TelemetryGames.Single(item => item.Game == GameTitle.F1_24);
        Assert.Equal(TelemetrySupportKind.LocalPlan, support.SupportKind);
        Assert.False(support.LiveTelemetryEnabled);
        Assert.Equal("F1 24 · 本地方案", support.OptionLabel);
        var port = ReserveUdpPort();
        await SwitchGameAndPortAsync(host, bootstrap, GameTitle.F1_24, port);
        await StartAsync(host, bootstrap);

        using var udp = new UdpClient();
        foreach (var frame in SessionFrames(GameTitle.F1_24, uid: 9301))
        {
            await udp.SendAsync(frame, frame.Length, "127.0.0.1", port);
        }

        await WaitUntilAsync(async () => (await GetStatusAsync(host)).RejectedFrames >= 3, "rolled-back rejections");
        var status = await GetStatusAsync(host);
        Assert.Equal(0, status.AcceptedFrames);
        Assert.Null(status.LastValidAt);
        Assert.Null(status.Session);
        Assert.Contains("本地方案", status.LastError, StringComparison.Ordinal);
        Assert.Empty(ReadManifests(host));
    }

    private static TelemetrySupportCatalog Promoted(params GameTitle[] games) =>
        new(TelemetrySupportCatalog.Default.Games.Select(entry =>
            entry.Game != GameTitle.F1_25 && games.Contains(entry.Game)
                ? entry with
                {
                    SupportKind = TelemetrySupportKind.LiveTelemetry,
                    SyntheticFrameVerified = true,
                    RealCaptureSigned = true,
                    EvidenceReference = $"docs/verification/1.0.1/f1-{entry.Game.ToString().Replace("F1_", string.Empty)}.md",
                }
                : entry));

    private static IEnumerable<byte[]> SessionFrames(GameTitle game, ulong uid) => game switch
    {
        GameTitle.F1_24 =>
        [
            F124UdpFrames.Session(uid),
            F124UdpFrames.Laps(uid, 3, 91_234),
            F124UdpFrames.Status(uid),
        ],
        GameTitle.F1_23 =>
        [
            F123UdpFrames.Session(uid),
            F123UdpFrames.Laps(uid, 2, 92_000),
            F123UdpFrames.Status(uid),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };

    private static async Task SwitchGameAndPortAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        GameTitle game,
        int port)
    {
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var current = (await host.Client.GetFromJsonAsync<SettingsDto>("/api/v1/host/settings", PitWallJson.Options))!;
        var next = current with { DefaultGame = game, TelemetryPort = port };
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
    }

    private static async Task StartAsync(ServerTestHost host, BootstrapResponse bootstrap)
    {
        using var request = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/host/telemetry/start",
            new { },
            bootstrap.CsrfToken,
            host.BaseUri.GetLeftPart(UriPartial.Authority));
        var response = await host.Client.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task StopAsync(ServerTestHost host, BootstrapResponse bootstrap)
    {
        using var request = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/host/telemetry/stop",
            new { },
            bootstrap.CsrfToken,
            host.BaseUri.GetLeftPart(UriPartial.Authority));
        var response = await host.Client.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<TelemetryStatusDto> GetStatusAsync(ServerTestHost host)
    {
        var response = await host.Client.GetAsync("/api/v1/telemetry/status");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TelemetryStatusDto>(PitWallJson.Options))!;
    }

    private static IReadOnlyList<SessionManifest> ReadManifests(ServerTestHost host) =>
        new SessionStore(new DataDirectoryLayout(host.DataRoot), new AtomicFileWriter()).List(out _);

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string description)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(6);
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
}
