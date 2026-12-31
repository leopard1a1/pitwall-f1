import { useEffect, useRef, useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { ApiRequestError } from "../api/client";
import {
  useHostSettings,
  usePreparedPlan,
  usePublicAiStatus,
  useSavePreparedPlan,
  useTelemetryStatus,
} from "../api/queries";
import { usePreparationStore } from "../state/preparationStore";
import { useTrackContext } from "../state/trackContext";
import styles from "./ReadinessPanel.module.css";

interface ReadinessCheck {
  key: string;
  title: string;
  ok: boolean;
  blocking: boolean;
  detail: string;
  jumpHref?: string;
  jumpLabel?: string;
}

const raceLengthLabels = {
  FiveLaps: "5 圈",
  Percent25: "25%",
  Percent50: "50%",
  Percent100: "100%",
} as const;

function Jump({ href, children }: { href: string; children: ReactNode }) {
  return href.startsWith("#") ? (
    <a href={href} className={styles.jump}>{children}</a>
  ) : (
    <Link to={href} className={styles.jump}>{children}</Link>
  );
}

export function ReadinessPanel({ isHost, csrfToken }: { isHost: boolean; csrfToken: string }) {
  const setup = usePreparationStore((state) => state.setup);
  const strategy = usePreparationStore((state) => state.strategy);
  const telemetryQuery = useTelemetryStatus();
  const aiQuery = usePublicAiStatus();
  const settingsQuery = useHostSettings(isHost);
  const telemetry = telemetryQuery.data;
  const game = telemetry?.game ?? "F1_25";
  const trackContext = useTrackContext(game);
  const trackName = trackContext.trackName ?? "";
  const preparedQuery = usePreparedPlan(game, trackName);
  const savePrepared = useSavePreparedPlan(csrfToken, game, trackName);
  const ai = aiQuery.data;
  const [saveNotice, setSaveNotice] = useState<string | null>(null);

  const connected = telemetry?.receiving === true && telemetry.connectionState === "Connected";
  const dataDetail = connected
    ? `已连接并收到有效游戏数据（${telemetry?.game ?? "F1 25"}，端口 ${telemetry?.port ?? 20777}）。`
    : telemetryQuery.isLoading
      ? "正在读取数据连接状态…"
      : telemetry?.receiving
        ? telemetry.connectionState === "Interrupted"
          ? "已开始接收，但超过 3 秒未收到有效数据。"
          : "已开始接收，但尚未收到有效游戏数据。"
        : "尚未开始接收游戏数据。";

  const strategySamePerformanceOk =
    strategy !== null &&
    (strategy.samePerformance === "Enabled" ||
      (strategy.samePerformance === "Disabled" && strategy.performanceReady));
  const setupSamePerformanceOk = setup === null || setup.samePerformance !== "Unconfirmed";
  const samePerformanceOk = strategySamePerformanceOk && setupSamePerformanceOk;
  const samePerformanceDetail = !strategy
    ? "策略工作台输入尚未加载；请前往计划页确认同性能。"
    : strategy.samePerformance === "Unconfirmed"
      ? "策略同性能未确认；请明确选择开启（系统不会代选）。"
      : setup?.samePerformance === "Unconfirmed"
        ? "调教同性能未确认；请明确选择开启或关闭。"
        : `策略：同性能开启；调教：${setup ? (setup.samePerformance === "Enabled" ? "同性能开启" : "同性能关闭") : "尚未加载"}。`;
  const setupView = "/setup";
  const strategyView = "/plan?view=strategy";
  const samePerformanceJump = strategy?.samePerformance === "Unconfirmed" || !strategy
    ? strategyView
    : setupView;

  const setupCurrentGame = setup === null || setup.game === undefined || setup.game === game;
  const strategyCurrentGame = strategy === null || strategy.game === undefined || strategy.game === game;
  const consistent =
    setup !== null &&
    strategy !== null &&
    setupCurrentGame &&
    strategyCurrentGame &&
    setup.trackName === strategy.trackName &&
    setup.trackName === trackName &&
    setup.isWet === strategy.isWet;
  const consistencyDetail = !setup || !strategy
    ? "调教与策略工作台输入尚未同时加载。"
    : !setupCurrentGame || !strategyCurrentGame
      ? "调教或策略上下文属于其它游戏；请切换到当前游戏后重新进入工作台生成并保存。"
      : consistent
        ? `赛道与干湿一致：${strategy.trackName} · ${strategy.isWet ? "湿地" : "干地"}。`
        : `当前共享赛道：${trackName || "待选择"}；调教：${setup.trackName} · ${setup.isWet ? "湿地" : "干地"}；策略：${strategy.trackName} · ${strategy.isWet ? "湿地" : "干地"}。请统一条件后重新生成并保存。`;
  const consistencyJump = setup && (!strategy || setup.trackName !== strategy.trackName || setup.isWet !== strategy.isWet)
    ? setupView
    : strategyView;

  const performanceOk =
    setup !== null && strategy !== null && setup.performanceReady && strategy.performanceReady;
  const performanceDetail = `调教：${setup?.performanceLabel ?? "尚未加载"}；策略：${strategy?.performanceLabel ?? "尚未加载"}。`;
  const performanceJump = setup && !setup.performanceReady ? setupView : strategyView;

  const setupSavedOk = setup?.savedCurrent === true;
  const setupSavedDetail = !setup
    ? "调教工作台输入尚未加载。"
    : setup.savedCurrent
      ? `调教已保存 · 版本 ${setup.savedVersionNumber}（${setup.trackName} · ${setup.isWet ? "湿地" : "干地"}）。`
      : setup.savedVersionNumber !== null
        ? `已保存版本 ${setup.savedVersionNumber}，但当前输入已变化；需重新生成并保存。`
        : "当前调教尚未保存为版本；请先生成并保存。";

  const strategySavedOk = strategy?.savedCurrent === true;
  const strategySavedDetail = !strategy
    ? "策略工作台输入尚未加载。"
    : strategy.savedCurrent
      ? `策略已保存 · 版本 ${strategy.savedVersionNumber}（${strategy.trackName} · ${strategy.raceKind === "Sprint" ? "冲刺赛" : "正赛"} · ${raceLengthLabels[strategy.raceLength]}）。`
      : strategy.savedVersionNumber !== null
        ? `已保存版本 ${strategy.savedVersionNumber}，但当前输入已变化；需重新生成并保存。`
        : "当前策略尚未保存为版本；请先生成并保存。";

  const aiAvailable = ai?.state === "Available" && ai.mode !== "Unconnected";
  const aiDetail = aiQuery.isLoading
    ? "正在读取工程师 AI 状态…"
    : aiAvailable
      ? `可用 · ${ai?.mode === "Local" ? "本地模型" : "外部接口"}${ai?.model ? ` · ${ai.model}` : ""}。`
      : ai?.state === "Unavailable"
        ? `${ai?.message ?? "暂时不可用。"} 内置算法继续工作；AI 不阻断就绪。`
        : "未配置工程师 AI；内置算法继续工作；AI 不阻断就绪。";

  const autoSwitchOk = isHost && settingsQuery.data?.autoSwitchToLive === true;
  const autoSwitchDetail = !isHost
    ? "仅主机可读取自动切换设置；当前设备只读（非必需）。"
    : settingsQuery.isLoading
      ? "正在读取主机设置…"
      : settingsQuery.data?.autoSwitchToLive
        ? "已开启：冲刺赛或正赛开始时仅页内跳转实时视图（非必需）。"
        : settingsQuery.data
          ? "已关闭：比赛开始不会自动切换页面，可手动进入实时视图（非必需）。"
          : "无法读取主机设置（非必需）。";

  const checks: ReadinessCheck[] = [
    {
      key: "data",
      title: "游戏数据已连接",
      ok: connected,
      blocking: true,
      detail: dataDetail,
      jumpHref: "/live",
      jumpLabel: "前往实时",
    },
    {
      key: "same-performance",
      title: "同性能已确认",
      ok: samePerformanceOk,
      blocking: true,
      detail: samePerformanceDetail,
      jumpHref: samePerformanceJump,
      jumpLabel: "前往确认",
    },
    {
      key: "consistency",
      title: "调教与策略条件一致",
      ok: consistent,
      blocking: true,
      detail: consistencyDetail,
      jumpHref: consistencyJump,
      jumpLabel: "统一条件",
    },
    {
      key: "performance",
      title: "车辆性能引用有效",
      ok: performanceOk,
      blocking: true,
      detail: performanceDetail,
      jumpHref: performanceJump,
      jumpLabel: "检查性能引用",
    },
    {
      key: "setup-saved",
      title: "当前调教已保存且未过期",
      ok: setupSavedOk,
      blocking: true,
      detail: setupSavedDetail,
    jumpHref: setupView,
      jumpLabel: "前往调教",
    },
    {
      key: "strategy-saved",
      title: "当前策略已保存且未过期",
      ok: strategySavedOk,
      blocking: true,
      detail: strategySavedDetail,
    jumpHref: strategyView,
      jumpLabel: "前往策略",
    },
    {
      key: "ai",
      title: "工程师 AI（非必需）",
      ok: aiAvailable,
      blocking: false,
      detail: aiDetail,
      jumpHref: isHost ? "/data?section=ai&view=model" : undefined,
      jumpLabel: isHost ? "配置 AI" : undefined,
    },
    {
      key: "voice",
      title: "语音（非必需）",
      ok: false,
      blocking: false,
      detail: "语音能力尚未实现；不影响本地调教、策略与就绪（非必需）。",
      jumpHref: isHost ? "/data?section=ai&view=voice" : undefined,
      jumpLabel: isHost ? "查看语音设置" : undefined,
    },
    {
      key: "auto-switch",
      title: "自动切换实时视图（仅页面导航）",
      ok: autoSwitchOk,
      blocking: false,
      detail: autoSwitchDetail,
      jumpHref: isHost ? "/data?section=connection" : undefined,
      jumpLabel: isHost ? "打开连接设置" : undefined,
    },
  ];

  const blocking = checks.filter((item) => item.blocking && !item.ok);
  const ready = blocking.length === 0;
  const blockingKey = blocking.map((item) => item.key).join("|");
  const previousReady = useRef<boolean | null>(null);
  const [invalidated, setInvalidated] = useState<string[]>([]);
  const currentPlan = preparedQuery.data?.current ?? null;
  const setupVersionId = setup?.savedVersionId ?? null;
  const strategyVersionId = strategy?.savedVersionId ?? null;
  const canSaveReady =
    ready &&
    trackContext.trackName !== null &&
    setup !== null &&
    strategy !== null &&
    setupVersionId !== null &&
    strategyVersionId !== null;
  const saveError =
    savePrepared.error instanceof ApiRequestError
      ? `${savePrepared.error.message} ${savePrepared.error.nextAction}`
      : savePrepared.error
        ? "保存就绪方案未完成，请重试。"
        : null;

  useEffect(() => {
    if (previousReady.current === true && !ready) {
      setInvalidated(blocking.map((item) => item.title));
    } else if (ready) {
      setInvalidated([]);
    }

    previousReady.current = ready;
    // The blocking key captures which checks changed; titles come from the current render.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ready, blockingKey]);

  const saveReadyPlan = () => {
    if (!setup || !strategy || !setupVersionId || !strategyVersionId || !trackContext.trackName) return;
    savePrepared.reset();
    setSaveNotice(null);
    savePrepared.mutate(
      {
        game,
        trackName: trackContext.trackName,
        raceKind: strategy.raceKind,
        raceLength: strategy.raceLength,
        totalLaps: strategy.totalLaps,
        isWet: strategy.isWet,
        samePerformance: strategy.samePerformance as "Enabled" | "Disabled" | "Unconfirmed",
        performanceSeason: null,
        performanceTeam: null,
        performanceSnapshotId:
          strategy.samePerformance === "Enabled"
            ? null
            : (strategy.performanceSnapshotId ?? setup.performanceSnapshotId ?? null),
        setupVersionId,
        strategyVersionId,
        confirmed: true,
      },
      {
        onSuccess: (plan) => {
          setSaveNotice(`就绪方案已保存为修订 ${plan.revision}；PitWall 不向游戏发送任何指令。`);
        },
      },
    );
  };

  return (
    <section className={`surface ${styles.panel}`} aria-labelledby="readiness-title">
      <div className={styles.header}>
        <div>
          <p className="eyebrow">READINESS</p>
          <h2 id="readiness-title">就绪检查</h2>
          <p>
            逐项核对缺口；AI 与语音不可用不阻断。就绪只表示本地调教与策略已保存且条件一致，PitWall 不向游戏发送任何指令。
          </p>
        </div>
        <span className={`status-pill ${ready ? "status-ok" : "status-warning"}`} role="status">
          {ready ? "保存就绪" : `尚未就绪 · ${blocking.length} 项待补齐`}
        </span>
      </div>

      {invalidated.length > 0 && !ready && (
        <p className={styles.invalidated} role="alert">
          就绪已失效：{invalidated.join("、")}。请补齐后重新确认。
        </p>
      )}
      {ready && (
        <div className={styles.readyBox} role="status">
          <strong>保存就绪 · 等待游戏进入冲刺赛或正赛</strong>
          <p>PitWall 只显示本地建议，不向游戏发送任何指令。</p>
        </div>
      )}
      {canSaveReady && (
        <div className={styles.saveRow}>
          <button
            type="button"
            className="button button-primary"
            onClick={saveReadyPlan}
            disabled={savePrepared.isPending}
          >
            {savePrepared.isPending ? "正在保存就绪方案…" : "保存就绪方案"}
          </button>
          <span>将当前已保存的调教与策略版本标记为就绪方案（仅本地记录，不向游戏发送指令）。</span>
        </div>
      )}
      {currentPlan && (
        <p className={styles.persisted} role="status">
          已保存就绪方案 · 修订 {currentPlan.revision} ·{" "}
          {new Date(currentPlan.createdAt).toLocaleString("zh-CN")}（调教 v
          {currentPlan.setupVersionNumber} · 策略 v{currentPlan.strategyVersionNumber} · {currentPlan.totalLaps} 圈）
        </p>
      )}
      {saveNotice && (
        <p className={styles.persisted} role="status">
          {saveNotice}
        </p>
      )}
      {saveError && (
        <p className={styles.invalidated} role="alert">
          {saveError}
        </p>
      )}

      <ul className={styles.checks}>
        {checks.map((item) => (
          <li
            key={item.key}
            className={item.ok ? styles.ok : item.blocking ? styles.blocked : styles.info}
          >
            <span
              className={
                item.ok
                  ? "status-pill status-ok"
                  : item.blocking
                    ? "status-pill status-error"
                    : "status-pill status-neutral"
              }
            >
              {item.ok ? "已满足" : item.blocking ? "待补齐" : "提示"}
            </span>
            <div>
              <strong>{item.title}</strong>
              <p>{item.detail}</p>
            </div>
            {item.jumpHref && item.jumpLabel && (
              <Jump href={item.jumpHref}>{item.jumpLabel}</Jump>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}
