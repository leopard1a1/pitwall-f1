using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.Rates;

/// <summary>
/// Coordinates manual rate persistence, on-demand learning from archived sessions and rate
/// resolution for strategy generation. Manual values always outrank automatic candidates.
/// </summary>
internal sealed class TrackRateService(
    SessionStore sessions,
    TrackRateStore rates,
    IDataClock clock)
{
    private readonly SessionStore _sessions = sessions;
    private readonly TrackRateStore _rates = rates;
    private readonly IDataClock _clock = clock;

    public TrackRatesDto Get(GameTitle game, string trackName)
    {
        EnsureTrack(trackName);
        var profile = _rates.LoadProfile(game, trackName);
        var automatic = _rates.ListAutomatic(game, trackName, out var diagnostics);
        return new TrackRatesDto(
            game,
            trackName,
            profile.Revision,
            profile.UpdatedAt,
            profile.Manual,
            automatic,
            diagnostics.Select(item => item.Message).ToArray());
    }

    public TrackRatesDto UpdateManual(UpdateManualRateRequest request)
    {
        EnsureTrack(request.TrackName);
        if (!DegradationRateRules.IsValid(request.SecondsPerLap, request.Low, request.High))
        {
            throw new ApiProblemException(
                400,
                "RATE_INVALID",
                $"手动损耗倍率必须在 0～{DegradationRateRules.MaxSecondsPerLap} 秒/圈之间，且满足 下限 ≤ 中心值 ≤ 上限。",
                "请修正倍率区间后重试。");
        }

        var now = _clock.UtcNow;
        try
        {
            _rates.SaveManual(
                request.Game,
                request.TrackName,
                request.Revision,
                new ManualDegradationRate(request.SecondsPerLap, request.Low, request.High, request.Locked, now),
                now);
        }
        catch (RateRevisionConflictException exception)
        {
            throw new ApiProblemException(409, "RATE_CONFLICT", exception.Message, "请刷新倍率配置后重试。");
        }

        return Get(request.Game, request.TrackName);
    }

    public TrackRatesDto ClearManual(ClearManualRateRequest request)
    {
        EnsureTrack(request.TrackName);
        var now = _clock.UtcNow;
        try
        {
            _rates.SaveManual(request.Game, request.TrackName, request.Revision, null, now);
        }
        catch (RateRevisionConflictException exception)
        {
            throw new ApiProblemException(409, "RATE_CONFLICT", exception.Message, "请刷新倍率配置后重试。");
        }

        return Get(request.Game, request.TrackName);
    }

    public RecomputeRatesResultDto Recompute(RecomputeRatesRequest request)
    {
        EnsureTrack(request.TrackName);
        var extracted = SessionDegradationExtractor.Extract(_sessions, request.Game, request.TrackName);
        var learned = DegradationLearner.Learn(extracted.Stints, _clock.UtcNow);
        foreach (var rate in learned)
        {
            _rates.SaveAutomatic(rate);
        }

        return new RecomputeRatesResultDto(
            request.Game,
            request.TrackName,
            extracted.SessionsScanned,
            extracted.SessionsEligible,
            learned,
            extracted.Diagnostics);
    }

    public DegradationRateCandidate? ResolveManualCandidate(GameTitle game, string trackName, out bool locked)
    {
        locked = false;
        var manual = _rates.LoadProfile(game, trackName).Manual;
        if (manual is null)
        {
            return null;
        }

        locked = manual.Locked;
        return new DegradationRateCandidate(manual.SecondsPerLap, manual.Low, manual.High, 0, 0, Manual: true);
    }

    public DegradationRateCandidate? ResolveAutomaticCandidate(
        GameTitle game,
        string trackName,
        RaceLength raceLength,
        bool isWet)
    {
        var label = RateScopeKeys.RaceLengthLabel(raceLength);
        var automatic = _rates.ListAutomatic(game, trackName, out _);
        var scope = automatic
            .Where(item =>
                item.Compound is null &&
                item.RaceLength == label &&
                item.IsWet == isWet &&
                item.SessionType is "正赛" or "冲刺赛")
            .OrderByDescending(item => item.Reliable)
            .ThenByDescending(item => item.ComputedAt)
            .FirstOrDefault();
        if (scope is null)
        {
            return null;
        }

        return new DegradationRateCandidate(
            scope.SecondsPerLap ?? 0m,
            scope.Low,
            scope.High,
            scope.SampleStints,
            scope.SampleLaps,
            Manual: false);
    }

    private static void EnsureTrack(string trackName)
    {
        if (string.IsNullOrWhiteSpace(trackName) || trackName.Length > 200)
        {
            throw new ApiProblemException(400, "TRACK_INVALID", "赛道名称不能为空。", "请选择或填写赛道后重试。");
        }
    }
}
