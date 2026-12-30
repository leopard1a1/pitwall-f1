using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.Middleware;

public static class MiddlewarePipelineExtensions
{
    private const string ContentSecurityPolicy =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self'; " +
        "img-src 'self' data:; " +
        "font-src 'self'; " +
        "connect-src 'self' ws: wss:; " +
        "object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";

    public static IApplicationBuilder UsePitWallRequestGuard(this IApplicationBuilder app)
    {
        app.Use(async (context, next) =>
        {
            var correlationId = "pw-" + Guid.NewGuid().ToString("N");
            context.Items["pitwall.correlationId"] = correlationId;
            context.Response.Headers["X-Correlation-Id"] = correlationId;
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["Content-Security-Policy"] = ContentSecurityPolicy;
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";

            try
            {
                await next(context);
            }
            catch (Exception exception) when (!context.Response.HasStarted)
            {
                await WriteProblemAsync(context, exception);
            }
        });

        return app;
    }

    private static async Task WriteProblemAsync(HttpContext context, Exception exception)
    {
        var (status, code, message, nextAction) = exception switch
        {
            ApiProblemException problem => (problem.StatusCode, problem.Code, problem.Message, problem.NextAction),
            CorruptDocumentException => (500, "DATA_CORRUPT", "本地记录损坏，原文件已保留。", "请查看数据诊断或从备份恢复；其他资料不会被覆盖。"),
            StorageWriteException => (500, "STORAGE_WRITE_FAILED", "无法保存到数据目录。", "请检查磁盘空间和目录权限后重试。"),
            BadHttpRequestException => (400, "BAD_REQUEST", "请求格式不正确。", "请刷新页面后重试。"),
            _ => (500, "INTERNAL_ERROR", "操作未完成。", "请稍后重试并保留关联编号用于诊断。"),
        };

        if (status >= 500)
        {
            context.RequestServices.GetService<ILoggerFactory>()
                ?.CreateLogger("PitWall.Server")
                .LogError(exception, "Request {CorrelationId} failed with {Code}", RequestCorrelation.Get(context), code);
        }

        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(
            ApiProblems.For(context, code, message, nextAction),
            PitWall.Storage.PitWallJson.Options);
    }
}
