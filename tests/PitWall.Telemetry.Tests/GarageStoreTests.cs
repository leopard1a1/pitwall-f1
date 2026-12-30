using PitWall.Contracts;
using PitWall.Engine;
using PitWall.Storage;

namespace PitWall.Telemetry.Tests;

public sealed class GarageStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Performance_updates_append_versions_and_preserve_previous_snapshot_bytes()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);
        var first = store.SavePerformance(Snapshot("p1", overall: 72m, locks: [PerformanceComponent.Chassis]), Now);
        var firstPath = Path.Combine(store.PerformanceDirectory(GameTitle.F1_25, "2026", "测试车队"), "snapshots", "v0001.json");
        var firstBytes = File.ReadAllBytes(firstPath);
        var second = store.SavePerformance(Snapshot("p2", overall: 74m, locks: [PerformanceComponent.PowerUnit]), Now.AddMinutes(1));
        var history = store.ReadPerformanceHistory(GameTitle.F1_25, "2026", "测试车队", out var diagnostics);
        var current = store.ReadCurrent(GameTitle.F1_25, "2026", "测试车队");

        Assert.Empty(diagnostics);
        Assert.Equal(1, first.VersionNumber);
        Assert.Null(first.PreviousSnapshotId);
        Assert.Equal(2, second.VersionNumber);
        Assert.Equal("p1", second.PreviousSnapshotId);
        Assert.Equal(firstBytes, File.ReadAllBytes(firstPath));
        Assert.Equal(["p1", "p2"], history.Select(item => item.Id));
        Assert.Equal("p2", current!.Id);
        Assert.Equal([PerformanceComponent.PowerUnit], current.LockedFields);
        Assert.Equal(SourceKind.Manual, current.Source);
    }

    [Fact]
    public void Unknown_values_remain_null_and_invalid_snapshot_is_not_written()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);
        var saved = store.SavePerformance(Snapshot("p1", overall: null, chassis: null), Now);
        Assert.Null(saved.Chassis);
        Assert.Null(saved.Overall);

        Assert.Throws<PerformanceValidationException>(() =>
            store.SavePerformance(Snapshot("bad", overall: 101m), Now.AddMinutes(1)));
        var history = store.ReadPerformanceHistory(GameTitle.F1_25, "2026", "测试车队", out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.Single(history);
        Assert.Equal("p1", store.ReadCurrent(GameTitle.F1_25, "2026", "测试车队")!.Id);
        Assert.False(File.Exists(Path.Combine(store.PerformanceDirectory(GameTitle.F1_25, "2026", "测试车队"), "snapshots", "v0002.json")));
    }

    [Fact]
    public void One_corrupt_snapshot_is_isolated_and_never_silently_replaced()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);
        store.SavePerformance(Snapshot("p1", overall: 72m), Now);
        store.SavePerformance(Snapshot("p2", overall: 73m), Now.AddMinutes(1));
        var secondPath = Path.Combine(store.PerformanceDirectory(GameTitle.F1_25, "2026", "测试车队"), "snapshots", "v0002.json");
        var badBytes = System.Text.Encoding.UTF8.GetBytes("{ broken");
        File.WriteAllBytes(secondPath, badBytes);

        var history = store.ReadPerformanceHistory(GameTitle.F1_25, "2026", "测试车队", out var diagnostics);

        Assert.Single(history);
        Assert.Equal("p1", history[0].Id);
        Assert.Single(diagnostics);
        Assert.Equal(badBytes, File.ReadAllBytes(secondPath));
    }

    private static GarageStore CreateStore(string root)
    {
        var layout = new DataDirectoryLayout(root);
        var writer = new AtomicFileWriter();
        return new GarageStore(layout, new JsonFileStore(writer), writer);
    }

    private static CarPerformanceSnapshot Snapshot(
        string id,
        decimal? overall,
        decimal? chassis = 71m,
        IReadOnlyList<PerformanceComponent>? locks = null) =>
        new()
        {
            Id = id,
            Game = GameTitle.F1_25,
            Season = "2026",
            Team = "测试车队",
            Aerodynamics = 80m,
            Chassis = chassis,
            PowerUnit = 70m,
            Reliability = 75m,
            Overall = overall,
            Round = 1,
            LockedFields = locks ?? [],
            CreatedAt = Now,
        };
}
