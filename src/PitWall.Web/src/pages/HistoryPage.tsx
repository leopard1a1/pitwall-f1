import { useState } from "react";
import { ApiRequestError } from "../api/client";
import type {
  SessionDeletedDto,
  SessionHistoryDetailDto,
  SessionHistoryItemDto,
} from "../api/contracts";
import {
  useDeleteHistorySession,
  useGenerateHistorySummary,
  useHistory,
  useHistoryDetail,
} from "../api/queries";
import { formatLapMs, gameLabel, tyreLabel, weatherLabel } from "../telemetry/presentation";
import { PageHeader } from "./PageHeader";
import styles from "./HistoryPage.module.css";

function statusLabel(status: SessionHistoryItemDto["status"]): string {
  return status === "Ended" || status === "Archived"
    ? "正常结束"
    : status === "StoppedIncomplete"
      ? "手动停止 · 未完成"
      : status === "RecoveredIncomplete"
        ? "已恢复 · 未完成"
        : "进行中";
}

function statusClass(status: SessionHistoryItemDto["status"]): string {
  return status === "Ended" || status === "Archived"
    ? "status-pill status-ok"
    : status === "Active"
      ? "status-pill status-warning"
      : "status-pill status-error";
}

function dateTime(value: string): string {
  return new Date(value).toLocaleString("zh-CN", {
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  });
}

function racePlanStatusLabel(status: string): string {
  switch (status) {
    case "Waiting":
      return "等待圈数数据";
    case "OnPlan":
      return "按计划继续";
    case "InWindow":
      return "进入进站窗口";
    case "PitDue":
      return "需要决策";
    case "ConditionsChanged":
      return "条件已变化";
    case "ManualDecision":
      return "人工决策";
    default:
      return status;
  }
}

function performanceFieldLabel(field: string): string {
  switch (field) {
    case "Aerodynamics":
      return "空气动力";
    case "Chassis":
      return "底盘";
    case "PowerUnit":
      return "动力单元";
    case "Reliability":
      return "耐用性";
    default:
      return field;
  }
}

function performanceSourceLabel(source: string): string {
  switch (source) {
    case "Manual":
      return "手动";
    case "GameReading":
      return "游戏读数";
    case "Estimated":
      return "估算";
    default:
      return source;
  }
}

function uniqueSorted(values: number[]): number[] {
  return [...new Set(values)].sort((left, right) => left - right);
}

function observedPitEventLaps(events: SessionHistoryDetailDto["events"]): number[] {
  const laps: number[] = [];
  for (const event of events) {
    if (event.type !== "PlayerPitEntry" || !event.detail) {
      continue;
    }

    try {
      const detail = JSON.parse(event.detail) as { lap?: unknown };
      if (typeof detail.lap === "number" && Number.isInteger(detail.lap) && detail.lap > 0) {
        laps.push(detail.lap);
      }
    } catch {
      // Malformed details are ignored; the UI does not invent a pit lap from unreadable data.
    }
  }

  return uniqueSorted(laps);
}

function inferredPitLaps(laps: SessionHistoryDetailDto["laps"]): number[] {
  const ordered = [...laps].sort((left, right) => left.lapNumber - right.lapNumber);
  const inferred: number[] = [];
  for (let index = 1; index < ordered.length; index += 1) {
    const previous = ordered[index - 1];
    const current = ordered[index];
    if (
      current.lapNumber !== previous.lapNumber + 1 ||
      previous.actualTyreCompound === 0 ||
      current.actualTyreCompound === 0 ||
      previous.tyresAgeLaps === 0 ||
      current.tyresAgeLaps === 0
    ) {
      continue;
    }

    const compoundChanged = current.actualTyreCompound !== previous.actualTyreCompound;
    const ageReset =
      previous.tyresAgeLaps >= 3 &&
      current.tyresAgeLaps <= 2 &&
      current.tyresAgeLaps < previous.tyresAgeLaps;
    if (compoundChanged || ageReset) {
      inferred.push(previous.lapNumber);
    }
  }

  return uniqueSorted(inferred);
}

type PitObservation = { lap: number; source: "event" | "inferred" };

function buildExecutionComparison(detail: SessionHistoryDetailDto) {
  const strategy = detail.snapshots?.strategy ?? null;
  if (!strategy) {
    return {
      hasPlan: false,
      totalLaps: 0,
      planned: [] as { lap: number; windowStart: number; windowEnd: number; hit: boolean }[],
      observed: [] as PitObservation[],
      outsideWindow: [] as number[],
      plannedCount: 0,
      observedCount: 0,
      basis: "inferred" as "event" | "inferred",
      incomplete: !detail.session.complete,
      hasLapRows: detail.laps.length > 0,
    };
  }

  const totalLaps = strategy.totalLaps;
  const eventLaps = observedPitEventLaps(detail.events);
  const inferred = eventLaps.length === 0 ? inferredPitLaps(detail.laps) : [];
  const basis = eventLaps.length > 0 ? "event" : "inferred";
  const observed: PitObservation[] = (basis === "event" ? eventLaps : inferred).map((lap) => ({
    lap,
    source: basis,
  }));
  const planned = strategy.primary.stints.slice(0, -1).map((stint) => {
    const lap = stint.endLap;
    const windowStart = Math.max(1, lap - 1);
    const windowEnd = Math.min(totalLaps, lap + 1);
    return {
      lap,
      windowStart,
      windowEnd,
      hit: observed.some((item) => item.lap >= windowStart && item.lap <= windowEnd),
    };
  });
  const outsideWindow = uniqueSorted(
    observed
      .filter((item) => !planned.some((plan) => item.lap >= plan.windowStart && item.lap <= plan.windowEnd))
      .map((item) => item.lap),
  );

  return {
    hasPlan: true,
    totalLaps,
    planned,
    observed,
    outsideWindow,
    plannedCount: planned.length,
    observedCount: observed.length,
    basis,
    incomplete: !detail.session.complete,
    hasLapRows: detail.laps.length > 0,
  };
}

function SessionDetail({
  detail,
  isHost,
  csrfToken,
  onDeleted,
}: {
  detail: SessionHistoryDetailDto;
  isHost: boolean;
  csrfToken: string;
  onDeleted: (deleted: SessionDeletedDto) => void;
}) {
  const session = detail.session;
  const snapshot = detail.snapshots ?? null;
  const execution = buildExecutionComparison(detail);
  const reviewSummary = detail.reviewSummary ?? null;
  const remove = useDeleteHistorySession(csrfToken);
  const generateSummary = useGenerateHistorySummary(csrfToken);
  const [confirming, setConfirming] = useState(false);
  const isActive = session.status === "Active";
  const deleteError =
    remove.error instanceof ApiRequestError
      ? `${remove.error.message} ${remove.error.nextAction}`
      : remove.error
        ? "删除比赛记录未完成，请重试。"
        : null;
  const summaryError =
    generateSummary.error instanceof ApiRequestError
      ? `${generateSummary.error.message} ${generateSummary.error.nextAction}`
      : generateSummary.error
        ? "生成赛后总结未完成，请重试。"
        : null;
  return (
    <section className={`surface ${styles.detail}`} aria-labelledby="session-detail-title">
      <header className={styles.detailHeader}>
        <div>
          <p className="eyebrow">SESSION REVIEW</p>
          <h2 id="session-detail-title">{session.trackName} · {session.sessionType}</h2>
          <p>{dateTime(session.startedAt)} · {gameLabel(session.game)} · {session.raceLength} · {session.committedLapCount} 个已提交圈</p>
        </div>
        <div className={styles.badges}>
          <span className={statusClass(session.status)}>{statusLabel(session.status)}</span>
          {session.simulated && <span className="status-pill status-warning">测试/模拟</span>}
        </div>
      </header>

      <div className={styles.dangerZone}>
        {isActive ? (
          <p className={styles.hint}>
            该场次正在记录中，不能删除；请先停止接收并等待场次封存。
          </p>
        ) : !isHost ? (
          <p className={styles.hint}>仅主机可删除场次记录；当前设备只读。</p>
        ) : confirming ? (
          <div className={styles.confirm} role="group" aria-label="确认删除场次记录">
            <p>
              确认删除这场比赛的全部记录？将永久删除已提交的圈、事件与原始数据段，不可恢复；
              其他场次与设置不受影响。
            </p>
            <div className={styles.actions}>
              <button
                type="button"
                className="button button-primary"
                onClick={() =>
                  remove.mutate(session.id, {
                    onSuccess: (deleted) => {
                      setConfirming(false);
                      onDeleted(deleted);
                    },
                  })
                }
                disabled={remove.isPending}
              >
                {remove.isPending ? "正在删除…" : "确认删除"}
              </button>
              <button
                type="button"
                className="button button-secondary"
                onClick={() => {
                  setConfirming(false);
                  remove.reset();
                }}
                disabled={remove.isPending}
              >
                取消
              </button>
            </div>
          </div>
        ) : (
          <button
            type="button"
            className="button button-secondary"
            onClick={() => {
              remove.reset();
              setConfirming(true);
            }}
          >
            删除本场记录
          </button>
        )}
        {deleteError && (
          <p className={styles.error} role="alert">
            {deleteError}
          </p>
        )}
      </div>

      {!session.complete && (
        <p className={styles.incomplete} role="note">
          本场未收到有效完赛信号：{session.incompleteReason ?? "程序退出或用户停止接收。"} 已提交的圈与事件保留，不会补造完赛状态或后续圈。
        </p>
      )}

      <dl className={styles.facts}>
        <div><dt>天气</dt><dd>{session.weatherCode === null ? "未知" : weatherLabel(session.weatherCode)}</dd></div>
        <div><dt>气温 / 赛道温度</dt><dd>{session.airTemperatureC ?? "未知"}°C / {session.trackTemperatureC ?? "未知"}°C</dd></div>
        <div><dt>事件 / 原始段</dt><dd>{session.eventCount} 个事件 · {session.rawSegmentCount} 段</dd></div>
        <div><dt>结束时间</dt><dd>{session.endedAt ? dateTime(session.endedAt) : "未结束"}</dd></div>
      </dl>

      <section aria-labelledby="embedded-snapshot-title">
        <h3 id="embedded-snapshot-title">采集时内嵌副本</h3>
        {!snapshot ? (
          <p className={styles.hint}>
            本场未内嵌就绪方案/调教/策略副本（旧场次或关闭时未捕获）；不伪造“当时版本”。
          </p>
        ) : (
          <div className={styles.snapshotBlock}>
            {snapshot.notes.length > 0 && (
              <ul className={styles.snapshotNotes} aria-label="内嵌副本提示">
                {snapshot.notes.map((note, index) => (
                  <li key={index}>{note}</li>
                ))}
              </ul>
            )}
            {snapshot.readyPlan && (
              <p>
                内嵌就绪方案 · 修订 {snapshot.readyPlan.revision}（{snapshot.readyPlan.trackName} ·{" "}
                {snapshot.readyPlan.raceKind === "Sprint" ? "冲刺赛" : "正赛"} ·{" "}
                {snapshot.readyPlan.totalLaps} 圈 · {snapshot.readyPlan.isWet ? "湿地" : "干地"} · 调教 v
                {snapshot.readyPlan.setupVersionNumber} · 策略 v{snapshot.readyPlan.strategyVersionNumber}）
              </p>
            )}
            {snapshot.performance ? (
              <div>
                <h4>
                  内嵌车辆性能快照 v{snapshot.performance.versionNumber}（
                  {snapshot.performance.season} · {snapshot.performance.team}）
                </h4>
                <ul className={styles.snapshotList} aria-label="内嵌车辆性能快照">
                  <li>综合性能：{snapshot.performance.overall ?? "未知"}</li>
                  <li>空气动力：{snapshot.performance.aerodynamics ?? "未知"}</li>
                  <li>底盘：{snapshot.performance.chassis ?? "未知"}</li>
                  <li>动力单元：{snapshot.performance.powerUnit ?? "未知"}</li>
                  <li>耐用性：{snapshot.performance.reliability ?? "未知"}</li>
                </ul>
                <p className={styles.snapshotFoot}>
                  来源：{performanceSourceLabel(snapshot.performance.source)} · 轮次{" "}
                  {snapshot.performance.round} · 记录时间 {dateTime(snapshot.performance.createdAt)}
                  {snapshot.performance.lockedFields.length > 0
                    ? ` · 锁定分项：${snapshot.performance.lockedFields.map(performanceFieldLabel).join("、")}`
                    : " · 未锁定分项"}
                  。缺失分项保持未知，不补造数值。
                  {snapshot.performance.staleReason
                    ? `记录时已标过期：${snapshot.performance.staleReason}。`
                    : ""}
                </p>
              </div>
            ) : (
              <p className={styles.hint}>
                本场内嵌副本没有车辆性能快照记录（可能同性能开启、旧格式或引用不可用）；不伪造缺失性能数据。
              </p>
            )}
            {snapshot.setup && (
              <div>
                <h4>
                  内嵌调教副本 v{snapshot.setup.versionNumber}（
                  {snapshot.setup.orientation === "Race" ? "正赛" : "排位"} ·{" "}
                  {snapshot.setup.isWet ? "湿地" : "干地"}）
                </h4>
                <ul className={styles.snapshotList} aria-label="内嵌调教副本">
                  {snapshot.setup.suggestions.map((suggestion) => (
                    <li key={suggestion.parameter}>
                      {suggestion.name}：{suggestion.value}
                      {suggestion.locked ? "（已锁定）" : ""}
                      {suggestion.wouldHaveBeen !== null
                        ? `（引擎原本 ${suggestion.wouldHaveBeen}）`
                        : ""}
                    </li>
                  ))}
                </ul>
                <p className={styles.snapshotFoot}>
                  {snapshot.setup.catalogVersion} · {snapshot.setup.disclaimer}
                </p>
              </div>
            )}
            {snapshot.strategy && (
              <div>
                <h4>
                  内嵌策略副本 v{snapshot.strategy.versionNumber}（
                  {snapshot.strategy.raceKind === "Sprint" ? "冲刺赛" : "正赛"} ·{" "}
                  {snapshot.strategy.totalLaps} 圈 · {snapshot.strategy.isWet ? "湿地" : "干地"}）
                </h4>
                <p className={styles.snapshotFoot}>
                  主方案：{snapshot.strategy.primary.stopCount} 停 · 预计{" "}
                  {snapshot.strategy.primary.expectedTimeSeconds.toFixed(1)} 秒（区间{" "}
                  {snapshot.strategy.primary.lowTimeSeconds.toFixed(1)}–
                  {snapshot.strategy.primary.highTimeSeconds.toFixed(1)}）· 起手{" "}
                  {snapshot.strategy.primary.startingTyre}；备选：{snapshot.strategy.backup.stopCount} 停 ·
                  预计 {snapshot.strategy.backup.expectedTimeSeconds.toFixed(1)} 秒。倍率：
                  {snapshot.strategy.degradationSource}。{snapshot.strategy.disclaimer}
                </p>
              </div>
            )}
            {snapshot.racePlans.length > 0 && (
              <div>
                <h4>内嵌实时计划版本（{snapshot.racePlans.length}）</h4>
                <ol className={styles.snapshotList} aria-label="内嵌实时计划版本">
                  {snapshot.racePlans.map((plan) => (
                    <li key={plan.id}>
                      v{plan.versionNumber} · {racePlanStatusLabel(plan.status)} · {plan.headline} ·{" "}
                      {plan.source}/{plan.trigger} · {dateTime(plan.createdAt)} · 原因：{plan.reason}
                    </li>
                  ))}
                </ol>
              </div>
            )}
            <p className={styles.snapshotFoot}>
              以上为场次关闭时内嵌的本地副本；车库之后的修改或删除不会改变本场复盘。车辆性能快照按就绪方案引用内嵌（同性能开启或缺失时见提示）；AI
              赛后总结单独生成（见下），不写入关闭时内嵌副本。
            </p>
          </div>
        )}
      </section>

      <section aria-labelledby="plan-execution-title">
        <h3 id="plan-execution-title">计划与实际执行对照</h3>
        {!execution.hasPlan ? (
          <p className={styles.hint}>
            缺少内嵌策略副本，无法形成计划与实际执行对照；不推断执行结果。
          </p>
        ) : (
          <div className={styles.snapshotBlock}>
            <ul className={styles.snapshotList} aria-label="计划与实际执行对照">
              <li>
                计划进站：
                {execution.planned.length === 0
                  ? "无（0 停）"
                  : execution.planned
                      .map(
                        (plan) =>
                          `第 ${plan.lap} 圈（窗口第 ${plan.windowStart}–${plan.windowEnd} 圈）`,
                      )
                      .join("；")}
              </li>
              <li>
                观察进站：
                {execution.observed.length === 0
                  ? "未观察到"
                  : execution.observed.map((item) => `第 ${item.lap} 圈`).join("、")}
              </li>
              <li>
                进站次数：计划 {execution.plannedCount} 次，观察 {execution.observedCount} 次
              </li>
              {execution.planned.map((plan) => (
                <li key={plan.lap}>
                  窗口对照：第 {plan.windowStart}–{plan.windowEnd} 圈 {plan.hit ? "命中" : "未命中"}
                  （目标第 {plan.lap} 圈）
                </li>
              ))}
              {execution.outsideWindow.length > 0 && (
                <li>
                  计划窗口外观察到的进站：
                  {execution.outsideWindow.map((lap) => `第 ${lap} 圈`).join("、")}
                </li>
              )}
            </ul>
            <p className={styles.snapshotFoot}>
              {execution.basis === "event"
                ? "对照依据：遥测 PlayerPitEntry 事件（PitStatus 由 0 变为非 0 时的当前圈）；不是赛后官方进站统计。对照基准：场次关闭时内嵌的策略主方案，未重放实时计划改版时序。"
                : "对照依据：未发现 PlayerPitEntry 事件，由相邻已提交圈的轮胎配方变化或年龄重置推断；这不是专用进站事件，可能漏检。对照基准：场次关闭时内嵌的策略主方案，未重放实时计划改版时序。"}
            </p>
            {execution.incomplete && (
              <p className={styles.snapshotFoot}>
                场次未完成，执行对照不完整，不能据此判定计划未执行。
              </p>
            )}
            {execution.basis === "inferred" && !execution.hasLapRows && (
              <p className={styles.snapshotFoot}>
                没有可用于推断进站的圈记录；不补造进站。
              </p>
            )}
          </div>
        )}
      </section>

      <section aria-labelledby="review-summary-title">
        <h3 id="review-summary-title">赛后总结</h3>
        {reviewSummary ? (
          <div className={styles.snapshotBlock}>
            <p>
              <span
                className={`status-pill ${
                  reviewSummary.usedFallback ? "status-warning" : "status-ok"
                }`}
              >
                {reviewSummary.usedFallback ? "内置规则摘要（非 AI）" : "AI 生成"}
              </span>{" "}
              {reviewSummary.usedFallback
                ? "AI 不可用或未通过校验；以下为内置事实摘要。"
                : `模型：${reviewSummary.model ?? "未提供"} · 仅供参考。`}{" "}
              · {dateTime(reviewSummary.generatedAt)}
            </p>
            <p className={styles.reviewAnswer}>{reviewSummary.answer}</p>
            {reviewSummary.evidence.length > 0 && (
              <ul className={styles.snapshotList} aria-label="总结依据">
                {reviewSummary.evidence.map((item) => (
                  <li key={item.id}>
                    {item.id} · {item.source} · {item.quality} · {item.text}
                  </li>
                ))}
              </ul>
            )}
            {reviewSummary.error && reviewSummary.usedFallback && (
              <p className={styles.snapshotFoot}>降级原因：{reviewSummary.error}</p>
            )}
            {reviewSummary.limitations.length > 0 && (
              <ul className={styles.snapshotNotes} aria-label="总结局限">
                {reviewSummary.limitations.map((item, index) => (
                  <li key={index}>{item}</li>
                ))}
              </ul>
            )}
          </div>
        ) : (
          <p className={styles.hint}>
            尚未生成赛后总结；AI 不可用时会显示内置规则摘要（非 AI），不会编造未提供的数据。
          </p>
        )}
        {session.status === "Active" ? (
          <p className={styles.hint}>场次仍在记录，封存后可生成赛后总结。</p>
        ) : (
          <div className={styles.actions}>
            <button
              type="button"
              className="button button-secondary"
              disabled={generateSummary.isPending}
              onClick={() => generateSummary.mutate(session.id)}
            >
              {generateSummary.isPending
                ? "正在生成…"
                : reviewSummary
                  ? "重新生成总结"
                  : "生成赛后总结"}
            </button>
          </div>
        )}
        {summaryError && (
          <p className={styles.error} role="alert">
            {summaryError}
          </p>
        )}
      </section>

      <section aria-labelledby="lap-review-title">
        <h3 id="lap-review-title">逐圈记录（仅已提交）</h3>
        {detail.laps.length === 0 ? (
          <p className={styles.hint}>该场次没有已提交的有效圈。缺失分段、轮胎或燃油保持未知。</p>
        ) : (
          <div className={styles.tableWrap}>
            <table>
              <caption>逐圈圈速、有效性与轮胎燃油</caption>
              <thead><tr><th>圈</th><th>圈速</th><th>有效</th><th>轮胎 / 年龄</th><th>剩余燃油</th><th>提交时间</th></tr></thead>
              <tbody>
                {detail.laps.map((lap) => (
                  <tr key={lap.lapNumber}>
                    <th scope="row">{lap.lapNumber}</th>
                    <td>{formatLapMs(lap.lapTimeMs)}</td>
                    <td>{lap.valid ? "有效" : "无效"}</td>
                    <td>
                      {lap.actualTyreCompound === 0 && !lap.tyreCompoundName
                        ? "未知"
                        : lap.tyreCompoundName ?? tyreLabel(lap.actualTyreCompound)} · {lap.tyresAgeLaps} 圈
                    </td>
                    <td>{lap.fuelRemainingKg === null ? "未知" : `${lap.fuelRemainingKg.toFixed(1)} kg`}</td>
                    <td>{dateTime(lap.completedAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <div className={styles.detailGrid}>
        <section aria-labelledby="event-review-title">
          <h3 id="event-review-title">关键事件</h3>
          {detail.events.length === 0 ? (
            <p className={styles.hint}>暂无已提交事件。</p>
          ) : (
            <ol className={styles.events}>
              {detail.events.map((item) => (
                <li key={item.sequence}>
                  <span>{dateTime(item.occurredAt)}</span>
                  <strong>{item.type}</strong>
                  {item.detail && <small>{item.detail}</small>}
                </li>
              ))}
            </ol>
          )}
        </section>
        <section aria-labelledby="raw-review-title">
          <h3 id="raw-review-title">原始数据段（gzip JSONL）</h3>
          {detail.rawSegments.length === 0 ? (
            <p className={styles.hint}>还没有封存的原始段。</p>
          ) : (
            <ul className={styles.rawList}>
              {detail.rawSegments.map((segment) => (
                <li key={segment.index}>
                  <span>{segment.fileName}</span>
                  <small>{segment.frameCount} 帧 · {(segment.lengthBytes / 1024).toFixed(1)} KB</small>
                </li>
              ))}
            </ul>
          )}
        </section>
      </div>

      <p className={styles.snapshotNote}>
        本阶段历史已读取真实提交的圈、事件和原始段；关闭场次时已内嵌就绪方案、调教/策略副本、车辆性能快照（有引用时）与实时计划版本（见上）。AI
        赛后总结可在下方单独生成；AI 不可用时显示内置规则摘要（非 AI），因此此处不伪造未捕获内容。删除仅主机可执行且需页内确认；删除后画像与自动倍率将按剩余场次重建。
      </p>
    </section>
  );
}

export function HistoryPage({ isHost, csrfToken }: { isHost: boolean; csrfToken: string }) {
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [deleteNotice, setDeleteNotice] = useState<string | null>(null);
  const [gameFilter, setGameFilter] = useState("all");
  const [kindFilter, setKindFilter] = useState("all");
  const [weatherFilter, setWeatherFilter] = useState("all");
  const history = useHistory();
  const sessions = history.data?.sessions ?? [];
  const filtered = sessions.filter((session) => {
    const weather = session.weatherCode === null ? "unknown" : session.weatherCode >= 3 ? "wet" : "dry";
    return (gameFilter === "all" || session.game === gameFilter) &&
      (kindFilter === "all" || session.sessionType === kindFilter) &&
      (weatherFilter === "all" || weather === weatherFilter);
  });
  const selected = filtered.find((item) => item.id === selectedId) ?? filtered[0] ?? null;
  const detail = useHistoryDetail(selected?.id ?? null);

  return (
    <div className={styles.page}>
      <PageHeader
        eyebrow="ARCHIVE"
        title="历史"
        description="每场比赛独立归档，保留已提交的逐圈、关键事件与原始数据段。未正常结束的场次明确标记，旧场次不会自动删除。"
      />

      <div className={styles.filters} role="group" aria-label="历史筛选">
        <label htmlFor="history-game">游戏
          <select id="history-game" value={gameFilter} onChange={(event) => setGameFilter(event.target.value)}>
            <option value="all">全部游戏</option>
            <option value="F1_25">F1 25</option>
            <option value="F1_24">F1 24</option>
            <option value="F1_23">F1 23</option>
          </select>
        </label>
        <label htmlFor="history-kind">场次类型
          <select id="history-kind" value={kindFilter} onChange={(event) => setKindFilter(event.target.value)}>
            <option value="all">全部类型</option>
            <option value="正赛">正赛</option>
            <option value="排位">排位</option>
            <option value="练习">练习</option>
            <option value="冲刺排位">冲刺排位</option>
          </select>
        </label>
        <label htmlFor="history-weather">天气
          <select id="history-weather" value={weatherFilter} onChange={(event) => setWeatherFilter(event.target.value)}>
            <option value="all">全部天气</option>
            <option value="dry">干地</option>
            <option value="wet">湿地</option>
            <option value="unknown">未知天气</option>
          </select>
        </label>
      </div>

      {history.isLoading && <p role="status">正在读取本机历史记录…</p>}
      {history.isError && (
        <p className={styles.error} role="alert">
          无法读取历史记录。
          <button type="button" className="button button-secondary" onClick={() => void history.refetch()}>重试</button>
        </p>
      )}
      {history.data && history.data.diagnostics.length > 0 && (
        <p className={styles.warning} role="status">单场记录无法读取，原文件保留且不影响其他场次：{history.data.diagnostics[0]}</p>
      )}
      {deleteNotice && (
        <p className="status-pill status-ok" role="status">
          {deleteNotice}
        </p>
      )}

      {history.data && sessions.length === 0 && (
        <section className={`surface ${styles.empty}`} aria-labelledby="history-empty-title">
          <h2 id="history-empty-title">还没有比赛记录</h2>
          <p>完成一次练习、排位、冲刺赛或正赛后，场次会出现在这里。后台封存的未完成记录会明确标记，不会显示成正常完赛。</p>
        </section>
      )}

      {sessions.length > 0 && (
        <div className={styles.layout}>
          <section className={styles.list} aria-label="场次列表">
            {filtered.length === 0 && <p className={styles.hint}>当前筛选没有匹配场次。</p>}
            {filtered.map((item) => (
              <button
                key={item.id}
                type="button"
                className={item.id === selected?.id ? styles.itemActive : styles.item}
                aria-pressed={item.id === selected?.id}
                onClick={() => setSelectedId(item.id)}
              >
                <span className={styles.itemTop}>
                  <strong>{item.trackName}</strong>
                  <span className={statusClass(item.status)}>{statusLabel(item.status)}</span>
                </span>
                <span>{dateTime(item.startedAt)} · {gameLabel(item.game)} · {item.sessionType} · {item.raceLength}</span>
                <span className={styles.itemMeta}>
                  {item.weatherCode === null ? "天气未知" : weatherLabel(item.weatherCode)} · {item.committedLapCount} 圈 · {item.eventCount} 事件
                  {item.simulated ? " · 测试/模拟" : ""}
                </span>
              </button>
            ))}
          </section>
          <div>
            {detail.isLoading && <p role="status">正在读取单场复盘…</p>}
            {detail.isError && <p className={styles.error} role="alert">该场次的已提交资料无法读取。原文件保留，请查看诊断或从备份恢复。</p>}
            {detail.data && (
              <SessionDetail
                detail={detail.data}
                isHost={isHost}
                csrfToken={csrfToken}
                onDeleted={(deleted) => {
                  setDeleteNotice(
        `已删除比赛记录：${deleted.trackName} · 删除 ${deleted.lapsRemoved} 个已提交圈、${deleted.eventsRemoved} 个事件、${deleted.segmentsRemoved} 个原始段；${deleted.rateSummary}清理 ${deleted.racePlanVersionsRemoved ?? 0} 个实时计划版本。`,
                  );
                  setSelectedId(null);
                }}
              />
            )}
          </div>
        </div>
      )}
    </div>
  );
}
