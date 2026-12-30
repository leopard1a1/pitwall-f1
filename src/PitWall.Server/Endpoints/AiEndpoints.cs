using PitWall.Ai;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Ai;
using PitWall.Server.Security;
using PitWall.Server.Telemetry;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

public static class AiEndpoints
{
    public static void MapAiEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/host/ai/status", (AiConfigService config) =>
            Results.Ok(ToDto(config.GetStatus())))
            .RequireCapability(Capability.ManageAiConfiguration);

        app.MapGet("/api/v1/ai/status", (AiConfigService config) =>
        {
            var status = config.GetStatus();
            return Results.Ok(new PublicAiStatusDto(status.Mode.ToString(), status.Model, status.State, status.Message));
        }).RequireCapability(Capability.ViewData);

        app.MapPut("/api/v1/host/ai/config", async (
            HttpContext context,
            AiConfigService config) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<UpdateAiConfigRequest>(context);
            if (!Enum.TryParse<AiModelMode>(request.Mode, ignoreCase: false, out var mode))
            {
                throw new ApiProblemException(400, "AI_MODE_INVALID", "AI 服务类型无效。", "请选择未连接、本地模型或外部兼容接口。");
            }

            try
            {
                return Results.Ok(ToDto(config.Update(
                    request.Revision,
                    mode,
                    request.BaseUrl,
                    request.Model,
                    request.TimeoutSeconds,
                    request.ApiKey,
                    request.ClearApiKey)));
            }
            catch (AiConfigConflictException exception)
            {
                throw new ApiProblemException(409, "AI_CONFIG_CONFLICT", exception.Message, "请刷新配置后重试。");
            }
            catch (SettingsValidationException exception)
            {
                throw new ApiProblemException(
                    400,
                    "AI_CONFIG_INVALID",
                    "AI 配置未保存：" + ApiEndpointHelpers.ValidationNextAction(exception),
                    "请修正字段后重试；密钥不回显。");
            }
            catch (ArgumentOutOfRangeException exception)
            {
                throw new ApiProblemException(400, "AI_CONFIG_INVALID", exception.Message, "请缩短或重新填写密钥。");
            }
            catch (AiSecretUnavailableException exception)
            {
                throw new ApiProblemException(409, "AI_SECRET_UNAVAILABLE", exception.Message, "请重新填写 AI 密钥；其他资料不受影响。");
            }
        }).RequireCapability(Capability.ManageAiConfiguration);

        app.MapPost("/api/v1/host/ai/test", async (
            AiConfigService config,
            CancellationToken cancellationToken) =>
        {
            try
            {
                await config.TestConnectionAsync(cancellationToken);
                return Results.Ok(new AiConnectionTestDto(true, "连接成功；模型返回了有效响应。"));
            }
            catch (AiServiceException exception)
            {
                return Results.Ok(new AiConnectionTestDto(false, exception.Message));
            }
            catch (AiSecretUnavailableException exception)
            {
                return Results.Ok(new AiConnectionTestDto(false, exception.Message));
            }
        }).RequireCapability(Capability.ManageAiConfiguration);

        app.MapPost("/api/v1/ai/trials", async (
            HttpContext context,
            StrategyTrialService trials,
            IDataClock clock) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<StrategyTrialRequest>(context);
            var resolved = trials.ResolveBaseline(request.BaseVersionId, request.BaseRequest);
            return Results.Ok(trials.RunTrial(resolved, request.Adjustments, clock.UtcNow));
        }).RequireCapability(Capability.ViewData);

        app.MapGet("/api/v1/host/ai/proposals", (ProposalService proposals) =>
            Results.Ok(proposals.List()))
            .RequireCapability(Capability.ViewAiRecords);

        app.MapPost("/api/v1/ai/proposals/{id}/adopt", (string id, ProposalService proposals) =>
            Results.Ok(proposals.Adopt(id)))
            .RequireCapability(Capability.WriteNonDestructive);

        app.MapPost("/api/v1/ai/proposals/{id}/ignore", (string id, ProposalService proposals) =>
            Results.Ok(proposals.Ignore(id)))
            .RequireCapability(Capability.WriteNonDestructive);

        app.MapGet("/api/v1/host/ai/conversations", (AiConversationStore conversations) =>
        {
            var list = conversations.List(out var diagnostics);
            return Results.Ok(new AiConversationListDto(list, diagnostics.Select(item => item.Message).ToArray()));
        }).RequireCapability(Capability.ViewAiRecords);

        app.MapGet("/api/v1/host/ai/conversations/{id}", (string id, AiConversationStore conversations) =>
        {
            var record = conversations.Get(id);
            if (record is null)
            {
                throw new ApiProblemException(404, "CONVERSATION_NOT_FOUND", "未找到该对话记录。", "请刷新对话列表后重试。");
            }

            return Results.Ok(record);
        }).RequireCapability(Capability.ViewAiRecords);

        app.MapPost("/api/v1/ai/chat", async (
            HttpContext context,
            EngineerAiService engineer,
            StrategyTrialService trials,
            ProposalService proposals,
            AiConversationStore conversations,
            TelemetryRuntime telemetry,
            IDataClock clock) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<AiChatRequest>(context);
            if (string.IsNullOrWhiteSpace(request.Question) || request.Question.Length > 2000)
            {
                throw new ApiProblemException(400, "QUESTION_INVALID", "问题不能为空且不能超过 2000 个字符。", "请缩短问题后重试。");
            }

            var now = clock.UtcNow;
            var conversationId = string.IsNullOrWhiteSpace(request.ConversationId)
                ? Guid.CreateVersion7().ToString("N")
                : request.ConversationId;
            if (!AiRecordIds.IsValid(conversationId))
            {
                throw new ApiProblemException(400, "CONVERSATION_ID_INVALID", "对话 ID 格式无效。", "请刷新页面后重新开始对话。");
            }

            var facts = BuildFacts(telemetry.GetStatus(), request.Page);
            AiAnswerResult answer;
            StrategyProposalDto? proposal = null;
            StrategyTrialResultDto? trial = null;

            if (request.TrialContext is { } trialContext)
            {
                var resolved = trials.ResolveBaseline(trialContext.BaseVersionId, trialContext.BaseRequest);
                facts.AddRange(BuildStrategyFacts(resolved.Stored, resolved.Input, now));
                var reply = await engineer.AskForProposalAsync(request.Question, request.Page, facts, context.RequestAborted);
                answer = new AiAnswerResult(reply.Answer, reply.EvidenceIds, reply.Model, reply.UsedFallback, reply.State, reply.GeneratedAt, reply.Error);
                if (reply.Adjustments is { } proposed && !reply.UsedFallback)
                {
                    var adjustments = new StrategyTrialAdjustmentsDto(
                        proposed.Risk,
                        proposed.LapDeltaSeconds,
                        proposed.PitLaneDeltaSeconds,
                        proposed.FuelPerLapKg,
                        proposed.DegradationSecondsPerLap,
                        proposed.DegradationLow,
                        proposed.DegradationHigh,
                        proposed.PreferencePriority,
                        proposed.ExtraLaps,
                        proposed.PitAtLap,
                        proposed.NextCompound);
                    var dynamicScenario =
                        adjustments.ExtraLaps is not null ||
                        adjustments.PitAtLap is not null ||
                        adjustments.NextCompound is not null;
                    try
                    {
                        trial = trials.RunTrial(resolved, adjustments, now);
                        if (!dynamicScenario)
                        {
                            proposal = proposals.Create(
                                resolved,
                                adjustments,
                                trial,
                                reply.Answer,
                                reply.EvidenceIds,
                                reply.Model,
                                conversationId);
                        }
                    }
                    catch (ApiProblemException exception) when (exception.Code is
                        "TRIAL_RATE_LOCKED" or "TRIAL_ADJUSTMENT_INVALID" or "TRIAL_NO_CHANGE" or "TRIAL_RANGE_INVALID")
                    {
                        trial = null;
                        proposal = proposals.Create(
                            resolved,
                            adjustments,
                            null,
                            reply.Answer,
                            reply.EvidenceIds,
                            reply.Model,
                            conversationId,
                            ProposalStatus.Rejected,
                            "试算未执行：" + exception.Message);
                    }
                }
            }
            else
            {
                answer = await engineer.AskWithFallbackAsync(request.Question, request.Page, facts, context.RequestAborted);
            }

            var turn = new AiConversationTurnDto(
                0,
                now,
                request.Question,
                request.Page,
                answer.Answer,
                answer.EvidenceIds,
                answer.Model,
                answer.UsedFallback,
                answer.State,
                answer.Error,
                proposal?.Id,
                proposal?.Status,
                trial);
            _ = conversations.AddTurn(conversationId, now, request.Question, turn);
            if (proposal is { Status: ProposalStatus.Rejected } rejected)
            {
                _ = conversations.AddDecision(
                    conversationId,
                    now,
                    rejected.Id,
                    "Rejected",
                    null,
                    null,
                    rejected.Reason);
            }

            return Results.Ok(new AiChatResponseDto(
                answer.Answer,
                answer.EvidenceIds,
                answer.Model,
                answer.UsedFallback,
                answer.State,
                answer.GeneratedAt,
                answer.Error,
                conversationId,
                proposal,
                trial));
        }).RequireCapability(Capability.ViewData);
    }

    private static List<AiFact> BuildFacts(TelemetryStatusDto status, string page)
    {
        var facts = new List<AiFact>
        {
            new(
                "telemetry.connection",
                "TelemetryRuntime",
                status.LastValidAt ?? DateTimeOffset.UtcNow,
                "游戏读数/运行状态",
                $"当前游戏数据连接为 {status.ConnectionState}，有效帧 {status.AcceptedFrames}，坏包 {status.RejectedFrames}，丢弃 {status.DroppedFrames}。"),
            new(
                "app.rule",
                "PitWall",
                DateTimeOffset.UtcNow,
                "内置规则",
                "所有数值由内置算法计算，AI 只解释给定事实，不能直接修改当前方案或操作游戏。"),
        };
        if (status.Session is { } session)
        {
            facts.Add(new AiFact(
                "session.summary",
                "TelemetryRuntime",
                status.LastValidAt ?? DateTimeOffset.UtcNow,
                "游戏读数汇总",
                $"赛道 {session.TrackName}，场次 {session.SessionType}，当前 {session.CurrentLap}/{session.TotalLaps} 圈，位置 {session.Position?.ToString() ?? "未知"}，最后圈 {session.LastLapMs?.ToString() ?? "未知"} 毫秒，最快圈 {session.BestLapMs?.ToString() ?? "未知"} 毫秒，轮胎 {session.TyreCompound?.ToString() ?? "未知"}，剩余燃油 {session.FuelKg?.ToString("0.0") ?? "未知"} kg。"));
        }

        facts.Add(new AiFact(
            "context.page",
            "UserInterface",
            DateTimeOffset.UtcNow,
            "页面上下文",
            $"用户所在页面标识：{page}。"));
        return facts;
    }

    private static IEnumerable<AiFact> BuildStrategyFacts(StrategyVersion version, StrategyInput input, DateTimeOffset now)
    {
        var primary = version.Primary;
        var backup = version.Backup;
        yield return new AiFact(
            "strategy.base",
            "StrategyStore",
            version.CreatedAt,
            "已保存策略版本",
            $"基准策略 {version.StrategyId} 版本 {version.VersionNumber}（{version.TrackName}，{version.RaceKind}，{version.TotalLaps} 圈，{(version.IsWet ? "湿地" : "干地")}）：主方案 {primary.StopCount} 次进站、起手 {primary.StartingTyre}、预计 {primary.ExpectedTimeSeconds:0.00} 秒（区间 {primary.LowTimeSeconds:0.00}–{primary.HighTimeSeconds:0.00}）；备选方案 {backup.StopCount} 次进站、起手 {backup.StartingTyre}、预计 {backup.ExpectedTimeSeconds:0.00} 秒。损耗倍率来源：{version.Degradation.Source}。风险 {version.Risk}。");
        yield return new AiFact(
            "strategy.trial.scope",
            "StrategyTrialService",
            now,
            "类型化试算范围",
            $"本次 AI 可返回静态重规划字段用于试算和待采用提案：risk 只能为 {string.Join('/', StrategyTrialText.RiskOptions)}；preferencePriority 只能为 {string.Join('/', StrategyTrialText.PriorityOptions)}；lapDeltaSeconds 在 ±{StrategyTrialText.MaxAbsLapDeltaSeconds} 秒/圈内；pitLaneDeltaSeconds 在 {StrategyTrialText.MinPitLaneDeltaSeconds}～{StrategyTrialText.MaxPitLaneDeltaSeconds} 秒/次内；fuelPerLapKg 在 {StrategyTrialText.MinFuelPerLapKg}～{StrategyTrialText.MaxFuelPerLapKg} kg/圈内；手动损耗倍率三值必须同时给出且 0～{StrategyTrialText.MaxDegradationSeconds} 秒/圈。AI 也可返回动态试算字段：extraLaps（1～{StrategyTrialText.MaxExtraLaps} 圈）、pitAtLap（指定首次进站圈，须小于基准/延长后总圈数）、nextCompound（{string.Join('/', StrategyTrialText.CompoundOptions)}，首停后配方；单独给出沿用基准主方案首停）；这些动态字段只触发内置试算，不会创建可采用提案。从当前圈继续、后续每次进站逐一指定、指定圈降雨或安全车时点等动态场景尚未支持，不能定量。");
        yield return new AiFact(
            "strategy.lock",
            "StrategyTrialService",
            now,
            "锁定状态",
            input.ManualRateLocked
                ? "手动损耗倍率已锁定，提案不得覆盖该倍率。"
                : "手动损耗倍率未锁定；如提议倍率假设，必须三值完整。");
    }

    private static AiStatusDto ToDto(AiServiceStatus status) =>
        new(
            status.Mode.ToString(),
            status.BaseUrl,
            status.Model,
            status.TimeoutSeconds,
            status.Revision,
            status.HasApiKey,
            status.State,
            status.Message);
}
