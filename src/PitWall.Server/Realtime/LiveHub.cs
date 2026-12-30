using Microsoft.AspNetCore.SignalR;
using PitWall.Server.RacePlan;
using PitWall.Server.Telemetry;

namespace PitWall.Server.Realtime;

public sealed class LiveHub(TelemetryRuntime runtime, RacePlanService racePlans) : Hub
{
    private readonly TelemetryRuntime _runtime = runtime;
    private readonly RacePlanService _racePlans = racePlans;

    public override async Task OnConnectedAsync()
    {
        await Clients.Caller.SendAsync("telemetry", _runtime.GetStatus());
        await Clients.Caller.SendAsync("racePlan", _racePlans.GetState());
        await base.OnConnectedAsync();
    }
}
