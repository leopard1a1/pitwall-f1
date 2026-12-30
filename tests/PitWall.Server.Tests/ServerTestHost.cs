using System.Net;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server;
using PitWall.Server.Hosting;
using PitWall.Storage;

namespace PitWall.Server.Tests;

internal sealed class ServerTestHost : IAsyncDisposable
{
    private readonly string _tempRoot;
    private readonly WebApplication _app;

    private ServerTestHost(string tempRoot, WebApplication app, Uri baseUri, Uri? remoteBaseUri, Uri serverUri)
    {
        _tempRoot = tempRoot;
        _app = app;
        BaseUri = baseUri;
        RemoteBaseUri = remoteBaseUri;
        ServerUri = serverUri;
        Client = new HttpClient { BaseAddress = baseUri, Timeout = TimeSpan.FromSeconds(10) };
    }

    public Uri BaseUri { get; }
    public Uri? RemoteBaseUri { get; }
    public Uri ServerUri { get; }
    public HttpClient Client { get; }
    public IServiceProvider Services => _app.Services;
    public string DataRoot => Path.Combine(_tempRoot, "data");
    public string WebRoot => Path.Combine(_tempRoot, "wwwroot");

    public static async Task<ServerTestHost> StartAsync(
        bool lanReachable = false,
        Action<IServiceCollection>? configure = null,
        TelemetrySupportCatalog? telemetrySupport = null)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "pitwall-server-tests-" + Guid.NewGuid().ToString("N"));
        var webRoot = Path.Combine(tempRoot, "wwwroot");
        Directory.CreateDirectory(webRoot);
        await File.WriteAllTextAsync(
            Path.Combine(webRoot, "index.html"),
            "<!doctype html><html><body><div id=\"root\">PITWALL TEST SHELL</div></body></html>");
        Directory.CreateDirectory(Path.Combine(webRoot, "assets"));
        await File.WriteAllTextAsync(Path.Combine(webRoot, "assets", "app.js"), "globalThis.__pitwall = true;");

        var app = PitWallServer.Build(
            new PitWallServerOptions
            {
                DataRoot = Path.Combine(tempRoot, "data"),
                WebRoot = webRoot,
                ContentRoot = webRoot,
                SimulatedTelemetry = true,
                TelemetrySupport = telemetrySupport,
            },
            builder => configure?.Invoke(builder.Services));
        app.Urls.Add(lanReachable ? "http://0.0.0.0:0" : "http://127.0.0.1:0");
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();
        var serverUri = new Uri(address);
        var baseUri = new Uri($"http://127.0.0.1:{serverUri.Port}");
        Uri? remoteBaseUri = null;
        if (lanReachable)
        {
            var addressIp = FindPrivateIpv4Address()
                ?? throw new InvalidOperationException("此主机没有可用于真实局域网测试的非回环 IPv4 地址。");
            remoteBaseUri = new Uri($"http://{addressIp}:{serverUri.Port}");
        }

        return new ServerTestHost(tempRoot, app, baseUri, remoteBaseUri, serverUri);
    }

    public async Task<BootstrapResponse> GetBootstrapAsync(HttpClient? client = null)
    {
        var response = await (client ?? Client).GetAsync("/api/v1/bootstrap");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync();
        try
        {
            return JsonSerializer.Deserialize<BootstrapResponse>(body, PitWallJson.Options)!;
        }
        catch (JsonException exception)
        {
            throw new Xunit.Sdk.XunitException($"Bootstrap JSON could not be read: {exception.Message}\n{body}");
        }
    }

    public async Task ConfirmAsync(HttpClient? client = null)
    {
        var http = client ?? Client;
        var bootstrap = await GetBootstrapAsync(http);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/system/disclaimer/confirm")
        {
            Content = JsonContent.Create(
                new ConfirmDisclaimerRequest(
                    DisclaimerCatalog.Document.Version,
                    DisclaimerCatalog.Document.Hash),
                options: PitWallJson.Options),
        };
        request.Headers.Add("X-PitWall-CSRF", bootstrap.CsrfToken);
        request.Headers.Add("Origin", BaseUri.GetLeftPart(UriPartial.Authority));
        var response = await http.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    public HttpClient CreateClientFor(Uri baseUri) =>
        new() { BaseAddress = baseUri, Timeout = TimeSpan.FromSeconds(10) };

    public HttpClient CreateRemoteClient() =>
        new()
        {
            BaseAddress = RemoteBaseUri ?? throw new InvalidOperationException("The test host was not started for LAN reachability."),
            Timeout = TimeSpan.FromSeconds(10),
        };

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await _app.StopAsync(timeout.Token);
        }
        catch (Exception)
        {
        }

        await _app.DisposeAsync();
        try
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public static string? FindPrivateIpv4Address() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(networkInterface => networkInterface.OperationalStatus == OperationalStatus.Up &&
                                       networkInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(networkInterface => networkInterface.GetIPProperties().UnicastAddresses)
            .Select(unicast => unicast.Address)
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
            .Select(address => address.ToString())
            .FirstOrDefault();
}

internal sealed class RecordingShutdown : IAppShutdown
{
    public int Requests { get; private set; }

    public void RequestExit() => Requests++;
}

internal static class HttpTestExtensions
{
    public static HttpRequestMessage CreateJsonRequest(
        HttpMethod method,
        string path,
        object? body,
        string? csrf = null,
        string? origin = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: PitWallJson.Options);
        }

        if (csrf is not null)
        {
            request.Headers.Add("X-PitWall-CSRF", csrf);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return request;
    }

    public static async Task<ApiError> ReadErrorAsync(HttpResponseMessage response)
    {
        var error = await response.Content.ReadFromJsonAsync<ApiError>(PitWallJson.Options);
        return error ?? throw new Xunit.Sdk.XunitException("Expected an ApiError JSON body.");
    }
}
