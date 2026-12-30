using System.Text.Json;
using PitWall.Contracts;

namespace PitWall.Storage;

public sealed class RateRevisionConflictException(long currentRevision)
    : Exception($"损耗倍率配置已被修改（当前修订 {currentRevision}），请刷新后重试。")
{
    public long CurrentRevision { get; } = currentRevision;
}

/// <summary>
/// Persistence for track degradation rates: manual value/lock lives in profile.v1.json; each learned
/// scope is a separate rates/{scope}.json. Saving an automatic scope never rewrites the manual profile.
/// </summary>
public sealed class TrackRateStore(DataDirectoryLayout layout, JsonFileStore files)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;
    private readonly object _gate = new();

    public TrackRateProfile LoadProfile(GameTitle game, string trackName)
    {
        lock (_gate)
        {
            return ReadProfile(game, trackName);
        }
    }

    public TrackRateProfile SaveManual(
        GameTitle game,
        string trackName,
        long expectedRevision,
        ManualDegradationRate? manual,
        DateTimeOffset now)
    {
        if (manual is not null)
        {
            DegradationRateRules.ThrowIfInvalid(manual.SecondsPerLap, manual.Low, manual.High);
        }

        lock (_gate)
        {
            var current = ReadProfile(game, trackName);
            if (current.Revision != expectedRevision)
            {
                throw new RateRevisionConflictException(current.Revision);
            }

            var next = current with
            {
                Revision = current.Revision + 1,
                UpdatedAt = now,
                Manual = manual,
            };
            _files.Write(ProfilePath(game, trackName), next);
            return next;
        }
    }

    public void SaveAutomatic(LearnedDegradationRate rate)
    {
        Validate(rate);
        lock (_gate)
        {
            _files.Write(RatePath(rate.Game, rate.TrackName, rate.ScopeKey), rate);
        }
    }

    public IReadOnlyList<LearnedDegradationRate> ListAutomatic(
        GameTitle game,
        string trackName,
        out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var problems = new List<SessionDiagnostic>();
        var rates = new List<LearnedDegradationRate>();
        lock (_gate)
        {
            var directory = RatesDirectory(game, trackName);
            if (Directory.Exists(directory))
            {
                foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
                {
                    try
                    {
                        var rate = _files.Read<LearnedDegradationRate>(path);
                        Validate(rate);
                        if (rate.Game != game || !string.Equals(rate.TrackName, trackName, StringComparison.Ordinal))
                        {
                            throw new CorruptDocumentException(path, new JsonException("倍率记录的赛道与所在目录不一致。"));
                        }

                        rates.Add(rate);
                    }
                    catch (Exception exception) when (exception is CorruptDocumentException or SessionWriteException or JsonException)
                    {
                        problems.Add(new SessionDiagnostic(path, exception.Message));
                    }
                }
            }
        }

        diagnostics = problems;
        return rates.OrderBy(item => item.ScopeKey, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Removes derived automatic rate ranges for one track; the manual profile is untouched.</summary>
    public int RemoveAutomatic(GameTitle game, string trackName)
    {
        var directory = RatesDirectory(game, trackName);
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        var removed = 0;
        foreach (var path in Directory.EnumerateFiles(directory, "*.json").ToArray())
        {
            File.Delete(path);
            removed++;
        }

        if (!Directory.EnumerateFileSystemEntries(directory).Any())
        {
            Directory.Delete(directory);
        }

        return removed;
    }

    private TrackRateProfile ReadProfile(GameTitle game, string trackName)
    {
        var path = ProfilePath(game, trackName);
        if (!File.Exists(path))
        {
            return new TrackRateProfile(1, game, trackName, 0, null, null);
        }

        var profile = _files.Read<TrackRateProfile>(path);
        if (profile.SchemaVersion != 1 ||
            profile.Game != game ||
            !string.Equals(profile.TrackName, trackName, StringComparison.Ordinal) ||
            profile.Revision < 0)
        {
            throw new CorruptDocumentException(path, new JsonException("倍率配置缺少必要字段或与所在位置不一致。"));
        }

        if (profile.Manual is { } manual)
        {
            DegradationRateRules.ThrowIfInvalid(manual.SecondsPerLap, manual.Low, manual.High);
        }

        return profile;
    }

    private static void Validate(LearnedDegradationRate rate)
    {
        if (rate.SchemaVersion != 1 ||
            string.IsNullOrWhiteSpace(rate.ScopeKey) ||
            string.IsNullOrWhiteSpace(rate.TrackName) ||
            string.IsNullOrWhiteSpace(rate.SessionType) ||
            string.IsNullOrWhiteSpace(rate.RaceLength) ||
            string.IsNullOrWhiteSpace(rate.MethodVersion) ||
            rate.Limitations is null ||
            rate.Evidence is null ||
            rate.SampleStints < 0 ||
            rate.SampleLaps < 0)
        {
            throw new CorruptDocumentException(rate.ScopeKey, new JsonException("倍率记录缺少必要字段。"));
        }

        if (rate.Reliable)
        {
            if (rate.SecondsPerLap is null ||
                !DegradationRateRules.IsValid(rate.SecondsPerLap.Value, rate.Low, rate.High))
            {
                throw new CorruptDocumentException(rate.ScopeKey, new JsonException("可靠倍率缺少有效区间。"));
            }
        }
        else if (rate.SecondsPerLap is not null)
        {
            throw new CorruptDocumentException(rate.ScopeKey, new JsonException("不可靠倍率不得包含精确值。"));
        }
    }

    private string BaseDirectory(GameTitle game, string trackName) =>
        SafeNames.ResolveUnderRoot(
            _layout.TrackRatesDirectory,
            SafeNames.SanitizeSegment(GameNames.Display(game)),
            SafeNames.SanitizeSegment(trackName));

    private string ProfilePath(GameTitle game, string trackName) =>
        SafeNames.ResolveUnderRoot(BaseDirectory(game, trackName), "profile.v1.json");

    private string RatesDirectory(GameTitle game, string trackName) =>
        SafeNames.ResolveUnderRoot(BaseDirectory(game, trackName), "rates");

    private string RatePath(GameTitle game, string trackName, string scopeKey) =>
        SafeNames.ResolveUnderRoot(
            RatesDirectory(game, trackName),
            SafeNames.SanitizeSegment(scopeKey) + ".json");
}
