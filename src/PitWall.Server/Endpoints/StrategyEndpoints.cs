using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Security;
using PitWall.Server.Rates;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

public static class StrategyEndpoints
{
    public static void MapStrategyEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/strategies/generate", async (
            HttpContext context,
            GarageStore garage,
            TrackRateService rates,
            IDataClock clock) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<GenerateStrategyRequest>(context);
            return Results.Ok(StrategyMapping.ToDto(StrategyRequests.Generate(request, garage, clock.UtcNow, rates)));
        }).RequireCapability(Capability.WriteNonDestructive);

        app.MapPost("/api/v1/strategies", async (
            HttpContext context,
            GarageStore garage,
            StrategyStore strategies,
            TrackRateService rates,
            IDataClock clock) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<GenerateStrategyRequest>(context);
            var version = StrategyRequests.Generate(request, garage, clock.UtcNow, rates) with
            {
                StrategyId = string.IsNullOrWhiteSpace(request.StrategyId) ? string.Empty : request.StrategyId,
            };
            try
            {
                return Results.Ok(StrategyMapping.ToDto(strategies.Save(version, clock.UtcNow)));
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(409, "STRATEGY_SAVE_CONFLICT", exception.Message, "请重新生成策略后再保存，不覆盖已有版本。");
            }
        }).RequireCapability(Capability.WriteNonDestructive);

        app.MapGet("/api/v1/strategies", (GameTitle game, string track, StrategyStore strategies) =>
        {
            var versions = strategies.List(game, track, out var diagnostics);
            return Results.Ok(new StrategyHistoryDto(versions.Select(StrategyMapping.ToDto).ToArray(), diagnostics.Select(item => item.Message).ToArray()));
        });

        app.MapPost("/api/v1/strategies/{versionId}/copy", (
            string versionId,
            GameTitle game,
            string track,
            StrategyStore strategies,
            IDataClock clock) =>
        {
            var versions = strategies.List(game, track, out _);
            var source = versions.SingleOrDefault(item => item.Id == versionId)
                ?? throw new ApiProblemException(
                    404,
                    "STRATEGY_VERSION_NOT_FOUND",
                    "未找到要复制的策略版本。",
                    "请刷新策略库并重新选择版本。");
            try
            {
                return Results.Ok(StrategyMapping.ToDto(strategies.CopyToNewStrategy(source, clock.UtcNow)));
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(
                    409,
                    "STRATEGY_COPY_CONFLICT",
                    exception.Message,
                    "请重新尝试复制；如仍失败，请检查策略存储诊断。");
            }
        }).RequireCapability(Capability.WriteNonDestructive);

        app.MapDelete("/api/v1/strategies/{versionId}", (
            string versionId,
            GameTitle game,
            string track,
            StrategyStore strategies,
            PreparedPlanStore prepared,
            DeletionAuditLog audit,
            IDataClock clock) =>
        {
            var versions = strategies.List(game, track, out _);
            var target = versions.SingleOrDefault(item => item.Id == versionId)
                ?? throw new ApiProblemException(
                    404,
                    "STRATEGY_VERSION_NOT_FOUND",
                    "未找到要删除的策略版本。",
                    "请刷新策略库后重试。");
            var references = CollectActiveReferences(target, versions);
            var readyPlans = prepared.List(game, track, out _)
                .Where(plan => plan.StrategyVersionId == target.Id)
                .OrderByDescending(plan => plan.Revision)
                .ToArray();
            if (readyPlans.Length > 0)
            {
                references.Add(
                    $"已标就绪方案引用（修订 {readyPlans[0].Revision}，共 {readyPlans.Length} 个就绪记录，" +
                    $"最近保存于 {readyPlans[0].CreatedAt:yyyy-MM-dd HH:mm}）");
            }

            if (references.Count > 0)
            {
                throw new ApiProblemException(
                    409,
                    "STRATEGY_VERSION_REFERENCED",
                    $"策略版本 v{target.VersionNumber} 仍被引用，不能删除：{string.Join("；", references)}。",
                    "只能删除已被新版本取代的旧版本；请先保存新版本，再删除旧版本。");
            }

            try
            {
                strategies.DeleteVersion(target);
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(
                    409,
                    "STRATEGY_DELETE_CONFLICT",
                    exception.Message,
                    "请刷新策略库后重新确认要删除的旧版本。");
            }

            var now = clock.UtcNow;
            audit.Append(new DeletionAuditEntry(
                now,
                "strategy",
                game.ToString(),
                target.TrackName,
                target.StrategyId,
                target.Id,
                target.VersionNumber));
            return Results.Ok(new StrategyVersionDeletedDto(
                target.Id,
                target.StrategyId,
                target.VersionNumber,
                target.Game,
                target.TrackName,
                now,
                audit.LogPath));
        }).RequireCapability(Capability.DeleteGarageVersions);
    }

    /// <summary>
    /// A version is protected while it is the newest version of its chain (the current preparation
    /// version and the default AI-trial baseline). Later stages add readiness/live-plan references.
    /// </summary>
    private static List<string> CollectActiveReferences(
        StrategyVersion target,
        IReadOnlyList<StrategyVersion> allVersions)
    {
        var chain = allVersions
            .Where(item => item.StrategyId == target.StrategyId)
            .OrderByDescending(item => item.VersionNumber)
            .ToArray();
        var references = new List<string>();
        if (chain.Length > 0 && chain[0].Id == target.Id)
        {
            references.Add($"当前版本引用（策略链 {target.StrategyId[..Math.Min(8, target.StrategyId.Length)]}… 的最新版本 v{target.VersionNumber}，当前备战与 AI 试算基准）");
        }

        return references;
    }
}
