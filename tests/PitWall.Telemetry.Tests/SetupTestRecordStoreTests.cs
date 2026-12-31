using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Telemetry.Tests;

public sealed class SetupTestRecordStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Save_list_and_delete_preserve_the_embedded_setup_snapshot()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);
        var record = Record();

        var saved = store.Save(record);
        var records = store.List(out var diagnostics);

        Assert.Same(record, saved);
        Assert.Empty(diagnostics);
        var listed = Assert.Single(records);
        Assert.Equal("record-1", listed.Id);
        Assert.Equal(25m, listed.Setup.Values["FrontWing"]);
        Assert.Equal("setup-v1", listed.Setup.SetupVersionId);
        Assert.True(File.Exists(Path.Combine(temp.Path, "调教测试记录", "record-1.json")));
        Assert.Throws<SessionWriteException>(() => store.Save(record));

        store.Delete(saved);
        Assert.Empty(store.List(out _));
    }

    [Fact]
    public void Corrupt_or_mismatched_record_files_are_reported_and_left_untouched()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);
        store.Save(Record());
        var directory = Path.Combine(temp.Path, "调教测试记录");
        var corruptPath = Path.Combine(directory, "corrupt.json");
        File.WriteAllText(corruptPath, "{ corrupt");
        var mismatchPath = Path.Combine(directory, "other-name.json");
        File.WriteAllText(mismatchPath, System.Text.Json.JsonSerializer.Serialize(Record(), PitWallJson.Options));

        var records = store.List(out var diagnostics);

        Assert.Single(records);
        Assert.Equal(2, diagnostics.Count);
        Assert.True(File.Exists(corruptPath));
        Assert.True(File.Exists(mismatchPath));
    }

    [Theory]
    [InlineData("bad/id")]
    [InlineData("..")]
    public void Invalid_ids_are_rejected_during_lookup_and_save(string id)
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);

        Assert.Throws<SessionWriteException>(() => store.Save(Record(id)));
        Assert.Throws<SessionWriteException>(() => store.Delete(Record(id)));
    }

    [Fact]
    public void Out_of_range_or_higher_schema_records_are_rejected()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);

        Assert.Throws<SessionWriteException>(() => store.Save(Record() with { LapTimeMs = 0 }));
        Assert.Throws<SessionWriteException>(() => store.Save(Record() with { SchemaVersion = 2 }));
        Assert.Throws<SessionWriteException>(() => store.Save(Record() with { FeedbackBalance = 3 }));
    }

    private static SetupTestRecordStore CreateStore(string root)
    {
        var layout = new DataDirectoryLayout(root);
        var files = new JsonFileStore(new AtomicFileWriter());
        return new SetupTestRecordStore(layout, files);
    }

    private static SetupTestRecordDto Record(string id = "record-1") =>
        new(
            id,
            Now,
            new SetupTestSetupSnapshotDto(
                GameTitle.F1_25,
                "巴林国际赛道",
                "setup-chain-1",
                "setup-v1",
                1,
                "f1-series-setup-unified/2",
                "setup-model/2",
                false,
                "Race",
                SetupObjective.RaceBalance,
                new Dictionary<string, decimal> { ["FrontWing"] = 25m }),
            SetupTestWeather.Dry,
            26,
            31,
            91_245,
            0,
            1,
            -1,
            "练习测试",
            true,
            false);
}
