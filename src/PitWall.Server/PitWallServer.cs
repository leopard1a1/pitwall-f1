using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.SignalR;
using PitWall.Ai;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Ai;
using PitWall.Server.Endpoints;
using PitWall.Server.Hosting;
using PitWall.Server.Middleware;
using PitWall.Server.Profiles;
using PitWall.Server.Rates;
using PitWall.Server.RacePlan;
using PitWall.Server.History;
using PitWall.Server.Realtime;
using PitWall.Server.Security;
using PitWall.Server.Telemetry;
using PitWall.Storage;
using PitWall.Telemetry;

namespace PitWall.Server;

public static class PitWallServer
{
    public static WebApplication Build(
        PitWallServerOptions options,
        Action<WebApplicationBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var dataRoot = Path.GetFullPath(options.DataRoot);
        var webRoot = Path.GetFullPath(options.WebRoot);
        Directory.CreateDirectory(dataRoot);
        Directory.CreateDirectory(webRoot);

        var layout = new DataDirectoryLayout(dataRoot);
        var writer = new AtomicFileWriter(options.FileFaultInjector);
        DataRootBootstrapper.InitializeOrValidate(layout, writer);
        // 2026-12-31 user decision: the old 11-parameter setup baseline is deleted and no
        // longer read. This removes legacy setup versions/tests/embedded history copies and
        // ready-plan revisions that referenced a removed setup version.
        _ = new LegacySetupDataCleaner(layout, writer).Cleanup(options.Clock.UtcNow);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(PitWallServer).Assembly.GetName().Name,
            ContentRootPath = options.ContentRoot is null
                ? AppContext.BaseDirectory
                : Path.GetFullPath(options.ContentRoot),
            WebRootPath = webRoot,
            EnvironmentName = Environments.Production,
        });
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);
        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(layout);
        builder.Services.AddSingleton(writer);
        builder.Services.AddSingleton(new JsonFileStore(writer));
        builder.Services.AddSingleton(new SettingsRepository(layout, new JsonFileStore(writer)));
        var sessionStore = new SessionStore(layout, writer);
        sessionStore.RecoverIncompleteSessions(options.Clock.UtcNow, out _);
        builder.Services.AddSingleton(sessionStore);
        builder.Services.AddSingleton<GarageStore>();
        builder.Services.AddSingleton<SetupStore>();
        builder.Services.AddSingleton<SetupTestRecordStore>();
        builder.Services.AddSingleton<PlayerProfileStore>();
        builder.Services.AddSingleton<PlayerProfileService>();
        builder.Services.AddSingleton<StrategyStore>();
        builder.Services.AddSingleton<PreparedPlanStore>();
        builder.Services.AddSingleton<RacePlanStore>();
        builder.Services.AddSingleton<DeletionAuditLog>();
        builder.Services.AddSingleton<SetupTestDeletionAuditLog>();
        builder.Services.AddSingleton<SessionDeletionAuditLog>();
        builder.Services.AddSingleton<ReminderEngine>();
        builder.Services.AddSingleton<RacePlanService>();
        builder.Services.AddSingleton<SessionSnapshotService>();
        builder.Services.AddSingleton<SessionReviewService>();
        builder.Services.AddSingleton<TrackRateStore>();
        builder.Services.AddSingleton<TrackRateService>();
        builder.Services.AddSingleton<ProposalStore>();
        builder.Services.AddSingleton<AiConversationStore>();
        builder.Services.AddSingleton<ISecretProtector, DpapiSecretProtector>();
        builder.Services.AddSingleton(sp => new AiConfigurationStore(
            layout,
            writer,
            sp.GetRequiredService<ISecretProtector>()));
        builder.Services.AddSingleton<IAiChatClient>(_ => new OpenAiCompatibleClient());
        builder.Services.AddSingleton<AiConfigService>();
        builder.Services.AddSingleton<EngineerAiService>();
        builder.Services.AddSingleton<StrategyTrialService>();
        builder.Services.AddSingleton<ProposalService>();
        builder.Services.AddSingleton<IDataClock>(options.Clock);
        builder.Services.AddSingleton<SettingsService>();
        builder.Services.AddSingleton<RequestBoundary>();
        builder.Services.AddSingleton<ServerSecurityState>();
        builder.Services.AddSingleton<IAccessPolicy, AccessPolicy>();
        builder.Services.AddSingleton<IAppShutdown, HostAppShutdown>();
        builder.Services.AddSingleton<IAppRestart>(_ => new DelegateAppRestart(options.RestartApplication));
        builder.Services.AddSingleton<IDataDirectoryOpener, WindowsDataDirectoryOpener>();
        var telemetrySupport = options.TelemetrySupport ?? TelemetrySupportCatalog.Default;
        builder.Services.AddSingleton(telemetrySupport);
        builder.Services.AddSingleton(GameCodecRegistry.CreateFromSupport(telemetrySupport));
        builder.Services.AddSingleton<TelemetryRuntime>();
        builder.Services.AddSingleton<LiveTicketService>();
        builder.Services.AddSignalR()
            .AddJsonProtocol(json =>
            {
                json.PayloadSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
                json.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
            });
        builder.Services.AddHostedService<LiveUpdateBroadcaster>();
        builder.Services.Configure<JsonOptions>(json =>
        {
            json.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
            json.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        });
        configure?.Invoke(builder);

        var app = builder.Build();

        // Learning is triggered after a real session closes. Simulated/recovered sessions are skipped,
        // and the calculation runs off the telemetry thread so acquisition is never blocked by it.
        var sessionStoreInstance = app.Services.GetRequiredService<SessionStore>();
        var rateService = app.Services.GetRequiredService<TrackRateService>();
        sessionStoreInstance.SessionClosed += manifest =>
        {
            if (!manifest.IsComplete ||
                manifest.Simulated ||
                !Enum.TryParse<GameTitle>(manifest.Game, ignoreCase: false, out var game))
            {
                return;
            }

            _ = Task.Run(() =>
            {
                try
                {
                    rateService.Recompute(new RecomputeRatesRequest(game, manifest.TrackName));
                }
                catch (Exception exception)
                {
                    app.Logger.LogWarning(
                        exception,
                        "Automatic degradation learning failed for {Track}.",
                        manifest.TrackName);
                }
            });
        };

        // Resolve settings during startup so corrupt or unsupported data fails before any listener starts.
        _ = app.Services.GetRequiredService<SettingsService>();

        app.UseRouting();
        app.UsePitWallRequestGuard();
        app.UseMiddleware<RequestGuardMiddleware>();
        app.UseMiddleware<LiveTicketMiddleware>();
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = context =>
            {
                context.Context.Response.Headers.CacheControl =
                    context.Context.Request.Path.StartsWithSegments("/assets")
                        ? "public, max-age=31536000, immutable"
                        : "no-store";
            },
        });

        app.MapPublicEndpoints();
        app.MapHostEndpoints();
        app.MapTelemetryEndpoints();
        app.MapGarageEndpoints();
        app.MapSetupEndpoints();
        app.MapSetupTestEndpoints();
        app.MapTrackEndpoints();
        app.MapProfileEndpoints();
        app.MapStrategyEndpoints();
        app.MapPreparationEndpoints();
        app.MapRacePlanEndpoints();
        app.MapRateEndpoints();
        app.MapReminderEndpoints();
        app.MapHistoryEndpoints();
        app.MapAiEndpoints();
        app.MapHub<LiveHub>("/hub/live");

        app.MapFallback(async context =>
        {
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) ||
                context.Request.Path.StartsWithSegments("/hub", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                await context.Response.WriteAsJsonAsync(
                    ApiProblems.For(context, "NOT_FOUND", "接口不存在。", "请确认页面与程序版本一致。"),
                    PitWallJson.Options);
                return;
            }

            var indexPath = Path.Combine(app.Environment.WebRootPath, "index.html");
            if (!File.Exists(indexPath))
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync("PitWall 页面资源尚未构建，请在开发环境运行 pnpm build。");
                return;
            }

            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.SendFileAsync(indexPath);
        });

        return app;
    }
}
