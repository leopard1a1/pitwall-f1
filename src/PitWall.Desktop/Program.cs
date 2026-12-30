using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using PitWall.Core;
using PitWall.Server;
using PitWall.Server.Hosting;
using PitWall.Server.Telemetry;
using PitWall.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace PitWall.Desktop;

internal static class Program
{
    private static int _restartScheduled;

    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var noBrowser = args.Any(argument => string.Equals(argument, "--no-browser", StringComparison.OrdinalIgnoreCase));
        var skipStartupDialog = args.Any(argument =>
            string.Equals(argument, "--skip-startup-dialog", StringComparison.OrdinalIgnoreCase));
        var waitForProcessId = ReadOption(args, "--wait-for-pid");
        if (waitForProcessId is { } waitingProcess && !WaitForProcessExit(waitingProcess))
        {
            ShowError("等待旧 PitWall 实例退出超时。请确认旧窗口已经关闭后重新启动。");
            return 1;
        }

        var programDirectory = AppContext.BaseDirectory;
        var dataRoot = Path.Combine(programDirectory, "data");
        using var instance = new SingleInstanceCoordinator(dataRoot);
        if (!instance.IsPrimary)
        {
            instance.SignalPrimaryToOpen();
            return 0;
        }

        var layout = new DataDirectoryLayout(dataRoot);
        DataDirectoryLock? dataLock = null;
        WebApplication? app = null;
        try
        {
            dataLock = DataDirectoryLock.TryAcquire(layout);
            if (dataLock is null)
            {
                ShowError("PitWall 无法取得数据目录的独占访问权。请关闭另一实例或检查数据目录权限。");
                return 1;
            }

            DataRootBootstrapper.InitializeOrValidate(layout);
            var settingsRepository = new SettingsRepository(layout, new JsonFileStore(new AtomicFileWriter()));
            var settings = settingsRepository.Load();
            if (!skipStartupDialog)
            {
                return RunConsole(programDirectory, dataRoot, settingsRepository, settings, noBrowser);
            }

            Action? restartAction = null;
            var options = new PitWallServerOptions
            {
                DataRoot = dataRoot,
                WebRoot = Path.Combine(programDirectory, "wwwroot"),
                ContentRoot = programDirectory,
                RestartApplication = () => restartAction?.Invoke(),
            };
            app = PitWallServer.Build(options);
            var port = settings.WebPort;
            var url = new Uri($"http://127.0.0.1:{port}/");

            app.Urls.Add($"http://0.0.0.0:{port}");
            if (!TryStartWithRetry(app, port))
            {
                return 1;
            }

            LauncherLog.Append(
                dataRoot,
                $"服务启动：版本 {DisclaimerCatalog.AppVersion}；游戏 {settings.DefaultGame}；网页 TCP {settings.WebPort}；游戏数据 UDP {settings.TelemetryPort}。");
            using var iconStream = LoadIconStream(programDirectory);
            using var icon = iconStream is null ? SystemIcons.Application : new Icon(iconStream);
            var shutdown = app.Services.GetRequiredService<IAppShutdown>();
            var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
            var telemetry = app.Services.GetRequiredService<TelemetryRuntime>();
            restartAction = () =>
            {
                if (telemetry.GetStatus().Receiving)
                {
                    ShowError("接收进行中，不能重启本机服务。请先停止接收并确认当前场次已封存。");
                    return;
                }

                RestartApplication(programDirectory, shutdown);
            };
            using var tray = new TrayApplicationContext(url, icon, lifetime, shutdown, instance, restartAction);
            if (!noBrowser)
            {
                tray.OpenBrowser();
            }

            Application.Run(tray);
            return 0;
        }
        catch (DataFormatException exception)
        {
            ShowError(exception.Message);
            return 2;
        }
        catch (SettingsValidationException exception)
        {
            ShowError("设置文件未通过校验，原资料已保留：" + string.Join("；", exception.Errors.Select(error => error.Message)));
            return 2;
        }
        catch (CorruptDocumentException exception)
        {
            ShowError(exception.Message);
            return 2;
        }
        catch (StorageWriteException exception)
        {
            ShowError(exception.Message + "\n请检查磁盘空间和目录权限，数据没有被转移到浏览器或其他目录。");
            return 2;
        }
        finally
        {
            if (app is not null)
            {
                try
                {
                    app.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
                }
                catch (Exception)
                {
                    // Process teardown continues. Committed files remain valid and startup recovery handles the session.
                }

                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }

            dataLock?.Dispose();
        }
    }

    private static int RunConsole(
        string programDirectory,
        string dataRoot,
        SettingsRepository settingsRepository,
        PitWallSettings settings,
        bool noBrowser)
    {
        using var iconStream = LoadIconStream(programDirectory);
        using var icon = iconStream is null ? SystemIcons.Application : new Icon(iconStream);
        var runtime = new PitWallRuntime(programDirectory, dataRoot, settingsRepository, settings);
        using var console = new PitWallConsoleForm(
            settings,
            runtime,
            icon,
            () => LauncherLog.Open(dataRoot),
            openBrowserOnStart: !noBrowser);
        console.ShowDialog();
        runtime.DisposeAsync().AsTask().GetAwaiter().GetResult();
        return 0;
    }

    private static int? ReadOption(string[] args, string name)
    {
        for (var index = 0; index < args.Length - 1; index++)
        {
            if (string.Equals(args[index], name, StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
                value > 0)
            {
                return value;
            }
        }

        return null;
    }

    private static bool WaitForProcessExit(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.WaitForExit(20_000);
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    private static void RestartApplication(string programDirectory, IAppShutdown shutdown)
    {
        if (Interlocked.Exchange(ref _restartScheduled, 1) != 0)
        {
            return;
        }

        try
        {
            var processPath = Environment.ProcessPath
                ?? throw new InvalidOperationException("无法确定当前 PitWall 可执行文件路径。");
            var start = new ProcessStartInfo(processPath)
            {
                UseShellExecute = false,
                WorkingDirectory = programDirectory,
            };
            if (string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var assembly = Assembly.GetEntryAssembly()?.Location;
                if (string.IsNullOrWhiteSpace(assembly))
                {
                    throw new InvalidOperationException("无法确定当前 PitWall 程序集路径。");
                }

                start.ArgumentList.Add(assembly);
            }

            start.ArgumentList.Add("--wait-for-pid");
            start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            start.ArgumentList.Add("--skip-startup-dialog");
            Process.Start(start);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or
            System.ComponentModel.Win32Exception or
            IOException)
        {
            Interlocked.Exchange(ref _restartScheduled, 0);
            ShowError("无法启动新的 PitWall 实例，当前服务保持运行。\n" + exception.Message);
            return;
        }

        shutdown.RequestExit();
    }

    private static bool TryStartWithRetry(WebApplication app, int port)
    {
        while (true)
        {
            try
            {
                app.StartAsync().GetAwaiter().GetResult();
                return true;
            }
            catch (IOException exception)
            {
                var choice = MessageBox.Show(
                    $"网页端口 TCP {port} 无法监听。\n\n可能被其他程序占用或无权绑定，原因：{exception.Message}\n\n点“重试”释放端口后再试；点“取消”退出。",
                    "PitWall 启动失败",
                    MessageBoxButtons.RetryCancel,
                    MessageBoxIcon.Error);
                if (choice != DialogResult.Retry)
                {
                    return false;
                }
            }
        }
    }

    private static FileStream? LoadIconStream(string programDirectory)
    {
        var path = Path.Combine(programDirectory, "resources", "brand", "pitwall.ico");
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    private static void ShowError(string message) =>
        MessageBox.Show(message, "PitWall · F1 工程师台", MessageBoxButtons.OK, MessageBoxIcon.Error);
}
