using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PitWall.Engine;

namespace PitWall.Storage;

public sealed record LegacySetupCleanupReport(
    int SetupFilesRemoved,
    int SetupTestFilesRemoved,
    int PreparedPlanFilesRemoved,
    int HistorySnapshotsCleaned,
    int Failures,
    string LogPath);

/// <summary>
/// One-time upgrade cleanup requested by the user on 2026-12-31: the old 11-parameter
/// setup baseline is removed and no longer read. Saved setup versions, setup test
/// records and embedded history setup snapshots written with that catalog are deleted;
/// ready plans that point at a deleted setup version are removed as well. The cleanup
/// runs on every startup and only touches records that do not match the current unified
/// 21-item catalog, so it is idempotent and leaves unrelated data untouched.
/// </summary>
public sealed class LegacySetupDataCleaner(DataDirectoryLayout layout, AtomicFileWriter writer)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly AtomicFileWriter _writer = writer;
    private static readonly HashSet<string> CurrentParameterNames = Enum.GetNames<SetupParameter>()
        .ToHashSet(StringComparer.Ordinal);
    private static readonly string CurrentCatalogVersion = GameCatalog.UnifiedCatalogVersion;

    public LegacySetupCleanupReport Cleanup(DateTimeOffset now)
    {
        var log = new StringBuilder();
        log.AppendLine($"[{now:O}] 清理旧 11 项调校数据（当前目录 {CurrentCatalogVersion}）");
        var removedSetupIds = new HashSet<string>(StringComparer.Ordinal);
        var setupRemoved = 0;
        var testsRemoved = 0;
        var plansRemoved = 0;
        var snapshotsCleaned = 0;
        var failures = 0;

        if (Directory.Exists(_layout.SetupsDirectory))
        {
            foreach (var path in Directory.EnumerateFiles(_layout.SetupsDirectory, "v*.json", SearchOption.AllDirectories))
            {
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllBytes(path));
                    if (!IsCurrentSetup(document.RootElement))
                    {
                        foreach (var idProperty in new[] { "id", "setupId" })
                        {
                            if (document.RootElement.TryGetProperty(idProperty, out var id) &&
                                id.ValueKind == JsonValueKind.String &&
                                !string.IsNullOrWhiteSpace(id.GetString()))
                            {
                                removedSetupIds.Add(id.GetString()!);
                            }
                        }

                        File.Delete(path);
                        setupRemoved++;
                        log.AppendLine($"删除旧调教版本：{path}");
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    failures++;
                    log.AppendLine($"失败（删除旧调教版本）：{path}：{exception.Message}");
                }
                catch (JsonException)
                {
                    // Unreadable setup files are already isolated by SetupStore diagnostics; leave them for inspection.
                    log.AppendLine($"跳过无法解析的调教文件：{path}");
                }
            }

            RemoveEmptyDirectories(_layout.SetupsDirectory);
        }

        if (Directory.Exists(_layout.SetupTestsDirectory))
        {
            foreach (var path in Directory.EnumerateFiles(_layout.SetupTestsDirectory, "*.json"))
            {
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllBytes(path));
                    if (!IsCurrentSetupTest(document.RootElement))
                    {
                        File.Delete(path);
                        testsRemoved++;
                        log.AppendLine($"删除旧调教测试记录：{path}");
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    failures++;
                    log.AppendLine($"失败（删除旧调教测试记录）：{path}：{exception.Message}");
                }
                catch (JsonException)
                {
                    log.AppendLine($"跳过无法解析的调教测试记录：{path}");
                }
            }
        }

        if (Directory.Exists(_layout.PreparationsDirectory) && removedSetupIds.Count > 0)
        {
            foreach (var path in Directory.EnumerateFiles(_layout.PreparationsDirectory, "v*.json", SearchOption.AllDirectories))
            {
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllBytes(path));
                    if (document.RootElement.TryGetProperty("setupVersionId", out var setupId) &&
                        setupId.ValueKind == JsonValueKind.String &&
                        removedSetupIds.Contains(setupId.GetString() ?? string.Empty))
                    {
                        File.Delete(path);
                        plansRemoved++;
                        log.AppendLine($"删除引用旧调教版本的就绪方案：{path}");
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    failures++;
                    log.AppendLine($"失败（删除旧就绪方案）：{path}：{exception.Message}");
                }
                catch (JsonException)
                {
                    log.AppendLine($"跳过无法解析的就绪方案：{path}");
                }
            }

            RemoveEmptyDirectories(_layout.PreparationsDirectory);
        }

        if (Directory.Exists(_layout.SessionsDirectory))
        {
            foreach (var path in Directory.EnumerateFiles(_layout.SessionsDirectory, "embedded.v1.json", SearchOption.AllDirectories))
            {
                try
                {
                    if (!TryCleanHistorySnapshot(path, now, out var changed))
                    {
                        failures++;
                        log.AppendLine($"失败（清理旧历史内嵌调教副本）：{path}");
                    }
                    else if (changed)
                    {
                        snapshotsCleaned++;
                        log.AppendLine($"移除旧历史内嵌调教副本：{path}");
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
                {
                    failures++;
                    log.AppendLine($"失败（清理旧历史内嵌调教副本）：{path}：{exception.Message}");
                }
            }
        }

        if (setupRemoved + testsRemoved + plansRemoved + snapshotsCleaned > 0 || failures > 0)
        {
            Directory.CreateDirectory(_layout.LogsAndBackupsDirectory);
            var logPath = SafeNames.ResolveUnderRoot(_layout.LogsAndBackupsDirectory, "setup-legacy-cleanup.log");
            File.AppendAllText(logPath, log.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return new LegacySetupCleanupReport(setupRemoved, testsRemoved, plansRemoved, snapshotsCleaned, failures, logPath);
        }

        return new LegacySetupCleanupReport(setupRemoved, testsRemoved, plansRemoved, snapshotsCleaned, failures,
            SafeNames.ResolveUnderRoot(_layout.LogsAndBackupsDirectory, "setup-legacy-cleanup.log"));
    }

    private static bool IsCurrentSetup(JsonElement root)
    {
        if (!TryGetString(root, "catalogVersion", out var catalogVersion) ||
            catalogVersion != CurrentCatalogVersion)
        {
            return false;
        }

        if (!root.TryGetProperty("suggestions", out var suggestions) || suggestions.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var suggestion in suggestions.EnumerateArray())
        {
            if (suggestion.ValueKind != JsonValueKind.Object ||
                !TryGetString(suggestion, "parameter", out var parameter) ||
                !CurrentParameterNames.Contains(parameter) ||
                !names.Add(parameter))
            {
                return false;
            }
        }

        return names.Count == CurrentParameterNames.Count;
    }

    private static bool IsCurrentSetupTest(JsonElement root)
    {
        if (!root.TryGetProperty("setup", out var setup) || setup.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (!TryGetString(setup, "catalogVersion", out var catalogVersion) ||
            catalogVersion != CurrentCatalogVersion)
        {
            return false;
        }

        if (!setup.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var count = 0;
        foreach (var property in values.EnumerateObject())
        {
            if (!CurrentParameterNames.Contains(property.Name))
            {
                return false;
            }

            count++;
        }

        return count > 0;
    }

    private bool TryCleanHistorySnapshot(string path, DateTimeOffset now, out bool changed)
    {
        changed = false;
        var root = JsonNode.Parse(File.ReadAllBytes(path)) as JsonObject;
        if (root is null)
        {
            return false;
        }

        var setup = root["setup"] as JsonObject;
        if (setup is null)
        {
            return true;
        }

        try
        {
            using var setupDocument = JsonDocument.Parse(setup.ToJsonString());
            if (IsCurrentSetup(setupDocument.RootElement))
            {
                return true;
            }
        }
        catch (JsonException)
        {
            // Treat an unreadable embedded setup as legacy data to remove.
        }

        root["setup"] = null;
        var note = $"旧 11 项调校副本（内嵌）已按 2026-12-31 用户决定在 {now:yyyy-MM-dd HH:mm} 升级清理时删除。";
        if (root["notes"] is JsonArray notes)
        {
            if (!notes.Any(item => item?.GetValue<string>() == note))
            {
                notes.Add(note);
            }
        }
        else
        {
            root["notes"] = new JsonArray(note);
        }

        _writer.Write(path, JsonSerializer.SerializeToUtf8Bytes(root, PitWallJson.Options));
        changed = true;
        return true;
    }

    private static bool TryGetString(JsonElement element, string property, out string value)
    {
        if (element.TryGetProperty(property, out var node) && node.ValueKind == JsonValueKind.String)
        {
            value = node.GetString() ?? string.Empty;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static void RemoveEmptyDirectories(string root)
    {
        if (!Directory.Exists(root))
        {
            return;
        }

        foreach (var directory in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                     .OrderByDescending(path => path.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
    }
}
