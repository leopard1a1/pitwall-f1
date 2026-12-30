namespace PitWall.Server.Hosting;

public interface IAppShutdown
{
    void RequestExit();
}

public interface IAppRestart
{
    void RequestRestart();
}

public sealed class DelegateAppRestart(Action? restart) : IAppRestart
{
    private readonly Action? _restart = restart;

    public void RequestRestart() => _restart?.Invoke();
}

public sealed class HostAppShutdown(IHostApplicationLifetime lifetime) : IAppShutdown
{
    private readonly IHostApplicationLifetime _lifetime = lifetime;

    public void RequestExit()
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(100).ConfigureAwait(false);
            _lifetime.StopApplication();
        });
    }
}
