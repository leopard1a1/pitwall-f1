import { useEffect, useRef, useState, type FormEvent } from "react";
import { Link, useLocation } from "react-router-dom";
import { ApiRequestError } from "../api/client";
import type {
  GenerateStrategyRequest,
  StrategyProposalDto,
  StrategyTrialAdjustmentsDto,
  StrategyTrialResultDto,
} from "../api/contracts";
import {
  useAdoptProposal,
  useAskEngineer,
  useIgnoreProposal,
  usePublicAiStatus,
  useRunTrial,
} from "../api/queries";
import { useUiStore } from "../state/uiStore";
import { Icon } from "./Icon";
import styles from "./EngineerPanel.module.css";

interface ChatMessage {
  role: "user" | "assistant";
  text: string;
  source?: "ai" | "builtin-trial";
  evidenceIds?: string[];
  usedFallback?: boolean;
  error?: string | null;
  proposal?: StrategyProposalDto | null;
  trial?: StrategyTrialResultDto | null;
}

function newConversationId(): string {
  const random =
    globalThis.crypto?.randomUUID?.() ??
    `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
  return `conv-${random}`.replace(/[^a-zA-Z0-9_-]/g, "").slice(0, 64);
}

function pageLabel(pathname: string): string {
  switch (pathname) {
    case "/":
      return "总览";
    case "/setup":
      return "调教";
    case "/tracks":
      return "赛道";
    case "/plan":
      return "计划";
    case "/live":
      return "实时";
    case "/data":
      return "数据";
    case "/help":
      return "声明与帮助";
    default:
      return "工程师面板";
  }
}

function messageOf(error: unknown): string | null {
  if (error instanceof ApiRequestError) return `${error.message} ${error.nextAction}`;
  return error ? "操作未完成，请重试。" : null;
}

function optionalNumber(value: string): number | null {
  const trimmed = value.trim();
  if (!trimmed) return null;
  const parsed = Number(trimmed);
  return Number.isFinite(parsed) ? parsed : null;
}

function signedSeconds(value: number): string {
  const sign = value > 0 ? "+" : value < 0 ? "−" : "";
  return `${sign}${Math.abs(value).toFixed(2)} 秒`;
}

function riskLabel(value: string): string {
  return value === "Conservative" ? "保守" : value === "Aggressive" ? "激进" : "均衡";
}

function priorityLabel(value: string): string {
  return value === "Tyres" ? "保胎" : value === "Fuel" ? "省油" : "均衡";
}

function compoundLabel(value: string): string {
  switch (value) {
    case "Soft":
      return "软胎";
    case "Medium":
      return "中性胎";
    case "Hard":
      return "硬胎";
    case "Intermediate":
      return "半雨胎";
    case "Wet":
      return "全雨胎";
    default:
      return value;
  }
}

function adjustmentLabels(adjustments: StrategyTrialAdjustmentsDto): string[] {
  const labels: string[] = [];
  if (adjustments.risk) labels.push(`风险：${riskLabel(adjustments.risk)}`);
  if (adjustments.preferencePriority) labels.push(`首要目标：${priorityLabel(adjustments.preferencePriority)}`);
  if (adjustments.lapDeltaSeconds !== null) labels.push(`基准圈速 ${signedSeconds(adjustments.lapDeltaSeconds)} / 圈`);
  if (adjustments.pitLaneDeltaSeconds !== null) labels.push(`进站损失 ${signedSeconds(adjustments.pitLaneDeltaSeconds)} / 次`);
  if (adjustments.fuelPerLapKg !== null) labels.push(`每圈油耗 ${adjustments.fuelPerLapKg.toFixed(2)} kg`);
  if (adjustments.degradationSecondsPerLap !== null) {
    labels.push(
      `手动损耗倍率 ${adjustments.degradationSecondsPerLap.toFixed(3)}（${adjustments.degradationLow?.toFixed(3)}–${adjustments.degradationHigh?.toFixed(3)}）秒/圈`,
    );
  }
  if (adjustments.extraLaps != null) {
    labels.push(`再跑 ${adjustments.extraLaps} 圈（比赛总圈数 +${adjustments.extraLaps}）`);
  }
  if (adjustments.pitAtLap != null) {
    labels.push(`指定首次进站：第 ${adjustments.pitAtLap} 圈`);
  }
  if (adjustments.nextCompound) {
    labels.push(`首停后配方：${compoundLabel(adjustments.nextCompound)}`);
  }

  return labels;
}

function emptyTrialAdjustments(): StrategyTrialAdjustmentsDto {
  return {
    risk: null,
    lapDeltaSeconds: null,
    pitLaneDeltaSeconds: null,
    fuelPerLapKg: null,
    degradationSecondsPerLap: null,
    degradationLow: null,
    degradationHigh: null,
    preferencePriority: null,
  };
}

function proposalStatusLabel(status: StrategyProposalDto["status"]): string {
  switch (status) {
    case "Pending":
      return "待采用";
    case "Adopted":
      return "已采用";
    case "Ignored":
      return "已忽略";
    case "Expired":
      return "已过期";
    case "Rejected":
      return "已拒绝";
  }
}

function applyAdjustmentsToRequest(
  request: GenerateStrategyRequest,
  adjustments: StrategyTrialAdjustmentsDto,
): GenerateStrategyRequest {
  return {
    ...request,
    risk: adjustments.risk ?? request.risk,
    preferencePriority: adjustments.preferencePriority ?? request.preferencePriority,
    baseLapSeconds: request.baseLapSeconds + (adjustments.lapDeltaSeconds ?? 0),
    pitLaneLossSeconds: request.pitLaneLossSeconds + (adjustments.pitLaneDeltaSeconds ?? 0),
    fuelPerLapKg: adjustments.fuelPerLapKg ?? request.fuelPerLapKg,
    manualRateSeconds: adjustments.degradationSecondsPerLap ?? request.manualRateSeconds,
    manualRateLow:
      adjustments.degradationSecondsPerLap !== null ? adjustments.degradationLow : request.manualRateLow,
    manualRateHigh:
      adjustments.degradationSecondsPerLap !== null ? adjustments.degradationHigh : request.manualRateHigh,
    manualRateLocked:
      adjustments.degradationSecondsPerLap !== null ? false : request.manualRateLocked,
    totalLaps: request.totalLaps + (adjustments.extraLaps ?? 0),
  };
}

function TrialSummary({ trial }: { trial: StrategyTrialResultDto }) {
  return (
    <div className={styles.trialCard} role="group" aria-label="试算结果">
      <div className={styles.trialHeader}>
        <strong>试算（当前方案未变）</strong>
        <span className="status-pill status-info">基准 v{trial.baseVersionNumber}</span>
      </div>
      <p>{trial.appliedChanges.join("；")}</p>
      <div className={styles.trialNumbers}>
        <span>
          主方案 {trial.basePrimary.expectedTimeSeconds.toFixed(2)} → {trial.trialPrimary.expectedTimeSeconds.toFixed(2)} 秒
          （{signedSeconds(trial.primaryDeltaSeconds)}）
        </span>
        <span>
          备选方案 {trial.baseBackup.expectedTimeSeconds.toFixed(2)} → {trial.trialBackup.expectedTimeSeconds.toFixed(2)} 秒
          （{signedSeconds(trial.backupDeltaSeconds)}）
        </span>
      </div>
      <p className={styles.trialMeta}>
        {trial.stopsChanged ? "停站次数发生变化" : "停站次数未变"} ·{" "}
        {trial.startingTyreChanged ? "起手胎变化" : "起手胎未变"} · 倍率来源：{trial.degradationSource}
      </p>
      {trial.locksApplied.map((item) => <small key={item}>{item}</small>)}
      <small>{trial.notice}</small>
      {trial.limitations.map((item, index) => <small key={`${index}-${item}`}>{item}</small>)}
      <small>{trial.disclaimer}</small>
    </div>
  );
}

function ProposalCard({
  proposal,
  busy,
  onAdopt,
  onIgnore,
}: {
  proposal: StrategyProposalDto;
  busy: boolean;
  onAdopt: (proposal: StrategyProposalDto) => void;
  onIgnore: (proposal: StrategyProposalDto) => void;
}) {
  const labels = adjustmentLabels(proposal.adjustments);
  return (
    <div className={styles.proposalCard} role="group" aria-label="AI 提案">
      <div className={styles.proposalHeader}>
        <strong>AI 提案 · {proposalStatusLabel(proposal.status)}</strong>
        <span className="status-pill status-neutral">基准 v{proposal.baseVersionNumber}</span>
      </div>
      <p>建议的试算假设（数值由内置算法计算，采用前由服务端重新校验）：</p>
      <ul>
        {labels.map((label) => <li key={label}>{label}</li>)}
      </ul>
      {proposal.status === "Pending" && (
        <div className={styles.proposalActions}>
          <button
            type="button"
            className="button button-primary"
            disabled={busy}
            onClick={() => onAdopt(proposal)}
          >
            {busy ? "正在采用…" : "采用并生成新版本"}
          </button>
          <button
            type="button"
            className="button button-secondary"
            disabled={busy}
            onClick={() => onIgnore(proposal)}
          >
            忽略提案
          </button>
        </div>
      )}
      {proposal.status === "Adopted" && (
        <p className={styles.proposalReason}>已采用：生成策略版本 {proposal.adoptedVersionNumber}。</p>
      )}
      {proposal.status !== "Pending" && proposal.status !== "Adopted" && proposal.reason && (
        <p className={styles.proposalReason}>{proposal.reason}</p>
      )}
      <small>忽略或过期不会改变当前方案；采用会新增策略版本并保留父版本。</small>
    </div>
  );
}

export function EngineerPanel({ csrfToken, isHost = false }: { csrfToken: string; isHost?: boolean }) {
  const location = useLocation();
  const collapsed = useUiStore((state) => state.engineerCollapsed);
  const toggleCollapsed = useUiStore((state) => state.toggleEngineerCollapsed);
  const trialBase = useUiStore((state) => state.trialBase);
  const setTrialBase = useUiStore((state) => state.setTrialBase);
  const aiStatus = usePublicAiStatus();
  const ask = useAskEngineer(csrfToken);
  const adopt = useAdoptProposal(csrfToken);
  const ignore = useIgnoreProposal(csrfToken);
  const runTrial = useRunTrial(csrfToken);
  const [conversationId, setConversationId] = useState(newConversationId);
  const [question, setQuestion] = useState("");
  const [messages, setMessages] = useState<ChatMessage[]>([]);
  const [actionError, setActionError] = useState<string | null>(null);
  const [trialFormOpen, setTrialFormOpen] = useState(false);
  const [offlineTrial, setOfflineTrial] = useState<StrategyTrialResultDto | null>(null);
  const panelRef = useRef<HTMLElement | null>(null);
  const openerRef = useRef<HTMLElement | null>(null);
  const [trialRisk, setTrialRisk] = useState<"" | "Conservative" | "Balanced" | "Aggressive">("");
  const [trialPriority, setTrialPriority] = useState<"" | "Tyres" | "Fuel" | "Balanced">("");
  const [trialLapDelta, setTrialLapDelta] = useState("");
  const [trialPitDelta, setTrialPitDelta] = useState("");
  const [trialFuel, setTrialFuel] = useState("");
  const [trialRate, setTrialRate] = useState("");
  const [trialRateLow, setTrialRateLow] = useState("");
  const [trialRateHigh, setTrialRateHigh] = useState("");
  const [trialExtraLaps, setTrialExtraLaps] = useState("");
  const [trialPitAtLap, setTrialPitAtLap] = useState("");
  const [trialNextCompound, setTrialNextCompound] = useState<
    "" | "Soft" | "Medium" | "Hard" | "Intermediate" | "Wet"
  >("");
  const status = aiStatus.data;
  const available = status?.state === "Available" && status.mode !== "Unconnected";
  const stateText = status?.state === "Unavailable"
    ? "暂时不可用"
    : available
      ? status?.mode === "Local" ? "本地模型" : "外部接口"
      : "未连接 AI";
  const modelLabel = available ? `${stateText} · ${status?.model ?? "未知模型"}` : stateText;
  const errorMessage = messageOf(ask.error) ?? messageOf(runTrial.error);
  const busy = adopt.isPending || ignore.isPending;

  const closePanelAndRestoreFocus = () => {
    toggleCollapsed();
    window.requestAnimationFrame(() => {
      const opener =
        openerRef.current && document.contains(openerRef.current)
          ? openerRef.current
          : document.getElementById("ai-engineer-toggle");
      if (opener instanceof HTMLElement) {
        opener.focus();
      }
    });
  };

  useEffect(() => {
    if (collapsed) {
      return;
    }

    const activeBeforeOpen = document.activeElement;
    if (
      activeBeforeOpen instanceof HTMLElement &&
      activeBeforeOpen !== document.body &&
      activeBeforeOpen.id !== "engineer-panel"
    ) {
      openerRef.current = activeBeforeOpen;
    }
    panelRef.current?.focus({ preventScroll: true });
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== "Escape" || event.defaultPrevented) {
        return;
      }
      const active = document.activeElement;
      const panel = panelRef.current;
      if (
        active instanceof HTMLElement &&
        active !== document.body &&
        active.id !== "ai-engineer-toggle" &&
        active.id !== "engineer-fab" &&
        !panel?.contains(active)
      ) {
        return;
      }
      event.preventDefault();
      closePanelAndRestoreFocus();
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [collapsed, toggleCollapsed]);
  const trialNumbers = [trialLapDelta, trialPitDelta, trialFuel, trialRate, trialRateLow, trialRateHigh];
  const trialNumberInvalid = trialNumbers.some(
    (value) => value.trim() !== "" && !Number.isFinite(Number(value)),
  );
  const trialRateFilled = [trialRate, trialRateLow, trialRateHigh].filter((value) => value.trim()).length;
  const trialRateIncomplete = trialRateFilled > 0 && trialRateFilled < 3;
  const trialExtraValue = trialExtraLaps.trim() === "" ? null : Number(trialExtraLaps);
  const trialExtraInvalid =
    trialExtraValue !== null &&
    (!Number.isInteger(trialExtraValue) || trialExtraValue < 1 || trialExtraValue > 20);
  const trialTotalLaps =
    (trialBase?.request.totalLaps ?? 0) + (trialExtraInvalid ? 0 : (trialExtraValue ?? 0));
  const trialPitAtValue = trialPitAtLap.trim() === "" ? null : Number(trialPitAtLap);
  const trialPitAtInvalid =
    trialPitAtValue !== null &&
    (!Number.isInteger(trialPitAtValue) ||
      trialPitAtValue < 1 ||
      trialPitAtValue >= trialTotalLaps);
  const trialEmpty =
    trialRisk === "" &&
    trialPriority === "" &&
    trialExtraLaps.trim() === "" &&
    trialPitAtLap.trim() === "" &&
    trialNextCompound === "" &&
    trialNumbers.every((value) => value.trim() === "");
  const trialCanRun =
    trialBase !== null &&
    !trialEmpty &&
    !trialNumberInvalid &&
    !trialRateIncomplete &&
    !trialExtraInvalid &&
    !trialPitAtInvalid &&
    !runTrial.isPending;

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const text = question.trim();
    if (!text || ask.isPending) return;
    setQuestion("");
    setActionError(null);
    setMessages((current) => [...current, { role: "user", text }]);
    ask.mutate(
      {
        question: text,
        page: pageLabel(location.pathname),
        conversationId,
        trialContext: trialBase
          ? { baseVersionId: trialBase.baseVersionId, baseRequest: trialBase.request }
          : null,
      },
      {
        onSuccess: (reply) => {
          if (reply.conversationId) {
            setConversationId(reply.conversationId);
          }

          setMessages((current) => [
            ...current,
            {
              role: "assistant",
              source: "ai",
              text: reply.answer,
              evidenceIds: reply.evidenceIds,
              usedFallback: reply.usedFallback,
              error: reply.error,
              proposal: reply.proposal ?? null,
              trial: reply.trial ?? null,
            },
          ]);
        },
      },
    );
  };

  const updateMessageProposal = (
    proposalId: string,
    updater: (proposal: StrategyProposalDto) => StrategyProposalDto,
  ) => {
    setMessages((current) =>
      current.map((message) =>
        message.proposal?.id === proposalId
          ? { ...message, proposal: updater(message.proposal) }
          : message,
      ),
    );
  };

  const handleAdopt = (proposal: StrategyProposalDto) => {
    setActionError(null);
    adopt.mutate(proposal.id, {
      onSuccess: (result) => {
        updateMessageProposal(result.proposal.id, () => result.proposal);
        if (trialBase && result.version.strategyId === trialBase.strategyId) {
          const nextRequest = applyAdjustmentsToRequest(trialBase.request, proposal.adjustments);
          setTrialBase({
            baseVersionId: result.version.id,
            strategyId: result.version.strategyId,
            versionNumber: result.version.versionNumber,
            trackName: result.version.trackName,
            request: { ...nextRequest, strategyId: result.version.strategyId },
          });
        }
      },
      onError: (error) => setActionError(messageOf(error) ?? "采用未完成，请重试。"),
    });
  };

  const handleIgnore = (proposal: StrategyProposalDto) => {
    setActionError(null);
    ignore.mutate(proposal.id, {
      onSuccess: (result) => updateMessageProposal(result.id, () => result),
      onError: (error) => setActionError(messageOf(error) ?? "忽略未完成，请重试。"),
    });
  };

  const applyTrialResult = (result: StrategyTrialResultDto) => {
    setTrialFormOpen(false);
    setOfflineTrial(result);
    setMessages((current) => [
      ...current,
      {
        role: "assistant",
        source: "builtin-trial",
        text: "内置试算：按输入参数重算前后差异；结果不保存，当前方案未变。",
        trial: result,
      },
    ]);
  };

  const runQuickTrial = (adjustments: StrategyTrialAdjustmentsDto) => {
    if (!trialBase || runTrial.isPending) return;
    setActionError(null);
    setOfflineTrial(null);
    runTrial.mutate(
      {
        baseVersionId: trialBase.baseVersionId,
        baseRequest: trialBase.request,
        adjustments,
      },
      { onSuccess: applyTrialResult },
    );
  };

  const runBuiltinTrial = (event: FormEvent) => {
    event.preventDefault();
    if (!trialBase || !trialCanRun) return;
    setActionError(null);
    setOfflineTrial(null);
    runTrial.mutate(
      {
        baseVersionId: trialBase.baseVersionId,
        baseRequest: trialBase.request,
        adjustments: {
          risk: trialRisk || null,
          preferencePriority: trialPriority || null,
          lapDeltaSeconds: optionalNumber(trialLapDelta),
          pitLaneDeltaSeconds: optionalNumber(trialPitDelta),
          fuelPerLapKg: optionalNumber(trialFuel),
          degradationSecondsPerLap: optionalNumber(trialRate),
          degradationLow: optionalNumber(trialRateLow),
          degradationHigh: optionalNumber(trialRateHigh),
          extraLaps: trialExtraInvalid ? null : trialExtraValue,
          pitAtLap: trialPitAtInvalid ? null : trialPitAtValue,
          nextCompound: trialNextCompound || null,
        },
      },
      {
        onSuccess: applyTrialResult,
      },
    );
  };

  const resetConversation = () => {
    setMessages([]);
    setQuestion("");
    setActionError(null);
    ask.reset();
    adopt.reset();
    ignore.reset();
    runTrial.reset();
    setTrialFormOpen(false);
    setOfflineTrial(null);
    setConversationId(newConversationId());
  };

  return (
    <>
      <aside
        ref={panelRef}
        id="engineer-panel"
        tabIndex={-1}
        className={[
          styles.panel,
          collapsed ? styles.collapsed : "",
        ].join(" ")}
        aria-label="工程师面板"
      >
        <div className={styles.body}>
          <header className={styles.header}>
            <div>
              <p className={styles.eyebrow}>RACE ENGINEER</p>
              <h2 className={styles.title} id="engineer-panel-title">工程师面板</h2>
            </div>
            <div className={styles.headerActions}>
              <button
                type="button"
                className={styles.iconButton}
                onClick={closePanelAndRestoreFocus}
                aria-label="关闭工程师面板"
                title="关闭工程师面板"
              >
                <Icon name="close" />
              </button>
            </div>
          </header>

          <div className={styles.statusGrid}>
            <div className={styles.statusRow}>
              <span className={styles.statusLabel}>工程师 AI</span>
              <span className={available ? "status-pill status-ok" : status?.state === "Unavailable" ? "status-pill status-warning" : "status-pill status-neutral"}>
                {stateText}
              </span>
            </div>
            <div className={styles.statusRow}>
              <span className={styles.statusLabel}>语音</span>
              <span className="status-pill status-neutral">待机</span>
            </div>
          </div>

          {!available && (
            <div className={styles.placeholder}>
              <div className={styles.placeholderIcon}>
                <Icon name="engineer" size={26} />
              </div>
              <h3>内置算法继续工作</h3>
              <p>
                {status?.state === "Unavailable"
                  ? `${status.message ?? "工程师 AI 暂时不可用。"} 画像、调教、策略、损耗、提醒与历史仍由内置算法运行。`
                  : "尚未配置工程师 AI。画像、调教、策略、损耗和提醒都不依赖 AI，仍然可用。"}
              </p>
              <p>可在“数据 → AI 与语音”配置本地或兼容接口。未连接时不提供 AI 聊天输入和语音；保存策略后仍可使用下方内置参数试算。</p>
              <span className={styles.localBadge}>{status?.state === "Unavailable" ? "暂时降级为内置规则摘要" : "当前为本地离线模式"}</span>
            </div>
          )}
          <div className={available ? styles.chat : styles.offlineTrial}>
            {available && (
              <div className={styles.conversationTools}>
                <span>会话 {conversationId.slice(-6)}</span>
                <div className={styles.toolActions}>
                  {isHost && (
                    <Link to="/data?section=records&view=ai-records" className="button button-secondary">
                      记录
                    </Link>
                  )}
                  <button type="button" className="button button-secondary" onClick={resetConversation}>
                    新对话
                  </button>
                </div>
              </div>
            )}
              <div className={styles.trialContextBar}>
                {trialBase ? (
                  <>
                    <span>
                      试算基准：已保存策略 {trialBase.strategyId.slice(0, 8)}… · 版本 {trialBase.versionNumber}
                      （{trialBase.trackName}）
                    </span>
                    <button type="button" className={styles.linkButton} onClick={() => setTrialBase(null)}>
                      清除基准
                    </button>
                  </>
                ) : (
                  <span>未选择已保存策略作为试算基准：先在计划页保存策略版本，再提问即可生成定量试算。</span>
                )}
              </div>
              {trialBase && (
                <div
                  className={styles.quickTrials}
                  role="group"
                  aria-label="动态场景快捷试算"
                >
                  <span>快捷场景（内置，不调用 AI）：</span>
                  <button
                    type="button"
                    className="button button-secondary"
                    disabled={runTrial.isPending}
                    onClick={() =>
                      runQuickTrial({ ...emptyTrialAdjustments(), extraLaps: 5 })
                    }
                  >
                    再跑 5 圈
                  </button>
                  <button
                    type="button"
                    className="button button-secondary"
                    disabled={runTrial.isPending}
                    onClick={() =>
                      runQuickTrial({
                        ...emptyTrialAdjustments(),
                        pitAtLap: Math.min(5, trialBase.request.totalLaps - 1),
                        nextCompound: "Hard",
                      })
                    }
                  >
                    第 {Math.min(5, trialBase.request.totalLaps - 1)} 圈进站换硬胎
                  </button>
                </div>
              )}
              {trialBase && (
                <details
                  className={styles.trialForm}
                  open={trialFormOpen}
                  onToggle={(event) => setTrialFormOpen(event.currentTarget.open)}
                >
                  <summary>参数试算（内置引擎，不调用 AI）</summary>
                  <form onSubmit={runBuiltinTrial}>
                    <div className={styles.trialGrid}>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-risk">风险</label>
                        <select
                          id="trial-risk"
                          value={trialRisk}
                          onChange={(event) => setTrialRisk(event.target.value as typeof trialRisk)}
                        >
                          <option value="">不调整</option>
                          <option value="Conservative">保守</option>
                          <option value="Balanced">均衡</option>
                          <option value="Aggressive">激进</option>
                        </select>
                      </div>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-priority">首要目标</label>
                        <select
                          id="trial-priority"
                          value={trialPriority}
                          onChange={(event) => setTrialPriority(event.target.value as typeof trialPriority)}
                        >
                          <option value="">不调整</option>
                          <option value="Tyres">保胎</option>
                          <option value="Fuel">省油</option>
                          <option value="Balanced">均衡</option>
                        </select>
                      </div>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-lap">基准圈速调整（秒/圈）</label>
                        <input
                          id="trial-lap"
                          inputMode="decimal"
                          value={trialLapDelta}
                          onChange={(event) => setTrialLapDelta(event.target.value)}
                          placeholder="例如 0.5 或 -0.3"
                        />
                      </div>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-pit">进站损失调整（秒/次）</label>
                        <input
                          id="trial-pit"
                          inputMode="decimal"
                          value={trialPitDelta}
                          onChange={(event) => setTrialPitDelta(event.target.value)}
                          placeholder="例如 2 或 -1"
                        />
                      </div>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-fuel">每圈油耗（kg）</label>
                        <input
                          id="trial-fuel"
                          inputMode="decimal"
                          value={trialFuel}
                          onChange={(event) => setTrialFuel(event.target.value)}
                          placeholder="留空表示不调整"
                        />
                      </div>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-extra-laps">再跑 N 圈（1–20）</label>
                        <input
                          id="trial-extra-laps"
                          inputMode="numeric"
                          value={trialExtraLaps}
                          onChange={(event) => setTrialExtraLaps(event.target.value)}
                          placeholder="例如 5（延长赛程试算）"
                        />
                      </div>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-pit-at-lap">指定首次进站圈（1–总圈数−1）</label>
                        <input
                          id="trial-pit-at-lap"
                          inputMode="numeric"
                          value={trialPitAtLap}
                          onChange={(event) => setTrialPitAtLap(event.target.value)}
                          placeholder="留空不指定"
                        />
                      </div>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-next-compound">首停后配方</label>
                        <select
                          id="trial-next-compound"
                          value={trialNextCompound}
                          onChange={(event) =>
                            setTrialNextCompound(event.target.value as typeof trialNextCompound)
                          }
                        >
                          <option value="">不指定</option>
                          <option value="Soft">软胎</option>
                          <option value="Medium">中性胎</option>
                          <option value="Hard">硬胎</option>
                          <option value="Intermediate">半雨胎</option>
                          <option value="Wet">全雨胎</option>
                        </select>
                      </div>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-rate">手动倍率中心值（秒/圈）</label>
                        <input
                          id="trial-rate"
                          inputMode="decimal"
                          value={trialRate}
                          onChange={(event) => setTrialRate(event.target.value)}
                          placeholder="三值同时填写"
                        />
                      </div>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-rate-low">手动倍率下限</label>
                        <input
                          id="trial-rate-low"
                          inputMode="decimal"
                          value={trialRateLow}
                          onChange={(event) => setTrialRateLow(event.target.value)}
                        />
                      </div>
                      <div className={styles.trialField}>
                        <label htmlFor="trial-rate-high">手动倍率上限</label>
                        <input
                          id="trial-rate-high"
                          inputMode="decimal"
                          value={trialRateHigh}
                          onChange={(event) => setTrialRateHigh(event.target.value)}
                        />
                      </div>
                    </div>
                    {(trialNumberInvalid || trialRateIncomplete || trialExtraInvalid || trialPitAtInvalid) && (
                      <p className={styles.trialFormHint} role="status">
                        {trialNumberInvalid
                          ? "试算参数必须是数字。"
                          : trialRateIncomplete
                            ? "手动倍率必须同时填写中心值、下限和上限，或全部留空。"
                            : trialExtraInvalid
                              ? "再跑圈数必须是 1～20 的整数。"
                              : `指定首次进站圈必须是 1～${Math.max(1, trialTotalLaps - 1)} 的整数。`}
                      </p>
                    )}
                    <div className={styles.trialFormActions}>
                      <button type="submit" className="button button-secondary" disabled={!trialCanRun}>
                        {runTrial.isPending ? "正在试算…" : "运行内置试算"}
                      </button>
                      <small>
                        只做内置估算模型的前后对比；再跑 N 圈、指定首次进站圈/首停后配方会按基准重构主/备选分段，只用于试算且不可采用为版本；锁定的手动倍率不可覆盖，结果不保存。
                      </small>
                    </div>
                  </form>
                </details>
              )}
              {!available && trialBase && offlineTrial && offlineTrial.baseVersionId === trialBase.baseVersionId && (
                <div className={styles.messages} role="log" aria-live="polite" aria-label="对话消息">
                  <span className="status-pill status-info">内置试算（未调用 AI）</span>
                  <TrialSummary trial={offlineTrial} />
                  <p className={styles.chatEmpty}>
                    <span>未调用 AI；当前方案未变。</span>
                  </p>
                </div>
              )}
              {!available && runTrial.error && (
                <p className={styles.chatError} role="alert">
                  {messageOf(runTrial.error) ?? "内置试算未完成，请重试。"}
                </p>
              )}
              {available && (
                <>
              <div className={styles.messages} role="log" aria-live="polite" aria-label="对话消息">
                {messages.length === 0 && (
                  <div className={styles.chatEmpty}>
                    <p>已连接 {modelLabel}。回答只引用当前事实包，数字由内置算法给出；AI 不直接修改方案。</p>
                    <div className={styles.quickQuestions}>
                      <button type="button" className="button button-secondary" onClick={() => setQuestion("当前连接怎么样？")}>当前连接怎么样？</button>
                      <button type="button" className="button button-secondary" onClick={() => setQuestion("为什么这样安排？")}>为什么这样安排？</button>
                      {trialBase && (
                        <>
                          <button type="button" className="button button-secondary" onClick={() => setQuestion("把基准圈速提高 0.5 秒会怎样？")}>把基准圈速提高 0.5 秒会怎样？</button>
                          <button type="button" className="button button-secondary" onClick={() => setQuestion("如果改为保胎优先会怎样？")}>如果改为保胎优先会怎样？</button>
                        </>
                      )}
                    </div>
                  </div>
                )}
                {messages.map((message, index) => (
                  <div key={`${message.role}-${index}`} className={message.role === "user" ? styles.userMessage : styles.assistantMessage}>
                    <strong>{message.role === "user" ? "你" : "工程师"}</strong>
                    <p>{message.text}</p>
                    {message.role === "assistant" && (
                      <div className={styles.answerMeta}>
                        <span className={`status-pill ${message.usedFallback ? "status-warning" : "status-info"}`}>
                          {message.source === "builtin-trial"
                            ? "内置试算（未调用 AI）"
                            : message.usedFallback
                              ? "内置规则摘要（非 AI）"
                              : "AI 生成，仅供参考"}
                        </span>
                        {message.evidenceIds && message.evidenceIds.length > 0 && (
                          <small>依据：{message.evidenceIds.join("、")}</small>
                        )}
                        {message.error && <small>{message.error}</small>}
                      </div>
                    )}
                    {message.role === "assistant" && message.trial && <TrialSummary trial={message.trial} />}
                    {message.role === "assistant" && message.proposal && (
                      <ProposalCard
                        proposal={message.proposal}
                        busy={busy}
                        onAdopt={handleAdopt}
                        onIgnore={handleIgnore}
                      />
                    )}
                  </div>
                ))}
              </div>
              {actionError && <p className={styles.chatError} role="alert">{actionError}</p>}
              {errorMessage && <p className={styles.chatError} role="alert">{errorMessage}</p>}
              <form className={styles.chatForm} onSubmit={submit}>
                <label htmlFor="engineer-question">向工程师提问</label>
                <textarea
                  id="engineer-question"
                  value={question}
                  onChange={(event) => setQuestion(event.target.value)}
                  placeholder="例如：当前连接怎么样？"
                  rows={2}
                  maxLength={2000}
                />
                <button type="submit" className="button button-primary" disabled={ask.isPending || !question.trim()}>
                  {ask.isPending ? "正在思考…" : "发送"}
                </button>
              </form>
                </>
              )}
            </div>

          <footer className={styles.footer}>
            <p>AI 生成或整理的内容仅供参考，请以数据来源和游戏实际表现为准。</p>
          </footer>
        </div>
      </aside>

    </>
  );
}
