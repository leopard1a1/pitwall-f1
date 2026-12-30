using PitWall.Contracts;
using PitWall.Server.Rates;
using PitWall.Server.Security;

namespace PitWall.Server.Endpoints;

public static class RateEndpoints
{
    public static void MapRateEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/rates", (GameTitle game, string track, TrackRateService rates) =>
            Results.Ok(rates.Get(game, track)))
            .RequireCapability(Capability.ViewData);

        app.MapPut("/api/v1/host/rates/manual", async (
            HttpContext context,
            TrackRateService rates) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<UpdateManualRateRequest>(context);
            return Results.Ok(rates.UpdateManual(request));
        }).RequireCapability(Capability.ManageRates);

        app.MapPost("/api/v1/host/rates/manual/clear", async (
            HttpContext context,
            TrackRateService rates) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<ClearManualRateRequest>(context);
            return Results.Ok(rates.ClearManual(request));
        }).RequireCapability(Capability.ManageRates);

        app.MapPost("/api/v1/host/rates/recompute", async (
            HttpContext context,
            TrackRateService rates) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<RecomputeRatesRequest>(context);
            return Results.Ok(rates.Recompute(request));
        }).RequireCapability(Capability.ManageRates);
    }
}
