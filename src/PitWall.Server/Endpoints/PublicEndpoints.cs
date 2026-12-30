using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server.Hosting;
using PitWall.Server.Security;
using PitWall.Server.Telemetry;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

public static class PublicEndpoints
{
    public static void MapPublicEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/disclaimer", () =>
            Results.Ok(DisclaimerCatalog.ToDto()));

        app.MapGet("/api/v1/bootstrap", (
            HttpContext context,
            SettingsService settings,
            TelemetrySupportCatalog telemetrySupport,
            IAccessPolicy policy,
            ServerSecurityState security) =>
        {
            var current = settings.Snapshot;
            var document = DisclaimerCatalog.Document;
            var confirmed = current.IsDisclaimerConfirmed(document.Version, document.Hash);
            var response = new BootstrapResponse(
                policy.IsHost(context),
                security.CsrfToken,
                new ConfirmationDto(!confirmed, confirmed, document.Version, current.DisclaimerAcceptedAt),
                DisclaimerCatalog.ProductName,
                DisclaimerCatalog.Subtitle,
                DisclaimerCatalog.AppVersion,
                DisclaimerCatalog.HasProductionBrandAssets,
                telemetrySupport.ToDto());
            return Results.Ok(response);
        });

        app.MapPost("/api/v1/system/disclaimer/confirm", async (
            HttpContext context,
            SettingsService settings,
            IAccessPolicy policy,
            ServerSecurityState security) =>
        {
            if (!policy.IsAllowed(Capability.ConfirmDisclaimer, policy.IsHost(context)))
            {
                throw new ApiProblemException(
                    403,
                    "HOST_ONLY",
                    "免责声明只能由主机确认。",
                    "请在运行 PitWall 的主机浏览器中完成确认。");
            }

            var request = await ApiEndpointHelpers.ReadJsonAsync<ConfirmDisclaimerRequest>(context);
            if (!security.IsValidCsrfToken(context.Request.Headers["X-PitWall-CSRF"].ToString()))
            {
                throw new ApiProblemException(403, "CSRF_REJECTED", "页面安全令牌无效。", "请刷新页面后再试。");
            }

            try
            {
                settings.ConfirmDisclaimer(request.Version, request.Hash);
            }
            catch (DisclaimerChangedException exception)
            {
                throw new ApiProblemException(
                    409,
                    "DISCLAIMER_CHANGED",
                    exception.Message,
                    "请重新加载完整声明后再确认。");
            }

            return Results.Ok(new { confirmed = true });
        });

        app.MapPost("/api/v1/system/exit", (
            HttpContext context,
            IAccessPolicy policy,
            IAppShutdown shutdown) =>
        {
            if (!policy.IsAllowed(Capability.ExitApplication, policy.IsHost(context)))
            {
                throw new ApiProblemException(
                    403,
                    "HOST_ONLY",
                    "退出程序只允许在主机上执行。",
                    "请在运行 PitWall 的主机上操作托盘退出。");
            }

            shutdown.RequestExit();
            return Results.Accepted(value: new ExitResponse(true));
        }).RequireCapability(Capability.ExitApplication);

        app.MapPost("/api/v1/system/restart", (
            TelemetryRuntime runtime,
            IAppRestart restart) =>
        {
            if (runtime.GetStatus().Receiving)
            {
                throw new ApiProblemException(
                    409,
                    "RECEIVER_ACTIVE",
                    "接收进行中，不能重启本机服务。",
                    "请先停止接收并确认当前场次已按未完成封存，再重启服务。");
            }

            restart.RequestRestart();
            return Results.Accepted(value: new RestartResponse(true));
        }).RequireCapability(Capability.ManageConnection);
    }
}
