using System.Text.Json;
using System.Text.Json.Nodes;
using PitWall.Contracts;
using PitWall.Engine;
using PitWall.Storage;

namespace PitWall.Telemetry.Tests;

public sealed class LegacySetupDataCleanerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Cleanup_deletes_old_11_field_records_and_keeps_current_21_field_records()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var writer = new AtomicFileWriter();
        var files = new JsonFileStore(writer);

        // Old 11-field setup version (removed), plus a current 21-field version saved through the store.
        var oldSetupPath = WriteJson(layout, Path.Combine("调教方案", "F1 25", "巴林国际赛道", "old-chain", "v0001.json"), new
        {
            id = "old-version-1",
            setupId = "old-chain",
            catalogVersion = "f1_25-setup-baseline/1",
            suggestions = new[] { new { parameter = "FrontWing", value = 25m } },
        });
        var setupStore = new SetupStore(layout, files);
        var current = setupStore.Save(SetupEngine.Generate(GameTitle.F1_25, Input(), Now), Now);
        var currentPath = Path.Combine(setupStore.SetupDirectory(GameTitle.F1_25, "巴林国际赛道", current.SetupId), "v0001.json");

        // Old and current setup test records.
        var oldTestPath = WriteJson(layout, Path.Combine("调教测试记录", "old-test.json"), new
        {
            id = "old-test",
            setup = new { catalogVersion = "f1_25-setup-baseline/1", values = new { FrontWing = 25m } },
        });
        var currentTestRecord = new SetupTestRecordDto(
            "current-test",
            Now,
            new SetupTestSetupSnapshotDto(
                GameTitle.F1_25, "巴林国际赛道", "current-chain", "current-version", 1,
                GameCatalog.UnifiedCatalogVersion, SetupModelEngine.Version, false, "Race",
                SetupObjective.RaceBalance, new Dictionary<string, decimal> { ["FrontWing"] = 25m }),
            SetupTestWeather.Dry, 26, 31, 91_245, 0, 1, -1, null, true, false);
        new SetupTestRecordStore(layout, files).Save(currentTestRecord);
        var currentTestPath = Path.Combine(layout.SetupTestsDirectory, "current-test.json");

        // A ready plan pointing at the deleted old setup version is removed; current ready plan is kept.
        var oldPlanPath = WriteJson(layout, Path.Combine("备战方案", "F1 25", "巴林国际赛道", "v0001.json"), new
        {
            revision = 1,
            setupVersionId = "old-version-1",
            strategyVersionId = "strategy-old",
        });
        var currentPlanPath = WriteJson(layout, Path.Combine("备战方案", "F1 25", "巴林国际赛道", "v0002.json"), new
        {
            revision = 2,
            setupVersionId = current.Id,
            strategyVersionId = "strategy-current",
        });

        // Old embedded history setup copy is nulled; current copy stays byte-identical.
        var oldSnapshotPath = Path.Combine(layout.SessionsDirectory, "old-session", "snapshots", "embedded.v1.json");
        Directory.CreateDirectory(Path.GetDirectoryName(oldSnapshotPath)!);
        File.WriteAllBytes(oldSnapshotPath, JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 1,
            capturedAt = Now,
            game = "F1_25",
            trackName = "巴林国际赛道",
            sessionId = "old-session",
            readyPlan = (object?)null,
            setup = new { catalogVersion = "f1_25-setup-baseline/1", suggestions = Array.Empty<object>() },
            strategy = (object?)null,
            racePlans = Array.Empty<object>(),
            notes = new[] { "原提示" },
            performance = (object?)null,
        }, PitWallJson.Options));
        var currentSnapshotPath = Path.Combine(layout.SessionsDirectory, "current-session", "snapshots", "embedded.v1.json");
        Directory.CreateDirectory(Path.GetDirectoryName(currentSnapshotPath)!);
        File.WriteAllBytes(currentSnapshotPath, JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 1,
            capturedAt = Now,
            game = "F1_25",
            trackName = "巴林国际赛道",
            sessionId = "current-session",
            readyPlan = (object?)null,
            setup = new
            {
                catalogVersion = GameCatalog.UnifiedCatalogVersion,
                suggestions = Enum.GetNames<SetupParameter>().Select(parameter => new { parameter }).ToArray(),
            },
            strategy = (object?)null,
            racePlans = Array.Empty<object>(),
            notes = Array.Empty<string>(),
            performance = (object?)null,
        }, PitWallJson.Options));
        var currentSnapshotBytes = File.ReadAllBytes(currentSnapshotPath);

        var report = new LegacySetupDataCleaner(layout, writer).Cleanup(Now);

        Assert.Equal(1, report.SetupFilesRemoved);
        Assert.Equal(1, report.SetupTestFilesRemoved);
        Assert.Equal(1, report.PreparedPlanFilesRemoved);
        Assert.Equal(1, report.HistorySnapshotsCleaned);
        Assert.Equal(0, report.Failures);
        Assert.False(File.Exists(oldSetupPath));
        Assert.True(File.Exists(currentPath));
        Assert.False(File.Exists(oldTestPath));
        Assert.True(File.Exists(currentTestPath));
        Assert.False(File.Exists(oldPlanPath));
        Assert.True(File.Exists(currentPlanPath));
        Assert.Equal(currentSnapshotBytes, File.ReadAllBytes(currentSnapshotPath));

        var oldSnapshot = JsonNode.Parse(File.ReadAllBytes(oldSnapshotPath))!.AsObject();
        Assert.Null(oldSnapshot["setup"]);
        var notes = oldSnapshot["notes"]!.AsArray();
        Assert.Equal(2, notes.Count);
        Assert.Contains("旧 11 项调校副本", notes[1]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Single(setupStore.List(GameTitle.F1_25, "巴林国际赛道", out _));
        Assert.True(File.Exists(report.LogPath));
    }

    [Fact]
    public void Cleanup_is_idempotent_and_does_not_touch_a_fresh_directory()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var cleaner = new LegacySetupDataCleaner(layout, new AtomicFileWriter());

        var first = cleaner.Cleanup(Now);
        var second = cleaner.Cleanup(Now);

        Assert.Equal(0, first.SetupFilesRemoved + first.SetupTestFilesRemoved + first.PreparedPlanFilesRemoved + first.HistorySnapshotsCleaned);
        Assert.Equal(0, second.SetupFilesRemoved + second.SetupTestFilesRemoved + second.PreparedPlanFilesRemoved + second.HistorySnapshotsCleaned);
    }

    private static string WriteJson(DataDirectoryLayout layout, string relativePath, object value)
    {
        var target = Path.Combine(layout.Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, JsonSerializer.Serialize(value, PitWallJson.Options));
        return target;
    }

    private static SetupInput Input() => new(
        null,
        SamePerformanceState.Enabled,
        false,
        "巴林国际赛道",
        "Race",
        "Balanced",
        new PracticeFeedback(0, 0, 0, null),
        new Dictionary<SetupParameter, decimal>());
}
