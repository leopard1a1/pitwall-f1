using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Engine.Tests;

public sealed class ReminderEngineTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Rain_alert_needs_a_dry_to_wet_transition_deduplicates_acknowledges_and_respects_cooldown()
    {
        var initialEngine = new ReminderEngine();
        var initial = Assert.Single(initialEngine.Observe(Status(Session(weather: 3)), Start).Reminders, item => item.Type == "Rain");
        Assert.True(initial.Active);
        Assert.Equal("降雨提醒", initial.Title);
        Assert.Contains("当前天气为 小雨（代码 3）", initial.Detail, StringComparison.Ordinal);
        Assert.Contains("本次连接首次观测或此前状态未知，未观察到由干转雨", initial.Detail, StringComparison.Ordinal);

        var engine = new ReminderEngine();
        _ = engine.Observe(Status(Session(weather: 0)), Start);
        _ = engine.Observe(Status(Session(weather: 1)), Start.AddSeconds(1));
        var rainy = engine.Observe(Status(Session(weather: 3)), Start.AddSeconds(2));
        var rain = Assert.Single(rainy.Reminders, item => item.Type == "Rain");
        Assert.True(rain.Active);
        Assert.False(rain.Acknowledged);
        Assert.Equal(ReminderSeverity.Warning, rain.Severity);
        Assert.Equal("降雨提醒", rain.Title);
        Assert.Contains("天气由 少云 转为 小雨", rain.Detail, StringComparison.Ordinal);
        Assert.Contains("游戏天气读数", rain.Basis, StringComparison.Ordinal);
        Assert.Contains("准备半雨胎", rain.SuggestedAction, StringComparison.Ordinal);
        Assert.Equal("rain:sess-1", rain.DedupeKey);

        var repeated = engine.Observe(Status(Session(weather: 3)), Start.AddSeconds(3));
        Assert.Single(repeated.Reminders, item => item.Type == "Rain");
        Assert.Equal(rain.Id, repeated.Reminders.Single(item => item.Type == "Rain").Id);

        var acknowledged = engine.Acknowledge(rain.Id);
        Assert.True(acknowledged!.Acknowledged);
        var afterAck = engine.Observe(Status(Session(weather: 3)), Start.AddSeconds(4));
        Assert.True(afterAck.Reminders.Single(item => item.Type == "Rain").Acknowledged);

        var heavy = engine.Observe(Status(Session(weather: 4)), Start.AddSeconds(5));
        var upgraded = heavy.Reminders.Single(item => item.Type == "Rain");
        Assert.Equal(rain.Id, upgraded.Id);
        Assert.Equal(ReminderSeverity.Critical, upgraded.Severity);
        Assert.True(upgraded.Acknowledged);
        Assert.Contains("当前天气为 大雨（代码 4）；降雨仍在持续。", upgraded.Detail, StringComparison.Ordinal);

        var cleared = engine.Observe(Status(Session(weather: 0)), Start.AddSeconds(6));
        Assert.False(cleared.Reminders.Single(item => item.Type == "Rain").Active);
        var tooSoon = engine.Observe(Status(Session(weather: 3)), Start.AddSeconds(7));
        Assert.Single(tooSoon.Reminders, item => item.Type == "Rain");
        Assert.DoesNotContain(tooSoon.Reminders, item => item.Type == "Rain" && item.Active);
        var stillSuppressed = engine.Observe(Status(Session(weather: 3)), Start.AddSeconds(20));
        Assert.DoesNotContain(stillSuppressed.Reminders, item => item.Type == "Rain" && item.Active);

        var afterCooldown = engine.Observe(Status(Session(weather: 3)), Start.AddSeconds(40));
        var rains = afterCooldown.Reminders.Where(item => item.Type == "Rain").ToArray();
        Assert.Equal(2, rains.Length);
        var active = Assert.Single(rains, item => item.Active);
        Assert.NotEqual(rain.Id, active.Id);
        Assert.False(active.Acknowledged);
    }

    [Fact]
    public void Safety_car_and_virtual_safety_car_need_transition_and_cooldown_then_end()
    {
        var firstEngine = new ReminderEngine();
        var firstSc = Assert.Single(firstEngine.Observe(Status(Session(sc: 1)), Start).Reminders);
        Assert.Equal("SafetyCar", firstSc.Type);
        Assert.True(firstSc.Active);
        Assert.Contains(
            "当前安全车（SC）正在运行；本次连接首次观测或此前状态未知，未观察到状态切换过程。",
            firstSc.Detail,
            StringComparison.Ordinal);

        var cleared = new ReminderEngine();
        _ = cleared.Observe(Status(Session(sc: 0)), Start);
        var safetyCar = cleared.Observe(Status(Session(sc: 1)), Start.AddSeconds(1));
        var sc = Assert.Single(safetyCar.Reminders);
        Assert.Equal("SafetyCar", sc.Type);
        Assert.Equal(ReminderSeverity.Critical, sc.Severity);
        Assert.Equal("安全车出动", sc.Title);
        Assert.Contains("安全车状态由无变为安全车（SC）", sc.Detail, StringComparison.Ordinal);
        Assert.True(sc.Active);
        var same = cleared.Observe(Status(Session(sc: 1)), Start.AddSeconds(2));
        Assert.Equal(sc.Id, Assert.Single(same.Reminders).Id);

        var ended = cleared.Observe(Status(Session(sc: 0)), Start.AddSeconds(3));
        Assert.False(Assert.Single(ended.Reminders).Active);
        var vscResult = cleared.Observe(Status(Session(sc: 2)), Start.AddSeconds(4));
        var vsc = Assert.Single(vscResult.Reminders, item => item.Type == "VirtualSafetyCar");
        Assert.Equal(ReminderSeverity.Warning, vsc.Severity);
        Assert.Equal("虚拟安全车出动", vsc.Title);
        Assert.True(vsc.Active);
        var vscEnded = cleared.Observe(Status(Session(sc: 0)), Start.AddSeconds(5));
        Assert.False(vscEnded.Reminders.Single(item => item.Type == "VirtualSafetyCar").Active);

        // SC redeployed within the 20s cooldown is suppressed, then appears once the cooldown ends.
        _ = cleared.Observe(Status(Session(sc: 1)), Start.AddSeconds(6));
        Assert.DoesNotContain(cleared.Snapshot().Reminders, item => item.Type == "SafetyCar" && item.Active);
        var later = cleared.Observe(Status(Session(sc: 1)), Start.AddSeconds(25));
        var redeployed = Assert.Single(later.Reminders, item => item.Type == "SafetyCar" && item.Active);
        Assert.NotEqual(sc.Id, redeployed.Id);
    }

    [Fact]
    public void Tyre_age_alert_triggers_at_threshold_updates_resets_and_skips_missing_or_wet_data()
    {
        var engine = new ReminderEngine();
        Assert.DoesNotContain(engine.Observe(Status(Session(compound: 17, age: 19)), Start).Reminders, item => item.Type == "TyreAge");
        var atThreshold = engine.Observe(Status(Session(compound: 17, age: 20)), Start.AddSeconds(1));
        var tyre = Assert.Single(atThreshold.Reminders);
        Assert.Equal("TyreAge", tyre.Type);
        Assert.Equal(ReminderSeverity.Warning, tyre.Severity);
        Assert.Contains("C4（中性胎）", tyre.Detail, StringComparison.Ordinal);
        Assert.Contains("轮胎年龄 20 圈", tyre.Detail, StringComparison.Ordinal);
        Assert.Contains("工程阈值 20 圈", tyre.Detail, StringComparison.Ordinal);
        Assert.Contains("未读取实际磨损", tyre.Basis, StringComparison.Ordinal);
        Assert.True(tyre.Active);

        var older = engine.Observe(Status(Session(compound: 17, age: 21)), Start.AddSeconds(2));
        var updated = older.Reminders.Single(item => item.Type == "TyreAge");
        Assert.Equal(tyre.Id, updated.Id);
        Assert.Contains("轮胎年龄 21 圈", updated.Detail, StringComparison.Ordinal);

        var pit = engine.Observe(Status(Session(compound: 17, age: 1)), Start.AddSeconds(3));
        Assert.False(pit.Reminders.Single(item => item.Type == "TyreAge").Active);
        var missing = engine.Observe(Status(Session(compound: null, age: null)), Start.AddSeconds(4));
        Assert.DoesNotContain(missing.Reminders, item => item.Type == "TyreAge" && item.Active);

        var wet = new ReminderEngine();
        Assert.DoesNotContain(
            wet.Observe(Status(Session(compound: 7, age: 99)), Start).Reminders,
            item => item.Type == "TyreAge");
        var noData = new ReminderEngine();
        Assert.Empty(noData.Observe(Status(Session(compound: null, age: null)), Start).Reminders);

        // The same tyre rule is condition-based and re-appears after the cooldown if the age is still high.
        var second = engine.Observe(Status(Session(compound: 17, age: 20)), Start.AddSeconds(70));
        var tyres = second.Reminders.Where(item => item.Type == "TyreAge").ToArray();
        Assert.Equal(2, tyres.Length);
        Assert.Single(tyres, item => item.Active);
    }

    [Fact]
    public void Fuel_alert_needs_two_lap_samples_and_updates_with_the_rolling_median()
    {
        var engine = new ReminderEngine();
        _ = engine.Observe(Status(Session(lap: 16, fuel: 8f)), Start);
        var oneSample = engine.Observe(Status(Session(lap: 17, fuel: 6f)), Start.AddSeconds(1));
        Assert.DoesNotContain(oneSample.Reminders, item => item.Type == "FuelRisk");
        Assert.Empty(oneSample.Reminders);

        var risk = engine.Observe(Status(Session(lap: 18, fuel: 4f)), Start.AddSeconds(2));
        var fuel = Assert.Single(risk.Reminders);
        Assert.Equal("FuelRisk", fuel.Type);
        Assert.Equal(ReminderSeverity.Warning, fuel.Severity);
        Assert.Equal("燃油可能不足", fuel.Title);
        Assert.Contains("剩余燃油 4.0 kg", fuel.Detail, StringComparison.Ordinal);
        Assert.Contains("最近 2 个单圈消耗样本的中位数 2.00 kg/圈", fuel.Detail, StringComparison.Ordinal);
        Assert.Contains("完成剩余 2 圈约需 4.5 kg", fuel.Detail, StringComparison.Ordinal);
        Assert.Contains("未校正安全车/节油模式", fuel.Basis, StringComparison.Ordinal);
        Assert.True(fuel.Active);

        var nextLap = engine.Observe(Status(Session(lap: 19, fuel: 2f)), Start.AddSeconds(3));
        var updated = nextLap.Reminders.Single(item => item.Type == "FuelRisk");
        Assert.Equal(fuel.Id, updated.Id);
        Assert.Contains("最近 3 个单圈消耗样本", updated.Detail, StringComparison.Ordinal);
        Assert.Contains("完成剩余 1 圈约需 2.5 kg", updated.Detail, StringComparison.Ordinal);

        var missingFuel = engine.Observe(Status(Session(lap: 19, fuel: null)), Start.AddSeconds(4));
        Assert.False(missingFuel.Reminders.Single(item => item.Type == "FuelRisk").Active);
        Assert.DoesNotContain(missingFuel.Reminders, item => item.Type == "FuelRisk" && item.Active);
    }

    [Fact]
    public void Fuel_with_enough_remaining_or_inconsistent_samples_does_not_alert()
    {
        var enough = new ReminderEngine();
        _ = enough.Observe(Status(Session(lap: 16, fuel: 12f)), Start);
        _ = enough.Observe(Status(Session(lap: 17, fuel: 10f)), Start.AddSeconds(1));
        var result = enough.Observe(Status(Session(lap: 18, fuel: 8f)), Start.AddSeconds(2));
        Assert.DoesNotContain(result.Reminders, item => item.Type == "FuelRisk");

        var noisy = new ReminderEngine();
        _ = noisy.Observe(Status(Session(lap: 10, fuel: 20f)), Start);
        _ = noisy.Observe(Status(Session(lap: 11, fuel: 5f)), Start.AddSeconds(1)); // 15 kg/lap is not a plausible sample
        _ = noisy.Observe(Status(Session(lap: 12, fuel: 4.5f)), Start.AddSeconds(2));
        Assert.DoesNotContain(noisy.Observe(Status(Session(lap: 13, fuel: 4f)), Start.AddSeconds(3)).Reminders, item => item.Type == "FuelRisk");
    }

    [Fact]
    public void Disconnect_deactivates_active_alerts_and_new_session_needs_its_own_transitions()
    {
        var engine = new ReminderEngine();
        _ = engine.Observe(Status(Session(weather: 0)), Start);
        _ = engine.Observe(Status(Session(weather: 1)), Start.AddSeconds(1));
        var rain = Assert.Single(engine.Observe(Status(Session(weather: 3)), Start.AddSeconds(2)).Reminders);
        Assert.True(rain.Active);

        var interrupted = engine.Observe(
            Status(Session(weather: 3), receiving: true, state: TelemetryConnectionState.Interrupted),
            Start.AddSeconds(3));
        Assert.False(interrupted.Reminders.Single(item => item.Type == "Rain").Active);
        var stopped = engine.Observe(Status(null, receiving: false, state: TelemetryConnectionState.Stopped), Start.AddSeconds(4));
        Assert.DoesNotContain(stopped.Reminders, item => item.Active);

        // Previous wet/dry and SC state is reset: first reconnect sample is only a baseline.
        var reconnect = engine.Observe(Status(Session(weather: 3)), Start.AddSeconds(5));
        Assert.DoesNotContain(reconnect.Reminders, item => item.Type == "Rain" && item.Active);
        var dryAgain = engine.Observe(Status(Session(weather: 0)), Start.AddSeconds(40));
        Assert.DoesNotContain(dryAgain.Reminders, item => item.Active);
        var newRain = Assert.Single(
            engine.Observe(Status(Session(weather: 3)), Start.AddSeconds(41)).Reminders,
            item => item.Type == "Rain" && item.Active);
        Assert.NotEqual(rain.Id, newRain.Id);

        // A different session has its own dedupe/cooldown namespace.
        _ = engine.Observe(Status(Session(id: "sess-1", weather: 0)), Start.AddSeconds(42));
        _ = engine.Observe(Status(Session(id: "sess-2", weather: 0)), Start.AddSeconds(43));
        var otherSession = engine.Observe(Status(Session(id: "sess-2", weather: 3)), Start.AddSeconds(44));
        var otherRain = Assert.Single(otherSession.Reminders, item => item.Type == "Rain" && item.Active);
        Assert.Equal("rain:sess-2", otherRain.DedupeKey);
        Assert.Equal("reminders-v1", otherSession.RuleVersion);
        Assert.Equal(Start.AddSeconds(44), otherSession.ObservedAt);
    }

    [Fact]
    public void Opponent_pit_entries_alert_once_per_new_batch_expire_and_do_not_replay_after_reconnect()
    {
        var engine = new ReminderEngine();
        _ = engine.Observe(Status(Session(opponentPits: [])), Start);
        var first = engine.Observe(
            Status(Session(opponentPits: [new TelemetryPitEntryDto(5, 1, 1)])),
            Start.AddSeconds(1));
        var alert = Assert.Single(first.Reminders, item => item.Type == "OpponentPit");
        Assert.Equal("对手进站", alert.Title);
        Assert.Equal(ReminderSeverity.Warning, alert.Severity);
        Assert.Contains("对手车辆 #5", alert.Detail, StringComparison.Ordinal);
        Assert.Contains("共 1 条新进站记录，最新序号 1", alert.Detail, StringComparison.Ordinal);
        Assert.Contains("LapData 的 PitStatus", alert.Basis, StringComparison.Ordinal);
        Assert.True(alert.Active);

        var repeated = engine.Observe(
            Status(Session(opponentPits: [new TelemetryPitEntryDto(5, 1, 1)])),
            Start.AddSeconds(2));
        Assert.Single(repeated.Reminders, item => item.Type == "OpponentPit");
        Assert.Equal(alert.Id, repeated.Reminders.Single(item => item.Type == "OpponentPit").Id);

        var batch = engine.Observe(
            Status(Session(opponentPits:
            [
                new TelemetryPitEntryDto(5, 1, 1),
                new TelemetryPitEntryDto(8, 1, 2),
                new TelemetryPitEntryDto(9, 2, 3),
            ])),
            Start.AddSeconds(3));
        var alerts = batch.Reminders.Where(item => item.Type == "OpponentPit").ToArray();
        Assert.Equal(2, alerts.Length);
        var newest = alerts.Single(item => item.Active && item.DedupeKey.EndsWith(":3", StringComparison.Ordinal));
        Assert.Equal("多名对手进站", newest.Title);
        Assert.Contains("对手车辆 #8、#9", newest.Detail, StringComparison.Ordinal);
        Assert.Contains("共 2 条新进站记录，最新序号 3", newest.Detail, StringComparison.Ordinal);

        var expired = engine.Observe(
            Status(Session(opponentPits:
            [
                new TelemetryPitEntryDto(5, 1, 1),
                new TelemetryPitEntryDto(8, 1, 2),
                new TelemetryPitEntryDto(9, 2, 3),
            ])),
            Start.AddSeconds(25));
        Assert.DoesNotContain(expired.Reminders, item => item.Type == "OpponentPit" && item.Active);
        Assert.Equal(2, expired.Reminders.Count(item => item.Type == "OpponentPit"));

        var reconnecting = new ReminderEngine();
        var entries = new[] { new TelemetryPitEntryDto(4, 1, 1) };
        _ = reconnecting.Observe(Status(Session(opponentPits: entries)), Start);
        Assert.Contains(reconnecting.Snapshot().Reminders, item => item.Type == "OpponentPit" && item.Active);
        var offline = reconnecting.Observe(
            Status(Session(opponentPits: entries), receiving: false, state: TelemetryConnectionState.Stopped),
            Start.AddSeconds(1));
        Assert.DoesNotContain(offline.Reminders, item => item.Type == "OpponentPit" && item.Active);
        var restored = reconnecting.Observe(Status(Session(opponentPits: entries)), Start.AddSeconds(2));
        Assert.DoesNotContain(restored.Reminders, item => item.Type == "OpponentPit" && item.Active);
    }

    private static TelemetryStatusDto Status(
        TelemetrySessionDto? session,
        bool receiving = true,
        TelemetryConnectionState state = TelemetryConnectionState.Connected) =>
        new(receiving, GameTitle.F1_25, state, "127.0.0.1", 20778, Start, null, null, 1, 0, 0, false, session);

    private static TelemetrySessionDto Session(
        string? id = "sess-1",
        byte? weather = 0,
        byte? sc = 0,
        byte? compound = 17,
        byte? age = 2,
        float? fuel = 30f,
        int lap = 1,
        int totalLaps = 20,
        bool active = true,
        bool complete = false,
        IReadOnlyList<TelemetryPitEntryDto>? opponentPits = null) =>
        new(
            id,
            active,
            complete,
            "巴林国际赛道",
            "正赛",
            "25%",
            totalLaps,
            lap,
            1,
            91_000,
            90_500,
            compound,
            age,
            fuel,
            30,
            25,
            weather,
            sc,
            opponentPits);
}
