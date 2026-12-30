using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using PitWall.Core;
using PitWall.Server;
using PitWall.Server.Hosting;
using PitWall.Server.Telemetry;
using PitWall.Storage;

namespace PitWall.Desktop;

internal enum PitWallServiceState
{
    Stopped,
    Starting,
    Running,
    Restarting,
    Stopping,
    Failed,
}

internal sealed record PitWallRuntimeSnapshot(
    PitWallServiceState State,
    Uri? Url,
    PitWallSettings Settings,
    string? Error,
    bool Receiving);

/// <summary>
/// Owns one in-process web host for the unified console. Starting, restarting and stopping
/// only update this host; the console window stays open and the same process survives restarts.
/// </summary>
internal sealed class PitWallRuntime : IAsyncDisposable
{
    private readonly string _programDirectory;
    private readonly SettingsRepository _repository;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _sync = new();
    private WebApplication? _app;
    private CancellationTokenRegistration _stopping;
    private bool _internalStop;
    private PitWallServiceState _state = PitWallServiceState.Stopped;
    private Uri? _url;
    private PitWallSettings _settings;
    private string? _error;

    public PitWallRuntime(
        string programDirectory,
        string dataRoot,
        SettingsRepository repository,
        PitWallSettings initialSettings)
    {
        _programDirectory = programDirectory;
        _repository = repository;
        _settings = initialSettings;
        DataRoot = dataRoot;
    }

    public string DataRoot { get; }

    public event Action? Changed;

    public event Action? ExitRequested;

    public bool IsReceiving => CurrentApp()?.Services.GetService<TelemetryRuntime>()?.GetStatus().Receiving == true;

    public PitWallRuntimeSnapshot Snapshot
    {
        get
        {
            lock (_sync)
            {
                return new PitWallRuntimeSnapshot(_state, _url, _settings, _error, IsReceiving);
            }
        }
    }

    public async Task<bool> StartAsync(PitWallSettings settings)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Snapshot.State is not (PitWallServiceState.Stopped or PitWallServiceState.Failed))
            {
                return false;
            }

            if (!ValidateAndProbe(settings, restarting: false, out var error))
            {
                SetState(Snapshot.State, error);
                return false;
            }

            SetState(PitWallServiceState.Starting, null);
            _repository.Save(settings);
            var started = await StartHostCoreAsync(settings).ConfigureAwait(false);
            if (!started)
            {
                SetState(PitWallServiceState.Failed, Snapshot.Error);
                return false;
            }

            SetRunning(settings);
            return true;
        }
        catch (SettingsValidationException exception)
        {
            SetState(PitWallServiceState.Failed, string.Join("；", exception.Errors.Select(item => item.Message)));
            return false;
        }
        catch (Exception exception) when (exception is IOException or StorageWriteException)
        {
            SetState(PitWallServiceState.Failed, exception.Message);
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RestartAsync(PitWallSettings settings)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Snapshot.State != PitWallServiceState.Running)
            {
                return false;
            }

            if (IsReceiving)
            {
                SetState(PitWallServiceState.Running, "接收进行中，不能重启服务。请先停止接收并确认当前场次已封存。");
                return false;
            }

            if (!ValidateAndProbe(settings, restarting: true, out var error))
            {
                SetState(PitWallServiceState.Running, error);
                return false;
            }

            _repository.Save(settings);
            SetState(PitWallServiceState.Restarting, null);
            await StopHostCoreAsync().ConfigureAwait(false);
            var started = await StartHostCoreAsync(settings).ConfigureAwait(false);
            if (!started)
            {
                SetState(PitWallServiceState.Failed, Snapshot.Error);
                return false;
            }

            SetRunning(settings);
            return true;
        }
        catch (SettingsValidationException exception)
        {
            SetState(Snapshot.State, string.Join("；", exception.Errors.Select(item => item.Message)));
            return false;
        }
        catch (Exception exception) when (exception is IOException or StorageWriteException)
        {
            SetState(Snapshot.State, exception.Message);
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (CurrentApp() is null)
            {
                SetState(PitWallServiceState.Stopped, null);
                return;
            }

            SetState(PitWallServiceState.Stopping, null);
            await StopHostCoreAsync().ConfigureAwait(false);
            SetState(PitWallServiceState.Stopped, null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RequestExitAsync()
    {
        await StopAsync().ConfigureAwait(false);
        ExitRequested?.Invoke();
    }

    public async Task RequestRestartFromApiAsync()
    {
        await Task.Delay(350).ConfigureAwait(false);
        var settings = Snapshot.Settings;
        await RestartAsync(settings).ConfigureAwait(false);
    }

    public void RequestRestartFromApi()
    {
        _ = Task.Run(RequestRestartFromApiAsync);
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopHostCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private async Task<bool> StartHostCoreAsync(PitWallSettings settings)
    {
        WebApplication? app = null;
        try
        {
            app = PitWallServer.Build(new PitWallServerOptions
            {
                DataRoot = DataRoot,
                WebRoot = Path.Combine(_programDirectory, "wwwroot"),
                ContentRoot = _programDirectory,
                RestartApplication = RequestRestartFromApi,
            });
            app.Urls.Add($"http://0.0.0.0:{settings.WebPort}");
            await app.StartAsync().ConfigureAwait(false);
            var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
            var stopping = lifetime.ApplicationStopping.Register(() => OnHostStopping(app));
            lock (_sync)
            {
                _app = app;
                _stopping = stopping;
                _url = new Uri($"http://127.0.0.1:{settings.WebPort}/");
            }

            app = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            if (app is not null)
            {
                try
                {
                    await app.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // The failed instance is already stopped; retain the original startup error.
                }
            }

            lock (_sync)
            {
                _error = $"网页端口 TCP {settings.WebPort} 无法监听；请换空闲端口后重试。";
            }

            LauncherLog.Append(DataRoot, $"启动失败：{exception.Message}");
            return false;
        }
    }

    private async Task StopHostCoreAsync()
    {
        WebApplication? app;
        CancellationTokenRegistration stopping;
        lock (_sync)
        {
            app = _app;
            stopping = _stopping;
            _app = null;
            _internalStop = true;
        }

        if (app is null)
        {
            lock (_sync)
            {
                _internalStop = false;
            }

            return;
        }

        try
        {
            try
            {
                await app.StopAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Keep disposing and releasing the data lock even if the stopped host reports a timeout.
            }

            stopping.Dispose();
            await app.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            lock (_sync)
            {
                _internalStop = false;
            }
        }
    }

    private void OnHostStopping(WebApplication app)
    {
        bool external;
        lock (_sync)
        {
            external = !_internalStop && ReferenceEquals(_app, app);
            if (external)
            {
                _state = PitWallServiceState.Stopping;
                _error = null;
            }
        }

        if (external)
        {
            Changed?.Invoke();
            ExitRequested?.Invoke();
        }
    }

    private WebApplication? CurrentApp()
    {
        lock (_sync)
        {
            return _app;
        }
    }

    private bool ValidateAndProbe(PitWallSettings settings, bool restarting, out string? error)
    {
        error = null;
        try
        {
            SettingsValidator.ThrowIfInvalid(settings);
        }
        catch (SettingsValidationException exception)
        {
            error = string.Join("；", exception.Errors.Select(item => item.Message));
            return false;
        }

        var current = Snapshot;
        var sameWebPort = restarting && current.Url is not null && settings.WebPort == current.Settings.WebPort;
        if (!sameWebPort && !CanBindTcp(settings.WebPort))
        {
            error = $"网页端口 TCP {settings.WebPort} 当前无法绑定，请换一个空闲端口。";
            return false;
        }

        if (!CanBindUdp(settings.TelemetryPort))
        {
            error = $"游戏数据端口 UDP {settings.TelemetryPort} 当前无法绑定，请换一个空闲端口。";
            return false;
        }

        return true;
    }

    private static bool CanBindTcp(int port)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        try
        {
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static bool CanBindUdp(int port)
    {
        using var client = new UdpClient(AddressFamily.InterNetwork);
        try
        {
            client.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private void SetRunning(PitWallSettings settings)
    {
        lock (_sync)
        {
            _settings = settings;
            _state = PitWallServiceState.Running;
            _error = null;
        }

        LauncherLog.Append(
            DataRoot,
            $"服务运行：版本 {DisclaimerCatalog.AppVersion}；游戏 {settings.DefaultGame}；网页 TCP {settings.WebPort}；游戏数据 UDP {settings.TelemetryPort}。");
        Changed?.Invoke();
    }

    private void SetState(PitWallServiceState state, string? error)
    {
        lock (_sync)
        {
            _state = state;
            _error = error;
        }

        Changed?.Invoke();
    }
}
