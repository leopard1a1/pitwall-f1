using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Telemetry;
using PitWall.Server.RacePlan;
using PitWall.Storage;

namespace PitWall.Server.Realtime;

public sealed class LiveUpdateBroadcaster(
    IHubContext<LiveHub> hub,
    TelemetryRuntime runtime,
    ReminderEngine reminders,
    RacePlanService racePlans,
    IDataClock clock) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);
    private readonly IHubContext<LiveHub> _hub = hub;
    private readonly TelemetryRuntime _runtime = runtime;
    private readonly ReminderEngine _reminders = reminders;
    private readonly RacePlanService _racePlans = racePlans;
    private readonly IDataClock _clock = clock;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        string? previous = null;
        string? previousPlan = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            var status = _runtime.GetStatus();
            _reminders.Observe(status, _clock.UtcNow);
            _racePlans.Observe(status, _clock.UtcNow);
            var serialized = JsonSerializer.Serialize(status, PitWallJson.Options);
            if (!string.Equals(serialized, previous, StringComparison.Ordinal))
            {
                previous = serialized;
                await _hub.Clients.All.SendAsync("telemetry", status, stoppingToken);
            }

            var plan = _racePlans.GetState();
            var planKey = PlanKey(plan);
            if (!string.Equals(planKey, previousPlan, StringComparison.Ordinal))
            {
                previousPlan = planKey;
                await _hub.Clients.All.SendAsync("racePlan", plan, stoppingToken);
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private static string PlanKey(RacePlanStateDto plan) =>
        string.Join(
            '\u001f',
            plan.SessionId ?? "-",
            plan.Ready,
            plan.NotReadyReason ?? "-",
            plan.Current?.Id ?? "-",
            plan.History.Count,
            string.Join("|", plan.Notes));
}
