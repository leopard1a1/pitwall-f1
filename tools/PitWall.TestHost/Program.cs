using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server;

var arguments = ParseArguments(args);
var dataRoot = Require(arguments, "--data-root");
var webRoot = Require(arguments, "--web-root");
var urls = arguments.TryGetValue("--urls", out var configuredUrls)
    ? configuredUrls
    : "http://127.0.0.1:0";
var support = BuildSupport(arguments);

var app = PitWallServer.Build(new PitWallServerOptions
{
    DataRoot = dataRoot,
    WebRoot = webRoot,
    ContentRoot = webRoot,
    SimulatedTelemetry = arguments.ContainsKey("--simulated"),
    TelemetrySupport = support,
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

// Test-host-only catalog overrides. Shipped PitWall.exe has no equivalent argument or environment hook.
static TelemetrySupportCatalog BuildSupport(Dictionary<string, string> arguments)
{
    if (!arguments.TryGetValue("--support-live", out var live) &&
        !arguments.TryGetValue("--support-synthetic", out _) &&
        !arguments.TryGetValue("--support-real", out _) &&
        !arguments.TryGetValue("--support-no-evidence", out _))
    {
        return TelemetrySupportCatalog.Default;
    }

    var entries = TelemetrySupportCatalog.Default.Games.ToList();
    foreach (var game in ParseGames(arguments, "--support-synthetic"))
    {
        entries[entries.FindIndex(item => item.Game == game)] =
            entries.First(item => item.Game == game) with { SyntheticFrameVerified = true };
    }

    foreach (var game in ParseGames(arguments, "--support-real"))
    {
        var current = entries.First(item => item.Game == game);
        entries[entries.FindIndex(item => item.Game == game)] =
            current with { RealCaptureSigned = true, SupportKind = TelemetrySupportKind.LocalPlan };
    }

    foreach (var game in ParseGames(arguments, "--support-no-evidence"))
    {
        var current = entries.First(item => item.Game == game);
        entries[entries.FindIndex(item => item.Game == game)] =
            current with
            {
                RealCaptureSigned = true,
                EvidenceReference = string.Empty,
                SupportKind = TelemetrySupportKind.LocalPlan,
            };
    }

    foreach (var game in ParseGames(arguments, "--support-live"))
    {
        if (game == GameTitle.F1_25)
        {
            continue;
        }

        var current = entries.First(item => item.Game == game);
        entries[entries.FindIndex(item => item.Game == game)] =
            current with
            {
                SyntheticFrameVerified = true,
                RealCaptureSigned = true,
                EvidenceReference = string.IsNullOrWhiteSpace(current.EvidenceReference)
                    ? $"docs/verification/1.0.1/f1-{game.ToString().Replace("F1_", string.Empty)}.md"
                    : current.EvidenceReference,
                SupportKind = TelemetrySupportKind.LiveTelemetry,
            };
    }

    return new TelemetrySupportCatalog(entries);
}

static IEnumerable<GameTitle> ParseGames(Dictionary<string, string> arguments, string key)
{
    if (!arguments.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value) || value == "true")
    {
        return [];
    }

    return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(item => item switch
        {
            "F1_25" => GameTitle.F1_25,
            "F1_24" => GameTitle.F1_24,
            "F1_23" => GameTitle.F1_23,
            _ => throw new ArgumentException($"未知游戏：{item}"),
        })
        .ToArray();
}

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
