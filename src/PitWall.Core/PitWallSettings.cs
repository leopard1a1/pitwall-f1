using PitWall.Contracts;

namespace PitWall.Core;

public sealed record PitWallSettings
{
    public const int CurrentSchemaVersion = 1;
    public const int DefaultWebPort = 8710;
    public const int DefaultTelemetryPort = 20777;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public long Revision { get; init; }
    public GameTitle DefaultGame { get; init; } = GameTitle.F1_25;
    public int WebPort { get; init; } = DefaultWebPort;
    public int TelemetryPort { get; init; } = DefaultTelemetryPort;
    public ListenScope ListenScope { get; init; } = ListenScope.Loopback;
    public bool AutoSwitchToLive { get; init; } = true;
    public bool LastReceiveEnabled { get; init; }
    public RacePlanThresholds RacePlanThresholds { get; init; } = new();
    public string? DisclaimerVersion { get; init; }
    public string? DisclaimerHash { get; init; }
    public DateTimeOffset? DisclaimerAcceptedAt { get; init; }

    public bool IsDisclaimerConfirmed(string currentVersion, string currentHash) =>
        string.Equals(DisclaimerVersion, currentVersion, StringComparison.Ordinal) &&
        string.Equals(DisclaimerHash, currentHash, StringComparison.Ordinal) &&
        DisclaimerAcceptedAt.HasValue;

    public PitWallSettings ConfirmDisclaimer(string version, string hash, DateTimeOffset acceptedAt) =>
        this with
        {
            DisclaimerVersion = version,
            DisclaimerHash = hash,
            DisclaimerAcceptedAt = acceptedAt,
        };
}

public sealed record SettingsValidationError(string Field, string Message);

public sealed class SettingsValidationException(IReadOnlyList<SettingsValidationError> errors)
    : Exception("设置校验未通过。")
{
    public IReadOnlyList<SettingsValidationError> Errors { get; } = errors;
}

public static class SettingsValidator
{
    public static IReadOnlyList<SettingsValidationError> Validate(PitWallSettings settings)
    {
        var errors = new List<SettingsValidationError>();

        if (settings.SchemaVersion != PitWallSettings.CurrentSchemaVersion)
        {
            errors.Add(new("schemaVersion", $"不支持设置格式版本 {settings.SchemaVersion}。"));
        }

        if (settings.Revision < 0)
        {
            errors.Add(new("revision", "修订号不能为负数。"));
        }

        if (!Enum.IsDefined(settings.DefaultGame))
        {
            errors.Add(new("defaultGame", "请选择 F1 25、F1 24 或 F1 23。"));
        }

        ValidatePort(settings.WebPort, "webPort", "网页", errors);
        ValidatePort(settings.TelemetryPort, "telemetryPort", "游戏数据", errors);

        if (!Enum.IsDefined(settings.ListenScope))
        {
            errors.Add(new("listenScope", "监听范围只能选择本机或局域网。"));
        }

        var hasVersion = !string.IsNullOrWhiteSpace(settings.DisclaimerVersion);
        var hasHash = !string.IsNullOrWhiteSpace(settings.DisclaimerHash);
        var hasAcceptedAt = settings.DisclaimerAcceptedAt.HasValue;
        if (!(hasVersion == hasHash && hasHash == hasAcceptedAt))
        {
            errors.Add(new("disclaimer", "免责声明版本、文本哈希和确认时间必须同时存在或同时为空。"));
        }

        var thresholds = settings.RacePlanThresholds;
        if (thresholds.TyreAgeTolerance is < 0 or > 20)
        {
            errors.Add(new("racePlanThresholds.tyreAgeTolerance", "轮胎年龄容差必须是 0～20 圈的整数。"));
        }

        if (thresholds.PitWindowMargin is < 0 or > 10)
        {
            errors.Add(new("racePlanThresholds.pitWindowMargin", "进站窗口余量必须是 0～10 圈的整数。"));
        }

        if (thresholds.FuelReserveMarginKg is < 0m or > 10m)
        {
            errors.Add(new("racePlanThresholds.fuelReserveMarginKg", "燃油工程余量必须在 0～10 kg 内。"));
        }

        if (thresholds.PaceDeviationMinSamples is < 2 or > 5)
        {
            errors.Add(new("racePlanThresholds.paceDeviationMinSamples", "节奏偏差最少有效圈数必须是 2～5 的整数。"));
        }

        if (thresholds.PaceDeviationToleranceSeconds is < 0.05m or > 10m)
        {
            errors.Add(new("racePlanThresholds.paceDeviationToleranceSeconds", "节奏偏差阈值必须在 0.05～10 秒/圈内。"));
        }

        if (thresholds.FuelSampleWindow is < 2 or > 10)
        {
            errors.Add(new("racePlanThresholds.fuelSampleWindow", "实际油耗样本窗口必须是 2～10 个完整圈。"));
        }

        if (thresholds.FuelMinSamples is < 2 or > 10)
        {
            errors.Add(new("racePlanThresholds.fuelMinSamples", "实际油耗最少样本数必须是 2～10。"));
        }
        else if (thresholds.FuelMinSamples > thresholds.FuelSampleWindow)
        {
            errors.Add(new("racePlanThresholds.fuelMinSamples", "实际油耗最少样本数不能大于样本窗口。"));
        }

        if (thresholds.FuelSampleMaxKgPerLap is < 1m or > 30m)
        {
            errors.Add(new("racePlanThresholds.fuelSampleMaxKgPerLap", "单圈实际油耗上限必须在 1～30 kg/圈内。"));
        }

        return errors;
    }

    public static void ThrowIfInvalid(PitWallSettings settings)
    {
        var errors = Validate(settings);
        if (errors.Count > 0)
        {
            throw new SettingsValidationException(errors);
        }
    }

    private static void ValidatePort(
        int port,
        string field,
        string purpose,
        List<SettingsValidationError> errors)
    {
        if (port is < 1024 or > 65535)
        {
            errors.Add(new(field, $"{purpose}端口 {port} 无效：必须是 1024～65535 之间的整数。"));
        }
    }
}

public static class SettingsContractMapper
{
    public static SettingsDto ToDto(PitWallSettings settings) =>
        new(
            settings.SchemaVersion,
            settings.Revision,
            settings.DefaultGame,
            settings.WebPort,
            settings.TelemetryPort,
            settings.ListenScope,
            settings.AutoSwitchToLive,
            settings.LastReceiveEnabled,
            settings.DisclaimerVersion ?? string.Empty,
            settings.DisclaimerHash ?? string.Empty,
            settings.DisclaimerAcceptedAt,
            settings.RacePlanThresholds);
}
