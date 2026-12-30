namespace PitWall.Contracts;

/// <summary>
/// Read-only view of one entry in the compiled telemetry support catalog. The host is the only source
/// of these values; clients never infer live support from a game selector or a codec being present.
/// </summary>
public sealed record GameTelemetrySupportDto(
    GameTitle Game,
    string DisplayName,
    TelemetrySupportKind SupportKind,
    bool LiveTelemetryEnabled,
    string OptionLabel,
    string Hint,
    string CodecVersion,
    string ProtocolSource,
    bool SyntheticFrameVerified,
    bool RealCaptureSigned);
