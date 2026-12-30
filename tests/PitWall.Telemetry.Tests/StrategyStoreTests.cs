using PitWall.Contracts;
using PitWall.Engine;
using PitWall.Storage;

namespace PitWall.Telemetry.Tests;

public sealed class StrategyStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Saving_strategy_versions_appends_parent_chain_and_preserves_old_files()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);
        var first = store.Save(StrategyEngine.Generate(Input(), Now), Now);
        var directory = store.StrategyDirectory(GameTitle.F1_25, "巴林国际赛道", first.StrategyId);
        var firstPath = Path.Combine(directory, "v0001.json");
        var firstBytes = File.ReadAllBytes(firstPath);
        var secondPreview = StrategyEngine.Generate(Input(), Now.AddMinutes(1)) with { StrategyId = first.StrategyId };

        var second = store.Save(secondPreview, Now.AddMinutes(1));
        var versions = store.List(GameTitle.F1_25, "巴林国际赛道", out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(1, first.VersionNumber);
        Assert.Null(first.ParentVersionId);
        Assert.Equal(2, second.VersionNumber);
        Assert.Equal(first.Id, second.ParentVersionId);
        Assert.Equal(first.StrategyId, second.StrategyId);
        Assert.Equal(firstBytes, File.ReadAllBytes(firstPath));
        Assert.Equal(2, versions.Count);
        Assert.All(versions, item => Assert.Equal(StrategyEngine.FixedDisclaimer, item.Disclaimer));
    }

    [Fact]
    public void Corrupt_strategy_version_is_isolated_and_preserved()
    {
        using var temp = new TempDirectory();
        var store = CreateStore(temp.Path);
        var saved = store.Save(StrategyEngine.Generate(Input(), Now), Now);
        var path = Path.Combine(store.StrategyDirectory(GameTitle.F1_25, "巴林国际赛道", saved.StrategyId), "v0001.json");
        var broken = System.Text.Encoding.UTF8.GetBytes("{ broken");
        File.WriteAllBytes(path, broken);

        var versions = store.List(GameTitle.F1_25, "巴林国际赛道", out var diagnostics);

        Assert.Empty(versions);
        Assert.Single(diagnostics);
        Assert.Equal(broken, File.ReadAllBytes(path));
    }

    private static StrategyStore CreateStore(string root)
    {
        var layout = new DataDirectoryLayout(root);
        var writer = new AtomicFileWriter();
        return new StrategyStore(layout, new JsonFileStore(writer));
    }

    private static StrategyInput Input() =>
        new(
            GameTitle.F1_25,
            RaceKind.Race,
            RaceLength.Percent25,
            20,
            false,
            "巴林国际赛道",
            SamePerformanceState.Enabled,
            null,
            RiskAppetite.Balanced,
            DriverPreference.Default,
            90m,
            22m,
            1.8m,
            new DegradationRateCandidate(0.05m, 0.04m, 0.06m, 0, 0, true),
            null,
            true);
}

