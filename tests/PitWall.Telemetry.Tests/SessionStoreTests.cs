using System.Text.Json;
using PitWall.Contracts;
using PitWall.Storage;
using PitWall.Telemetry;

namespace PitWall.Telemetry.Tests;

public sealed class SessionStoreTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 19, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Session_paths_are_readable_and_same_second_gets_a_suffix()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path, out _);

        var first = store.Create(Request(), Start);
        var second = store.Create(Request(), Start);

        Assert.Contains("F1 25", first.DirectoryPath, StringComparison.Ordinal);
        Assert.Contains("2026-12-29", first.DirectoryPath, StringComparison.Ordinal);
        Assert.Contains("巴林国际赛道", first.DirectoryPath, StringComparison.Ordinal);
        Assert.EndsWith("正赛_25%_19-30-00", first.DirectoryPath, StringComparison.Ordinal);
        Assert.EndsWith("正赛_25%_19-30-00_2", second.DirectoryPath, StringComparison.Ordinal);
        Assert.NotEqual(first.Manifest.Id, second.Manifest.Id);
    }

    [Fact]
    public void Lap_is_only_visible_after_manifest_commit_and_reads_verify_checksum()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path, out _);
        var writer = store.Create(Request(), Start);
        var lap = MakeLap(writer.Manifest.Id, 1);

        var entry = writer.CommitLap(lap, Start.AddMinutes(2));
        var manifests = store.List(out var diagnostics);
        var loaded = store.ReadCommittedLaps(writer.DirectoryPath, manifests.Single());

        Assert.Empty(diagnostics);
        Assert.Single(loaded);
        Assert.Equal(91_234U, loaded[0].LapTimeMs);
        Assert.Equal(1, manifests.Single().LastCommittedLap);
        Assert.Equal(entry.Sha256, manifests.Single().Laps.Single().Sha256);

        File.WriteAllBytes(Path.Combine(writer.DirectoryPath, "laps", "0001.json"), [1, 2, 3]);
        Assert.Throws<CorruptDocumentException>(() => store.ReadCommittedLaps(writer.DirectoryPath, manifests.Single()));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(writer.DirectoryPath, "laps", "0001.json")));
    }

    [Fact]
    public void Unreferenced_lap_file_is_not_counted_after_a_failed_manifest_commit()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path, out var files);
        var writer = store.Create(Request(), Start);
        var orphan = MakeLap(writer.Manifest.Id, 1);
        files.Write(Path.Combine(writer.DirectoryPath, "laps", "0001.json"), orphan);

        var manifest = store.List(out _).Single();

        Assert.Equal(0, manifest.LastCommittedLap);
        Assert.Empty(manifest.Laps);
        Assert.Empty(store.ReadCommittedLaps(writer.DirectoryPath, manifest));
        Assert.True(File.Exists(Path.Combine(writer.DirectoryPath, "laps", "0001.json")));
    }

    [Fact]
    public void Duplicate_lap_with_same_time_is_idempotent_but_different_content_is_rejected()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path, out _);
        var writer = store.Create(Request(), Start);
        var first = MakeLap(writer.Manifest.Id, 1);
        var committed = writer.CommitLap(first, Start.AddMinutes(2));
        var bytes = File.ReadAllBytes(Path.Combine(writer.DirectoryPath, "laps", "0001.json"));

        var duplicate = writer.CommitLap(first with { CompletedAt = Start.AddMinutes(3) }, Start.AddMinutes(3));
        Assert.Equal(committed, duplicate);
        Assert.Single(writer.Manifest.Laps);
        Assert.Throws<DuplicateLapException>(() =>
            writer.CommitLap(first with { LapTimeMs = 1 }, Start.AddMinutes(4)));
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(writer.DirectoryPath, "laps", "0001.json")));
    }

    [Fact]
    public void Events_are_ordered_and_raw_segments_are_readable_gzip_jsonl()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path, out _);
        var writer = store.Create(Request(), Start);

        var firstEvent = writer.CommitEvent("WeatherChanged", "LightRain", Start.AddMinutes(1), simulated: false, Start.AddMinutes(1));
        var secondEvent = writer.CommitEvent("SafetyCar", "Deployed", Start.AddMinutes(2), simulated: false, Start.AddMinutes(2));
        var segment = writer.CommitRawSegment(
            [
                new RawTelemetryFrame
                {
                    ReceivedAt = Start,
                    PacketId = 1,
                    SessionTimeSeconds = 1.5f,
                    FrameIdentifier = 5,
                    PayloadBase64 = Convert.ToBase64String(F125PacketBuilder.Session()),
                },
            ],
            Start.AddMinutes(2));

        var manifest = store.List(out _).Single();
        var events = store.ReadCommittedEvents(writer.DirectoryPath, manifest);
        var raw = store.ReadRawSegmentJson(writer.DirectoryPath, manifest.Segments.Single());
        using var document = JsonDocument.Parse(raw.Trim());

        Assert.Equal([1L, 2L], events.Select(item => item.Sequence));
        Assert.Equal("WeatherChanged", events[0].Type);
        Assert.Equal(secondEvent.Sequence, writer.Manifest.LastEventSequence);
        Assert.Equal(firstEvent.Sequence + 1, secondEvent.Sequence);
        Assert.Equal(1, segment.FrameCount);
        Assert.Equal(1, document.RootElement.GetProperty("packetId").GetInt32());
        Assert.Equal(5u, document.RootElement.GetProperty("frameIdentifier").GetUInt32());
    }

    [Fact]
    public void Closing_distinguishes_complete_and_incomplete_and_blocks_further_writes()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path, out _);
        var complete = store.Create(Request(uid: 1), Start);
        var incomplete = store.Create(Request(uid: 2), Start);
        complete.CommitLap(MakeLap(complete.Manifest.Id, 1), Start.AddMinutes(2));
        incomplete.CommitLap(MakeLap(incomplete.Manifest.Id, 1), Start.AddMinutes(2));

        var ended = complete.Close(StoredSessionStatus.Ended, Start.AddMinutes(3), null);
        var stopped = incomplete.Close(StoredSessionStatus.StoppedIncomplete, Start.AddMinutes(3), "用户停止接收");

        Assert.True(ended.IsComplete);
        Assert.Null(ended.IncompleteReason);
        Assert.False(stopped.IsComplete);
        Assert.Equal("用户停止接收", stopped.IncompleteReason);
        Assert.Single(complete.Manifest.Laps);
        Assert.Throws<SessionWriteException>(() => complete.CommitEvent("Late", null, Start, false, Start));
    }

    [Fact]
    public void Startup_recovery_marks_active_as_recovered_without_inventing_completion_or_laps()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path, out _);
        var active = store.Create(Request(uid: 1), Start);
        active.CommitLap(MakeLap(active.Manifest.Id, 1), Start.AddMinutes(2));
        var complete = store.Create(Request(uid: 2), Start);
        complete.Close(StoredSessionStatus.Ended, Start.AddMinutes(3), null);

        var recovered = store.RecoverIncompleteSessions(Start.AddHours(1), out var diagnostics);
        var manifests = store.List(out _);
        var recoveredManifest = manifests.Single(item => item.GameSessionUid == "0000000000000001");

        Assert.Equal(1, recovered);
        Assert.Empty(diagnostics);
        Assert.Equal(StoredSessionStatus.RecoveredIncomplete, recoveredManifest.Status);
        Assert.False(recoveredManifest.IsComplete);
        Assert.NotNull(recoveredManifest.EndedAt);
        Assert.Equal(1, recoveredManifest.LastCommittedLap);
        Assert.NotNull(recoveredManifest.IncompleteReason);
        Assert.Equal(StoredSessionStatus.Ended, manifests.Single(item => item.GameSessionUid == "0000000000000002").Status);
    }

    [Fact]
    public void Corrupt_session_listing_keeps_other_sessions_readable_and_preserves_bad_document()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path, out _);
        var healthy = store.Create(Request(uid: 1), Start);
        var broken = store.Create(Request(uid: 2), Start);
        var manifestPath = Path.Combine(broken.DirectoryPath, "manifest.json");
        var brokenBytes = System.Text.Encoding.UTF8.GetBytes("{ not-json");
        File.WriteAllBytes(manifestPath, brokenBytes);

        var listed = store.List(out var diagnostics);

        Assert.Single(listed);
        Assert.Equal(healthy.Manifest.Id, listed[0].Id);
        Assert.Single(diagnostics);
        Assert.Equal(brokenBytes, File.ReadAllBytes(manifestPath));
    }

    [Fact]
    public void Simulated_flag_is_persisted_on_manifest_and_records()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path, out _);
        var writer = store.Create(Request(simulated: true), Start);
        writer.CommitLap(MakeLap(writer.Manifest.Id, 1, simulated: true), Start.AddMinutes(2));

        var manifest = store.List(out _).Single();

        Assert.True(manifest.Simulated);
        Assert.True(store.ReadCommittedLaps(writer.DirectoryPath, manifest).Single().Simulated);
    }

    private static SessionStore CreateStore(string root, out JsonFileStore files)
    {
        var writer = new AtomicFileWriter();
        files = new JsonFileStore(writer);
        var layout = new DataDirectoryLayout(root);
        DataRootBootstrapper.InitializeOrValidate(layout, writer);
        return new SessionStore(layout, writer);
    }

    private static SessionCreateRequest Request(ulong uid = 42, bool simulated = false) =>
        new(GameTitle.F1_25, "巴林国际赛道", "正赛", "25%", Start, uid, simulated);

    private static LapRecord MakeLap(string sessionId, int lapNumber, bool simulated = false) =>
        new()
        {
            Id = Guid.CreateVersion7().ToString("N"),
            SessionId = sessionId,
            LapNumber = lapNumber,
            LapTimeMs = 91_234,
            Sector1Ms = 28_450,
            Sector2Ms = 64_200,
            Valid = true,
            ActualTyreCompound = 17,
            TyresAgeLaps = 4,
            FuelRemainingKg = 18.4f,
            CompletedAt = Start.AddMinutes(lapNumber),
            Simulated = simulated,
        };
}

