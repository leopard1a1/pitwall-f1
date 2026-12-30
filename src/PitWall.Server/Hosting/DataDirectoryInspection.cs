using System.Diagnostics;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Server.Hosting;

public interface IDataDirectoryOpener
{
    void Open(string directory);
}

/// <summary>Opens only the host-owned data directory through the Windows shell; no client path is accepted.</summary>
public sealed class WindowsDataDirectoryOpener : IDataDirectoryOpener
{
    public void Open(string directory)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("仅 Windows 支持通过资源管理器打开数据目录。");
        }

        var started = Process.Start(new ProcessStartInfo
        {
            FileName = directory,
            UseShellExecute = true,
            Verb = "open",
        });
        if (started is null)
        {
            throw new InvalidOperationException("系统未能启动资源管理器。");
        }
    }
}

/// <summary>Read-only, best-effort usage scan. Reparse points are skipped and IO failures remain diagnostics.</summary>
public static class DataDirectoryInspector
{
    private const string RootFilesName = "（根目录文件）";

    public static DataDirectoryInfoDto Inspect(DataDirectoryLayout layout, DateTimeOffset now)
    {
        var diagnostics = new List<string>();
        var totals = new Dictionary<string, (long Bytes, int Files)>(StringComparer.Ordinal);
        var root = new DirectoryInfo(layout.Root);
        if (!root.Exists)
        {
            return new DataDirectoryInfoDto(layout.Root, 0, 0, [], ["数据目录不存在。"], now);
        }

        ScanFiles(root, RootFilesName, totals, diagnostics);
        DirectoryInfo[] directories;
        try
        {
            directories = root.GetDirectories();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add("无法枚举数据目录：" + exception.Message);
            directories = [];
        }

        foreach (var directory in directories.OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                diagnostics.Add($"已跳过重解析点目录：{directory.Name}");
                continue;
            }

            ScanFiles(directory, directory.Name, totals, diagnostics);
            ScanChildren(directory, directory.Name, totals, diagnostics);
        }

        var groups = totals
            .Where(item => item.Value.Files > 0)
            .OrderByDescending(item => item.Value.Bytes)
            .ThenBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => new DataDirectoryUsageDto(item.Key, item.Value.Bytes, item.Value.Files))
            .ToArray();
        return new DataDirectoryInfoDto(
            layout.Root,
            groups.Sum(item => item.Bytes),
            groups.Sum(item => item.Files),
            groups,
            diagnostics,
            now);
    }

    private static void ScanChildren(
        DirectoryInfo directory,
        string group,
        Dictionary<string, (long Bytes, int Files)> totals,
        List<string> diagnostics)
    {
        DirectoryInfo[] children;
        try
        {
            children = directory.GetDirectories();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add($"无法枚举 {directory.FullName}：" + exception.Message);
            return;
        }

        foreach (var child in children)
        {
            if (child.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                diagnostics.Add($"已跳过重解析点目录：{child.FullName}");
                continue;
            }

            ScanFiles(child, group, totals, diagnostics);
            ScanChildren(child, group, totals, diagnostics);
        }
    }

    private static void ScanFiles(
        DirectoryInfo directory,
        string group,
        Dictionary<string, (long Bytes, int Files)> totals,
        List<string> diagnostics)
    {
        FileInfo[] files;
        try
        {
            files = directory.GetFiles();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add($"无法枚举 {directory.FullName}：" + exception.Message);
            return;
        }

        var bytes = 0L;
        var count = 0;
        foreach (var file in files)
        {
            try
            {
                bytes += file.Length;
                count++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                diagnostics.Add($"无法读取文件大小 {file.FullName}：" + exception.Message);
            }
        }

        if (count == 0)
        {
            return;
        }

        totals.TryGetValue(group, out var current);
        totals[group] = (current.Bytes + bytes, current.Files + count);
    }
}
