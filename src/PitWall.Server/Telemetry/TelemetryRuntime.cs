using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Storage;
using PitWall.Telemetry;
using PitWall.Server.History;

namespace PitWall.Server.Telemetry;

public sealed class TelemetryBindException(int port, string protocol, string reason, Exception inner)
    : Exception($"{protocol} 端口 {port} 无法监听：{reason}", inner)
{
    public int Port { get; } = port;
    public string Protocol { get; } = protocol;
}

public sealed class TelemetryRuntime : IAsyncDisposable
{
    private const int QueueCapacity = 1024;
    private static readonly TimeSpan InterruptionThreshold = TimeSpan.FromSeconds(3);
    private readonly object _stateGate = new();
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly SessionAssembler _assembler;
    private readonly GameCodecRegistry _registry;
    private readonly TelemetrySupportCatalog _support;
    private readonly SettingsService _settings;
    private readonly IDataClock _clock;
    private readonly ILogger<TelemetryRuntime> _logger;
    private readonly bool _simulated;
    private UdpClient? _udp;
    private CancellationTokenSource? _cts;
    private Task? _receiveTask;
    private Task? _processTask;
    private Channel<ReceivedDatagram>? _channel;
    private bool _receiving;
    private int _port;
    private string _listenAddress = "127.0.0.1";
    private DateTimeOffset? _lastValidAt;
    private DateTimeOffset? _lastErrorAt;
    private string? _lastError;
    private long _acceptedFrames;
    private long _rejectedFrames;
    private long _droppedFrames;

    public TelemetryRuntime(
        SessionStore store,
        GameCodecRegistry registry,
        TelemetrySupportCatalog support,
        SettingsService settings,
        IDataClock clock,
        PitWallServerOptions options,
        ILogger<TelemetryRuntime> logger,
        SessionSnapshotService snapshots)
    {
        _registry = registry;
        _support = support;
        _settings = settings;
        _clock = clock;
        _logger = logger;
        _simulated = options.SimulatedTelemetry;
        _assembler = new SessionAssembler(
            store,
            _simulated,
            snapshots.Capture,
            () =>
            {
                var thresholds = _settings.Snapshot.RacePlanThresholds;
                return new TelemetryFuelSamplingOptions(
                    thresholds.FuelSampleWindow,
                    thresholds.FuelSampleMaxKgPerLap);
            });
    }

    public GameCodecRegistry Codecs => _registry;

    public async Task<TelemetryStatusDto> StartAsync(int port, ListenScope scope, CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (_stateGate)
            {
                if (_receiving)
                {
                    return BuildStatusLocked(_clock.UtcNow);
                }
            }

            var address = scope == ListenScope.Loopback ? IPAddress.Loopback : IPAddress.Any;
            var udp = new UdpClient(AddressFamily.InterNetwork);
            try
            {
                udp.Client.ExclusiveAddressUse = true;
                udp.Client.Bind(new IPEndPoint(address, port));
            }
            catch (SocketException exception)
            {
                udp.Dispose();
                throw new TelemetryBindException(port, "UDP", Explain(exception), exception);
            }

            try
            {
                _settings.SetReceiveEnabled(true);
            }
            catch
            {
                udp.Dispose();
                throw;
            }

            var cts = new CancellationTokenSource();
            var channel = Channel.CreateBounded<ReceivedDatagram>(new BoundedChannelOptions(QueueCapacity)
            {
                SingleReader = true,
                SingleWriter = true,
                FullMode = BoundedChannelFullMode.Wait,
            });
            lock (_stateGate)
            {
                _udp = udp;
                _cts = cts;
                _channel = channel;
                _port = port;
                _listenAddress = scope == ListenScope.Loopback ? "127.0.0.1" : "0.0.0.0";
                _receiving = true;
                _lastValidAt = null;
                _lastErrorAt = null;
                _lastError = null;
                Interlocked.Exchange(ref _acceptedFrames, 0);
                Interlocked.Exchange(ref _rejectedFrames, 0);
                Interlocked.Exchange(ref _droppedFrames, 0);
            }

            _receiveTask = Task.Run(() => ReceiveLoopAsync(udp, channel.Writer, cts.Token), CancellationToken.None);
            _processTask = Task.Run(() => ProcessLoopAsync(channel.Reader, cts.Token), CancellationToken.None);
            return GetStatus();
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task<TelemetryStatusDto> StopAsync(string reason)
    {
        await _lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            UdpClient? udp;
            CancellationTokenSource? cts;
            Channel<ReceivedDatagram>? channel;
            Task? receive;
            Task? process;
            lock (_stateGate)
            {
                if (!_receiving)
                {
                    return BuildStatusLocked(_clock.UtcNow);
                }

                _receiving = false;
                udp = _udp;
                cts = _cts;
                channel = _channel;
                receive = _receiveTask;
                process = _processTask;
                _udp = null;
                _cts = null;
                _channel = null;
                _receiveTask = null;
                _processTask = null;
            }

            cts?.Cancel();
            channel?.Writer.TryComplete();
            udp?.Dispose();
            try
            {
                if (receive is not null && process is not null)
                {
                    await Task.WhenAll(receive, process).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }

            cts?.Dispose();
            _assembler.StopIncomplete(reason, _clock.UtcNow);
            try
            {
                _settings.SetReceiveEnabled(false);
            }
            catch (Exception exception) when (exception is StorageWriteException or SettingsValidationException)
            {
                _logger.LogError(exception, "Failed to persist receive-stopped state.");
                RecordError("接收已停止，但接收状态未能写入设置：" + exception.Message);
            }

            return GetStatus();
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public TelemetryStatusDto GetStatus()
    {
        lock (_stateGate)
        {
            return BuildStatusLocked(_clock.UtcNow);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await StopAsync("程序退出或关闭。").ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            try
            {
                _logger.LogWarning(exception, "Telemetry runtime did not stop cleanly during disposal.");
            }
            catch
            {
                // Logging providers (for example the Windows Event Log under restricted accounts)
                // must not turn a best-effort shutdown into a failed application disposal.
            }
        }

        _lifecycleGate.Dispose();
    }

    private async Task ReceiveLoopAsync(UdpClient udp, ChannelWriter<ReceivedDatagram> output, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var result = await udp.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                if (!output.TryWrite(new ReceivedDatagram(result.Buffer, _clock.UtcNow)))
                {
                    Interlocked.Increment(ref _droppedFrames);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (SocketException exception) when (!cancellationToken.IsCancellationRequested)
            {
                RecordError($"UDP 接收错误：{exception.SocketErrorCode}");
                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task ProcessLoopAsync(ChannelReader<ReceivedDatagram> input, CancellationToken cancellationToken)
    {
        await foreach (var datagram in input.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            var game = _settings.Snapshot.DefaultGame;
            var support = _support.Resolve(game);
            if (support.SupportKind != TelemetrySupportKind.LiveTelemetry)
            {
                Interlocked.Increment(ref _rejectedFrames);
                RecordError(
                    $"当前选择的是 {_support.DescribeOption(game)}：尚未通过实时遥测所需的合成与真实抓包验证，" +
                    "游戏 UDP 数据不会作为有效遥测接收，也不会创建场次或圈速。");
                continue;
            }

            var result = _registry.Decode(game, datagram.Bytes);
            if (!result.Success || result.Packet is null)
            {
                Interlocked.Increment(ref _rejectedFrames);
                RecordError(result.Message ?? "数据包无法解码。");
                continue;
            }

            Interlocked.Increment(ref _acceptedFrames);
            lock (_stateGate)
            {
                _lastValidAt = datagram.ReceivedAt;
                _lastErrorAt = null;
                _lastError = null;
            }

            try
            {
                _assembler.Process(result.Packet, datagram.Bytes, datagram.ReceivedAt);
            }
            catch (Exception exception) when (exception is StorageWriteException or CorruptDocumentException or SessionWriteException)
            {
                _logger.LogError(exception, "Failed to persist an accepted telemetry packet.");
                RecordError("已接收数据，但写入场次失败：" + exception.Message);
            }
        }
    }

    private TelemetryStatusDto BuildStatusLocked(DateTimeOffset now)
    {
        var state = !_receiving
            ? TelemetryConnectionState.Stopped
            : _lastValidAt is null
                ? TelemetryConnectionState.Waiting
                : now - _lastValidAt.Value <= InterruptionThreshold
                    ? TelemetryConnectionState.Connected
                    : TelemetryConnectionState.Interrupted;
        var snapshot = _assembler.Snapshot;
        var session = snapshot.SessionId is null
            ? null
            : new TelemetrySessionDto(
                snapshot.SessionId,
                snapshot.HasActiveSession,
                snapshot.Complete,
                snapshot.TrackName,
                snapshot.SessionType,
                snapshot.RaceLength,
                snapshot.TotalLaps,
                snapshot.CurrentLap,
                snapshot.Position,
                snapshot.LastLapMs,
                snapshot.BestLapMs,
                snapshot.TyreCompound,
                snapshot.TyreAgeLaps,
                snapshot.FuelKg,
                snapshot.TrackTemperatureC,
                snapshot.AirTemperatureC,
            snapshot.Weather,
            snapshot.SafetyCarStatus,
            snapshot.OpponentPitEntries,
            snapshot.PlayerPitEntries,
            snapshot.Retirements,
            snapshot.RecentValidLapTimesMs,
            snapshot.RecentFuelSamplesKgPerLap,
            snapshot.TyreCompoundName);
        return new TelemetryStatusDto(
            _receiving,
            _settings.Snapshot.DefaultGame,
            state,
            _listenAddress,
            _port,
            _lastValidAt,
            _lastErrorAt,
            _lastError,
            Interlocked.Read(ref _acceptedFrames),
            Interlocked.Read(ref _rejectedFrames),
            Interlocked.Read(ref _droppedFrames),
            _simulated,
            session);
    }

    private void RecordError(string message)
    {
        lock (_stateGate)
        {
            _lastError = message;
            _lastErrorAt = _clock.UtcNow;
        }
    }

    private static string Explain(SocketException exception) => exception.SocketErrorCode switch
    {
        SocketError.AccessDenied => "没有权限绑定该地址或端口",
        SocketError.AddressAlreadyInUse => "端口已被其他进程占用",
        SocketError.AddressNotAvailable => "监听地址在本机不可用",
        _ => exception.Message,
    };

    private sealed record ReceivedDatagram(byte[] Bytes, DateTimeOffset ReceivedAt);
}
