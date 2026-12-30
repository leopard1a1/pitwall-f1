using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PitWall.Server;

var arguments = ParseArguments(args);
var dataRoot = Require(arguments, "--data-root");
var webRoot = Require(arguments, "--web-root");
var urls = arguments.TryGetValue("--urls", out var configuredUrls)
    ? configuredUrls
    : "http://127.0.0.1:0";

var app = PitWallServer.Build(new PitWallServerOptions
{
    DataRoot = dataRoot,
    WebRoot = webRoot,
    ContentRoot = webRoot,
    SimulatedTelemetry = arguments.ContainsKey("--simulated"),
    AdditionalAllowedHostNames = arguments.TryGetValue("--allowed-host", out var host)
        ? host.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        : [],
});
foreach (var url in urls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
{
    app.Urls.Add(url);
}

await app.StartAsync();
var address = app.Services.GetRequiredService<IServer>()
    .Features.Get<IServerAddressesFeature>()!
    .Addresses.First();
Console.WriteLine($"PITWALL_URL={address}");
Console.Out.Flush();
await app.WaitForShutdownAsync();
await app.DisposeAsync();
return 0;

static Dictionary<string, string> ParseArguments(string[] raw)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var index = 0; index < raw.Length; index++)
    {
        var key = raw[index];
        if (!key.StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"无法识别的参数：{key}");
        }

        if (index + 1 >= raw.Length || raw[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            result[key] = "true";
        }
        else
        {
            result[key] = raw[++index];
        }
    }

    return result;
}

static string Require(Dictionary<string, string> values, string key) =>
    values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
        ? value
        : throw new ArgumentException($"缺少参数 {key}");
