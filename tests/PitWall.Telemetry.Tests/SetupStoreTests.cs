using PitWall.Contracts;
using PitWall.Engine;
using PitWall.Storage;

namespace PitWall.Telemetry.Tests;

public sealed class SetupStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Saving_into_existing_setup_creates_next_version_and_preserves_old_bytes()
    {
        using var temp = new TempDirectory();
        var (store, writer) = CreateStore(temp.Path);
        var preview = SetupEngine.Generate(GameTitle.F1_25, Input(SamePerformanceState.Enabled), Now);
        var first = store.Save(preview, Now);
        var directory = store.SetupDirectory(GameTitle.F1_25, "巴林国际赛道", first.SetupId);
        var firstPath = Path.Combine(directory, "v0001.json");
        var firstBytes = File.ReadAllBytes(firstPath);

        var secondPreview = SetupEngine.Generate(GameTitle.F1_25, Input(SamePerformanceState.Enabled), Now.AddMinutes(1)) with
        {
            SetupId = first.SetupId,
        };
        var second = store.Save(secondPreview, Now.AddMinutes(1));
        var versions = store.List(GameTitle.F1_25, "巴林国际赛道", out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(1, first.VersionNumber);
        Assert.Null(first.ParentVersionId);
        Assert.Equal(2, second.VersionNumber);
        Assert.Equal(first.Id, second.ParentVersionId);
        Assert.Equal(first.SetupId, second.SetupId);
        Assert.Equal(firstBytes, File.ReadAllBytes(firstPath));
        Assert.Equal(2, versions.Count);
        Assert.Equal(second.Id, versions.OrderBy(item => item.VersionNumber).Last().Id);
        Assert.True(writer is not null);
    }

    [Fact]
    public void Missing_setup_id_starts_a_new_setup_chain()
    {
        using var temp = new TempDirectory();
        var (store, _) = CreateStore(temp.Path);
        var first = store.Save(SetupEngine.Generate(GameTitle.F1_25, Input(SamePerformanceState.Enabled), Now), Now);
        var second = store.Save(
            SetupEngine.Generate(GameTitle.F1_25, Input(SamePerformanceState.Enabled), Now.AddMinutes(1)) with { SetupId = string.Empty },
            Now.AddMinutes(1));

        Assert.NotEqual(first.SetupId, second.SetupId);
        Assert.Equal(1, second.VersionNumber);
        Assert.Null(second.ParentVersionId);
        Assert.Equal(2, store.List(GameTitle.F1_25, "巴林国际赛道", out _).Count);
    }

    [Fact]
    public void Corrupt_version_file_is_isolated_and_not_overwritten()
    {
        using var temp = new TempDirectory();
        var (store, _) = CreateStore(temp.Path);
        var saved = store.Save(SetupEngine.Generate(GameTitle.F1_25, Input(SamePerformanceState.Enabled), Now), Now);
        var path = Path.Combine(store.SetupDirectory(GameTitle.F1_25, "巴林国际赛道", saved.SetupId), "v0001.json");
        var bad = System.Text.Encoding.UTF8.GetBytes("{ corrupt");
        File.WriteAllBytes(path, bad);

        var versions = store.List(GameTitle.F1_25, "巴林国际赛道", out var diagnostics);

        Assert.Empty(versions);
        Assert.Single(diagnostics);
        Assert.Equal(bad, File.ReadAllBytes(path));
    }

    private static (SetupStore Store, JsonFileStore Files) CreateStore(string root)
    {
        var layout = new DataDirectoryLayout(root);
        var writer = new AtomicFileWriter();
        var files = new JsonFileStore(writer);
        return (new SetupStore(layout, files), files);
    }

    private static SetupInput Input(SamePerformanceState state) =>
        new(
            null,
            state,
            false,
            "巴林国际赛道",
            "Race",
            "Balanced",
            new PracticeFeedback(0, 0, 0, null),
            new Dictionary<SetupParameter, decimal>());
}

