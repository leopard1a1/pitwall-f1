using PitWall.Contracts;

namespace PitWall.Storage;

public sealed record DegradationExtractionResult(
    IReadOnlyList<ComparableStint> Stints,
    int SessionsScanned,
    int SessionsEligible,
    IReadOnlyList<string> Diagnostics);

/// <summary>
/// Builds comparable clean stints from complete, non-simulated race sessions of one game/track.
/// Incomplete sessions, practice/qualifying, simulated data, red-flag sessions, first/out/in laps,
/// invalid laps and safety-car/VSC windows are excluded before the learner sees a sample.
/// </summary>
public static class SessionDegradationExtractor
{
    public static DegradationExtractionResult Extract(
        SessionStore sessions,
        GameTitle game,
        string trackName)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var manifests = sessions.List(out var listDiagnostics);
        var notes = new List<string>();
        var stints = new List<ComparableStint>();
        var scanned = 0;
        var eligible = 0;

        foreach (var manifest in manifests)
        {
            if (!string.Equals(manifest.Game, game.ToString(), StringComparison.Ordinal) ||
                !string.Equals(manifest.TrackName, trackName, StringComparison.Ordinal))
            {
                continue;
            }

            scanned++;
            if (!manifest.IsComplete)
            {
                notes.Add($"场次 {manifest.Id} 未完成，不参与倍率学习。");
                continue;
            }

            if (manifest.Simulated)
            {
                notes.Add($"场次 {manifest.Id} 为模拟/回放数据，不参与倍率学习。");
                continue;
            }

            if (!IsRaceSession(manifest.SessionType))
            {
                notes.Add($"场次 {manifest.Id} 类型“{manifest.SessionType}”不参与倍率学习。");
                continue;
            }

            if (manifest.WeatherCode is not (0 or 1 or 2 or 3))
            {
                notes.Add($"场次 {manifest.Id} 干湿未知，不参与倍率学习。");
                continue;
            }

            var directory = sessions.FindSessionDirectory(manifest.Id);
            if (directory is null)
            {
                notes.Add($"场次 {manifest.Id} 找不到已提交数据，不参与倍率学习。");
                continue;
            }

            IReadOnlyList<LapRecord> laps;
            IReadOnlyList<SessionEventRecord> events;
            try
            {
                laps = sessions.ReadCommittedLaps(directory, manifest);
                events = sessions.ReadCommittedEvents(directory, manifest);
            }
            catch (Exception exception) when (exception is CorruptDocumentException or SessionWriteException)
            {
                notes.Add($"场次 {manifest.Id} 已提交圈/事件损坏，不参与倍率学习：{exception.Message}");
                continue;
            }

            if (events.Any(item => item.Type == "RedFlag"))
            {
                notes.Add($"场次 {manifest.Id} 含红旗事件，整场不参与倍率学习。");
                continue;
            }

            eligible++;
            var isWet = manifest.WeatherCode != 0;
            var excludedLaps = SafetyCarExcludedLaps(laps, events);
            var sessionStints = BuildStints(manifest, laps, isWet, excludedLaps, notes);
            stints.AddRange(sessionStints);
        }

        return new DegradationExtractionResult(
            stints,
            scanned,
            eligible,
            notes.Concat(listDiagnostics.Select(item => item.Message)).ToArray());
    }

    private static bool IsRaceSession(string sessionType) =>
        sessionType is "正赛" or "冲刺赛";

    private static IReadOnlyList<ComparableStint> BuildStints(
        SessionManifest manifest,
        IReadOnlyList<LapRecord> laps,
        bool isWet,
        IReadOnlySet<int> excludedLaps,
        List<string> notes)
    {
        if (!Enum.TryParse<GameTitle>(manifest.Game, ignoreCase: false, out var game))
        {
            notes.Add($"场次 {manifest.Id} 的游戏标识无法识别，不参与倍率学习。");
            return [];
        }

        var groups = new List<List<LapRecord>>();
        foreach (var lap in laps.OrderBy(item => item.LapNumber))
        {
            if (groups.Count == 0)
            {
                groups.Add([lap]);
                continue;
            }

            var current = groups[^1];
            var previous = current[^1];
            var contiguous = lap.LapNumber == previous.LapNumber + 1;
            var sameTyres = lap.ActualTyreCompound == previous.ActualTyreCompound &&
                            lap.TyresAgeLaps > previous.TyresAgeLaps;
            if (contiguous && sameTyres)
            {
                current.Add(lap);
            }
            else
            {
                groups.Add([lap]);
            }
        }

        var results = new List<ComparableStint>();
        var unknownCompounds = new HashSet<byte>();
        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            var compound = CompoundName(group[0].ActualTyreCompound);
            if (compound is null)
            {
                unknownCompounds.Add(group[0].ActualTyreCompound);
                continue;
            }

            var clean = new List<ComparableLap>();
            for (var lapIndex = 0; lapIndex < group.Count; lapIndex++)
            {
                var lap = group[lapIndex];
                if (!lap.Valid || lap.LapTimeMs is not { } lapTimeMs || lapTimeMs is < 20_000 or > 600_000)
                {
                    continue;
                }

                if (lap.LapNumber == 1 || excludedLaps.Contains(lap.LapNumber))
                {
                    continue;
                }

                var isOutLap = lapIndex == 0;
                var isInLap = lapIndex == group.Count - 1 && index != groups.Count - 1;
                if (isOutLap || isInLap)
                {
                    continue;
                }

                clean.Add(new ComparableLap(
                    lap.LapNumber,
                    lap.TyresAgeLaps,
                    lapTimeMs / 1000m,
                    lap.FuelRemainingKg));
            }

            if (clean.Count == 0)
            {
                continue;
            }

            results.Add(new ComparableStint(
                game,
                manifest.TrackName,
                manifest.SessionType,
                manifest.RaceLength,
                isWet,
                compound,
                manifest.Id,
                index + 1,
                group[0].LapNumber,
                group[^1].LapNumber,
                clean));
        }

        if (unknownCompounds.Count > 0)
        {
            notes.Add($"场次 {manifest.Id} 含未识别轮胎配方 {string.Join(',', unknownCompounds.Order())}，相关 stint 已跳过。");
        }

        return results;
    }

    private static IReadOnlySet<int> SafetyCarExcludedLaps(
        IReadOnlyList<LapRecord> laps,
        IReadOnlyList<SessionEventRecord> events)
    {
        var excluded = new HashSet<int>();
        var orderedLaps = laps.OrderBy(item => item.CompletedAt).ToArray();
        var scStart = (DateTimeOffset?)null;
        foreach (var sessionEvent in events.Where(item => item.Type == "SafetyCar").OrderBy(item => item.OccurredAt))
        {
            var parts = (sessionEvent.Detail ?? string.Empty).Split(':');
            var ending = parts.Length >= 3 && parts[2] is "1" or "2" or "3";
            if (!ending && scStart is null)
            {
                scStart = sessionEvent.OccurredAt;
            }
            else if (ending && scStart is { } start)
            {
                ExcludeWindow(excluded, orderedLaps, start, sessionEvent.OccurredAt);
                scStart = null;
            }
        }

        if (scStart is { } openStart)
        {
            ExcludeWindow(excluded, orderedLaps, openStart, DateTimeOffset.MaxValue);
        }

        return excluded;
    }

    private static void ExcludeWindow(
        HashSet<int> excluded,
        IReadOnlyList<LapRecord> orderedLaps,
        DateTimeOffset start,
        DateTimeOffset end)
    {
        var firstAfterEnd = (LapRecord?)null;
        foreach (var lap in orderedLaps)
        {
            if (lap.CompletedAt >= start && lap.CompletedAt <= end)
            {
                excluded.Add(lap.LapNumber);
            }
            else if (lap.CompletedAt > end && firstAfterEnd is null)
            {
                firstAfterEnd = lap;
            }
        }

        if (firstAfterEnd is not null)
        {
            excluded.Add(firstAfterEnd.LapNumber);
        }
    }

    private static string? CompoundName(byte compound) => compound switch
    {
        16 => "Soft",
        17 => "Medium",
        18 => "Hard",
        7 => "Intermediate",
        8 => "Wet",
        _ => null,
    };
}
