using PitWall.Contracts;
using PitWall.Engine;
using PitWall.Storage;

namespace PitWall.Telemetry.Tests;

public sealed class DegradationExtractionTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 19, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Extractor_builds_clean_comparable_stints_and_excludes_ineligible_sessions()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);
        var elapsed = 0UL;

        CreateSession(store, ++elapsed, "正赛", simulated: false, weather: 0, RaceLaps());
        CreateSession(store, ++elapsed, "正赛", simulated: true, weather: 0, RaceLaps(simulated: true));
        CreateSession(store, ++elapsed, "正赛", simulated: false, weather: 0, RaceLaps(), closeStatus: StoredSessionStatus.StoppedIncomplete);
        CreateSession(store, ++elapsed, "练习", simulated: false, weather: 0, RaceLaps());
        CreateSession(store, ++elapsed, "正赛", simulated: false, weather: null, RaceLaps());
        CreateSession(store, ++elapsed, "正赛", simulated: false, weather: 0, RaceLaps(), redFlag: true);

        var extracted = SessionDegradationExtractor.Extract(store, GameTitle.F1_25, "巴林国际赛道");

        Assert.Equal(6, extracted.SessionsScanned);
        Assert.Equal(1, extracted.SessionsEligible);
        Assert.Equal(3, extracted.Stints.Count);
        Assert.All(extracted.Stints, stint => Assert.False(stint.IsWet));
        Assert.All(extracted.Stints, stint => Assert.Equal("正赛", stint.SessionType));
        Assert.All(extracted.Stints, stint => Assert.Equal("25%", stint.RaceLength));
        Assert.Equal(["Medium", "Hard", "Medium"], extracted.Stints.Select(stint => stint.Compound).ToArray());
        Assert.Equal([2, 3, 5, 6], extracted.Stints[0].Laps.Select(lap => lap.LapNumber).ToArray());
        Assert.Equal([9, 10, 11, 12, 13], extracted.Stints[1].Laps.Select(lap => lap.LapNumber).ToArray());
        Assert.Equal([16, 17, 18, 19, 20], extracted.Stints[2].Laps.Select(lap => lap.LapNumber).ToArray());
        Assert.DoesNotContain(extracted.Stints.SelectMany(stint => stint.Laps), lap => lap.LapNumber is 1 or 4 or 7 or 8 or 14 or 15);
        Assert.Contains(extracted.Diagnostics, item => item.Contains("模拟/回放", StringComparison.Ordinal));
        Assert.Contains(extracted.Diagnostics, item => item.Contains("未完成", StringComparison.Ordinal));
        Assert.Contains(extracted.Diagnostics, item => item.Contains("不参与", StringComparison.Ordinal) && item.Contains("练习", StringComparison.Ordinal));
        Assert.Contains(extracted.Diagnostics, item => item.Contains("干湿未知", StringComparison.Ordinal));
        Assert.Contains(extracted.Diagnostics, item => item.Contains("红旗", StringComparison.Ordinal));

        var learned = DegradationLearner.Learn(extracted.Stints, Start);
        var overall = learned.Single(item => item.Compound is null && !item.IsWet);
        Assert.True(overall.Reliable);
        Assert.Equal(3, overall.SampleStints);
        Assert.Equal(13, overall.SampleLaps);
        Assert.Equal(0.04m, overall.Low);
        Assert.Equal(0.05m, overall.High);
        Assert.Equal(0.046m, overall.SecondsPerLap);

        var medium = learned.Single(item => item.Compound == "Medium" && !item.IsWet);
        Assert.False(medium.Reliable);
        Assert.Null(medium.SecondsPerLap);
        Assert.Equal(2, medium.SampleStints);
        Assert.Equal(8, medium.SampleLaps);
        var hard = learned.Single(item => item.Compound == "Hard" && !item.IsWet);
        Assert.False(hard.Reliable);
        Assert.Null(hard.SecondsPerLap);
        Assert.Equal(1, hard.SampleStints);
        Assert.Equal(5, hard.SampleLaps);
    }

    [Fact]
    public void Extractor_excludes_safety_car_window_and_restart_lap()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);
        var clean = new List<LapRecord>();
        for (var lap = 1; lap <= 8; lap++)
        {
            clean.Add(Lap(lap, lap, 17, (uint)(90_000 + lap * 50)));
        }

        CreateSession(
            store,
            7,
            "正赛",
            simulated: false,
            weather: 0,
            clean,
            events:
            [
                ("SafetyCar", "SCAR:0:0:0", Start.AddMinutes(3.5)),
                ("SafetyCar", "SCAR:0:1:0", Start.AddMinutes(4.5)),
            ]);

        var extracted = SessionDegradationExtractor.Extract(store, GameTitle.F1_25, "巴林国际赛道");

        var stint = Assert.Single(extracted.Stints);
        Assert.Equal([2, 3, 6, 7, 8], stint.Laps.Select(lap => lap.LapNumber).ToArray());
        Assert.DoesNotContain(stint.Laps, lap => lap.LapNumber is 1 or 4 or 5);
    }

    [Fact]
    public void Rate_store_persists_manual_lock_and_automatic_scopes_without_overwriting_manual()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var store = new TrackRateStore(layout, new JsonFileStore(new AtomicFileWriter()));
        var now = Start;

        var initial = store.LoadProfile(GameTitle.F1_25, "巴林国际赛道");
        Assert.Equal(0, initial.Revision);
        Assert.Null(initial.Manual);

        var manual = new ManualDegradationRate(0.05m, 0.04m, 0.06m, Locked: true, now);
        var saved = store.SaveManual(GameTitle.F1_25, "巴林国际赛道", 0, manual, now);
        Assert.Equal(1, saved.Revision);
        Assert.Equal(manual, saved.Manual);
        Assert.Throws<RateRevisionConflictException>(() =>
            store.SaveManual(GameTitle.F1_25, "巴林国际赛道", 0, manual with { SecondsPerLap = 0.06m }, now));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            store.SaveManual(GameTitle.F1_25, "巴林国际赛道", 1, new ManualDegradationRate(0.9m, 0.8m, 1m, false, now), now));

        var reloaded = new TrackRateStore(layout, new JsonFileStore(new AtomicFileWriter()))
            .LoadProfile(GameTitle.F1_25, "巴林国际赛道");
        Assert.Equal(1, reloaded.Revision);
        Assert.Equal(0.05m, reloaded.Manual!.SecondsPerLap);
        Assert.True(reloaded.Manual.Locked);
        Assert.True(File.Exists(Path.Combine(
            layout.TrackRatesDirectory,
            "F1 25",
            "巴林国际赛道",
            "profile.v1.json")));

        var scopeKey = RateScopeKeys.Build(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", false, null);
        var rate = Learned(scopeKey, 0.05m, 0.04m, 0.06m, reliable: true);
        store.SaveAutomatic(rate);
        store.SaveAutomatic(Learned(scopeKey, 0.06m, 0.05m, 0.07m, reliable: true, now.AddMinutes(1)));
        var automatic = store.ListAutomatic(GameTitle.F1_25, "巴林国际赛道", out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.Equal(0.06m, Assert.Single(automatic).SecondsPerLap);

        var afterAuto = store.LoadProfile(GameTitle.F1_25, "巴林国际赛道");
        Assert.Equal(1, afterAuto.Revision);
        Assert.Equal(manual, afterAuto.Manual);

        var unreliable = Learned(
            RateScopeKeys.Build(GameTitle.F1_25, "巴林国际赛道", "正赛", "50%", false, "Medium"),
            0m,
            0m,
            0m,
            reliable: false) with { SampleStints = 2, SampleLaps = 8 };
        store.SaveAutomatic(unreliable);
        var mixed = store.ListAutomatic(GameTitle.F1_25, "巴林国际赛道", out var mixedDiagnostics);
        Assert.Empty(mixedDiagnostics);
        Assert.Equal(2, mixed.Count);
        Assert.False(mixed.Single(item => item.ScopeKey == unreliable.ScopeKey).Reliable);
        Assert.Null(mixed.Single(item => item.ScopeKey == unreliable.ScopeKey).SecondsPerLap);
        Assert.Throws<CorruptDocumentException>(() =>
            store.SaveAutomatic(Learned(scopeKey, 0.05m, 0.04m, 0.06m, reliable: true) with { SecondsPerLap = null }));

        var ratesDirectory = Path.Combine(layout.TrackRatesDirectory, "F1 25", "巴林国际赛道", "rates");
        File.WriteAllText(Path.Combine(ratesDirectory, "corrupt.json"), "{ not json");
        var withCorrupt = store.ListAutomatic(GameTitle.F1_25, "巴林国际赛道", out var corruptDiagnostics);
        Assert.Equal(2, withCorrupt.Count);
        Assert.Single(corruptDiagnostics);

        var cleared = store.SaveManual(GameTitle.F1_25, "巴林国际赛道", 1, null, now.AddMinutes(2));
        Assert.Equal(2, cleared.Revision);
        Assert.Null(cleared.Manual);
        Assert.Equal(2, store.ListAutomatic(GameTitle.F1_25, "巴林国际赛道", out _).Count);
    }

    private static SessionStore CreateStore(string root)
    {
        var layout = new DataDirectoryLayout(root);
        var writer = new AtomicFileWriter();
        DataRootBootstrapper.InitializeOrValidate(layout, writer);
        return new SessionStore(layout, writer);
    }

    private static void CreateSession(
        SessionStore store,
        ulong uid,
        string sessionType,
        bool simulated,
        byte? weather,
        IReadOnlyList<LapRecord> laps,
        StoredSessionStatus closeStatus = StoredSessionStatus.Ended,
        bool redFlag = false,
        IReadOnlyList<(string Type, string Detail, DateTimeOffset At)>? events = null)
    {
        var session = store.Create(
            new SessionCreateRequest(GameTitle.F1_25, "巴林国际赛道", sessionType, "25%", Start, uid, simulated, weather),
            Start);
        foreach (var lap in laps)
        {
            session.CommitLap(lap with { SessionId = session.Manifest.Id, Simulated = simulated }, Start.AddMinutes(lap.LapNumber));
        }

        if (redFlag)
        {
            session.CommitEvent("RedFlag", "RDFL", Start.AddMinutes(10), simulated, Start.AddMinutes(10));
        }

        if (events is not null)
        {
            foreach (var item in events)
            {
                session.CommitEvent(item.Type, item.Detail, item.At, simulated, item.At);
            }
        }

        session.Close(closeStatus, Start.AddMinutes(30), closeStatus == StoredSessionStatus.Ended ? null : "测试停止");
    }

    private static IReadOnlyList<LapRecord> RaceLaps(bool simulated = false)
    {
        var laps = new List<LapRecord>();
        for (var lap = 1; lap <= 7; lap++)
        {
            var time = lap == 5 ? 120_000U : (uint)(90_000 + lap * 50);
            laps.Add(Lap(lap, lap, 17, time, simulated: simulated, valid: lap != 4));
        }

        for (var lap = 8; lap <= 14; lap++)
        {
            laps.Add(Lap(lap, lap - 7, 18, (uint)(90_500 + (lap - 7) * 40), simulated: simulated));
        }

        for (var lap = 15; lap <= 20; lap++)
        {
            laps.Add(Lap(lap, lap - 14, 17, (uint)(90_000 + (lap - 14) * 50), simulated: simulated));
        }

        return laps;
    }

    private static LapRecord Lap(
        int lapNumber,
        int age,
        byte compound,
        uint timeMs,
        bool simulated = false,
        bool valid = true) =>
        new()
        {
            Id = Guid.CreateVersion7().ToString("N"),
            SessionId = "pending",
            LapNumber = lapNumber,
            LapTimeMs = timeMs,
            Valid = valid,
            ActualTyreCompound = compound,
            TyresAgeLaps = (byte)age,
            FuelRemainingKg = 50f - lapNumber,
            CompletedAt = Start.AddMinutes(lapNumber),
            Simulated = simulated,
        };

    private static LearnedDegradationRate Learned(
        string scopeKey,
        decimal central,
        decimal low,
        decimal high,
        bool reliable,
        DateTimeOffset? now = null) =>
        new(
            1,
            scopeKey,
            GameTitle.F1_25,
            "巴林国际赛道",
            "正赛",
            "25%",
            false,
            null,
            reliable,
            reliable ? central : null,
            low,
            high,
            reliable ? 3 : 0,
            reliable ? 12 : 0,
            DegradationLearner.MethodVersion,
            now ?? Start,
            ["测试限制"],
            [],
            reliable ? "来自 3 个可比 stint、12 个干净绿旗圈。" : "暂无可靠数据。");
}
