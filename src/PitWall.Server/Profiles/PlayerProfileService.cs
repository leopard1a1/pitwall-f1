using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Storage;

namespace PitWall.Server.Profiles;

public sealed class PlayerProfileService(
    SessionStore sessions,
    PlayerProfileStore profiles,
    IDataClock clock)
{
    private readonly SessionStore _sessions = sessions;
    private readonly PlayerProfileStore _profiles = profiles;
    private readonly IDataClock _clock = clock;

    public DriverProfileDto Get(GameTitle game, bool? wetFilter)
    {
        var state = _profiles.LoadState(game);
        var manifests = _sessions.List(out var listDiagnostics);
        var diagnostics = listDiagnostics.Select(item => item.Message).ToList();
        var laps = new List<ProfileLap>();
        foreach (var manifest in manifests)
        {
            if (manifest.Simulated ||
                !Enum.TryParse<GameTitle>(manifest.Game, out var manifestGame) ||
                manifestGame != game)
            {
                continue;
            }

            var directory = _sessions.FindSessionDirectory(manifest.Id);
            if (directory is null)
            {
                continue;
            }

            try
            {
                bool? isWet = manifest.WeatherCode switch
                {
                    >= 3 and <= 5 => true,
                    <= 2 => false,
                    _ => null,
                };
                foreach (var lap in _sessions.ReadCommittedLaps(directory, manifest))
                {
                    if (lap.LapTimeMs is not null)
                    {
                        laps.Add(new ProfileLap(
                            manifestGame,
                            manifest.Id,
                            lap.LapNumber,
                            lap.CompletedAt,
                            lap.LapTimeMs.Value,
                            lap.Valid,
                            isWet,
                            manifest.Simulated));
                    }
                }
            }
            catch (CorruptDocumentException exception)
            {
                diagnostics.Add(exception.Message);
            }
        }

        var version = DriverProfileCalculator.Build(
            $"profile-{game}",
            game,
            laps,
            _clock.UtcNow,
            state.ClearedAt,
            wetFilter);
        return ToDto(version, diagnostics);
    }

    public DriverProfileDto Clear(GameTitle game)
    {
        _profiles.Clear(game, _clock.UtcNow);
        return Get(game, null);
    }

    public DriverPreferenceDto GetPreference(GameTitle game)
    {
        var stored = _profiles.LoadPreference(game);
        return new DriverPreferenceDto(game, stored.Revision, stored.RiskAppetite, stored.Priority);
    }

    public DriverPreferenceDto SavePreference(GameTitle game, long revision, string risk, string priority)
    {
        var preference = DriverPreference.Default.WithRisk(risk).WithPriority(priority);
        var stored = _profiles.SavePreference(game, revision, preference, _clock.UtcNow);
        return new DriverPreferenceDto(game, stored.Revision, stored.RiskAppetite, stored.Priority);
    }

    private static DriverProfileDto ToDto(DriverProfileVersion version, IReadOnlyList<string> diagnostics) =>
        new(
            version.Id,
            version.Game,
            version.GeneratedAt,
            version.ClearedAt,
            version.ValidLapCount,
            version.SessionCount,
            version.OverallConfidence,
            version.OverallBand,
            version.Dimensions.Select(item => new ProfileDimensionDto(
                item.Dimension.ToString(),
                item.Name,
                item.Status.ToString(),
                item.Value,
                item.Band,
                item.SampleLaps,
                item.SampleSessions,
                item.Confidence,
                item.Basis,
                item.Limitations)).ToArray(),
            diagnostics);
}

