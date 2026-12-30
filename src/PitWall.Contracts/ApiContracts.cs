namespace PitWall.Contracts;

public sealed record ApiError(
    string Code,
    string Message,
    string NextAction,
    string CorrelationId);

public sealed record ConfirmationDto(
    bool Required,
    bool Confirmed,
    string Version,
    DateTimeOffset? AcceptedAt);

public sealed record BootstrapResponse(
    bool IsHost,
    string CsrfToken,
    ConfirmationDto Confirmation,
    string ProductName,
    string Subtitle,
    string AppVersion,
    bool HasProductionBrandAssets,
    IReadOnlyList<GameTelemetrySupportDto> TelemetryGames);

public sealed record DisclaimerDto(
    string Version,
    string Hash,
    string Title,
    IReadOnlyList<string> KeyPoints,
    string FullText,
    string ShortText);

public sealed record ConfirmDisclaimerRequest(string Version, string Hash);

public sealed record SettingsDto(
    int SchemaVersion,
    long Revision,
    GameTitle DefaultGame,
    int WebPort,
    int TelemetryPort,
    ListenScope ListenScope,
    bool AutoSwitchToLive,
    bool LastReceiveEnabled,
    string DisclaimerVersion,
    string DisclaimerHash,
    DateTimeOffset? DisclaimerAcceptedAt,
    RacePlanThresholds RacePlanThresholds);

public sealed record RacePlanThresholds(
    int TyreAgeTolerance = 3,
    int PitWindowMargin = 1,
    decimal FuelReserveMarginKg = 0.5m,
    int PaceDeviationMinSamples = 3,
    decimal PaceDeviationToleranceSeconds = 0.75m,
    int FuelMinSamples = 2,
    int FuelSampleWindow = 5,
    decimal FuelSampleMaxKgPerLap = 10m)
{
    public static RacePlanThresholds Default { get; } = new();
}

public sealed record UpdateSettingsRequest(
    long Revision,
    GameTitle DefaultGame,
    int WebPort,
    int TelemetryPort,
    ListenScope ListenScope,
    bool AutoSwitchToLive,
    bool LastReceiveEnabled,
    RacePlanThresholds? RacePlanThresholds = null);

public sealed record SystemInfoDto(
    string AppVersion,
    string DataFormatVersion,
    string DataRoot,
    bool IsPackagedBuild);

public sealed record ExitResponse(bool Accepted);

public sealed record RestartResponse(bool Accepted);
