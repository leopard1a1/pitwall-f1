using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using PitWall.Core;
using PitWall.Desktop;
using PitWall.Storage;

namespace PitWall.Desktop.Tests;

public sealed class PitWallRuntimeTests
{
    [Fact]
    public async Task Same_runtime_starts_restarts_on_new_ports_and_stops_cleanly()
    {
        var temp = Path.Combine(Path.GetTempPath(), "pitwall-runtime-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(temp, "wwwroot"));
        await File.WriteAllTextAsync(
            Path.Combine(temp, "wwwroot", "index.html"),
            "<!doctype html><html><body><div id=\"root\">runtime test</div></body></html>");
        var dataRoot = Path.Combine(temp, "data");
        var layout = new DataDirectoryLayout(dataRoot);
        DataRootBootstrapper.InitializeOrValidate(layout);
        var repository = new SettingsRepository(layout, new JsonFileStore(new AtomicFileWriter()));
        var firstPort = FreeTcpPort();
        var firstUdp = FreeUdpPort();
        var settings = repository.Load() with
        {
            WebPort = firstPort,
            TelemetryPort = firstUdp,
            DefaultGame = PitWall.Contracts.GameTitle.F1_25,
            Revision = 1,
        };
        var runtime = new PitWallRuntime(temp, dataRoot, repository, settings);
        try
        {
            Assert.True(await runtime.StartAsync(settings));
            var running = runtime.Snapshot;
            Assert.Equal(PitWallServiceState.Running, running.State);
            Assert.Equal($"http://127.0.0.1:{firstPort}/", running.Url!.AbsoluteUri);
            Assert.Equal(HttpStatusCode.OK, (await GetAsync(running.Url!)).StatusCode);

            var secondPort = FreeTcpPort();
            var secondUdp = FreeUdpPort();
            var changed = settings with
            {
                WebPort = secondPort,
                TelemetryPort = secondUdp,
                DefaultGame = PitWall.Contracts.GameTitle.F1_23,
                Revision = 2,
            };
            Assert.True(await runtime.RestartAsync(changed));

            var restarted = runtime.Snapshot;
            Assert.Equal(PitWallServiceState.Running, restarted.State);
            Assert.Equal($"http://127.0.0.1:{secondPort}/", restarted.Url!.AbsoluteUri);
            Assert.Equal(PitWall.Contracts.GameTitle.F1_23, restarted.Settings.DefaultGame);
            Assert.Equal(HttpStatusCode.OK, (await GetAsync(restarted.Url!)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await GetAsync(new Uri($"http://127.0.0.1:{secondPort}/api/v1/bootstrap"))).StatusCode);
            await Assert.ThrowsAnyAsync<Exception>(() => GetAsync(new Uri($"http://127.0.0.1:{firstPort}/api/v1/bootstrap")));

            await runtime.StopAsync();
            Assert.Equal(PitWallServiceState.Stopped, runtime.Snapshot.State);
            var released = new TcpListener(IPAddress.Loopback, secondPort);
            released.Start();
            released.Stop();
        }
        finally
        {
            await runtime.DisposeAsync();
            if (Directory.Exists(temp))
            {
                Directory.Delete(temp, recursive: true);
            }
        }
    }

    private static async Task<HttpResponseMessage> GetAsync(Uri url)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        return await client.GetAsync(url);
    }

    private static int FreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static int FreeUdpPort()
    {
        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)client.Client.LocalEndPoint!).Port;
    }
}
