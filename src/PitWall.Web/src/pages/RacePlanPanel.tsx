import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { ApiRequestError } from "../api/client";
import type { RacePlanStatus, RacePlanVersionDto } from "../api/contracts";
import {
  useEvaluateRacePlan,
  useRacePlan,
  useRestoreRacePlan,
  useSetRacePlanLocks,
} from "../api/queries";
import { tyreLabel, weatherLabel } from "../telemetry/presentation";
import styles from "./RacePlanPanel.module.css";

const statusLabels: Record<RacePlanStatus, string> = {
  Waiting: "等待圈数数据",
  OnPlan: "按计划继续",
  InWindow: "进入进站窗口",
  PitDue: "需要决策",
  ConditionsChanged: "条件已变化",
  ManualDecision: "人工决策",
};

function statusPill(status: RacePlanStatus | null, ready: boolean): string {
  if (!ready) return "status-pill status-warning";
  if (status === null) return "status-pill status-neutral";
  if (status === "OnPlan") return "status-pill status-ok";
  if (status === "Waiting") return "status-pill status-neutral";
  return "status-pill status-error";
}

function triggerLabel(trigger: string): string {
  switch (trigger) {
    case "initial":
      return "首次评估";
    case "manual":
      return "手动重新评估";
    case "tyre-age":
      return "轮胎年龄超出计划";
    case "pit-window":
      return "进入进站窗口";
    case "conditions":
      return "条件变化";
    case "safety-car":
      return "安全车/VSC";
    case "player-pit":
      return "玩家进站事件";
    case "opponent-pit":
      return "对手进站事件";
    case "player-retirement":
      return "玩家退赛事件";
    case "opponent-retirement":
      return "对手退赛事件";
    case "fuel-margin":
      return "燃油余量偏差";
    case "pace-deviation":
      return "节奏慢于基准";
    case "thresholds":
      return "阈值变更";
    case "lock":
      return "手动锁定";
    case "unlock":
      return "解除锁定";
    case "lock-conflict":
      return "锁定冲突";
    case "restore":
      return "恢复旧版";
    case "re-evaluation":
      return "自动重评";
    case "lap-complete":
      return "完成一圈";
    default:
      return trigger;
  }
}

function sourceLabel(source: string): string {
  if (source === "Auto") return "自动";
  if (source === "Manual") return "手动";
  if (source === "Restore") return "恢复旧版";
  return source;
}

function lockLabel(field: string): string {
  return field === "pitWindow" ? "进站窗口" : field;
}

function lapText(lap: number | null): string {
  return lap === null ? "—" : `第 ${lap} 圈`;
}

function windowText(start: number | null, end: number | null): string {
  return start !== null && end !== null ? `第 ${start}–${end} 圈` : "—";
}

function planDiff(parent: RacePlanVersionDto, current: RacePlanVersionDto): string[] {
  const items: string[] = [];
  const push = (label: string, before: string, after: string) => {
    if (before !== after) {
      items.push(`${label}：${before} → ${after}`);
    }
  };
  push("状态", statusLabels[parent.status], statusLabels[current.status]);
  push("标题", parent.headline, current.headline);
  push("动作", parent.action, current.action);
  push("计划进站圈", lapText(parent.plannedPitLap), lapText(current.plannedPitLap));
  push(
    "计划窗口",
    windowText(parent.windowStart, parent.windowEnd),
    windowText(current.windowStart, current.windowEnd),
  );
  push("本段计划轮胎", parent.tyreCompound ?? "未知", current.tyreCompound ?? "未知");
  push(
    "锁定字段",
    parent.lockedFields.length === 0 ? "无" : parent.lockedFields.map(lockLabel).join("、"),
    current.lockedFields.length === 0 ? "无" : current.lockedFields.map(lockLabel).join("、"),
  );
  push(
    "基础版本",
    `就绪方案修订 ${parent.basePreparedPlanRevision} · 策略版本 v${parent.baseStrategyVersionNumber}`,
    `就绪方案修订 ${current.basePreparedPlanRevision} · 策略版本 v${current.baseStrategyVersionNumber}`,
  );
  const addedAdvisories = current.advisories.filter((item) => !parent.advisories.includes(item));
  if (addedAdvisories.length > 0) {
    items.push(`新增建议：${addedAdvisories.join("；")}`);
  }
  const removedAdvisories = parent.advisories.filter((item) => !current.advisories.includes(item));
  if (removedAdvisories.length > 0) {
    items.push(`移除建议：${removedAdvisories.join("；")}`);
  }
  const addedBlocked = current.blockedChanges.filter((item) => !parent.blockedChanges.includes(item));
  if (addedBlocked.length > 0) {
    items.push(`新增被阻止变更：${addedBlocked.join("；")}`);
  }
  const removedBlocked = parent.blockedChanges.filter((item) => !current.blockedChanges.includes(item));
  if (removedBlocked.length > 0) {
    items.push(`移除被阻止变更：${removedBlocked.join("；")}`);
  }
  if (items.length === 0) {
    items.push("语义字段无差异（仅读数、原因或生成时间不同）。");
  }
  return items;
}

function safetyCarLabel(value: number | null): string {
  if (value === null) return "安全车状态未知";
  if (value === 1) return "安全车";
  if (value === 2) return "虚拟安全车";
  return "无安全车";
}

function dateTime(value: string): string {
  return new Date(value).toLocaleString("zh-CN", {
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hour12: false,
  });
}

function describeError(error: unknown): string | null {
  if (error instanceof ApiRequestError) return `${error.message} ${error.nextAction}`;
  return error ? "操作未完成，请重试。" : null;
}

export function RacePlanPanel({ csrfToken }: { csrfToken: string }) {
  const query = useRacePlan();
  const evaluate = useEvaluateRacePlan(csrfToken);
  const locks = useSetRacePlanLocks(csrfToken);
  const restore = useRestoreRacePlan(csrfToken);
  const [message, setMessage] = useState<string | null>(null);
  const [compareBaseId, setCompareBaseId] = useState<string>("");
  const [compareTargetId, setCompareTargetId] = useState<string>("");
  const lastSeenVersion = useRef<number | null>(null);
  const state = query.data;
  const current = state?.current ?? null;
  const thresholds = current?.thresholds ?? {
    tyreAgeTolerance: 3,
    pitWindowMargin: 1,
    fuelReserveMarginKg: 0.5,
    paceDeviationMinSamples: 3,
    paceDeviationToleranceSeconds: 0.75,
    fuelMinSamples: 2,
    fuelSampleWindow: 5,
    fuelSampleMaxKgPerLap: 10,
  };
  const history = state?.history ?? [];
  const parent = current ? history.find((item) => item.id === current.parentVersionId) : undefined;
  const compareBase = history.find((item) => item.id === compareBaseId) ?? current ?? undefined;
  const compareTarget = history.find((item) => item.id === compareTargetId) ?? current ?? undefined;
  const errorMessage = describeError(query.error ?? evaluate.error ?? locks.error ?? restore.error);
  const locked = current?.lockedFields.includes("pitWindow") ?? false;
  const canLock =
    current !== null &&
    current.windowStart !== null &&
    (state?.supportedLocks ?? []).includes("pitWindow");

  useEffect(() => {
    if (!current) return;
    if (
      lastSeenVersion.current !== null &&
      current.versionNumber > lastSeenVersion.current &&
      current.source === "Auto"
    ) {
      setMessage(
        `计划已更新为 v${current.versionNumber}（${triggerLabel(current.trigger)}）；非阻断提示，展开计划卡中的“与上一版本差异”查看前后变化。`,
      );
    }

    lastSeenVersion.current = current.versionNumber;
    // Only a new version number should raise the non-blocking "updated" notice.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [current?.versionNumber, current?.source, current?.trigger]);

  useEffect(() => {
    if (!current) return;
    const parentId = current.parentVersionId && history.some((item) => item.id === current.parentVersionId)
      ? current.parentVersionId
      : null;
    setCompareBaseId(parentId ?? current.id);
    setCompareTargetId(current.id);
    // Reset selection only when a new current version arrives, not when the user changes selectors.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [current?.id, history.length]);

  const runEvaluate = () => {
    setMessage(null);
    evaluate.mutate(undefined, {
      onSuccess: (next) => {
        setMessage(
          next.createdNewVersion && next.current
            ? `计划已更新为 v${next.current.versionNumber}（${triggerLabel(next.current.trigger)}）。`
            : "已重新评估；计划未发生实质变化，未生成新版本。",
        );
      },
    });
  };

  const toggleLock = () => {
    if (!current) return;
    setMessage(null);
    locks.mutate(locked ? [] : ["pitWindow"], {
      onSuccess: (next) => {
        setMessage(
          next.current?.lockedFields.includes("pitWindow")
            ? "进站窗口已锁定；自动重评不会改动锁定字段，也不会自动解除。"
            : "进站窗口已解除锁定。",
        );
      },
    });
  };

  const restoreVersion = (version: RacePlanVersionDto) => {
    setMessage(null);
    restore.mutate(version.id, {
      onSuccess: (next) => {
        setMessage(
          next.current
            ? `已恢复旧版 v${version.versionNumber} 为当前版本 v${next.current.versionNumber}；中间历史保留。`
            : "已恢复旧版。",
        );
      },
    });
  };

  return (
    <section className={`surface ${styles.panel}`} aria-labelledby="race-plan-title">
      <div className={styles.header}>
        <div>
          <p className="eyebrow">LIVE RACE PLAN</p>
          <h2 id="race-plan-title">比赛实时计划</h2>
          <p>
            从已保存的就绪方案起步；只在计划语义发生实质变化时生成新版本。
            PitWall 只显示本地建议，不向游戏发送任何指令。
          </p>
        </div>
        <div className={styles.statusRow}>
          {current && (
            <span className="status-pill status-neutral" aria-label={`当前计划版本 v${current.versionNumber}`}>
              v{current.versionNumber}
            </span>
          )}
          <span className={statusPill(current?.status ?? null, state?.ready === true)} role="status">
            {state?.ready === true
              ? current
                ? statusLabels[current.status]
                : "等待首次评估"
              : "未就绪"}
          </span>
        </div>
      </div>

      {query.isLoading && <p className={styles.hint}>正在读取实时计划…</p>}
      {errorMessage && (
        <p className={styles.error} role="alert">
          {errorMessage}
        </p>
      )}
      {message && (
        <p className="status-pill status-ok" role="status">
          {message}
        </p>
      )}

      {state && !state.ready && (
        <div className={styles.notReady} role="note">
          <strong>实时计划尚未就绪</strong>
          <p>{state.notReadyReason ?? "等待游戏数据与已保存的就绪方案。"}</p>
          <Link to="/plan?view=readiness" className={styles.link}>
            前往计划页检查并保存就绪方案
          </Link>
        </div>
      )}

      {state && state.notes.length > 0 && (
        <ul className={styles.notes} aria-label="实时计划提示">
          {state.notes.map((note, index) => (
            <li key={index}>{note}</li>
          ))}
        </ul>
      )}

      {current ? (
        <article className={styles.planCard} aria-label="当前实时计划">
          <header className={styles.planHeader}>
            <div>
              <h3>{current.headline}</h3>
              <p>{current.action}</p>
            </div>
            <div className={styles.actions}>
              <button
                type="button"
                className="button button-secondary"
                onClick={runEvaluate}
                disabled={evaluate.isPending || restore.isPending}
              >
                {evaluate.isPending ? "正在评估…" : "重新评估"}
              </button>
              {canLock && !locked && (
                <button
                  type="button"
                  className="button button-secondary"
                  onClick={toggleLock}
                  disabled={locks.isPending}
                >
                  {locks.isPending ? "正在保存锁定…" : "锁定进站窗口"}
                </button>
              )}
              {locked && (
                <button
                  type="button"
                  className="button button-secondary"
                  onClick={toggleLock}
                  disabled={locks.isPending}
                >
                  {locks.isPending ? "正在保存锁定…" : "解除锁定"}
                </button>
              )}
            </div>
          </header>

          <dl className={styles.facts}>
            <div>
              <dt>当前圈</dt>
              <dd>
                {current.currentLap} / {current.totalLaps}
              </dd>
            </div>
            <div>
              <dt>计划进站圈</dt>
              <dd>{current.plannedPitLap ?? "—"}</dd>
            </div>
            <div>
              <dt>计划进站窗口</dt>
              <dd>
                {current.windowStart !== null && current.windowEnd !== null
                  ? `第 ${current.windowStart}–${current.windowEnd} 圈`
                  : "—"}
              </dd>
            </div>
            <div>
              <dt>本段计划轮胎</dt>
              <dd>{current.tyreCompound ?? "未知"}</dd>
            </div>
            <div>
              <dt>计划轮胎年龄</dt>
              <dd>{current.expectedTyreAge === null ? "未知" : `约 ${current.expectedTyreAge} 圈`}</dd>
            </div>
            <div>
              <dt>实际轮胎</dt>
              <dd>
                {current.actualTyreCompound === null && !current.actualTyreCompoundName
                  ? "未知"
                  : current.actualTyreCompoundName ?? tyreLabel(current.actualTyreCompound)}
                {" · "}
                {current.tyreAgeLaps === null ? "年龄未知" : `年龄 ${current.tyreAgeLaps} 圈`}
              </dd>
            </div>
            <div>
              <dt>剩余燃油</dt>
              <dd>{current.fuelKg === null ? "未知" : `${current.fuelKg.toFixed(1)} kg`}</dd>
            </div>
            <div>
              <dt>天气 / 安全车</dt>
              <dd>
                {current.weather === null ? "天气未知" : weatherLabel(current.weather)}
                {" · "}
                {safetyCarLabel(current.safetyCarStatus)}
              </dd>
            </div>
          </dl>

          <section className={styles.why} aria-label="依据与局限">
            <h4>为什么这样安排</h4>
            <p>{current.reason}</p>
            <p className={styles.basis}>
              依据：就绪方案修订 {current.basePreparedPlanRevision} · 基础策略版本 v
              {current.baseStrategyVersionNumber} · 引擎 race-plan-v1 · {sourceLabel(current.source)}（
              {triggerLabel(current.trigger)}）· {dateTime(current.createdAt)}
            </p>
            <p className={styles.basis}>
              锁定字段：{current.lockedFields.length === 0 ? "无" : current.lockedFields.map(lockLabel).join("、")}。
          当前阈值：轮胎容差 {thresholds.tyreAgeTolerance} 圈、窗口 ±{thresholds.pitWindowMargin} 圈、燃油余量{" "}
          {thresholds.fuelReserveMarginKg} kg、节奏 {thresholds.paceDeviationMinSamples} 圈/
          {thresholds.paceDeviationToleranceSeconds} 秒、实际油耗至少 {thresholds.fuelMinSamples} 样本/最近{" "}
          {thresholds.fuelSampleWindow} 圈/上限 {thresholds.fuelSampleMaxKgPerLap} kg/圈（由主机设置配置）；本面板不重算圈速或预计时间，不保证游戏内效果。
            </p>
            {!canLock && !locked && (
              <p className={styles.basis}>当前计划没有可锁定的进站窗口（等待圈数或已是最后一段）。</p>
            )}
          </section>

          {parent && (
            <details className={styles.diff}>
              <summary>
                与上一版本 v{parent.versionNumber} 的差异（当前 v{current.versionNumber}）
              </summary>
              <ul aria-label="版本差异">
                {planDiff(parent, current).map((item, index) => (
                  <li key={index}>{item}</li>
                ))}
              </ul>
              <p className={styles.basis}>
                仅比较当前版本与其父版本；更早版本请在“计划历史”中查看。差异不改变当前计划。
              </p>
          </details>
        )}

        {current && compareBase && compareTarget && history.length >= 2 && (
          <details className={styles.diff}>
            <summary>任选两版本对比</summary>
            <div className={styles.formActions}>
              <label>
                对比基准版本
                <select
                  aria-label="对比基准版本"
                  value={compareBaseId}
                  onChange={(event) => setCompareBaseId(event.target.value)}
                >
                  {history.map((version) => (
                    <option key={version.id} value={version.id}>
                      v{version.versionNumber} · {triggerLabel(version.trigger)} · {sourceLabel(version.source)}
                    </option>
                  ))}
                </select>
              </label>
              <label>
                对比目标版本
                <select
                  aria-label="对比目标版本"
                  value={compareTargetId}
                  onChange={(event) => setCompareTargetId(event.target.value)}
                >
                  {history.map((version) => (
                    <option key={version.id} value={version.id}>
                      v{version.versionNumber} · {triggerLabel(version.trigger)} · {sourceLabel(version.source)}
                    </option>
                  ))}
                </select>
              </label>
            </div>
            <ul aria-label="任选版本差异">
              {planDiff(compareBase, compareTarget).map((item, index) => (
                <li key={index}>{item}</li>
              ))}
            </ul>
            <p className={styles.basis}>
              任选历史中的两个版本比较；差异只读，不改变当前计划（当前 v{current.versionNumber}）。
              {compareBase.id === compareTarget.id ? " 当前选择的是同一版本。" : ""}
            </p>
          </details>
        )}

          {current.advisories.length > 0 && (
            <ul className={styles.advisories} aria-label="实时建议">
              {current.advisories.map((advisory, index) => (
                <li key={index}>{advisory}</li>
              ))}
            </ul>
          )}

          {current.blockedChanges.length > 0 && (
            <section className={styles.blocked} aria-label="被阻止的变更">
              <h4>被阻止的变更</h4>
              <ul>
                {current.blockedChanges.map((change, index) => (
                  <li key={index}>{change}</li>
                ))}
              </ul>
            </section>
          )}

          <p className={styles.disclaimer}>{current.disclaimer}</p>
        </article>
      ) : (
        state?.ready === true && (
          <p className={styles.hint}>
            尚无实时计划版本；点击“重新评估”或等待自动评估（每 250ms 观察一次，仅实质变化时生成版本）。
          </p>
        )
      )}

      {history.length > 0 && (
        <section className={styles.history} aria-label="实时计划历史">
          <h4>计划历史（{history.length}）</h4>
          <div className={styles.tableWrap}>
            <table>
              <caption>不可变计划版本（恢复旧版会生成新的当前版本）</caption>
              <thead>
                <tr>
                  <th>版本</th>
                  <th>状态</th>
                  <th>标题 / 时间</th>
                  <th>来源 · 触发</th>
                  <th>操作</th>
                </tr>
              </thead>
              <tbody>
                {history.map((version) => (
                  <tr
                    key={version.id}
                    aria-label={`计划版本 v${version.versionNumber} · ${version.id}`}
                  >
                    <th scope="row">v{version.versionNumber}</th>
                    <td>{statusLabels[version.status]}</td>
                    <td>
                      {version.headline}
                      <br />
                      <small>{dateTime(version.createdAt)}</small>
                    </td>
                    <td>
                      {sourceLabel(version.source)} · {triggerLabel(version.trigger)}
                    </td>
                    <td>
                      {version.id === current?.id ? (
                        "当前版本"
                      ) : (
                        <button
                          type="button"
                          className="button button-secondary"
                          onClick={() => restoreVersion(version)}
                          disabled={restore.isPending || evaluate.isPending}
                        >
                          {restore.isPending ? "正在恢复…" : "恢复为当前版本"}
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}
    </section>
  );
}
