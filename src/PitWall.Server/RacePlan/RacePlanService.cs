using System.Globalization;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Security;
using PitWall.Server.Telemetry;
using PitWall.Storage;
using PitWall.Telemetry;

namespace PitWall.Server.RacePlan;

/// <summary>
/// Resolves the ready plan for the active session, evaluates the live recommendation and appends a
/// race-plan version only when the plan semantics materially change. All operations are serialized
/// because the live broadcaster and HTTP requests share one service instance.
/// </summary>
public sealed class RacePlanService(
    RacePlanStore plans,
    PreparedPlanStore preparedPlans,
    StrategyStore strategies,
    TelemetryRuntime telemetry,
    SettingsService settings,
    IDataClock clock)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _lastEvaluated = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _autoGate = new(StringComparer.Ordinal);

    public RacePlanStateDto GetState()
    {
        lock (_gate)
        {
            var now = clock.UtcNow;
            return StateFromContext(Resolve(telemetry.GetStatus()), false, now);
        }
    }

    public RacePlanStateDto EvaluateManual()
    {
        lock (_gate)
        {
            var now = clock.UtcNow;
            var context = Resolve(telemetry.GetStatus());
            if (!context.Ready || context.Session?.SessionId is null)
            {
                return StateFromContext(context, false, now);
            }

            return EvaluateCore(context, "Manual", now);
        }
    }

    /// <summary>Called from the live broadcaster. Never throws into the broadcast loop.</summary>
    public void Observe(TelemetryStatusDto status, DateTimeOffset now)
    {
        try
        {
            lock (_gate)
            {
                var context = Resolve(status);
                if (!context.Ready || context.Session?.SessionId is null)
                {
                    return;
                }

                _ = EvaluateCore(context, "Auto", now);
            }
        }
        catch (Exception)
        {
            // Keep previously committed plan versions; the next tick retries. A failure here must
            // never interrupt raw telemetry broadcast or reminder evaluation.
        }
    }

    public RacePlanStateDto SetLocks(IReadOnlyList<string> lockedFields)
    {
        lock (_gate)
        {
            var now = clock.UtcNow;
            var context = Resolve(telemetry.GetStatus());
            if (!context.Ready || context.Session?.SessionId is null)
            {
                throw new ApiProblemException(
                    409,
                    "RACE_PLAN_NOT_READY",
                    context.NotReadyReason ?? "实时计划尚未就绪，不能修改锁定。",
                    "请先确保比赛数据已连接且已保存就绪方案，并等待实时计划生成。");
            }

            var distinct = (lockedFields ?? []).Distinct(StringComparer.Ordinal).ToArray();
            if (distinct.Any(field => !RacePlanEngine.SupportedLocks.Contains(field, StringComparer.Ordinal)))
            {
                throw new ApiProblemException(
                    400,
                    "RACE_PLAN_LOCK_INVALID",
                    "只支持锁定进站窗口（pitWindow）。",
                    "请使用支持的决策字段，未知字段不会被保存。");
            }

            var sessionId = context.Session.SessionId!;
            var history = plans.List(sessionId, out _);
            var current = history.OrderByDescending(item => item.VersionNumber).FirstOrDefault()
                ?? throw new ApiProblemException(
                    409,
                    "RACE_PLAN_NOT_INITIALIZED",
                    "实时计划尚未生成版本，无法设置锁定。",
                    "请先点击“重新评估”或等待自动评估生成当前计划。");
            if (current.LockedFields.OrderBy(field => field, StringComparer.Ordinal)
                .SequenceEqual(distinct.OrderBy(field => field, StringComparer.Ordinal)))
            {
                return StateFromContext(context, false, now);
            }

            var added = distinct.Except(current.LockedFields, StringComparer.Ordinal).ToArray();
            var removed = current.LockedFields.Except(distinct, StringComparer.Ordinal).ToArray();
            if (added.Contains(RacePlanEngine.PitWindowLock, StringComparer.Ordinal) && current.WindowStart is null)
            {
                throw new ApiProblemException(
                    409,
                    "RACE_PLAN_LOCK_UNAVAILABLE",
                    "当前计划没有可供锁定的进站窗口（例如尚未收到圈数或当前为最后一段）。",
                    "请在出现计划进站窗口后再锁定，或保持未锁定。");
            }

            var parts = new List<string>();
            if (added.Length > 0)
            {
                parts.Add("锁定 " + string.Join("、", added.Select(LockLabel)));
            }

            if (removed.Length > 0)
            {
                parts.Add("解除锁定 " + string.Join("、", removed.Select(LockLabel)));
            }

            plans.Save(current with
            {
                Id = Guid.CreateVersion7().ToString("N"),
                VersionNumber = 0,
                ParentVersionId = current.Id,
                LockedFields = distinct,
                Trigger = added.Length > 0 ? "lock" : "unlock",
                Source = "Manual",
                Reason = current.Reason + " 手动" + string.Join("，", parts) + "；锁定不会被自动重评或恢复旧版破坏。",
                CreatedAt = now,
            }, now);
            _lastEvaluated[sessionId] = now;
            RefreshAutoGate(context);
            return StateFromContext(context, true, now);
        }
    }

    public RacePlanStateDto Restore(string versionId)
    {
        lock (_gate)
        {
            var now = clock.UtcNow;
            var context = Resolve(telemetry.GetStatus());
            if (!context.Ready || context.Session?.SessionId is null)
            {
                throw new ApiProblemException(
                    409,
                    "RACE_PLAN_NOT_READY",
                    context.NotReadyReason ?? "实时计划尚未就绪，不能恢复旧版。",
                    "请先确保比赛数据已连接且已保存就绪方案。");
            }

            var sessionId = context.Session.SessionId!;
            var history = plans.List(sessionId, out _);
            var current = history.OrderByDescending(item => item.VersionNumber).FirstOrDefault()
                ?? throw new ApiProblemException(
                    409,
                    "RACE_PLAN_NOT_INITIALIZED",
                    "实时计划尚未生成版本，没有可恢复的历史。",
                    "请先点击“重新评估”或等待自动评估生成当前计划。");
            var target = history.SingleOrDefault(item => item.Id == versionId)
                ?? throw new ApiProblemException(
                    404,
                    "RACE_PLAN_VERSION_NOT_FOUND",
                    "未找到要恢复的实时计划版本。",
                    "请刷新实时计划历史后重试。");
            if (target.Id == current.Id)
            {
                return StateFromContext(context, false, now);
            }

            var locks = current.LockedFields;
            if (locks.Contains(RacePlanEngine.PitWindowLock, StringComparer.Ordinal) &&
                (target.WindowStart != current.WindowStart ||
                 target.WindowEnd != current.WindowEnd ||
                 target.PlannedPitLap != current.PlannedPitLap))
            {
                throw new ApiProblemException(
                    409,
                    "RACE_PLAN_LOCK_CONFLICT",
                    "恢复旧版会改变已锁定的进站窗口；锁未被破坏，恢复未执行。",
                    "请先明确解除进站窗口锁定，再恢复旧版。");
            }

            plans.Save(target with
            {
                Id = Guid.CreateVersion7().ToString("N"),
                VersionNumber = 0,
                ParentVersionId = current.Id,
                LockedFields = locks,
                Source = "Restore",
                Trigger = "restore",
                Reason = $"恢复旧版 v{target.VersionNumber}；以旧内容生成新的当前版本，保留中间历史。旧版原因：{target.Reason}",
                CreatedAt = now,
            }, now);
            _lastEvaluated[sessionId] = now;
            RefreshAutoGate(context);
            return StateFromContext(context, true, now);
        }
    }

    private RacePlanStateDto EvaluateCore(PlanContext context, string source, DateTimeOffset now)
    {
        var session = context.Session!;
        var sessionId = session.SessionId!;
        var prepared = context.Prepared!;
        var baseStrategy = context.BaseStrategy!;
        var current = plans.List(sessionId, out _).OrderByDescending(item => item.VersionNumber).FirstOrDefault();
        var locks = current?.LockedFields ?? [];
        var previous = current is null ? null : ToRecommendation(current);
        var thresholds = settings.Snapshot.RacePlanThresholds;
        var recommendation = RacePlanEngine.Evaluate(
            baseStrategy,
            ToInput(session),
            locks,
            previous,
            thresholds);
        var gateKey = AutoKey(recommendation, prepared, baseStrategy, locks, thresholds);
        if (source == "Auto" &&
            current is not null &&
            _autoGate.TryGetValue(sessionId, out var gate) &&
            string.Equals(gate, gateKey, StringComparison.Ordinal))
        {
            _lastEvaluated[sessionId] = now;
            return StateFromContext(context, false, now);
        }

        _autoGate[sessionId] = gateKey;
        if (current is not null && SameSignature(current, recommendation, prepared, baseStrategy, locks, thresholds))
        {
            _lastEvaluated[sessionId] = now;
            return StateFromContext(context, false, now);
        }

        var trigger = source == "Manual"
            ? "manual"
            : current is not null && ThresholdsChanged(current, thresholds)
                ? "thresholds"
                : recommendation.Triggers.FirstOrDefault() ?? "initial";
        var version = new RacePlanVersionDto(
            Guid.CreateVersion7().ToString("N"),
            0,
            current?.Id,
            sessionId,
            prepared.Game,
            prepared.TrackName,
            prepared.Id,
            prepared.Revision,
            baseStrategy.Id,
            baseStrategy.StrategyId,
            baseStrategy.VersionNumber,
            recommendation.Status,
            recommendation.Headline,
            recommendation.Action,
            recommendation.Reason,
            recommendation.PlannedPitLap,
            recommendation.WindowStart,
            recommendation.WindowEnd,
            recommendation.TyreCompound,
            recommendation.CurrentLap,
            recommendation.TotalLaps,
            recommendation.ExpectedTyreAge,
            session.TyreCompound,
            session.TyreAgeLaps,
            session.FuelKg,
            session.Weather,
            session.SafetyCarStatus,
            recommendation.Advisories,
            recommendation.BlockedChanges,
            locks,
            trigger,
            source,
            now,
            RacePlanEngine.FixedDisclaimer,
            thresholds,
            GameSemanticsCatalog.For(prepared.Game)
                .DescribeActualTyre(session.TyreCompound ?? 0, 0));
        plans.Save(version, now);
        _lastEvaluated[sessionId] = now;
        return StateFromContext(context, true, now);
    }

    private PlanContext Resolve(TelemetryStatusDto status)
    {
        var notes = new List<string>();
        if (status.Simulated)
        {
            notes.Add("数据来源为模拟/测试源；实时计划仅用于开发验证，不代表真实比赛。");
        }

        var session = status.Session;
        var sessionId = session?.SessionId;
        if (!status.Receiving ||
            status.ConnectionState != TelemetryConnectionState.Connected ||
            session is null ||
            !session.HasActiveSession ||
            session.Complete ||
            string.IsNullOrWhiteSpace(sessionId))
        {
            var reason = !status.Receiving
                ? "尚未开始接收游戏数据；实时计划等待有效数据。"
                : status.ConnectionState != TelemetryConnectionState.Connected
                    ? "游戏数据尚未连接或已中断；实时计划暂停评估（原始实时数据继续显示）。"
                    : session is null
                        ? "尚未收到游戏场次信息；实时计划等待数据。"
                        : session.Complete
                            ? "本场已结束；实时计划不再评估，历史计划仍可查看。"
                            : "当前没有进行中的冲刺赛/正赛；实时计划等待比赛开始。";
            return new PlanContext(status, sessionId, false, reason, notes, null, null);
        }

        var preparedState = preparedPlans.Get(status.Game, session.TrackName);
        if (preparedState.Diagnostics.Count > 0)
        {
            notes.Add("存在损坏的就绪方案修订，已隔离且不影响其他修订。");
        }

        var prepared = preparedState.Current;
        if (prepared is null)
        {
            return new PlanContext(
                status,
                sessionId,
                false,
                "尚未保存就绪方案；请到备战页完成就绪检查并保存就绪方案。",
                notes,
                null,
                null);
        }

        var strategyVersions = strategies.List(status.Game, session.TrackName, out var strategyDiagnostics);
        if (strategyDiagnostics.Count > 0)
        {
            notes.Add("策略存储中存在损坏版本，已隔离且不影响其他版本。");
        }

        var baseStrategy = strategyVersions.SingleOrDefault(item => item.Id == prepared.StrategyVersionId);
        if (baseStrategy is null)
        {
            return new PlanContext(
                status,
                sessionId,
                false,
                "就绪方案引用的策略版本不存在或已损坏；请重新在备战页保存就绪方案。",
                notes,
                prepared,
                null);
        }

        var latestVersion = strategyVersions
            .Where(item => item.StrategyId == baseStrategy.StrategyId)
            .Max(item => item.VersionNumber);
        if (latestVersion != baseStrategy.VersionNumber)
        {
            notes.Add(
                $"基于旧/过期条件：就绪方案引用的策略版本 v{baseStrategy.VersionNumber} 已不是车库最新版本（最新 v{latestVersion}）；" +
                "当前计划仍基于该版本显示，未自动重算或覆盖。");
        }

        return new PlanContext(status, sessionId, true, null, notes, prepared, baseStrategy);
    }

    private RacePlanStateDto StateFromContext(PlanContext context, bool createdNewVersion, DateTimeOffset now)
    {
        var notes = new List<string>(context.Notes);
        var sessionId = context.SessionId;
        IReadOnlyList<RacePlanVersionDto> history = [];
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            try
            {
                history = plans.List(sessionId, out var diagnostics);
                if (diagnostics.Count > 0)
                {
                    notes.Add("实时计划历史中有损坏版本，已隔离且未覆盖原文件。");
                }
            }
            catch (Exception)
            {
                notes.Add("读取实时计划历史失败，请检查数据目录。");
            }
        }

        var ordered = history.OrderByDescending(item => item.VersionNumber).ToArray();
        var current = ordered.FirstOrDefault();
        DateTimeOffset? lastEvaluated = null;
        if (!string.IsNullOrWhiteSpace(sessionId) && _lastEvaluated.TryGetValue(sessionId, out var stored))
        {
            lastEvaluated = stored;
        }

        lastEvaluated ??= current?.CreatedAt;
        return new RacePlanStateDto(
            sessionId,
            context.Ready,
            context.NotReadyReason,
            current,
            ordered,
            RacePlanEngine.SupportedLocks,
            lastEvaluated,
            createdNewVersion,
            notes);
    }

    private static RacePlanInput ToInput(TelemetrySessionDto session) =>
        new(
            session.CurrentLap,
            session.TotalLaps,
            session.TyreCompound,
            session.TyreAgeLaps,
            session.FuelKg,
            session.Weather,
            session.SafetyCarStatus,
            session.SessionType,
            session.OpponentPitEntries,
            session.PlayerPitEntries,
            session.Retirements,
            session.RecentValidLapTimesMs,
            session.RecentFuelSamplesKgPerLap);

    /// <summary>
    /// Automatic observation only appends when the live trigger/plan key differs from the key that was
    /// current at the last evaluation or manual action. This prevents a restored/manual plan from being
    /// immediately overwritten by the same unchanged telemetry condition, while still re-evaluating on
    /// a new trigger (lap/stint change, window opening, tyre-age step, conditions, safety car).
    /// </summary>
    private void RefreshAutoGate(PlanContext context)
    {
        if (!context.Ready ||
            context.Session?.SessionId is null ||
            context.Prepared is null ||
            context.BaseStrategy is null)
        {
            return;
        }

        var sessionId = context.Session.SessionId!;
        var current = plans.List(sessionId, out _).OrderByDescending(item => item.VersionNumber).FirstOrDefault();
        if (current is null)
        {
            return;
        }

        var recommendation = RacePlanEngine.Evaluate(
            context.BaseStrategy,
            ToInput(context.Session!),
            current.LockedFields,
            ToRecommendation(current),
            settings.Snapshot.RacePlanThresholds);
        _autoGate[sessionId] = AutoKey(
            recommendation,
            context.Prepared,
            context.BaseStrategy,
            current.LockedFields,
            settings.Snapshot.RacePlanThresholds);
    }

    private static string AutoKey(
        RacePlanRecommendation recommendation,
        PreparedPlanDto prepared,
        StrategyVersion strategy,
        IReadOnlyList<string> locks,
        RacePlanThresholds thresholds) =>
        string.Join('\u001f',
            prepared.Id,
            prepared.Revision,
            strategy.Id,
            ThresholdKey(thresholds),
            recommendation.CurrentLap,
            recommendation.Status,
            string.Join("|", recommendation.Triggers),
            recommendation.PlannedPitLap?.ToString() ?? "-",
            recommendation.WindowStart?.ToString() ?? "-",
            recommendation.WindowEnd?.ToString() ?? "-",
            string.Join("|", recommendation.Advisories),
            string.Join("|", recommendation.BlockedChanges),
            string.Join("|", locks.OrderBy(item => item, StringComparer.Ordinal)));

    private static RacePlanRecommendation ToRecommendation(RacePlanVersionDto version) =>
        new(
            version.Status,
            version.Headline,
            version.Action,
            version.Reason,
            version.PlannedPitLap,
            version.WindowStart,
            version.WindowEnd,
            version.TyreCompound,
            version.CurrentLap,
            version.TotalLaps,
            version.ExpectedTyreAge,
            version.Advisories,
            version.BlockedChanges,
            []);

    private static bool SameSignature(
        RacePlanVersionDto current,
        RacePlanRecommendation recommendation,
        PreparedPlanDto prepared,
        StrategyVersion strategy,
        IReadOnlyList<string> locks,
        RacePlanThresholds thresholds) =>
        string.Equals(
            Signature(current),
            Signature(recommendation, prepared, strategy, locks, thresholds),
            StringComparison.Ordinal);

    private static string Signature(RacePlanVersionDto version) =>
        string.Join('\u001f',
            version.BasePreparedPlanId,
            version.BasePreparedPlanRevision,
            version.BaseStrategyVersionId,
            ThresholdKey(version.Thresholds ?? RacePlanThresholds.Default),
            version.CurrentLap,
            version.Status,
            version.Headline,
            version.Action,
            version.PlannedPitLap?.ToString() ?? "-",
            version.WindowStart?.ToString() ?? "-",
            version.WindowEnd?.ToString() ?? "-",
            string.Join("|", version.Advisories),
            string.Join("|", version.BlockedChanges),
            string.Join("|", version.LockedFields));

    private static string Signature(
        RacePlanRecommendation recommendation,
        PreparedPlanDto prepared,
        StrategyVersion strategy,
        IReadOnlyList<string> locks,
        RacePlanThresholds thresholds) =>
        string.Join('\u001f',
            prepared.Id,
            prepared.Revision,
            strategy.Id,
            ThresholdKey(thresholds),
            recommendation.CurrentLap,
            recommendation.Status,
            recommendation.Headline,
            recommendation.Action,
            recommendation.PlannedPitLap?.ToString() ?? "-",
            recommendation.WindowStart?.ToString() ?? "-",
            recommendation.WindowEnd?.ToString() ?? "-",
            string.Join("|", recommendation.Advisories),
            string.Join("|", recommendation.BlockedChanges),
            string.Join("|", locks.OrderBy(item => item, StringComparer.Ordinal)));

    private static bool ThresholdsChanged(RacePlanVersionDto current, RacePlanThresholds thresholds) =>
        !Equals(current.Thresholds ?? RacePlanThresholds.Default, thresholds);

    private static string ThresholdKey(RacePlanThresholds thresholds) =>
        string.Join(
            '|',
            thresholds.TyreAgeTolerance,
            thresholds.PitWindowMargin,
            thresholds.FuelReserveMarginKg.ToString("0.######", CultureInfo.InvariantCulture),
            thresholds.PaceDeviationMinSamples,
            thresholds.PaceDeviationToleranceSeconds.ToString("0.######", CultureInfo.InvariantCulture),
            thresholds.FuelMinSamples,
            thresholds.FuelSampleWindow,
            thresholds.FuelSampleMaxKgPerLap.ToString("0.######", CultureInfo.InvariantCulture));

    private static string LockLabel(string field) => field switch
    {
        RacePlanEngine.PitWindowLock => "进站窗口",
        _ => field,
    };

    private sealed record PlanContext(
        TelemetryStatusDto Status,
        string? SessionId,
        bool Ready,
        string? NotReadyReason,
        List<string> Notes,
        PreparedPlanDto? Prepared,
        StrategyVersion? BaseStrategy)
    {
        public TelemetrySessionDto? Session => Status.Session;
    }
}
