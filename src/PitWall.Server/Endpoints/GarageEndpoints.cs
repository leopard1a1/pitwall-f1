using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

public static class GarageEndpoints
{
    public static void MapGarageEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/garage/performance", (
            GameTitle game,
            string season,
            string team,
            GarageStore garage) =>
        {
            if (string.IsNullOrWhiteSpace(season) || string.IsNullOrWhiteSpace(team))
            {
                throw new ApiProblemException(400, "TEAM_REQUIRED", "必须指定赛季和车队。", "请重新选择车队。");
            }

            var snapshots = garage.ReadPerformanceHistory(game, season, team, out var diagnostics);
            return Results.Ok(new PerformanceHistoryDto(snapshots.Select(ToDto).ToArray(), diagnostics.Select(item => item.Message).ToArray()));
        });

        app.MapPost("/api/v1/garage/performance", async (
            HttpContext context,
            GarageStore garage,
            IDataClock clock) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<CreatePerformanceSnapshotRequest>(context);
            var locks = new List<PerformanceComponent>();
            foreach (var name in request.LockedFields)
            {
                if (!Enum.TryParse<PerformanceComponent>(name, ignoreCase: true, out var component))
                {
                    throw new ApiProblemException(400, "PERFORMANCE_FIELD_INVALID", $"未知的性能分项 {name}。", "请只锁定目录中的四项分项。");
                }

                locks.Add(component);
            }

            var snapshot = new CarPerformanceSnapshot
            {
                Id = Guid.CreateVersion7().ToString("N"),
                Game = request.Game,
                Season = request.Season,
                Team = request.Team,
                Aerodynamics = request.Aerodynamics,
                Chassis = request.Chassis,
                PowerUnit = request.PowerUnit,
                Reliability = request.Reliability,
                Overall = request.Overall,
                Round = request.Round,
                PreviousSnapshotId = request.PreviousSnapshotId,
                Source = SourceKind.Manual,
                LockedFields = locks.Distinct().ToArray(),
                CreatedAt = clock.UtcNow,
            };
            try
            {
                var stored = garage.SavePerformance(snapshot, clock.UtcNow);
                return Results.Ok(ToDto(stored));
            }
            catch (PerformanceValidationException exception)
            {
                throw new ApiProblemException(400, "PERFORMANCE_INVALID", exception.Message, "请修正性能值或锁定项后重试；缺失值保持未知，不要填 0 代替。");
            }
        }).RequireCapability(Capability.WriteNonDestructive);
    }

    internal static PerformanceSnapshotDto ToDto(CarPerformanceSnapshot snapshot) =>
        new(
            snapshot.Id,
            snapshot.VersionNumber,
            snapshot.Game,
            snapshot.Season,
            snapshot.Team,
            snapshot.Aerodynamics,
            snapshot.Chassis,
            snapshot.PowerUnit,
            snapshot.Reliability,
            snapshot.Overall,
            snapshot.Source.ToString(),
            snapshot.LockedFields.Select(item => item.ToString()).ToArray(),
            snapshot.CreatedAt,
            snapshot.Round,
            snapshot.PreviousSnapshotId,
            snapshot.StaleReason);
}
