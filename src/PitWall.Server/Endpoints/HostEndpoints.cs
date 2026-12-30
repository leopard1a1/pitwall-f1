using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server.Hosting;
using PitWall.Server.Security;
using PitWall.Server.Telemetry;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

public static class HostEndpoints
{
    public static void MapHostEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/host");

        group.MapGet("/settings", (HttpContext context, SettingsService settings) =>
        {
            var current = settings.Snapshot;
            SetSettingsEtag(context, current.Revision);
            return Results.Ok(SettingsContractMapper.ToDto(current));
        }).RequireCapability(Capability.ManageSettings);

        group.MapPut("/settings", async (
            HttpContext context,
            SettingsService settings,
            TelemetryRuntime runtime) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<UpdateSettingsRequest>(context);
            var current = settings.Snapshot;
            if (runtime.GetStatus().Receiving &&
                (request.TelemetryPort != current.TelemetryPort ||
                 request.ListenScope != current.ListenScope ||
                 request.DefaultGame != current.DefaultGame))
            {
                throw new ApiProblemException(
                    409,
                    "RECEIVER_ACTIVE",
                    "接收进行中，不能切换游戏或修改游戏数据端口、监听范围。",
                    "请先停止接收并确认当前场次已按未完成封存，再修改这些设置。");
            }

            try
            {
                var updated = settings.UpdateConnectionSettings(
                    request.Revision,
                    request.DefaultGame,
                    request.WebPort,
                    request.TelemetryPort,
  request.ListenScope,
  request.AutoSwitchToLive,
  request.LastReceiveEnabled,
  request.RacePlanThresholds);
                SetSettingsEtag(context, updated.Revision);
                return Results.Ok(SettingsContractMapper.ToDto(updated));
            }
            catch (SettingsConflictException exception)
            {
                SetSettingsEtag(context, exception.Current.Revision);
                throw new ApiProblemException(
                    409,
                    "SETTINGS_CONFLICT",
                    exception.Message,
                    "请刷新设置后重新提交。");
            }
            catch (SettingsValidationException exception)
            {
                throw new ApiProblemException(
                    400,
                    "SETTINGS_INVALID",
                    "设置未保存：" + ApiEndpointHelpers.ValidationNextAction(exception),
                    "请修正标记的字段后再保存。");
            }
        }).RequireCapability(Capability.ManageSettings);

        group.MapGet("/system/info", (
            DataDirectoryLayout layout,
            PitWallServerOptions options) =>
            Results.Ok(new SystemInfoDto(
                DisclaimerCatalog.AppVersion,
                DataRootBootstrapper.SupportedFormatVersion.ToString(),
                layout.Root,
                options.IsPackagedBuild)))
            .RequireCapability(Capability.ReadHostSystemInfo);

        group.MapGet("/data-directory", (DataDirectoryLayout layout, IDataClock clock) =>
            Results.Ok(DataDirectoryInspector.Inspect(layout, clock.UtcNow)))
            .RequireCapability(Capability.ReadHostSystemInfo);

        group.MapPost("/data-directory/open", (
            DataDirectoryLayout layout,
            IDataDirectoryOpener opener) =>
        {
            try
            {
                opener.Open(layout.Root);
                return Results.Ok(new OpenDataDirectoryResultDto(true, layout.Root));
            }
            catch (Exception exception) when (
                exception is InvalidOperationException or
                PlatformNotSupportedException or
                System.ComponentModel.Win32Exception or
                IOException or
                UnauthorizedAccessException)
            {
                throw new ApiProblemException(
                    503,
                    "DATA_DIRECTORY_OPEN_FAILED",
                    "无法打开数据目录：" + exception.Message,
                    "请手动复制设置页显示的数据目录路径到资源管理器；PitWall 未改动任何文件。");
            }
        }).RequireCapability(Capability.OpenDataDirectory);
    }

    private static void SetSettingsEtag(HttpContext context, long revision) =>
        context.Response.Headers.ETag = $"\"settings-{revision}\"";
}
