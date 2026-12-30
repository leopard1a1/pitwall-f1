using PitWall.Contracts;

namespace PitWall.Engine;

/// <summary>
/// Offline reminder rule engine. It only raises alerts from valid telemetry readings and observed
/// transitions/samples; missing data never creates an alert. Active alerts are deduplicated per
/// condition and re-created only after the condition clears and its cooldown has elapsed.
/// </summary>
public sealed class ReminderEngine
{
    public const string RuleVersion = "reminders-v1";
    public const int MaximumRetained = 100;
    public static readonly TimeSpan RainCooldown = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan SafetyCarCooldown = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan TyreCooldown = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan FuelCooldown = TimeSpan.FromSeconds(60);

    private static readonly IReadOnlyDictionary<byte, int> TyreAgeThresholds = new Dictionary<byte, int>
    {
        [16] = 14,
        [17] = 20,
        [18] = 28,
        [19] = 32,
        [20] = 36,
    };

    private readonly object _gate = new();
    private readonly List<ReminderDto> _reminders = [];
    private readonly Dictionary<string, DateTimeOffset> _cooldowns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _active = new(StringComparer.Ordinal);
    private readonly List<decimal> _fuelSamples = [];
    private readonly Dictionary<string, EventReminder> _events = new(StringComparer.Ordinal);
    private string? _sessionKey;
    private string? _pitSessionKey;
    private int _lastOpponentPitSequence;
    private byte? _previousWeather;
    private byte? _previousSafetyCar;
    private int? _previousLap;
    private float? _previousFuel;
    private DateTimeOffset _lastObservedAt = DateTimeOffset.UnixEpoch;

    public ReminderListDto Observe(TelemetryStatusDto status, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(status);
        lock (_gate)
        {
            _lastObservedAt = now;
            var session = status.Session;
            var live = status.Receiving &&
                       status.ConnectionState == TelemetryConnectionState.Connected &&
                       session is { HasActiveSession: true, Complete: false };
            if (!live)
            {
                DeactivateAll(now);
                ResetSamplesAndTransitions();
                if (session is not null)
                {
                    var sessionKey = SessionKey(session);
                    if (!string.Equals(_pitSessionKey, sessionKey, StringComparison.Ordinal))
                    {
                        _pitSessionKey = sessionKey;
                        _lastOpponentPitSequence = 0;
                    }

                    if (session.OpponentPitEntries is { Count: > 0 } entries)
                    {
                        _lastOpponentPitSequence = Math.Max(
                            _lastOpponentPitSequence,
                            entries.Max(item => item.Sequence));
                    }
                }

                _events.Clear();
                _sessionKey = null;
                return SnapshotLocked();
            }

            var key = SessionKey(session!);
            if (!string.Equals(_sessionKey, key, StringComparison.Ordinal))
            {
                DeactivateAll(now);
                _sessionKey = key;
                ResetSamplesAndTransitions();
                if (!string.Equals(_pitSessionKey, key, StringComparison.Ordinal))
                {
                    _pitSessionKey = key;
                    _lastOpponentPitSequence = 0;
                    _events.Clear();
                }
            }

            var desired = new Dictionary<string, ReminderDraft>(StringComparer.Ordinal);
            EvaluateRain(session!, desired);
            EvaluateSafetyCar(session!, desired);
            EvaluateTyreAge(session!, desired);
            EvaluateFuel(session!, desired);
            EvaluateOpponentPits(session!, desired, now);
            ApplyDesired(desired, now);
            return SnapshotLocked();
        }
    }

    public ReminderListDto Snapshot()
    {
        lock (_gate)
        {
            return SnapshotLocked();
        }
    }

    public ReminderDto? Acknowledge(string id)
    {
        lock (_gate)
        {
            var index = _reminders.FindIndex(item => item.Id == id);
            if (index < 0)
            {
                return null;
            }

            if (!_reminders[index].Acknowledged)
            {
                _reminders[index] = _reminders[index] with { Acknowledged = true };
            }

            return _reminders[index];
        }
    }

    private void EvaluateRain(TelemetrySessionDto session, Dictionary<string, ReminderDraft> desired)
    {
        var weather = session.Weather;
        if (weather is null)
        {
            _previousWeather = null;
            return;
        }

        var key = $"rain:{_sessionKey}";
        var previous = _previousWeather;
        var raining = weather.Value >= 3;
        if (raining)
        {
            var transitioned = previous is { } before && before <= 2;
            var detail = transitioned
                ? $"天气由 {WeatherName(previous!.Value)} 转为 {WeatherName(weather.Value)}（代码 {weather.Value}）。"
                : previous is { } current && current >= 3
                    ? $"当前天气为 {WeatherName(weather.Value)}（代码 {weather.Value}）；降雨仍在持续。"
                    : $"当前天气为 {WeatherName(weather.Value)}（代码 {weather.Value}）；本次连接首次观测或此前状态未知，未观察到由干转雨的过程。";
            desired[key] = new ReminderDraft(
                "Rain",
                weather.Value >= 4 ? ReminderSeverity.Critical : ReminderSeverity.Warning,
                "降雨提醒",
                detail,
                "依据为游戏天气读数；只表示当前/近期天气状态，不推断未来雨量。",
                "准备半雨胎并扩大进站窗口；是否进站由人工确认。");
        }

        _previousWeather = weather;
    }

    private void EvaluateSafetyCar(TelemetrySessionDto session, Dictionary<string, ReminderDraft> desired)
    {
        var status = session.SafetyCarStatus;
        if (status is null)
        {
            _previousSafetyCar = null;
            return;
        }

        var previous = _previousSafetyCar;
        if (status == 1)
        {
            var detail = previous == 0
                ? "安全车状态由无变为安全车（SC）。"
                : previous == 1
                    ? "当前安全车（SC）仍在运行。"
                    : previous is null
                        ? "当前安全车（SC）正在运行；本次连接首次观测或此前状态未知，未观察到状态切换过程。"
                        : "当前安全车（SC）正在运行。";
            desired[SafetyCarKey()] = new ReminderDraft(
                "SafetyCar",
                ReminderSeverity.Critical,
                "安全车出动",
                detail,
                "依据为游戏安全车状态读数。",
                "优先保胎与燃油；是否进站由人工确认。");
        }

        if (status == 2)
        {
            var detail = previous == 0
                ? "安全车状态由无变为虚拟安全车（VSC）。"
                : previous == 2
                    ? "当前虚拟安全车（VSC）仍在运行。"
                    : previous is null
                        ? "当前虚拟安全车（VSC）正在运行；本次连接首次观测或此前状态未知，未观察到状态切换过程。"
                        : "当前虚拟安全车（VSC）正在运行。";
            desired[VirtualSafetyCarKey()] = new ReminderDraft(
                "VirtualSafetyCar",
                ReminderSeverity.Warning,
                "虚拟安全车出动",
                detail,
                "依据为游戏安全车状态读数。",
                "优先保胎与燃油；是否进站由人工确认。");
        }

        _previousSafetyCar = status;
    }

    private void EvaluateTyreAge(TelemetrySessionDto session, Dictionary<string, ReminderDraft> desired)
    {
        if (session.TyreCompound is not { } compound ||
            session.TyreAgeLaps is not { } age ||
            !TyreAgeThresholds.TryGetValue(compound, out var threshold) ||
            age < threshold)
        {
            return;
        }

        var key = $"tyre:{_sessionKey}:{compound}";
        desired[key] = new ReminderDraft(
            "TyreAge",
            ReminderSeverity.Warning,
            "轮胎年龄超过工程阈值",
            $"当前配方 {CompoundName(compound)}，轮胎年龄 {age} 圈，工程阈值 {threshold} 圈。",
            "轮胎年龄与配方为游戏读数；未读取实际磨损，阈值为工程初值，不代表轮胎寿命保证。",
            "检查实际轮胎状态与进站窗口；PitWall 不会自动更改策略或操作游戏。");
    }

    private void EvaluateFuel(TelemetrySessionDto session, Dictionary<string, ReminderDraft> desired)
    {
        var lap = session.CurrentLap;
        var fuel = session.FuelKg;
        if (lap > 0 &&
            fuel is > 0 &&
            _previousLap is { } previousLap &&
            _previousFuel is { } previousFuel &&
            lap > previousLap)
        {
            var deltaLaps = lap - previousLap;
            var used = previousFuel - fuel.Value;
            if (deltaLaps > 0 && used > 0 && used / deltaLaps <= 10f)
            {
                _fuelSamples.Add((decimal)used / deltaLaps);
                if (_fuelSamples.Count > 5)
                {
                    _fuelSamples.RemoveAt(0);
                }
            }
        }

        _previousLap = lap > 0 ? lap : null;
        _previousFuel = fuel;

        if (fuel is not > 0 ||
            lap <= 0 ||
            session.TotalLaps <= 0 ||
            _fuelSamples.Count < 2)
        {
            return;
        }

        var remaining = session.TotalLaps - lap;
        if (remaining <= 0)
        {
            return;
        }

        var sorted = _fuelSamples.OrderBy(value => value).ToArray();
        var median = sorted.Length % 2 == 1
            ? sorted[sorted.Length / 2]
            : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2m;
        var required = median * remaining + 0.5m;
        var fuelKg = (decimal)fuel.Value;
        if (fuelKg >= required)
        {
            return;
        }

        var key = $"fuel:{_sessionKey}";
        desired[key] = new ReminderDraft(
            "FuelRisk",
            ReminderSeverity.Warning,
            "燃油可能不足",
            $"剩余燃油 {fuelKg:0.0} kg；按最近 {_fuelSamples.Count} 个单圈消耗样本的中位数 {median:0.00} kg/圈估计，完成剩余 {remaining} 圈约需 {required:0.0} kg（含 0.5 kg 工程余量）。",
            "燃油余量为游戏读数；单圈消耗取相邻完整圈燃油下降值的中位数，未校正安全车/节油模式。",
            "检查燃油目标与保胎/省油优先级；是否调整由人工确认。");
    }

    private void EvaluateOpponentPits(
        TelemetrySessionDto session,
        Dictionary<string, ReminderDraft> desired,
        DateTimeOffset now)
    {
        foreach (var expired in _events
                     .Where(item => item.Value.ExpiresAt <= now)
                     .Select(item => item.Key)
                     .ToArray())
        {
            _events.Remove(expired);
        }

        if (session.OpponentPitEntries is { Count: > 0 } entries)
        {
            var fresh = entries
                .Where(item => item.Sequence > _lastOpponentPitSequence)
                .OrderBy(item => item.Sequence)
                .ToArray();
            if (fresh.Length > 0)
            {
                _lastOpponentPitSequence = fresh[^1].Sequence;
                var cars = string.Join("、", fresh.Select(item => $"#{item.CarIndex}"));
                var key = $"opponent-pit:{_sessionKey}:{_lastOpponentPitSequence}";
                var draft = new ReminderDraft(
                    "OpponentPit",
                    ReminderSeverity.Warning,
                    fresh.Length == 1 ? "对手进站" : "多名对手进站",
                    $"检测到对手车辆 {cars} 进入维修区（共 {fresh.Length} 条新进站记录，最新序号 {_lastOpponentPitSequence}）。",
                    "对手进站状态来自 LapData 的 PitStatus 字段（游戏读数）；不推断对手轮胎或策略意图。",
                    "对照当前策略评估进站窗口与覆盖策略；是否响应由人工确认。");
                _events[key] = new EventReminder(draft, now.AddSeconds(20));
            }
        }

        foreach (var (key, eventReminder) in _events)
        {
            desired[key] = eventReminder.Draft;
        }
    }

    private void ApplyDesired(Dictionary<string, ReminderDraft> desired, DateTimeOffset now)
    {
        foreach (var key in _active.Keys.ToArray())
        {
            if (desired.ContainsKey(key))
            {
                continue;
            }

            Deactivate(key, now);
        }

        foreach (var (key, draft) in desired)
        {
            if (_active.TryGetValue(key, out var existingId))
            {
                var index = _reminders.FindIndex(item => item.Id == existingId);
                if (index >= 0)
                {
                    var existing = _reminders[index];
                    if (existing.Detail != draft.Detail ||
                        existing.Title != draft.Title ||
                        existing.Basis != draft.Basis ||
                        existing.SuggestedAction != draft.SuggestedAction ||
                        existing.Severity != draft.Severity)
                    {
                        _reminders[index] = existing with
                        {
                            Title = draft.Title,
                            Detail = draft.Detail,
                            Basis = draft.Basis,
                            SuggestedAction = draft.SuggestedAction,
                            Severity = draft.Severity,
                            Active = true,
                        };
                    }
                }

                continue;
            }

            if (_cooldowns.TryGetValue(key, out var until) && now < until)
            {
                continue;
            }

            var reminder = new ReminderDto(
                Guid.CreateVersion7().ToString("N"),
                key,
                draft.Type,
                draft.Severity,
                draft.Title,
                draft.Detail,
                draft.Basis,
                draft.SuggestedAction,
                now,
                true,
                false);
            _reminders.Add(reminder);
            _active[key] = reminder.Id;
            Prune();
        }
    }

    private void DeactivateAll(DateTimeOffset now)
    {
        foreach (var key in _active.Keys.ToArray())
        {
            Deactivate(key, now);
        }
    }

    private void Deactivate(string key, DateTimeOffset now)
    {
        if (!_active.TryGetValue(key, out var id))
        {
            return;
        }

        _active.Remove(key);
        var index = _reminders.FindIndex(item => item.Id == id);
        if (index < 0)
        {
            return;
        }

        var existing = _reminders[index];
        _reminders[index] = existing with { Active = false };
        _cooldowns[key] = now + CooldownFor(existing.Type);
    }

    private void Prune()
    {
        while (_reminders.Count > MaximumRetained)
        {
            var index = _reminders.FindIndex(item => !item.Active);
            if (index < 0)
            {
                break;
            }

            _reminders.RemoveAt(index);
        }
    }

    private void ResetSamplesAndTransitions()
    {
        _previousWeather = null;
        _previousSafetyCar = null;
        _previousLap = null;
        _previousFuel = null;
        _fuelSamples.Clear();
    }

    private ReminderListDto SnapshotLocked() =>
        new(
            _reminders
                .OrderByDescending(item => item.Active)
                .ThenByDescending(item => item.Severity)
                .ThenByDescending(item => item.OccurredAt)
                .ToArray(),
            _lastObservedAt,
            RuleVersion);

    private string SafetyCarKey() => $"sc:{_sessionKey}";

    private string VirtualSafetyCarKey() => $"vsc:{_sessionKey}";

    private static string SessionKey(TelemetrySessionDto session) =>
        string.IsNullOrWhiteSpace(session.SessionId)
            ? $"fallback:{session.TrackName}|{session.SessionType}|{session.TotalLaps}"
            : session.SessionId;

    private static TimeSpan CooldownFor(string type) => type switch
    {
        "Rain" => RainCooldown,
        "SafetyCar" or "VirtualSafetyCar" => SafetyCarCooldown,
        "TyreAge" => TyreCooldown,
        "FuelRisk" => FuelCooldown,
        "OpponentPit" => TimeSpan.Zero,
        _ => TimeSpan.FromSeconds(30),
    };

    private static string WeatherName(byte weather) => weather switch
    {
        0 => "晴朗",
        1 => "少云",
        2 => "阴天",
        3 => "小雨",
        4 => "大雨",
        5 => "暴雨",
        _ => $"未知天气（{weather}）",
    };

    private static string CompoundName(byte compound) => compound switch
    {
        16 => "C5（软胎）",
        17 => "C4（中性胎）",
        18 => "C3（硬胎）",
        19 => "C2（硬胎）",
        20 => "C1（硬胎）",
        7 => "半雨胎",
        8 => "全雨胎",
        _ => $"未知配方（{compound}）",
    };

    private sealed record ReminderDraft(
        string Type,
        ReminderSeverity Severity,
        string Title,
        string Detail,
        string Basis,
        string SuggestedAction);

    private sealed record EventReminder(ReminderDraft Draft, DateTimeOffset ExpiresAt);
}
