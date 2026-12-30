using PitWall.Contracts;
using PitWall.Core;
using PitWall.Storage;

namespace PitWall.Server.Security;

public sealed class RequestGuardMiddleware(RequestDelegate next)
{
    private readonly RequestDelegate _next = next;

    public async Task InvokeAsync(
        HttpContext context,
        RequestBoundary boundary,
        ServerSecurityState security,
        SettingsService settings)
    {
        if (!boundary.IsValidHost(context))
        {
            await WriteErrorAsync(
                context,
                400,
                "INVALID_HOST",
                "请求使用了未经允许的主机名。",
                "请使用本机地址或当前局域网地址重新打开页面。");
            return;
        }

        var isUnsafe = HttpMethods.IsPost(context.Request.Method) ||
                       HttpMethods.IsPut(context.Request.Method) ||
                       HttpMethods.IsPatch(context.Request.Method) ||
                       HttpMethods.IsDelete(context.Request.Method);
        var isLiveHub = context.Request.Path.StartsWithSegments("/hub/live", StringComparison.OrdinalIgnoreCase);
        var isApi = context.Request.Path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase);

        if ((isApi && isUnsafe) || isLiveHub)
        {
            if (!boundary.IsValidOrigin(context))
            {
                await WriteErrorAsync(
                    context,
                    403,
                    "ORIGIN_NOT_ALLOWED",
                    "请求来源与当前页面不一致。",
                    "请从 PitWall 自己的页面操作。");
                return;
            }
        }

        if ((isApi && isUnsafe) && !security.IsValidCsrfToken(context.Request.Headers["X-PitWall-CSRF"].ToString()))
        {
            await WriteErrorAsync(
                context,
                403,
                "CSRF_REJECTED",
                "页面安全令牌无效或缺失。",
                "请刷新页面后再试。");
            return;
        }

        var requiredCapability = context.GetEndpoint()?.Metadata.GetMetadata<CapabilityMetadata>();
        var accessPolicy = context.RequestServices.GetRequiredService<IAccessPolicy>();
        if (requiredCapability is not null &&
            !accessPolicy.IsAllowed(requiredCapability.Capability, accessPolicy.IsHost(context)))
        {
            await WriteErrorAsync(
                context,
                403,
                "HOST_ONLY",
                $"{CapabilityNames.For(requiredCapability.Capability)}只允许在运行 PitWall 的主机上执行。",
                "请在本机浏览器中打开 PitWall 后再试。");
            return;
        }

        if (isApi && !ConfirmationGate.Allows(context.Request.Path, context.Request.Method))
        {
            var current = settings.Snapshot;
            if (!current.IsDisclaimerConfirmed(DisclaimerCatalog.Version, DisclaimerCatalog.Document.Hash))
            {
                await WriteErrorAsync(
                    context,
                    428,
                    "DISCLAIMER_NOT_CONFIRMED",
                    accessPolicy.IsHost(context)
                        ? "需要先在本机确认免责声明。"
                        : "需要由主机确认免责声明后才能访问业务数据。",
                    accessPolicy.IsHost(context)
                        ? "请完整阅读后点击“我已阅读并了解”。"
                        : "请在主机浏览器完成确认后刷新此页面。");
                return;
            }
        }

        await _next(context);
    }

    private static Task WriteErrorAsync(
        HttpContext context,
        int status,
        string code,
        string message,
        string nextAction)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        return context.Response.WriteAsJsonAsync(
            ApiProblems.For(context, code, message, nextAction),
            PitWallJson.Options);
    }
}

public static class ConfirmationGate
{
    private static readonly HashSet<string> AllowedBeforeConfirmation = new(StringComparer.OrdinalIgnoreCase)
    {
        "/api/v1/bootstrap",
        "/api/v1/disclaimer",
        "/api/v1/system/disclaimer/confirm",
        "/api/v1/system/exit",
    };

    public static bool Allows(PathString path, string method)
    {
        var normalized = path.Value?.TrimEnd('/') ?? string.Empty;
        if (string.Equals(normalized, "/api/v1/disclaimer", StringComparison.OrdinalIgnoreCase))
        {
            return HttpMethods.IsGet(method);
        }

        if (string.Equals(normalized, "/api/v1/bootstrap", StringComparison.OrdinalIgnoreCase))
        {
            return HttpMethods.IsGet(method);
        }

        return AllowedBeforeConfirmation.Contains(normalized);
    }
}
