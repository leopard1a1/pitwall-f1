using PitWall.Contracts;
using PitWall.Server.Realtime;
using PitWall.Server.Security;
using PitWall.Server.Telemetry;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

public static class TelemetryEndpoints
{
    public static void MapTelemetryEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/telemetry/status", (TelemetryRuntime runtime) =>
            Results.Ok(runtime.GetStatus()));

        app.MapPost("/api/v1/host/telemetry/start", async (
            SettingsService settings,
            TelemetryRuntime runtime,
            CancellationToken cancellationToken) =>
        {
            var current = settings.Snapshot;
            try
            {
                return Results.Ok(await runtime.StartAsync(current.TelemetryPort, current.ListenScope, cancellationToken));
            }
            catch (TelemetryBindException exception)
            {
                throw new ApiProblemException(
                    409,
                    "UDP_PORT_UNAVAILABLE",
                    exception.Message,
                    "请释放该 UDP 端口、改用可用端口或检查监听权限后重试。");
            }
        }).RequireCapability(Capability.ManageConnection);

        app.MapPost("/api/v1/host/telemetry/stop", async (TelemetryRuntime runtime) =>
            Results.Ok(await runtime.StopAsync("用户在驾驶台停止接收。")))
            .RequireCapability(Capability.ManageConnection);

        app.MapPost("/api/v1/live/ticket", (LiveTicketService tickets) =>
            Results.Ok(tickets.Issue()));
    }
}

