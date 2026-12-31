using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Server.Endpoints;

public static class TrackEndpoints
{
    public static void MapTrackEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/tracks/catalog", (GameTitle game) =>
        {
            var tracks = TrackCatalog.For(game);
            var dtos = tracks.Select(track => new TrackDto(
                track.Id,
                track.Order,
                track.Name,
                track.OriginalName,
                track.GrandPrix,
                track.Country,
                track.City,
                track.IsAdditional,
                track.TrackType,
                track.Aliases.ToArray(),
                track.LengthMetres,
                track.Turns,
                track.StandardLaps,
                track.Facts.Select(fact => new TrackFactDto(
                    fact.Key,
                    fact.Label,
                    fact.Value,
                    fact.Unit,
                    fact.Source,
                    fact.IsProvided,
                    fact.IsModelValue)).ToArray(),
                track.CharacteristicsComplete,
                track.Characteristics.Select(item => new TrackCharacteristicDto(
                    item.Key,
                    item.Label,
                    item.Unit,
                    item.Value,
                    item.Source,
                    item.IsModelValue,
                    item.Note)).ToArray(),
                ToBaseline(track.DryBaseline),
                ToBaseline(track.WetBaseline),
                track.DryBaselineNote,
                track.WetBaselineNote)).ToArray();
            return Results.Ok(new TrackCatalogDto(
                game,
                TrackCatalog.VersionFor(game),
                TrackCatalog.VerificationNoteFor(game),
                dtos,
                dtos.Count(track => track.DryBaseline is not null),
                dtos.Count(track => track.WetBaseline is not null)));
        });
    }

    private static TrackBaselineDto? ToBaseline(TrackBaselineDefinition? baseline) =>
        baseline is null
            ? null
            : new TrackBaselineDto(
                baseline.Weather,
                baseline.Name,
                baseline.Source,
                baseline.VerificationNote,
                baseline.VerifiedAt,
                baseline.Values);
}
