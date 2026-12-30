using System.Security.Cryptography;
using System.Text;

namespace PitWall.Desktop;

/// <summary>
/// Holds the per-data-root instance mutex. A second process signals the first to open its page instead of starting a server.
/// </summary>
public sealed class SingleInstanceCoordinator : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _openEvent;
    private bool _ownsMutex;

    public SingleInstanceCoordinator(string dataRoot)
    {
        var identity = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(dataRoot).ToUpperInvariant())))[..24];
        var suffix = $"PitWall-{identity}";
        _mutex = new Mutex(initiallyOwned: true, $"Local\\{suffix}.Instance", out var createdNew);
        if (createdNew)
        {
            _ownsMutex = true;
        }
        else
        {
            try
            {
                _ownsMutex = _mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                _ownsMutex = true;
            }
        }

        _openEvent = new EventWaitHandle(false, EventResetMode.AutoReset, $"Local\\{suffix}.Open");
    }

    public bool IsPrimary => _ownsMutex;

    public void SignalPrimaryToOpen() => _openEvent.Set();

    public bool WaitForOpenRequest(TimeSpan timeout) => _openEvent.WaitOne(timeout);

    public void Dispose()
    {
        _openEvent.Dispose();
        if (_ownsMutex)
        {
            _mutex.ReleaseMutex();
            _ownsMutex = false;
        }

        _mutex.Dispose();
    }
}

