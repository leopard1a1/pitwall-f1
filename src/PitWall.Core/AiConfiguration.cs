namespace PitWall.Core;

public enum AiModelMode
{
    Unconnected,
    Local,
    External,
}

public sealed record AiModelConfig
{
    public int SchemaVersion { get; init; } = 1;
    public AiModelMode Mode { get; init; } = AiModelMode.Unconnected;
    public string? BaseUrl { get; init; }
    public string? Model { get; init; }
    public int TimeoutSeconds { get; init; } = 30;
    public long Revision { get; init; }
}

public static class AiModelConfigValidator
{
    public static IReadOnlyList<SettingsValidationError> Validate(AiModelConfig config)
    {
        var errors = new List<SettingsValidationError>();
        if (!Enum.IsDefined(config.Mode))
        {
            errors.Add(new("mode", "AI 服务类型无效。"));
        }

        if (config.TimeoutSeconds is < 1 or > 120)
        {
            errors.Add(new("timeoutSeconds", "AI 调用超时必须在 1～120 秒之间。"));
        }

        if (config.Mode == AiModelMode.Unconnected)
        {
            return errors;
        }

        if (!Uri.TryCreate(config.BaseUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            errors.Add(new("baseUrl", "AI 接口地址必须是有效 HTTP/HTTPS 地址，且不能包含账号密码。"));
        }

        if (string.IsNullOrWhiteSpace(config.Model))
        {
            errors.Add(new("model", "请填写模型名。"));
        }

        return errors;
    }

    public static void ThrowIfInvalid(AiModelConfig config)
    {
        var errors = Validate(config);
        if (errors.Count > 0)
        {
            throw new SettingsValidationException(errors);
        }
    }
}

