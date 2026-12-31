using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

public static class SetupEndpoints
{
    public static void MapSetupEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/setups/catalog", (GameTitle game) =>
        {
            var catalog = GameCatalog.For(game);
            return Results.Ok(new SetupCatalogDto(
                catalog.Game,
                catalog.Version,
                catalog.VerifiedByGameUi,
                catalog.VerificationNote,
                catalog.Parameters.Select(definition => new SetupCatalogParameterDto(
                    definition.Parameter.ToString(),
                    definition.Group,
                    definition.Name,
                    definition.Unit,
                    definition.Decimals,
                    definition.Minimum,
                    definition.Maximum,
                    definition.Step,
                    definition.MinimumLabel,
                    definition.MaximumLabel,
                    definition.Direction,
                    definition.Reason,
                    definition.Tradeoff,
                    definition.StepsVerified,
                    definition.StepSource)).ToArray()));
        });

        app.MapPost("/api/v1/setups/generate", async (
            HttpContext context,
            GarageStore garage,
            SetupTestRecordStore setupTests,
            IDataClock clock) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<GenerateSetupRequest>(context);
            return Results.Ok(ToDto(Generate(request, garage, setupTests, clock.UtcNow)));
        }).RequireCapability(Capability.WriteNonDestructive);

        app.MapPost("/api/v1/setups", async (
            HttpContext context,
            GarageStore garage,
            SetupStore setups,
            SetupTestRecordStore setupTests,
            IDataClock clock) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<GenerateSetupRequest>(context);
            var version = Generate(request, garage, setupTests, clock.UtcNow) with
            {
                SetupId = string.IsNullOrWhiteSpace(request.SetupId) ? string.Empty : request.SetupId,
            };
            try
            {
                return Results.Ok(ToDto(setups.Save(version, clock.UtcNow)));
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(409, "SETUP_SAVE_CONFLICT", exception.Message, "请重新生成调教版本后重试，不覆盖已有版本。");
            }
        }).RequireCapability(Capability.WriteNonDestructive);

        app.MapGet("/api/v1/setups", (GameTitle game, string track, SetupStore setups) =>
        {
            var versions = setups.List(game, track, out var diagnostics);
            return Results.Ok(new SetupHistoryDto(versions.Select(ToDto).ToArray(), diagnostics.Select(item => item.Message).ToArray()));
        });

        app.MapPost("/api/v1/setups/{versionId}/copy", (
            string versionId,
            GameTitle game,
            string track,
            SetupStore setups,
            IDataClock clock) =>
        {
            var versions = setups.List(game, track, out _);
            var source = versions.SingleOrDefault(item => item.Id == versionId)
                ?? throw new ApiProblemException(
                    404,
                    "SETUP_VERSION_NOT_FOUND",
                    "未找到要复制的调教版本。",
                    "请刷新调教库并重新选择版本。");
            try
            {
                return Results.Ok(ToDto(setups.CopyToNewSetup(source, clock.UtcNow)));
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(
                    409,
                    "SETUP_COPY_CONFLICT",
                    exception.Message,
                    "请重新尝试复制；如仍失败，请检查调教存储诊断。");
            }
        }).RequireCapability(Capability.WriteNonDestructive);

        app.MapDelete("/api/v1/setups/{versionId}", (
            string versionId,
            GameTitle game,
            string track,
            SetupStore setups,
            PreparedPlanStore prepared,
            DeletionAuditLog audit,
            IDataClock clock) =>
        {
            var versions = setups.List(game, track, out _);
            var target = versions.SingleOrDefault(item => item.Id == versionId)
                ?? throw new ApiProblemException(
                    404,
                    "SETUP_VERSION_NOT_FOUND",
                    "未找到要删除的调教版本。",
                    "请刷新调教库后重试。");
            var chain = versions
                .Where(item => item.SetupId == target.SetupId)
                .OrderByDescending(item => item.VersionNumber)
                .ToArray();
            var planReferences = prepared.List(game, track, out _)
                .Where(plan => plan.SetupVersionId == target.Id)
                .OrderByDescending(plan => plan.Revision)
                .ToArray();
            if (planReferences.Length > 0)
            {
                throw new ApiProblemException(
                    409,
                    "SETUP_VERSION_REFERENCED",
                    $"调教版本 v{target.VersionNumber} 仍被引用，不能删除：已标就绪方案引用（修订 " +
                    $"{planReferences[0].Revision}，共 {planReferences.Length} 个就绪记录，最近保存于 " +
                    $"{planReferences[0].CreatedAt:yyyy-MM-dd HH:mm}）。",
                    "请先在备战页保存新的就绪方案或重新生成调教；被就绪方案引用的旧版本不能删除。");
            }

            if (chain.Length > 0 && chain[0].Id == target.Id)
            {
                throw new ApiProblemException(
                    409,
                    "SETUP_VERSION_REFERENCED",
                    $"调教版本 v{target.VersionNumber} 仍被引用，不能删除：当前版本引用（调教链 " +
                    $"{target.SetupId[..Math.Min(8, target.SetupId.Length)]}… 的最新版本 v{target.VersionNumber}，" +
                    "当前备战与就绪默认引用）。",
                    "只能删除已被新版本取代的旧版本；请先保存新版本，再删除旧版本。");
            }

            try
            {
                setups.DeleteVersion(target);
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(
                    409,
                    "SETUP_DELETE_CONFLICT",
                    exception.Message,
                    "请刷新调教库后重新确认要删除的旧版本。");
            }

            var now = clock.UtcNow;
            audit.Append(new DeletionAuditEntry(
                now,
                "setup",
                game.ToString(),
                target.TrackName,
                target.SetupId,
                target.Id,
                target.VersionNumber));
            return Results.Ok(new SetupVersionDeletedDto(
                target.Id,
                target.SetupId,
                target.VersionNumber,
                target.Game,
                target.TrackName,
                now,
                audit.LogPath));
        }).RequireCapability(Capability.DeleteGarageVersions);
    }

    private static SetupVersion Generate(
        GenerateSetupRequest request,
        GarageStore garage,
        SetupTestRecordStore setupTests,
        DateTimeOffset now)
    {
        if (!TrackCatalog.IsCatalogTrack(request.Game, request.TrackName))
        {
            throw new ApiProblemException(
                400,
                "TRACK_NOT_IN_CATALOG",
                "该赛道不在当前游戏的赛道目录中。",
                "请刷新赛道目录并重新选择当前游戏的赛道，不会把其它游戏的赛道自动带入。");
        }

        if (request.Orientation is not ("Race" or "Qualifying"))
        {
            throw new ApiProblemException(400, "SETUP_ORIENTATION_INVALID", "调教取向只能是 Race 或 Qualifying。", "请选择排位或正赛取向。");
        }

        if (request.DriverPreference is not ("Conservative" or "Balanced" or "Aggressive"))
        {
            throw new ApiProblemException(400, "SETUP_PREFERENCE_INVALID", "驾驶偏好不是已识别选项。", "请选择保守、均衡或激进。");
        }

        if (request.FeedbackBalance is < -2 or > 2 ||
            request.FeedbackBrakingStability is < -2 or > 2 ||
            request.FeedbackTraction is < -2 or > 2)
        {
            throw new ApiProblemException(400, "SETUP_FEEDBACK_INVALID", "练习反馈必须在 -2～2 之间。", "请修正车辆感受评分。");
        }

        if (request.Objective is { } objective && !Enum.IsDefined(objective))
        {
            throw new ApiProblemException(400, "SETUP_OBJECTIVE_INVALID", "目标不是已识别选项。", "请重新选择调教目标。");
        }

        if (request.Symptoms?.Any(symptom => !Enum.IsDefined(symptom)) == true)
        {
            throw new ApiProblemException(400, "SETUP_SYMPTOM_INVALID", "症状列表包含未识别选项。", "请重新选择症状或刷新页面。");
        }

        var locks = new Dictionary<SetupParameter, decimal>();
        foreach (var (name, value) in request.LockedValues)
        {
            if (!Enum.TryParse<SetupParameter>(name, ignoreCase: true, out var parameter))
            {
                throw new ApiProblemException(400, "SETUP_PARAMETER_INVALID", $"未知的调教项目 {name}。", "请只锁定目录中的调教项目。");
            }

            locks[parameter] = value;
        }

        var currentValues = ParseCurrentValues(request.CurrentValues);
        if (currentValues is not null)
        {
            var catalog = GameCatalog.For(request.Game);
            if (currentValues.Count != catalog.Parameters.Count)
            {
                throw new ApiProblemException(
                    400,
                    "SETUP_CURRENT_INVALID",
                    "当前调教必须填写目录中的全部参数。",
                    "请填写完整当前值，或留空以仅显示推荐值。");
            }

            foreach (var definition in catalog.Parameters)
            {
                if (!currentValues.TryGetValue(definition.Parameter, out var value) ||
                    !GameSetupCatalog.IsLegal(definition, value))
                {
                    throw new ApiProblemException(
                        400,
                        "SETUP_CURRENT_INVALID",
                        $"{definition.Name} 的当前值不在目录范围或步进内。",
                        "请修正当前调教值，使其符合 F1 系列统一 21 项目录。");
                }
            }
        }

        CarPerformanceSnapshot? performance = null;
        if (!string.IsNullOrWhiteSpace(request.PerformanceSnapshotId))
        {
            if (string.IsNullOrWhiteSpace(request.PerformanceSeason) || string.IsNullOrWhiteSpace(request.PerformanceTeam))
            {
                throw new ApiProblemException(400, "PERFORMANCE_REFERENCE_REQUIRED", "引用性能快照时必须提供赛季和车队。", "请重新选择车辆性能快照。");
            }

            performance = garage.ReadPerformanceHistory(request.Game, request.PerformanceSeason, request.PerformanceTeam, out _)
                .SingleOrDefault(item => item.Id == request.PerformanceSnapshotId)
                ?? throw new ApiProblemException(404, "PERFORMANCE_NOT_FOUND", "所选车辆性能快照不存在。", "请刷新车库并重新选择。");
        }
        else if (request.SamePerformance == SamePerformanceState.Disabled)
        {
            throw new ApiProblemException(400, "PERFORMANCE_REQUIRED", "同性能关闭时必须选择车辆性能快照。", "请先录入或选择车辆性能快照。");
        }

        var samples = setupTests.List(out _)
            .Select(record => new SetupCalibrationSample(
                record.Id,
                record.Setup.SetupId,
                record.Setup.Game,
                record.Setup.TrackName,
                record.Setup.IsWet,
                record.Setup.Objective,
                record.Setup.CatalogVersion,
                record.Setup.ModelVersion,
                record.IncludeInCalibration,
                record.Simulated))
            .ToArray();
        var input = new SetupInput(
            performance,
            request.SamePerformance,
            request.IsWet,
            request.TrackName,
            request.Orientation,
            request.DriverPreference,
            new PracticeFeedback(request.FeedbackBalance, request.FeedbackBrakingStability, request.FeedbackTraction, request.FeedbackNote),
            locks,
            request.Objective,
            currentValues,
            request.Symptoms,
            samples,
            request.SetupId);
        try
        {
            return SetupEngine.Generate(request.Game, input, now);
        }
        catch (SamePerformanceUnconfirmedException exception)
        {
            throw new ApiProblemException(409, "SAME_PERFORMANCE_UNCONFIRMED", exception.Message, "请先明确选择同性能开启或关闭，系统不会代选。");
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new ApiProblemException(400, "SETUP_LOCK_INVALID", exception.Message, "请修正锁定值，使其符合目录范围与步进。");
        }
        catch (PerformanceValidationException exception)
        {
            throw new ApiProblemException(400, "PERFORMANCE_INVALID", exception.Message, "请先修正车辆性能快照后重试。");
        }
    }

    private static Dictionary<SetupParameter, decimal>? ParseCurrentValues(IReadOnlyDictionary<string, decimal>? values)
    {
        if (values is null)
        {
            return null;
        }

        var result = new Dictionary<SetupParameter, decimal>();
        foreach (var (name, value) in values)
        {
            if (!Enum.TryParse<SetupParameter>(name, ignoreCase: true, out var parameter))
            {
                throw new ApiProblemException(
                    400,
                    "SETUP_CURRENT_INVALID",
                    $"当前调教包含未知项目 {name}。",
                    "请只填写当前游戏目录中的调教项目。");
            }

            result[parameter] = value;
        }

        return result;
    }

    internal static SetupVersionDto ToDto(SetupVersion version) =>
        new(
            version.Id,
            version.SetupId,
            version.VersionNumber,
            version.ParentVersionId,
            version.Game,
            version.TrackName,
            version.CreatedAt,
            version.Orientation,
            version.IsWet,
            version.SamePerformance,
            version.PerformanceSnapshotId,
            version.CatalogVersion,
            version.InputFingerprint,
            version.Suggestions.Select(item => new SetupSuggestionDto(
                item.Parameter.ToString(),
                item.Name,
                item.Value,
                item.Low,
                item.High,
                item.Confidence,
                item.Locked,
                item.WouldHaveBeen,
                item.Reason,
                item.Tradeoff,
                item.Source)).ToArray(),
            version.TradeoffSummary,
            version.ConfidenceNote,
            version.Disclaimer,
            version.MissingBasis,
            version.Analysis);
}
