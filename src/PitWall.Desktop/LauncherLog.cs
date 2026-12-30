using System.Diagnostics;
using System.Text;

namespace PitWall.Desktop;

/// <summary>
/// Small, bounded lifecycle log for the desktop launcher. It must never contain AI keys, CSRF
/// tokens, request bodies or other user data.
/// </summary>
internal static class LauncherLog
{
    private const long MaximumBytes = 1_000_000;

    public static string PathFor(string dataRoot) =>
        Path.Combine(dataRoot, "日志和备份", "logs", "launcher.log");

    public static string Append(string dataRoot, string message)
    {
        var path = PathFor(dataRoot);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        if (File.Exists(path) && new FileInfo(path).Length > MaximumBytes)
        {
            var previous = path + ".old";
            File.Move(path, previous, overwrite: true);
        }

        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} {message}{Environment.NewLine}";
        File.AppendAllText(path, line, new UTF8Encoding(false));
        return path;
    }

    public static void Open(string dataRoot)
    {
        var path = PathFor(dataRoot);
        if (!File.Exists(path))
        {
            Append(dataRoot, "日志为空；这是新创建的控制台日志。");
        }

        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(
                $"无法打开日志文件：\n{path}\n\n{exception.Message}",
                "PitWall 控制台",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }
}
