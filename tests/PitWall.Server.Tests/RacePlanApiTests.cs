using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using PitWall.Contracts;
using PitWall.Engine;
using PitWall.Server.Telemetry;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class RacePlanApiTests
{
    private const string Track = "巴林国际赛道";
    private const ulong Uid = 88;

    [Fact]
    public async Task Race_plan_appends_only_on_material_change_supports_locks_restore_and_auto_evaluation()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);

        var initial = await WaitForStateAsync(host, state => state.Current is { Status: RacePlanStatus.Waiting });
        Assert.True(initial.Ready);
        Assert.Null(initial.NotReadyReason);
        var v1 = initial.Current!;
        Assert.Equal(1, v1.VersionNumber);
        Assert.Null(v1.ParentVersionId);
        Assert.Equal(strategy.Id, v1.BaseStrategyVersionId);
        Assert.Equal(1, v1.BasePreparedPlanRevision);
        Assert.Equal(RacePlanEngine.FixedDisclaimer, v1.Disclaimer);
        Assert.Null(v1.WindowStart);
        Assert.Empty(v1.LockedFields);
        Assert.Single(initial.History);
        Assert.Contains(RacePlanEngine.PitWindowLock, initial.SupportedLocks);

        var noChange = await EvaluateAsync(host, bootstrap, origin);
        Assert.False(noChange.CreatedNewVersion);
        Assert.Equal(v1.Id, noChange.Current!.Id);
        Assert.Single(noChange.History);

        using (var invalidLock = await PostAsync(
                   host,
                   bootstrap,
                   origin,
                   "/api/v1/race-plan/locks",
                   new { lockedFields = new[] { "bogus" } }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalidLock.StatusCode);
            Assert.Equal("RACE_PLAN_LOCK_INVALID", (await HttpTestExtensions.ReadErrorAsync(invalidLock)).Code);
        }

        using (var unavailable = await PostAsync(
                   host,
                   bootstrap,
                   origin,
                   "/api/v1/race-plan/locks",
                   new { lockedFields = new[] { "pitWindow" } }))
        {
            Assert.Equal(HttpStatusCode.Conflict, unavailable.StatusCode);
            Assert.Equal("RACE_PLAN_LOCK_UNAVAILABLE", (await HttpTestExtensions.ReadErrorAsync(unavailable)).Code);
        }

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 3));
        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, compound: 17, tyreAge: 3, fuelKg: 20f));
        var onPlanState = await WaitForStateAsync(
            host,
            state => state.Current is { Status: RacePlanStatus.OnPlan } current &&
                     current.WindowStart == 9 &&
                     current.CurrentLap == 3);
        var v2 = onPlanState.Current!;
        Assert.Equal(10, v2.PlannedPitLap);
        Assert.Equal(11, v2.WindowEnd);
        Assert.Equal("Auto", v2.Source);
        Assert.Equal(CompoundName(strategy.Primary.Stints[0].Compound), v2.TyreCompound);
        Assert.Equal(3, v2.ExpectedTyreAge);
        Assert.Equal(v2.VersionNumber, onPlanState.History.Count);

        var beforeLock = await GetStateAsync(host);
        var locked = await LockAsync(host, bootstrap, origin, ["pitWindow"]);
        Assert.True(locked.CreatedNewVersion);
        var v3 = locked.Current!;
        Assert.Equal("lock", v3.Trigger);
        Assert.Equal("Manual", v3.Source);
        Assert.Equal("pitWindow", Assert.Single(v3.LockedFields));
        Assert.Equal(beforeLock.Current!.Id, v3.ParentVersionId);
        Assert.Equal(9, v3.WindowStart);
        Assert.Equal(11, v3.WindowEnd);

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 5));
        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, compound: 17, tyreAge: 10, fuelKg: 20f));
        var blockedState = await WaitForStateAsync(
            host,
            state => state.Current is { Status: RacePlanStatus.ManualDecision } current &&
                     current.CurrentLap == 5);
        var v4 = blockedState.Current!;
        Assert.True(v4.VersionNumber > v3.VersionNumber);
        Assert.Equal("tyre-age", v4.Trigger);
        Assert.Equal("Auto", v4.Source);
        Assert.Equal("pitWindow", Assert.Single(v4.LockedFields));
        Assert.Equal(9, v4.WindowStart);
        Assert.Equal(11, v4.WindowEnd);
        Assert.Contains(v4.BlockedChanges, item => item.Contains("已锁定，保持第 9–11 圈", StringComparison.Ordinal));
        Assert.Contains(v4.BlockedChanges, item => item.Contains("锁定未被自动解除", StringComparison.Ordinal));

        var beforeUnlock = await GetStateAsync(host);
        var unlocked = await LockAsync(host, bootstrap, origin, []);
        Assert.True(unlocked.CreatedNewVersion);
        var v5 = unlocked.Current!;
        Assert.Equal("unlock", v5.Trigger);
        Assert.Empty(v5.LockedFields);
        Assert.Equal(beforeUnlock.Current!.Id, v5.ParentVersionId);
        Assert.Equal(beforeUnlock.Current.Status, v5.Status);
        Assert.Equal(beforeUnlock.Current.BlockedChanges, v5.BlockedChanges);

        var manual = await EvaluateAsync(host, bootstrap, origin);
        Assert.True(manual.CreatedNewVersion);
        var v6 = manual.Current!;
        Assert.Equal("manual", v6.Trigger);
        Assert.Equal("Manual", v6.Source);
        Assert.Equal(RacePlanStatus.PitDue, v6.Status);
        Assert.Equal(5, v6.WindowStart);
        Assert.Equal(6, v6.WindowEnd);
        Assert.Empty(v6.LockedFields);
        Assert.Empty(v6.BlockedChanges);
        Assert.Equal(v5.Id, v6.ParentVersionId);

        var again = await EvaluateAsync(host, bootstrap, origin);
        Assert.False(again.CreatedNewVersion);
        await Task.Delay(600);
        var stable = await GetStateAsync(host);
        Assert.Equal(again.History.Count, stable.History.Count);
        Assert.Equal(v6.Id, stable.Current!.Id);

        var locked2 = await LockAsync(host, bootstrap, origin, ["pitWindow"]);
        Assert.True(locked2.CreatedNewVersion);
        var v7 = locked2.Current!;
        Assert.Equal(5, v7.WindowStart);
        Assert.Equal(6, v7.WindowEnd);
        Assert.Equal("pitWindow", Assert.Single(v7.LockedFields));

        using (var conflict = await RestoreAsync(host, bootstrap, origin, v2.Id))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            Assert.Equal("RACE_PLAN_LOCK_CONFLICT", (await HttpTestExtensions.ReadErrorAsync(conflict)).Code);
        }

        var afterConflict = await GetStateAsync(host);
        Assert.Equal(v7.Id, afterConflict.Current!.Id);

        var unlock2 = await LockAsync(host, bootstrap, origin, []);
        Assert.True(unlock2.CreatedNewVersion);
        var beforeRestore = await GetStateAsync(host);
        var restoreResponse = await RestoreResponseAsync(host, bootstrap, origin, v2.Id);
        Assert.Equal(HttpStatusCode.OK, restoreResponse.StatusCode);
        var restored = await restoreResponse.Content.ReadFromJsonAsync<RacePlanStateDto>(PitWallJson.Options);
        Assert.True(restored!.CreatedNewVersion);
        var vRestore = restored.Current!;
        Assert.Equal("Restore", vRestore.Source);
        Assert.Equal("restore", vRestore.Trigger);
        Assert.Equal(beforeRestore.Current!.Id, vRestore.ParentVersionId);
        Assert.Equal(v2.Status, vRestore.Status);
        Assert.Equal(v2.WindowStart, vRestore.WindowStart);
        Assert.Equal(v2.WindowEnd, vRestore.WindowEnd);
        Assert.Equal(v2.Action, vRestore.Action);
        Assert.Equal(v2.CurrentLap, vRestore.CurrentLap);
        Assert.Empty(vRestore.LockedFields);
        Assert.Contains("恢复旧版 v2", vRestore.Reason, StringComparison.Ordinal);

        await Task.Delay(700);
        var afterRestore = await GetStateAsync(host);
        Assert.Equal(vRestore.Id, afterRestore.Current!.Id);
        Assert.Equal(restored.History.Count, afterRestore.History.Count);
        Assert.Equal(afterRestore.Current.VersionNumber, afterRestore.History.Count);
        Assert.Equal(
            afterRestore.History.Count,
            afterRestore.History.Select(item => item.VersionNumber).Distinct().Count());
        Assert.Equal(
            afterRestore.History.Count,
            afterRestore.History.Select(item => item.Id).Distinct().Count());

        using var unknownRestore = await RestoreAsync(host, bootstrap, origin, "does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, unknownRestore.StatusCode);
        Assert.Equal("RACE_PLAN_VERSION_NOT_FOUND", (await HttpTestExtensions.ReadErrorAsync(unknownRestore)).Code);
    }

    [Fact]
    public async Task Udp_pit_status_frames_append_opponent_and_player_versions_without_duplicate_or_plan_change()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);
        await WaitForStateAsync(host, state => state.Current is { VersionNumber: 1 });

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 3));
        var baselineState = await WaitForStateAsync(
            host,
            state => state.Current is { Status: RacePlanStatus.OnPlan, CurrentLap: 3 });
        var baseline = baselineState.Current!;
        Assert.Equal(10, baseline.PlannedPitLap);
        Assert.Equal(9, baseline.WindowStart);
        Assert.Equal(11, baseline.WindowEnd);
        Assert.DoesNotContain(baseline.Advisories, item => item.Contains("维修区状态事件", StringComparison.Ordinal));

        await SendAsync(
            udp,
            link.Port,
            UdpFrameFactory.Laps(
                Uid,
                currentLap: 3,
                opponentPitCar: 5,
                opponentPitStatus: 1,
                opponentPitStops: 1));
        var opponentState = await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "opponent-pit" } current &&
                     current.Advisories.Any(item =>
                         item.Contains("1 次对手进入维修区状态事件", StringComparison.Ordinal)));
        var opponentVersion = opponentState.Current!;
        Assert.True(opponentVersion.VersionNumber > baseline.VersionNumber);
        Assert.Equal(baseline.Id, opponentVersion.ParentVersionId);
        Assert.Equal("Auto", opponentVersion.Source);
        Assert.Equal(baseline.PlannedPitLap, opponentVersion.PlannedPitLap);
        Assert.Equal(baseline.WindowStart, opponentVersion.WindowStart);
        Assert.Equal(baseline.WindowEnd, opponentVersion.WindowEnd);
        Assert.Contains(
            opponentVersion.Advisories,
            item => item.Contains("不推断对手策略", StringComparison.Ordinal));
        Assert.DoesNotContain(
            opponentVersion.Advisories,
            item => item.Contains("玩家进入维修区状态事件", StringComparison.Ordinal));
        var opponentSession = host.Services.GetRequiredService<TelemetryRuntime>().GetStatus().Session!;
        Assert.Equal(new TelemetryPitEntryDto(5, 1, 1), Assert.Single(opponentSession.OpponentPitEntries!));
        Assert.Empty(opponentSession.PlayerPitEntries!);

        await SendAsync(
            udp,
            link.Port,
            UdpFrameFactory.Laps(
                Uid,
                currentLap: 3,
                opponentPitCar: 5,
                opponentPitStatus: 1,
                opponentPitStops: 1,
                playerPitStatus: 1,
                playerPitStops: 1));
        var playerState = await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "player-pit" } current &&
                     current.Advisories.Any(item =>
                         item.Contains("玩家进入维修区状态事件（记录 1 次）", StringComparison.Ordinal)));
        var playerVersion = playerState.Current!;
        Assert.True(playerVersion.VersionNumber > opponentVersion.VersionNumber);
        Assert.Equal(opponentVersion.Id, playerVersion.ParentVersionId);
        Assert.Equal("Auto", playerVersion.Source);
        Assert.Equal(baseline.PlannedPitLap, playerVersion.PlannedPitLap);
        Assert.Equal(baseline.WindowStart, playerVersion.WindowStart);
        Assert.Equal(baseline.WindowEnd, playerVersion.WindowEnd);
        Assert.Contains(
            playerVersion.Advisories,
            item => item.Contains("1 次对手进入维修区状态事件", StringComparison.Ordinal));
        var playerSession = host.Services.GetRequiredService<TelemetryRuntime>().GetStatus().Session!;
        Assert.Equal(new TelemetryPitEntryDto(0, 1, 1), Assert.Single(playerSession.PlayerPitEntries!));
        Assert.Equal(new TelemetryPitEntryDto(5, 1, 1), Assert.Single(playerSession.OpponentPitEntries!));

        var beforeDuplicate = await GetStateAsync(host);
        await SendAsync(
            udp,
            link.Port,
            UdpFrameFactory.Laps(
                Uid,
                currentLap: 3,
                opponentPitCar: 5,
                opponentPitStatus: 1,
                opponentPitStops: 1,
                playerPitStatus: 1,
                playerPitStops: 1));
        await Task.Delay(700);
        var afterDuplicate = await GetStateAsync(host);
        Assert.Equal(beforeDuplicate.History.Count, afterDuplicate.History.Count);
        Assert.Equal(playerVersion.Id, afterDuplicate.Current!.Id);
    }

    [Fact]
    public async Task Udp_lap_advance_appends_one_lap_complete_version_per_new_lap()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);
        await WaitForStateAsync(host, state => state.Current is { VersionNumber: 1 });

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 3));
        var lap3State = await WaitForStateAsync(
            host,
            state => state.Current is { Status: RacePlanStatus.OnPlan, CurrentLap: 3 });
        var lap3 = lap3State.Current!;
        Assert.Equal(10, lap3.PlannedPitLap);
        Assert.Equal(9, lap3.WindowStart);
        Assert.Equal(11, lap3.WindowEnd);

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 4));
        var lap4State = await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "lap-complete", CurrentLap: 4, Status: RacePlanStatus.OnPlan });
        var lap4 = lap4State.Current!;
        Assert.True(lap4.VersionNumber > lap3.VersionNumber);
        Assert.Equal(lap3.Id, lap4.ParentVersionId);
        Assert.Equal("Auto", lap4.Source);
        Assert.Equal(lap3.PlannedPitLap, lap4.PlannedPitLap);
        Assert.Equal(lap3.WindowStart, lap4.WindowStart);
        Assert.Equal(lap3.WindowEnd, lap4.WindowEnd);
        Assert.Empty(lap4.Advisories);

        var beforeDuplicate = await GetStateAsync(host);
        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 4));
        await Task.Delay(700);
        var afterDuplicate = await GetStateAsync(host);
        Assert.Equal(beforeDuplicate.History.Count, afterDuplicate.History.Count);
        Assert.Equal(lap4.Id, afterDuplicate.Current!.Id);

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 5));
        var lap5State = await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "lap-complete", CurrentLap: 5, Status: RacePlanStatus.OnPlan });
        var lap5 = lap5State.Current!;
        Assert.True(lap5.VersionNumber > lap4.VersionNumber);
        Assert.Equal(lap4.Id, lap5.ParentVersionId);
        Assert.Equal("Auto", lap5.Source);
        Assert.Equal(lap4.PlannedPitLap, lap5.PlannedPitLap);
        Assert.Equal(lap4.WindowStart, lap5.WindowStart);
        Assert.Equal(lap4.WindowEnd, lap5.WindowEnd);
        Assert.Empty(lap5.Advisories);
    }

    [Fact]
    public async Task Udp_retirement_events_append_versions_for_opponent_and_player_once_per_car()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);
        await WaitForStateAsync(host, state => state.Current is { VersionNumber: 1 });

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 3));
        var baselineState = await WaitForStateAsync(
            host,
            state => state.Current is { Status: RacePlanStatus.OnPlan, CurrentLap: 3 });
        var baseline = baselineState.Current!;
        Assert.Equal(10, baseline.PlannedPitLap);
        Assert.Equal(9, baseline.WindowStart);
        Assert.Equal(11, baseline.WindowEnd);

        await SendAsync(udp, link.Port, UdpFrameFactory.Event(Uid, "RTMT", first: 5, second: 1));
        var opponentState = await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "opponent-retirement" } current &&
                     current.Advisories.Any(item =>
                         item.Contains("1 次对手退赛事件", StringComparison.Ordinal)));
        var opponentVersion = opponentState.Current!;
        Assert.True(opponentVersion.VersionNumber > baseline.VersionNumber);
        Assert.Equal(baseline.Id, opponentVersion.ParentVersionId);
        Assert.Equal("Auto", opponentVersion.Source);
        Assert.Equal(baseline.PlannedPitLap, opponentVersion.PlannedPitLap);
        Assert.Equal(baseline.WindowStart, opponentVersion.WindowStart);
        Assert.Equal(baseline.WindowEnd, opponentVersion.WindowEnd);
        Assert.DoesNotContain(
            opponentVersion.Advisories,
            item => item.Contains("玩家退赛事件", StringComparison.Ordinal));
        var opponentSession = host.Services.GetRequiredService<TelemetryRuntime>().GetStatus().Session!;
        Assert.Equal(
            new TelemetryRetirementDto(5, false, 1, 1),
            Assert.Single(opponentSession.Retirements!));

        await SendAsync(udp, link.Port, UdpFrameFactory.Event(Uid, "RTMT", first: 0, second: 2));
        var playerState = await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "player-retirement" } current &&
                     current.Advisories.Any(item =>
                         item.Contains("玩家退赛事件（记录 1 次）", StringComparison.Ordinal)));
        var playerVersion = playerState.Current!;
        Assert.True(playerVersion.VersionNumber > opponentVersion.VersionNumber);
        Assert.Equal(opponentVersion.Id, playerVersion.ParentVersionId);
        Assert.Equal("Auto", playerVersion.Source);
        Assert.Equal(baseline.PlannedPitLap, playerVersion.PlannedPitLap);
        Assert.Equal(baseline.WindowStart, playerVersion.WindowStart);
        Assert.Equal(baseline.WindowEnd, playerVersion.WindowEnd);
        Assert.Contains(
            playerVersion.Advisories,
            item => item.Contains("1 次对手退赛事件", StringComparison.Ordinal));
        var sessionWithBoth = host.Services.GetRequiredService<TelemetryRuntime>().GetStatus().Session!;
        Assert.Collection(
            sessionWithBoth.Retirements!,
            item => Assert.Equal(new TelemetryRetirementDto(5, false, 1, 1), item),
            item => Assert.Equal(new TelemetryRetirementDto(0, true, 2, 2), item));

        var beforeDuplicate = await GetStateAsync(host);
        await SendAsync(udp, link.Port, UdpFrameFactory.Event(Uid, "RTMT", first: 5, second: 1));
        await SendAsync(udp, link.Port, UdpFrameFactory.Event(Uid, "RTMT", first: 0, second: 2));
        await Task.Delay(700);
        var afterDuplicate = await GetStateAsync(host);
        Assert.Equal(beforeDuplicate.History.Count, afterDuplicate.History.Count);
        Assert.Equal(playerVersion.Id, afterDuplicate.Current!.Id);
        Assert.Equal(
            2,
            host.Services.GetRequiredService<TelemetryRuntime>().GetStatus().Session!.Retirements!.Count);
    }

    [Fact]
    public async Task Udp_low_fuel_reading_appends_one_fuel_margin_version_without_changing_plan_window()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        Assert.Equal(1.8m, strategy.FuelPerLapKg);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);
        await WaitForStateAsync(host, state => state.Current is { VersionNumber: 1 });

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 3));
        var baselineState = await WaitForStateAsync(
            host,
            state => state.Current is { Status: RacePlanStatus.OnPlan, CurrentLap: 3 });
        var baseline = baselineState.Current!;
        Assert.Equal(10, baseline.PlannedPitLap);
        Assert.Equal(9, baseline.WindowStart);
        Assert.Equal(11, baseline.WindowEnd);
        Assert.Empty(baseline.Advisories);

        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, compound: 17, tyreAge: 3, fuelKg: 10f));
        var lowState = await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "fuel-margin" } current &&
                     current.Advisories.Any(item =>
                         item.Contains("燃油余量低于策略计划的工程估算", StringComparison.Ordinal)));
        var low = lowState.Current!;
        Assert.True(low.VersionNumber > baseline.VersionNumber);
        Assert.Equal(baseline.Id, low.ParentVersionId);
        Assert.Equal("Auto", low.Source);
        Assert.Equal(RacePlanStatus.OnPlan, low.Status);
        Assert.Equal(baseline.PlannedPitLap, low.PlannedPitLap);
        Assert.Equal(baseline.WindowStart, low.WindowStart);
        Assert.Equal(baseline.WindowEnd, low.WindowEnd);
        Assert.Contains(
            low.Advisories,
            item => item.Contains("未按实际单圈消耗校正", StringComparison.Ordinal));

        var beforeDuplicate = await GetStateAsync(host);
        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, compound: 17, tyreAge: 3, fuelKg: 10f));
        await Task.Delay(700);
        var afterDuplicate = await GetStateAsync(host);
        Assert.Equal(beforeDuplicate.History.Count, afterDuplicate.History.Count);
        Assert.Equal(low.Id, afterDuplicate.Current!.Id);
    }

    [Fact]
    public async Task Udp_actual_fuel_sample_median_precedes_planned_rate_in_fuel_margin_advisory()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        Assert.Equal(1.8m, strategy.FuelPerLapKg);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);
        await WaitForStateAsync(host, state => state.Current is { VersionNumber: 1 });

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 2));
        var baselineState = await WaitForStateAsync(
            host,
            state => state.Current is { Status: RacePlanStatus.OnPlan, CurrentLap: 2 });
        var baseline = baselineState.Current!;
        Assert.Equal(10, baseline.PlannedPitLap);
        Assert.Equal(9, baseline.WindowStart);
        Assert.Equal(11, baseline.WindowEnd);

        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, fuelKg: 30f));
        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 3));
        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, fuelKg: 27.9f));
        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 4));
        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, fuelKg: 25.8f));
        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 5));
        var actualState = await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "fuel-margin", CurrentLap: 5 } current &&
                     current.Advisories.Any(item =>
                         item.Contains("燃油余量低于最近实际单圈消耗的工程估算", StringComparison.Ordinal)));
        var actual = actualState.Current!;
        Assert.Equal("Auto", actual.Source);
        Assert.Equal(RacePlanStatus.OnPlan, actual.Status);
        Assert.Equal(baseline.PlannedPitLap, actual.PlannedPitLap);
        Assert.Equal(baseline.WindowStart, actual.WindowStart);
        Assert.Equal(baseline.WindowEnd, actual.WindowEnd);
        Assert.Contains(
            actual.Advisories,
            item => item.Contains("中位数 2.10 kg/圈", StringComparison.Ordinal) &&
                    item.Contains("按剩余 15 圈估算约需 32.0 kg", StringComparison.Ordinal));
        Assert.DoesNotContain(
            actual.Advisories,
            item => item.Contains("策略计划的工程估算", StringComparison.Ordinal));
        var session = host.Services.GetRequiredService<TelemetryRuntime>().GetStatus().Session!;
        Assert.Equal(new decimal[] { 2.1m, 2.1m }, session.RecentFuelSamplesKgPerLap);

        var beforeDuplicate = await GetStateAsync(host);
        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, fuelKg: 25.8f));
        await Task.Delay(700);
        var afterDuplicate = await GetStateAsync(host);
        Assert.Equal(beforeDuplicate.History.Count, afterDuplicate.History.Count);
        Assert.Equal(actual.Id, afterDuplicate.Current!.Id);
    }

    [Fact]
    public async Task Configured_actual_fuel_max_sample_ignores_high_consumption_laps()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var current = await host.Client.GetFromJsonAsync<SettingsDto>("/api/v1/host/settings", PitWallJson.Options);
        using (var update = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Put,
                   "/api/v1/host/settings",
                   new UpdateSettingsRequest(
                       current!.Revision,
                       current.DefaultGame,
                       current.WebPort,
                       current.TelemetryPort,
                       current.ListenScope,
                       current.AutoSwitchToLive,
                       current.LastReceiveEnabled,
                       new RacePlanThresholds(FuelSampleMaxKgPerLap: 1.5m)),
                   bootstrap.CsrfToken,
                   origin))
        {
            var response = await host.Client.SendAsync(update);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);
        await WaitForStateAsync(host, state => state.Current is { VersionNumber: 1 });

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 2));
        await WaitForStateAsync(host, state => state.Current is { Status: RacePlanStatus.OnPlan, CurrentLap: 2 });
        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, fuelKg: 30f));
        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 3));
        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, fuelKg: 27.9f));
        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 4));
        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, fuelKg: 25.8f));
        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 5));

        var state = await WaitForStateAsync(
            host,
            plan => plan.Current is { Trigger: "fuel-margin", CurrentLap: 5 } version &&
                    version.Advisories.Any(item =>
                        item.Contains("燃油余量低于策略计划的工程估算", StringComparison.Ordinal)));
        var fuelVersion = state.Current!;
        Assert.Equal(RacePlanStatus.OnPlan, fuelVersion.Status);
        Assert.DoesNotContain(
            fuelVersion.Advisories,
            item => item.Contains("最近实际单圈消耗的工程估算", StringComparison.Ordinal));
        var session = host.Services.GetRequiredService<TelemetryRuntime>().GetStatus().Session!;
        Assert.Empty(session.RecentFuelSamplesKgPerLap!);
    }

    [Fact]
    public async Task Udp_three_slow_valid_laps_append_one_pace_deviation_version_without_changing_plan_window()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        Assert.Equal(90m, strategy.BaseLapSeconds);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);
        await WaitForStateAsync(host, state => state.Current is { VersionNumber: 1 });

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 2));
        var baselineState = await WaitForStateAsync(
            host,
            state => state.Current is { Status: RacePlanStatus.OnPlan, CurrentLap: 2 });
        var baseline = baselineState.Current!;
        Assert.Equal(10, baseline.PlannedPitLap);
        Assert.Equal(9, baseline.WindowStart);
        Assert.Equal(11, baseline.WindowEnd);

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 3, lastLapMs: 92_700));
        await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "lap-complete", CurrentLap: 3, Status: RacePlanStatus.OnPlan });

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 4, lastLapMs: 92_800));
        var lap4State = await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "lap-complete", CurrentLap: 4, Status: RacePlanStatus.OnPlan });
        var lap4 = lap4State.Current!;

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 5, lastLapMs: 92_900));
        var paceState = await WaitForStateAsync(
            host,
            state => state.Current is { Trigger: "pace-deviation", CurrentLap: 5 } current &&
                     current.Advisories.Any(item =>
                         item.Contains("最近 3 个有效圈平均 92.80 秒", StringComparison.Ordinal)));
        var pace = paceState.Current!;
        Assert.True(pace.VersionNumber > lap4.VersionNumber);
        Assert.Equal(lap4.Id, pace.ParentVersionId);
        Assert.Equal("Auto", pace.Source);
        Assert.Equal(RacePlanStatus.OnPlan, pace.Status);
        Assert.Equal(baseline.PlannedPitLap, pace.PlannedPitLap);
        Assert.Equal(baseline.WindowStart, pace.WindowStart);
        Assert.Equal(baseline.WindowEnd, pace.WindowEnd);
        Assert.Contains(
            pace.Advisories,
            item => item.Contains("慢于策略基准圈速 90.00 秒约 2.80 秒", StringComparison.Ordinal) &&
                    item.Contains("未剔除交通/安全车/天气", StringComparison.Ordinal));
        Assert.Equal(
            new uint[] { 92_700, 92_800, 92_900 },
            host.Services.GetRequiredService<TelemetryRuntime>().GetStatus().Session!.RecentValidLapTimesMs);

        var beforeDuplicate = await GetStateAsync(host);
        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 5, lastLapMs: 92_900));
        await Task.Delay(700);
        var afterDuplicate = await GetStateAsync(host);
        Assert.Equal(beforeDuplicate.History.Count, afterDuplicate.History.Count);
        Assert.Equal(pace.Id, afterDuplicate.Current!.Id);
    }

    [Fact]
    public async Task Race_plan_is_not_ready_without_session_and_confirmed_lan_device_can_read_and_evaluate()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);

        var notReady = await GetStateAsync(host);
        Assert.False(notReady.Ready);
        Assert.Null(notReady.Current);
        Assert.Empty(notReady.History);
        Assert.Contains("尚未开始接收", notReady.NotReadyReason ?? string.Empty, StringComparison.Ordinal);
        using (var lockNotReady = await PostAsync(
                   host,
                   bootstrap,
                   origin,
                   "/api/v1/race-plan/locks",
                   new { lockedFields = new[] { "pitWindow" } }))
        {
            Assert.Equal(HttpStatusCode.Conflict, lockNotReady.StatusCode);
            Assert.Equal("RACE_PLAN_NOT_READY", (await HttpTestExtensions.ReadErrorAsync(lockNotReady)).Code);
        }

        using (var restoreNotReady = await RestoreAsync(host, bootstrap, origin, "x"))
        {
            Assert.Equal(HttpStatusCode.Conflict, restoreNotReady.StatusCode);
            Assert.Equal("RACE_PLAN_NOT_READY", (await HttpTestExtensions.ReadErrorAsync(restoreNotReady)).Code);
        }

        using (var missingCsrf = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Post,
                   "/api/v1/race-plan/evaluate",
                   new { },
                   null,
                   origin))
        {
            var response = await host.Client.SendAsync(missingCsrf);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("CSRF_REJECTED", (await HttpTestExtensions.ReadErrorAsync(response)).Code);
        }

        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);
        var hostState = await WaitForStateAsync(host, state => state.Current is not null);
        Assert.True(hostState.Ready);
        Assert.NotNull(hostState.Current);

        using var remote = host.CreateRemoteClient();
        var remoteState = await remote.GetFromJsonAsync<RacePlanStateDto>("/api/v1/race-plan", PitWallJson.Options);
        Assert.NotNull(remoteState);
        Assert.True(remoteState!.Ready);
        Assert.NotNull(remoteState.Current);
        var remoteBootstrap = await host.GetBootstrapAsync(remote);
        using var remoteEvaluate = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/race-plan/evaluate",
            new { },
            remoteBootstrap.CsrfToken,
            host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority));
        var remoteEvaluateResponse = await remote.SendAsync(remoteEvaluate);
        Assert.Equal(HttpStatusCode.OK, remoteEvaluateResponse.StatusCode);
        var remoteEvaluated = await remoteEvaluateResponse.Content.ReadFromJsonAsync<RacePlanStateDto>(PitWallJson.Options);
        Assert.False(remoteEvaluated!.CreatedNewVersion);
    }

    [Fact]
    public async Task Host_settings_tyre_age_threshold_changes_live_plan_trigger()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var current = await host.Client.GetFromJsonAsync<SettingsDto>("/api/v1/host/settings", PitWallJson.Options);
        using (var update = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Put,
                   "/api/v1/host/settings",
                   new UpdateSettingsRequest(
                       current!.Revision,
                       current.DefaultGame,
                       current.WebPort,
                       current.TelemetryPort,
                       current.ListenScope,
                       current.AutoSwitchToLive,
                       current.LastReceiveEnabled,
                       new RacePlanThresholds(TyreAgeTolerance: 1)),
                   bootstrap.CsrfToken,
                   origin))
        {
            var response = await host.Client.SendAsync(update);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var updated = await response.Content.ReadFromJsonAsync<SettingsDto>(PitWallJson.Options);
            Assert.Equal(1, updated!.RacePlanThresholds.TyreAgeTolerance);
        }

        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);
        await WaitForStateAsync(host, state => state.Current is { VersionNumber: 1 });

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 3));
        await SendAsync(udp, link.Port, UdpFrameFactory.Status(Uid, compound: 17, tyreAge: 5, fuelKg: 20f));
        var state = await WaitForStateAsync(
            host,
            plan => plan.Current is { Trigger: "tyre-age", Status: RacePlanStatus.PitDue, CurrentLap: 3 });
        var due = state.Current!;
        Assert.Equal("Auto", due.Source);
        Assert.Equal(10, due.PlannedPitLap);
        Assert.Equal(3, due.WindowStart);
        Assert.Equal(4, due.WindowEnd);
        Assert.Contains("容差（1 圈）", due.Reason, StringComparison.Ordinal);
        Assert.Equal(new RacePlanThresholds(TyreAgeTolerance: 1), due.Thresholds);

        var beforeChange = await host.Client.GetFromJsonAsync<SettingsDto>(
            "/api/v1/host/settings",
            PitWallJson.Options);
        using (var change = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Put,
                   "/api/v1/host/settings",
                   new UpdateSettingsRequest(
                       beforeChange!.Revision,
                       beforeChange.DefaultGame,
                       beforeChange.WebPort,
                       beforeChange.TelemetryPort,
                       beforeChange.ListenScope,
                       beforeChange.AutoSwitchToLive,
                       beforeChange.LastReceiveEnabled,
                       new RacePlanThresholds(TyreAgeTolerance: 2)),
                   bootstrap.CsrfToken,
                   origin))
        {
            var response = await host.Client.SendAsync(change);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var changedState = await WaitForStateAsync(
            host,
            plan => plan.Current is { Trigger: "thresholds" } changed &&
                    changed.Thresholds?.TyreAgeTolerance == 2);
        var changed = changedState.Current!;
        Assert.True(changed.VersionNumber > due.VersionNumber);
        Assert.Equal(due.Id, changed.ParentVersionId);
        Assert.Equal("Auto", changed.Source);
        Assert.Equal(new RacePlanThresholds(TyreAgeTolerance: 2), changed.Thresholds);
        Assert.Equal(RacePlanStatus.PitDue, changed.Status);
        Assert.Equal(10, changed.PlannedPitLap);
        Assert.Equal(3, changed.WindowStart);
        Assert.Equal(4, changed.WindowEnd);
        Assert.Contains("容差（2 圈）", changed.Reason, StringComparison.Ordinal);

        var beforeSamplingChange = await host.Client.GetFromJsonAsync<SettingsDto>(
            "/api/v1/host/settings",
            PitWallJson.Options);
        using (var samplingChange = HttpTestExtensions.CreateJsonRequest(
                   HttpMethod.Put,
                   "/api/v1/host/settings",
                   new UpdateSettingsRequest(
                       beforeSamplingChange!.Revision,
                       beforeSamplingChange.DefaultGame,
                       beforeSamplingChange.WebPort,
                       beforeSamplingChange.TelemetryPort,
                       beforeSamplingChange.ListenScope,
                       beforeSamplingChange.AutoSwitchToLive,
                       beforeSamplingChange.LastReceiveEnabled,
                       new RacePlanThresholds(TyreAgeTolerance: 2, FuelSampleMaxKgPerLap: 1.5m)),
                   bootstrap.CsrfToken,
                   origin))
        {
            var response = await host.Client.SendAsync(samplingChange);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var samplingChangedState = await WaitForStateAsync(
            host,
            plan => plan.Current is { Trigger: "thresholds" } sampling &&
                    sampling.Thresholds?.FuelSampleMaxKgPerLap == 1.5m);
        var samplingChanged = samplingChangedState.Current!;
        Assert.Equal(changed.Id, samplingChanged.ParentVersionId);
        Assert.Equal(
            new RacePlanThresholds(TyreAgeTolerance: 2, FuelSampleMaxKgPerLap: 1.5m),
            samplingChanged.Thresholds);
    }

    [Fact]
    public async Task SignalR_live_hub_sends_initial_and_updated_race_plan_states()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        using var ticketResponse = await PostAsync(
            host,
            bootstrap,
            origin,
            "/api/v1/live/ticket",
            new { });
        Assert.Equal(HttpStatusCode.OK, ticketResponse.StatusCode);
        var ticket = (await ticketResponse.Content.ReadFromJsonAsync<LiveTicketResponse>(PitWallJson.Options))!;

        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Origin", origin);
        await socket.ConnectAsync(
            new Uri($"ws://127.0.0.1:{host.BaseUri.Port}/hub/live?access_token={Uri.EscapeDataString(ticket.Ticket)}"),
            CancellationToken.None);
        await SendSignalRAsync(socket, "{\"protocol\":\"json\",\"version\":1}");
        var initial = await WaitForSignalRPlanAsync(socket, minimumVersion: 0);
        Assert.False(initial.GetProperty("ready").GetBoolean());
        Assert.Equal(JsonValueKind.Null, initial.GetProperty("current").ValueKind);

        var setup = await SaveSetupAsync(host, bootstrap, origin);
        var strategy = await SaveStrategyAsync(host, bootstrap, origin);
        var link = await ConnectTelemetryAsync(host);
        using var udp = link.Client;
        await SendAsync(udp, link.Port, UdpFrameFactory.Session(Uid));
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostAsync(host, bootstrap, origin, "/api/v1/preparation/ready", ReadyRequest(setup.Id, strategy.Id))).StatusCode);
        await WaitForStateAsync(host, state => state.Current is { VersionNumber: 1 });

        await SendAsync(udp, link.Port, UdpFrameFactory.Laps(Uid, currentLap: 3));
        var pushed = await WaitForSignalRPlanAsync(socket, minimumVersion: 2);
        var pushedVersion = pushed.GetProperty("current");
        Assert.Equal(3, pushedVersion.GetProperty("currentLap").GetInt32());
        Assert.Equal("OnPlan", pushedVersion.GetProperty("status").GetString());
        var apiState = await GetStateAsync(host);
        Assert.Equal(apiState.Current!.Id, pushedVersion.GetProperty("id").GetString());
        Assert.Equal(apiState.Current.VersionNumber, pushedVersion.GetProperty("versionNumber").GetInt32());
    }

    private static async Task SendSignalRAsync(ClientWebSocket socket, string json)
    {
        var payload = Encoding.UTF8.GetBytes(json + "\u001e");
        await socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, CancellationToken.None);
    }

    private static async Task<JsonElement> WaitForSignalRPlanAsync(ClientWebSocket socket, int minimumVersion)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var buffer = new byte[64 * 1024];
        var pending = new StringBuilder();
        try
        {
            while (true)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    throw new Xunit.Sdk.XunitException("SignalR socket closed before the expected racePlan message.");
                }

                pending.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                while (true)
                {
                    var text = pending.ToString();
                    var separator = text.IndexOf('\u001e');
                    if (separator < 0)
                    {
                        break;
                    }

                    var message = text[..separator];
                    pending.Remove(0, separator + 1);
                    using var document = JsonDocument.Parse(message);
                    var root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object ||
                        !root.TryGetProperty("type", out var type) ||
                        type.ValueKind != JsonValueKind.Number ||
                        type.GetInt32() != 1 ||
                        !root.TryGetProperty("target", out var target) ||
                        target.GetString() != "racePlan" ||
                        !root.TryGetProperty("arguments", out var arguments) ||
                        arguments.GetArrayLength() == 0)
                    {
                        continue;
                    }

                    var state = arguments[0];
                    var version = 0;
                    if (state.TryGetProperty("current", out var current) &&
                        current.ValueKind == JsonValueKind.Object &&
                        current.TryGetProperty("versionNumber", out var versionElement) &&
                        versionElement.TryGetInt32(out var parsed))
                    {
                        version = parsed;
                    }

                    if (version >= minimumVersion)
                    {
                        return state.Clone();
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw new Xunit.Sdk.XunitException("SignalR racePlan update did not arrive in time.");
        }
    }

    private static async Task<RacePlanStateDto> GetStateAsync(ServerTestHost host) =>
        (await host.Client.GetFromJsonAsync<RacePlanStateDto>("/api/v1/race-plan", PitWallJson.Options))!;

    private static string CompoundName(string compound) => compound switch
    {
        "Soft" => "软胎",
        "Medium" => "中性胎",
        "Hard" => "硬胎",
        "Intermediate" => "半雨胎",
        "Wet" => "全雨胎",
        _ => compound,
    };

    private static async Task<RacePlanStateDto> WaitForStateAsync(
        ServerTestHost host,
        Func<RacePlanStateDto, bool> predicate)
    {
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            var state = await GetStateAsync(host);
            if (predicate(state))
            {
                return state;
            }

            await Task.Delay(60);
        }

        throw new Xunit.Sdk.XunitException("Race plan state did not reach the expected condition in time.");
    }

    private static async Task<RacePlanStateDto> EvaluateAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin)
    {
        using var response = await PostAsync(host, bootstrap, origin, "/api/v1/race-plan/evaluate", new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RacePlanStateDto>(PitWallJson.Options))!;
    }

    private static async Task<RacePlanStateDto> LockAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string[] lockedFields)
    {
        using var response = await PostAsync(host, bootstrap, origin, "/api/v1/race-plan/locks", new { lockedFields });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RacePlanStateDto>(PitWallJson.Options))!;
    }

    private static async Task<HttpResponseMessage> RestoreAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string versionId) =>
        await RestoreResponseAsync(host, bootstrap, origin, versionId);

    private static async Task<HttpResponseMessage> RestoreResponseAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin,
        string versionId) =>
        await PostAsync(host, bootstrap, origin, "/api/v1/race-plan/restore", new { versionId });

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

    private static SavePreparedPlanRequest ReadyRequest(string setupVersionId, string strategyVersionId) =>
        new(
            GameTitle.F1_25,
            Track,
            RaceKind.Race,
            RaceLength.Percent25,
            20,
            false,
            SamePerformanceState.Enabled,
            null,
            null,
            null,
            setupVersionId,
            strategyVersionId,
            true);

    private static async Task<SetupVersionDto> SaveSetupAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin)
    {
        var request = new GenerateSetupRequest(
            GameTitle.F1_25,
            Track,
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
        using var save = HttpTestExtensions.CreateJsonRequest(HttpMethod.Post, "/api/v1/setups", request, bootstrap.CsrfToken, origin);
        var response = await host.Client.SendAsync(save);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options))!;
    }

    private static async Task<StrategyVersionDto> SaveStrategyAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin)
    {
        var request = new GenerateStrategyRequest(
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
        using var save = HttpTestExtensions.CreateJsonRequest(HttpMethod.Post, "/api/v1/strategies", request, bootstrap.CsrfToken, origin);
        var response = await host.Client.SendAsync(save);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StrategyVersionDto>(PitWallJson.Options))!;
    }

    private static async Task<(UdpClient Client, int Port)> ConnectTelemetryAsync(ServerTestHost host)
    {
        int port;
        using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
        }

        var runtime = host.Services.GetRequiredService<TelemetryRuntime>();
        await runtime.StartAsync(port, ListenScope.Loopback);
        var client = new UdpClient();
        var frame = UdpFrameFactory.Session(Uid);
        for (var attempt = 0; attempt < 80; attempt++)
        {
            await client.SendAsync(frame, frame.Length, "127.0.0.1", port);
            var status = runtime.GetStatus();
            if (status.Receiving &&
                status.ConnectionState == TelemetryConnectionState.Connected &&
                status.Session is not null)
            {
                return (client, port);
            }

            await Task.Delay(50);
        }

        client.Dispose();
        throw new Xunit.Sdk.XunitException("Telemetry did not reach Connected in time.");
    }

    private static async Task SendAsync(UdpClient client, int port, byte[] frame)
    {
        await client.SendAsync(frame, frame.Length, "127.0.0.1", port);
    }
}
