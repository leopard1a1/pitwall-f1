using PitWall.Core;
using PitWall.Storage;

namespace PitWall.Server;

public sealed record PitWallServerOptions
{
    public required string DataRoot { get; init; }
    public required string WebRoot { get; init; }
    public string? ContentRoot { get; init; }
    public IReadOnlyCollection<string> AdditionalAllowedHostNames { get; init; } = [];
    public IFileFaultInjector? FileFaultInjector { get; init; }
    public IDataClock Clock { get; init; } = new SystemDataClock();
    public bool IsPackagedBuild { get; init; }
    public bool SimulatedTelemetry { get; init; }
    public Action? RestartApplication { get; init; }
    // Test hosts may inject a validated catalog. Shipped programs leave this null and use the
    // compiled default; no setting, request, environment variable or shipped argument can set it.
    public TelemetrySupportCatalog? TelemetrySupport { get; init; }
}
