using PitWall.Contracts;
using PitWall.Storage;
using PitWall.Telemetry;
using System.Text.Json;

namespace PitWall.Telemetry.Tests;

public sealed class SessionAssemblerTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 20, 0, 0, TimeSpan.Zero);
    private readonly F125Codec _codec = new();

    [Fact]
    public void Session_is_created_from_first_session_packet_and_lap_is_committed_after_lap_increment()
    {
        using var temp = new TempDirectory();
        var (store, assembler) = Create(temp.Path, simulated: false);

        Feed(assembler, F125PacketBuilder.Session(), Start);
        Feed(assembler, F125PacketBuilder.Status(), Start.AddSeconds(1));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0, valid: false), Start.AddSeconds(2));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 3, lastLapMs: 91_234, valid: true), Start.AddSeconds(93));

        var manifest = store.List(out var diagnostics).Single();
        var lap = store.ReadCommittedLaps(store.FindSessionDirectory(manifest.Id)!, manifest).Single();
        Assert.Empty(diagnostics);
        Assert.Equal(2, lap.LapNumber);
        Assert.Equal(91_234U, lap.LapTimeMs);
        Assert.False(lap.Valid);
        Assert.Equal((byte)17, lap.ActualTyreCompound);
        Assert.Equal((byte)4, lap.TyresAgeLaps);
        Assert.Equal(18.4f, lap.FuelRemainingKg);
        Assert.False(lap.Simulated);
        Assert.Equal(91_234U, assembler.Snapshot.LastLapMs);
        Assert.Null(assembler.Snapshot.BestLapMs);
        Assert.Equal(3, assembler.Snapshot.CurrentLap);
        Assert.Equal("上海国际赛车场", assembler.Snapshot.TrackName);
        Assert.Equal("正赛", assembler.Snapshot.SessionType);
        Assert.NotEmpty(manifest.Segments);
    }

    [Fact]
    public void Frames_before_the_session_packet_are_buffered_then_committed_once_session_arrives()
    {
        using var temp = new TempDirectory();
        var (store, assembler) = Create(temp.Path, simulated: false);

        Feed(assembler, F125PacketBuilder.Status(), Start);
        Assert.Empty(store.List(out _));
        Feed(assembler, F125PacketBuilder.Session(), Start.AddSeconds(1));
        assembler.StopIncomplete("测试停止", Start.AddSeconds(2));

        var manifest = store.List(out _).Single();
        var sessionDirectory = store.FindSessionDirectory(manifest.Id)!;
        var raw = manifest.Segments.Select(segment => store.ReadRawSegmentJson(sessionDirectory, segment)).ToArray();
        Assert.Equal(2, manifest.Segments.Sum(segment => segment.FrameCount));
        Assert.Contains(raw, text => text.Contains("\"packetId\":7", StringComparison.Ordinal));
        Assert.Contains(raw, text => text.Contains("\"packetId\":1", StringComparison.Ordinal));
    }

    [Fact]
    public void Repeated_lap_packet_does_not_create_a_duplicate_lap_or_version_storm()
    {
        using var temp = new TempDirectory();
        var (store, assembler) = Create(temp.Path, simulated: false);
        Feed(assembler, F125PacketBuilder.Session(), Start);
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0), Start.AddSeconds(1));
        var completed = F125PacketBuilder.Laps(currentLap: 3, lastLapMs: 91_234);
        Feed(assembler, completed, Start.AddSeconds(93));
        Feed(assembler, completed, Start.AddSeconds(94));
        Feed(assembler, completed, Start.AddSeconds(95));
        assembler.StopIncomplete("测试停止", Start.AddSeconds(96));

        var manifest = store.List(out _).Single();
        Assert.Single(manifest.Laps);
        Assert.Equal(1, manifest.Events.Count(item => item.Type == "LapCompleted"));
    }

    [Fact]
    public void New_game_session_closes_previous_as_incomplete_and_end_signal_marks_complete()
    {
        using var temp = new TempDirectory();
        var (store, assembler) = Create(temp.Path, simulated: false);
        Feed(assembler, F125PacketBuilder.Session(), Start);
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0), Start.AddSeconds(1));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 3, lastLapMs: 91_234), Start.AddSeconds(93));

        var second = F125PacketBuilder.WithUid(F125PacketBuilder.Session(trackId: 2), 2);
        Feed(assembler, second, Start.AddSeconds(100));
        Feed(assembler, F125PacketBuilder.WithUid(F125PacketBuilder.Laps(currentLap: 3, lastLapMs: 0), 2), Start.AddSeconds(105));
        Feed(assembler, F125PacketBuilder.WithUid(F125PacketBuilder.Laps(currentLap: 4, lastLapMs: 92_000), 2), Start.AddSeconds(110));
        Feed(assembler, F125PacketBuilder.WithUid(F125PacketBuilder.Event("SEND"), 2), Start.AddSeconds(120));
        Feed(assembler, F125PacketBuilder.WithUid(F125PacketBuilder.Laps(currentLap: 5, lastLapMs: 93_000), 2), Start.AddSeconds(121));

        var manifests = store.List(out _).OrderBy(item => item.StartedAt).ToArray();
        Assert.Equal(2, manifests.Length);
        Assert.Equal(StoredSessionStatus.StoppedIncomplete, manifests[0].Status);
        Assert.False(manifests[0].IsComplete);
        Assert.Single(manifests[0].Laps);
        Assert.Equal(StoredSessionStatus.Ended, manifests[1].Status);
        Assert.True(manifests[1].IsComplete);
        Assert.Equal("巴林国际赛道", manifests[1].TrackName);
        Assert.Single(manifests[1].Laps);
        Assert.True(assembler.Snapshot.Complete);
        Assert.False(assembler.Snapshot.HasActiveSession);
    }

    [Fact]
    public void Final_classification_or_user_stop_cannot_be_mistaken_for_normal_completion()
    {
        using var temp = new TempDirectory();
        var (store, firstAssembler) = Create(temp.Path, simulated: false);
        Feed(firstAssembler, F125PacketBuilder.Session(), Start);
        firstAssembler.StopIncomplete("用户停止接收", Start.AddSeconds(2));
        var stopped = store.List(out _).Single();
        Assert.Equal(StoredSessionStatus.StoppedIncomplete, stopped.Status);
        Assert.False(stopped.IsComplete);

        var secondAssembler = new SessionAssembler(store, simulated: false);
        var secondSession = F125PacketBuilder.WithUid(F125PacketBuilder.Session(), 2);
        Feed(secondAssembler, secondSession, Start.AddSeconds(10));
        Feed(secondAssembler, F125PacketBuilder.WithUid(F125PacketBuilder.Classification(2), 2), Start.AddSeconds(20));
        var ended = store.List(out _).Single(item => item.GameSessionUid == "0000000000000002");
        Assert.Equal(StoredSessionStatus.Ended, ended.Status);
        Assert.True(ended.IsComplete);
        Assert.Contains(ended.Events, item => item.Type == "FinalClassification");
    }

    [Fact]
    public void Simulated_sessions_stay_flagged_through_laps_events_and_manifest()
    {
        using var temp = new TempDirectory();
        var (store, assembler) = Create(temp.Path, simulated: true);
        Feed(assembler, F125PacketBuilder.Session(), Start);
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0), Start.AddSeconds(1));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 3, lastLapMs: 91_234), Start.AddSeconds(93));
        Feed(assembler, F125PacketBuilder.Event("SEND"), Start.AddSeconds(94));

        var manifest = store.List(out _).Single();
        var lap = store.ReadCommittedLaps(store.FindSessionDirectory(manifest.Id)!, manifest).Single();
        Assert.True(manifest.Simulated);
        Assert.True(lap.Simulated);
        Assert.All(store.ReadCommittedEvents(store.FindSessionDirectory(manifest.Id)!, manifest), item => Assert.True(item.Simulated));
    }

    [Fact]
    public void Opponent_pit_entries_are_sequenced_once_per_entry_and_never_include_the_player()
    {
        using var temp = new TempDirectory();
        var (_, assembler) = Create(temp.Path, simulated: false);
        Feed(assembler, F125PacketBuilder.Session(), Start);
        Feed(
            assembler,
            F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0, opponentPitCar: 5, opponentPitStatus: 0),
            Start.AddSeconds(1));
        Assert.Empty(assembler.Snapshot.OpponentPitEntries ?? []);

        Feed(
            assembler,
            F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0, opponentPitCar: 5, opponentPitStatus: 1, opponentPitStops: 1),
            Start.AddSeconds(2));
        var entry = Assert.Single(assembler.Snapshot.OpponentPitEntries!);
        Assert.Equal(new TelemetryPitEntryDto(5, 1, 1), entry);

        Feed(
            assembler,
            F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0, opponentPitCar: 5, opponentPitStatus: 2, opponentPitStops: 1),
            Start.AddSeconds(3));
        Assert.Single(assembler.Snapshot.OpponentPitEntries!);
        Feed(
            assembler,
            F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0, opponentPitCar: 5, opponentPitStatus: 0, opponentPitStops: 1),
            Start.AddSeconds(4));
        Assert.Single(assembler.Snapshot.OpponentPitEntries!);
        Feed(
            assembler,
            F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0, opponentPitCar: 5, opponentPitStatus: 1, opponentPitStops: 2),
            Start.AddSeconds(5));
        var entries = assembler.Snapshot.OpponentPitEntries!;
        Assert.Equal(2, entries.Count);
        Assert.Equal(new TelemetryPitEntryDto(5, 2, 2), entries[1]);
        Assert.DoesNotContain(entries, item => item.CarIndex == 0);
        Assert.All(entries, item => Assert.Equal(5, item.CarIndex));
    }

    [Fact]
    public void Player_pit_status_transitions_are_committed_once_with_lap_and_stops()
    {
        using var temp = new TempDirectory();
        var (store, assembler) = Create(temp.Path, simulated: false);
        Feed(assembler, F125PacketBuilder.Session(), Start);
        Feed(
            assembler,
            F125PacketBuilder.Laps(currentLap: 3, lastLapMs: 0, playerPitStatus: 0, playerPitStops: 0),
            Start.AddSeconds(1));
        Feed(
            assembler,
            F125PacketBuilder.Laps(currentLap: 3, lastLapMs: 0, playerPitStatus: 0, playerPitStops: 0),
            Start.AddSeconds(2));
        Feed(
            assembler,
            F125PacketBuilder.Laps(currentLap: 4, lastLapMs: 0, playerPitStatus: 1, playerPitStops: 1),
            Start.AddSeconds(3));
        Feed(
            assembler,
            F125PacketBuilder.Laps(currentLap: 4, lastLapMs: 0, playerPitStatus: 1, playerPitStops: 1),
            Start.AddSeconds(4));
        Feed(
            assembler,
            F125PacketBuilder.Laps(currentLap: 5, lastLapMs: 91_234, playerPitStatus: 0, playerPitStops: 1),
            Start.AddSeconds(5));
        assembler.StopIncomplete("测试停止", Start.AddSeconds(6));

        var manifest = store.List(out _).Single();
        var events = store.ReadCommittedEvents(store.FindSessionDirectory(manifest.Id)!, manifest);
        var entry = Assert.Single(events, item => item.Type == "PlayerPitEntry");
        using (var detail = JsonDocument.Parse(entry.Detail!))
        {
            Assert.Equal(4, detail.RootElement.GetProperty("lap").GetInt32());
            Assert.Equal(1, detail.RootElement.GetProperty("pitStops").GetInt32());
            Assert.Equal(0, detail.RootElement.GetProperty("from").GetInt32());
            Assert.Equal(1, detail.RootElement.GetProperty("to").GetInt32());
        }

        var exit = Assert.Single(events, item => item.Type == "PlayerPitExit");
        using (var detail = JsonDocument.Parse(exit.Detail!))
        {
            Assert.Equal(5, detail.RootElement.GetProperty("lap").GetInt32());
            Assert.Equal(1, detail.RootElement.GetProperty("from").GetInt32());
            Assert.Equal(0, detail.RootElement.GetProperty("to").GetInt32());
        }

        var playerPit = Assert.Single(assembler.Snapshot.PlayerPitEntries!);
        Assert.Equal(new TelemetryPitEntryDto(0, 1, 1), playerPit);
    }

    [Fact]
    public void Retirement_events_are_deduplicated_per_car_and_mark_player_separately()
    {
        using var temp = new TempDirectory();
        var (store, assembler) = Create(temp.Path, simulated: false);
        Feed(assembler, F125PacketBuilder.Session(), Start);
        Feed(assembler, F125PacketBuilder.Event("RTMT", first: 5, second: 1), Start.AddSeconds(1));
        var opponent = Assert.Single(assembler.Snapshot.Retirements!);
        Assert.Equal(new TelemetryRetirementDto(5, false, 1, 1), opponent);

        Feed(assembler, F125PacketBuilder.Event("RTMT", first: 5, second: 1), Start.AddSeconds(2));
        Assert.Single(assembler.Snapshot.Retirements!);

        Feed(assembler, F125PacketBuilder.Event("RTMT", first: 0, second: 2), Start.AddSeconds(3));
        Assert.Collection(
            assembler.Snapshot.Retirements!,
            item => Assert.Equal(new TelemetryRetirementDto(5, false, 1, 1), item),
            item => Assert.Equal(new TelemetryRetirementDto(0, true, 2, 2), item));

        assembler.StopIncomplete("测试停止", Start.AddSeconds(4));
        var manifest = store.List(out _).Single();
        var events = store.ReadCommittedEvents(store.FindSessionDirectory(manifest.Id)!, manifest);
        Assert.Equal(2, events.Count(item => item.Type == "Retirement"));
    }

    [Fact]
    public void Recent_valid_lap_times_skip_invalid_laps_and_keep_the_latest_five()
    {
        using var temp = new TempDirectory();
        var (_, assembler) = Create(temp.Path, simulated: false);
        Feed(assembler, F125PacketBuilder.Session(), Start);
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0, valid: true), Start.AddSeconds(1));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 3, lastLapMs: 91_000, valid: false), Start.AddSeconds(2));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 4, lastLapMs: 92_000, valid: true), Start.AddSeconds(3));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 5, lastLapMs: 93_000, valid: true), Start.AddSeconds(4));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 6, lastLapMs: 94_000, valid: true), Start.AddSeconds(5));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 7, lastLapMs: 95_000, valid: true), Start.AddSeconds(6));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 8, lastLapMs: 96_000, valid: true), Start.AddSeconds(7));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 9, lastLapMs: 97_000, valid: true), Start.AddSeconds(8));

        Assert.Equal(
            new uint[] { 93_000, 94_000, 95_000, 96_000, 97_000 },
            assembler.Snapshot.RecentValidLapTimesMs);
        Assert.Equal(97_000u, assembler.Snapshot.LastLapMs);
        Assert.Equal(91_000u, assembler.Snapshot.BestLapMs);
    }

    [Fact]
    public void Actual_fuel_samples_use_lap_advance_deltas_and_keep_the_latest_five()
    {
        using var temp = new TempDirectory();
        var (_, assembler) = Create(temp.Path, simulated: false);
        Feed(assembler, F125PacketBuilder.Session(), Start);
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 2, lastLapMs: 0), Start.AddSeconds(1));
        Feed(assembler, F125PacketBuilder.Status(fuelKg: 30.0f), Start.AddSeconds(2));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 3, lastLapMs: 0), Start.AddSeconds(3));
        Feed(assembler, F125PacketBuilder.Status(fuelKg: 28.2f), Start.AddSeconds(4));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 4, lastLapMs: 0), Start.AddSeconds(5));
        Feed(assembler, F125PacketBuilder.Status(fuelKg: 26.3f), Start.AddSeconds(6));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 5, lastLapMs: 0), Start.AddSeconds(7));
        Feed(assembler, F125PacketBuilder.Status(fuelKg: 24.5f), Start.AddSeconds(8));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 6, lastLapMs: 0), Start.AddSeconds(9));
        Feed(assembler, F125PacketBuilder.Status(fuelKg: 22.6f), Start.AddSeconds(10));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 7, lastLapMs: 0), Start.AddSeconds(11));
        Feed(assembler, F125PacketBuilder.Status(fuelKg: 20.8f), Start.AddSeconds(12));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 8, lastLapMs: 0), Start.AddSeconds(13));
        Feed(assembler, F125PacketBuilder.Status(fuelKg: 18.9f), Start.AddSeconds(14));
        Feed(assembler, F125PacketBuilder.Laps(currentLap: 9, lastLapMs: 0), Start.AddSeconds(15));

        Assert.Equal(
            new decimal[] { 1.9m, 1.8m, 1.9m, 1.8m, 1.9m },
            assembler.Snapshot.RecentFuelSamplesKgPerLap);

        Feed(assembler, F125PacketBuilder.Status(fuelKg: 18.9f), Start.AddSeconds(16));
        Assert.Equal(
            new decimal[] { 1.9m, 1.8m, 1.9m, 1.8m, 1.9m },
            assembler.Snapshot.RecentFuelSamplesKgPerLap);
    }

    private static (SessionStore Store, SessionAssembler Assembler) Create(string root, bool simulated)
    {
        var writer = new AtomicFileWriter();
        var layout = new DataDirectoryLayout(root);
        DataRootBootstrapper.InitializeOrValidate(layout, writer);
        var store = new SessionStore(layout, writer);
        return (store, new SessionAssembler(store, simulated));
    }

    private void Feed(SessionAssembler assembler, byte[] datagram, DateTimeOffset at)
    {
        var result = _codec.Decode(datagram);
        Assert.True(result.Success, result.Message);
        assembler.Process(result.Packet!, datagram, at);
    }

}
