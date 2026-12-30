using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.Realtime;

public sealed class LiveTicketMiddleware(RequestDelegate next)
{
    private readonly RequestDelegate _next = next;

    public async Task InvokeAsync(HttpContext context, LiveTicketService tickets)
    {
        var path = context.Request.Path;
        if (path.Equals("/hub/live", StringComparison.OrdinalIgnoreCase))
        {
            var token = context.Request.Query["access_token"].ToString();
            if (string.IsNullOrEmpty(token))
            {
                token = context.Request.Query["ticket"].ToString();
            }

            if (!tickets.TryConsume(token))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsJsonAsync(
                    ApiProblems.For(
                        context,
                        "LIVE_TICKET_REQUIRED",
                        "实时连接票据无效、已过期或已使用。",
                        "请重新获取实时连接票据后再连接。"),
                    PitWallJson.Options);
                return;
            }
        }

        await _next(context);
    }
}

