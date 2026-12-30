using PitWall.Contracts;
using PitWall.Server.RacePlan;
using PitWall.Server.Security;

namespace PitWall.Server.Endpoints;

public static class RacePlanEndpoints
{
    public static void MapRacePlanEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/race-plan", (RacePlanService service) => Results.Ok(service.GetState()))
            .RequireCapability(Capability.ViewData);

        app.MapPost("/api/v1/race-plan/evaluate", (RacePlanService service) => Results.Ok(service.EvaluateManual()))
            .RequireCapability(Capability.WriteNonDestructive);

        app.MapPost("/api/v1/race-plan/locks", async (HttpContext context, RacePlanService service) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<RacePlanLockRequest>(context);
            return Results.Ok(service.SetLocks(request.LockedFields));
        }).RequireCapability(Capability.WriteNonDestructive);

        app.MapPost("/api/v1/race-plan/restore", async (HttpContext context, RacePlanService service) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<RacePlanRestoreRequest>(context);
            return Results.Ok(service.Restore(request.VersionId));
        }).RequireCapability(Capability.WriteNonDestructive);
    }
}
