import { useEffect, useState, type FormEvent } from "react";
import { ApiRequestError } from "../api/client";
import type { GenerateStrategyRequest, LearnedDegradationRateDto } from "../api/contracts";
import {
  useBootstrap,
  useClearManualRate,
  useRecomputeRates,
  useSaveManualRate,
  useTrackRates,
} from "../api/queries";
import styles from "./RatePanel.module.css";

const raceLengthLabels: Record<GenerateStrategyRequest["raceLength"], string> = {
  FiveLaps: "5 圈",
  Percent25: "25%",
  Percent50: "50%",
  Percent100: "100%",
};

function messageOf(error: unknown): string | null {
  if (error instanceof ApiRequestError) return `${error.message} ${error.nextAction}`;
  return error ? "操作未完成，请重试。" : null;
}

function rateText(value: number): string {
  return value.toFixed(3);
}

function rangeText(low: number, high: number): string {
  return `${low.toFixed(3)}–${high.toFixed(3)}`;
}

function scopeSummary(scope: LearnedDegradationRateDto): string {
  const name = scope.compound ?? "All";
  return scope.reliable && scope.secondsPerLap !== null
    ? `${name}：${rateText(scope.secondsPerLap)}（${rangeText(scope.low, scope.high)}）秒/圈 · ${scope.sampleStints} stint / ${scope.sampleLaps} 圈`
    : `${name}：暂无可靠数据（${scope.sampleStints} stint / ${scope.sampleLaps} 圈）`;
}

export function RatePanel({
  csrfToken,
  trackName,
  raceLength,
  isWet,
}: {
  csrfToken: string;
  trackName: string;
  raceLength: GenerateStrategyRequest["raceLength"];
  isWet: boolean;
}) {
  const bootstrap = useBootstrap();
  const isHost = bootstrap.data?.isHost === true;
  const ratesQuery = useTrackRates("F1_25", trackName);
  const saveManual = useSaveManualRate(csrfToken, "F1_25", trackName);
  const clearManual = useClearManualRate(csrfToken, "F1_25", trackName);
  const recompute = useRecomputeRates(csrfToken, "F1_25", trackName);
  const [seconds, setSeconds] = useState("");
  const [low, setLow] = useState("");
  const [high, setHigh] = useState("");
  const [locked, setLocked] = useState(true);
  const [message, setMessage] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const revision = ratesQuery.data?.revision;

  useEffect(() => {
    if (!ratesQuery.data) return;
    setSeconds(ratesQuery.data.manual ? ratesQuery.data.manual.secondsPerLap.toFixed(3) : "");
    setLow(ratesQuery.data.manual ? ratesQuery.data.manual.low.toFixed(3) : "");
    setHigh(ratesQuery.data.manual ? ratesQuery.data.manual.high.toFixed(3) : "");
    setLocked(ratesQuery.data.manual ? ratesQuery.data.manual.locked : true);
  }, [revision]);

  useEffect(() => {
    setMessage(null);
    setActionError(null);
  }, [trackName]);

  if (ratesQuery.isLoading) {
    return (
      <section className={`surface ${styles.panel}`} aria-labelledby="rate-panel-title">
        <h2 id="rate-panel-title">赛道损耗倍率</h2>
        <p role="status">正在读取赛道倍率…</p>
      </section>
    );
  }

  if (ratesQuery.isError || !ratesQuery.data) {
    return (
      <section className={`surface ${styles.panel}`} aria-labelledby="rate-panel-title">
        <h2 id="rate-panel-title">赛道损耗倍率</h2>
        <p role="alert">
          无法读取赛道倍率。
          <button type="button" className="button button-secondary" onClick={() => void ratesQuery.refetch()}>
            重试
          </button>
        </p>
      </section>
    );
  }

  const data = ratesQuery.data;
  const label = raceLengthLabels[raceLength];
  const applicable = data.automatic.filter(
    (scope) => scope.raceLength === label && scope.isWet === isWet,
  );
  const overall = applicable.find((scope) => scope.compound === null) ?? null;
  const compoundScopes = applicable.filter((scope) => scope.compound !== null);
  const manual = data.manual;
  const reliableAuto = overall?.reliable === true && overall.secondsPerLap !== null;
  const effectiveLabel = manual
    ? `当前生效：手动倍率${manual.locked ? " · 已锁定" : ""}`
    : reliableAuto
      ? "当前生效：自动学习"
      : "当前生效：暂无可靠数据";

  const trimNumbers = [seconds, low, high].map((value) => value.trim());
  const filled = trimNumbers.every((value) => value !== "");
  const parsed = trimNumbers.map((value) => Number(value));
  const numeric = parsed.every((value) => Number.isFinite(value));
  const valid =
    numeric &&
    parsed[0] >= 0 &&
    parsed[0] <= 0.5 &&
    parsed[1] >= 0 &&
    parsed[1] <= parsed[0] &&
    parsed[0] <= parsed[2] &&
    parsed[2] <= 0.5;
  const manualCanSave = isHost && filled && valid && !saveManual.isPending;
  const errorMessage =
    messageOf(ratesQuery.error) ?? messageOf(saveManual.error) ?? messageOf(clearManual.error) ?? messageOf(recompute.error);

  const submitManual = (event: FormEvent) => {
    event.preventDefault();
    if (!manualCanSave) return;
    setMessage(null);
    setActionError(null);
    saveManual.mutate(
      {
        game: "F1_25",
        trackName,
        revision: data.revision,
        secondsPerLap: parsed[0],
        low: parsed[1],
        high: parsed[2],
        locked,
      },
      {
        onSuccess: (next) =>
          setMessage(
            `赛道手动倍率已保存（${next.manual?.locked ? "已锁定" : "未锁定"}）；策略手动倍率三值留空时会采用它。`,
          ),
        onError: (error) => setActionError(messageOf(error) ?? "保存未完成，请重试。"),
      },
    );
  };

  const submitClear = () => {
    setMessage(null);
    setActionError(null);
    clearManual.mutate(
      { game: "F1_25", trackName, revision: data.revision },
      {
        onSuccess: () => setMessage("已清除赛道手动倍率；当前由自动范围或“暂无可靠数据”接管。"),
        onError: (error) => setActionError(messageOf(error) ?? "清除未完成，请重试。"),
      },
    );
  };

  const submitRecompute = () => {
    setMessage(null);
    setActionError(null);
    recompute.mutate(
      { game: "F1_25", trackName },
      {
        onSuccess: (result) =>
          setMessage(
            `重新学习完成：扫描 ${result.sessionsScanned} 场，可用 ${result.sessionsEligible} 场，得到 ${result.learned.length} 个范围。`,
          ),
        onError: (error) => setActionError(messageOf(error) ?? "重新学习未完成，请重试。"),
      },
    );
  };

  return (
    <section className={`surface ${styles.panel}`} aria-labelledby="rate-panel-title">
      <div className={styles.header}>
        <div>
          <p className="eyebrow">DEGRADATION RATE · TRACK</p>
          <h2 id="rate-panel-title">赛道损耗倍率</h2>
          <p>
            手动倍率优先于自动学习；自动倍率只从已结束、非模拟的正赛类场次中可比 stint 计算。样本不足时明确“暂无可靠数据”，不编造精确值。
          </p>
        </div>
        <span className={`status-pill ${manual || reliableAuto ? "status-ok" : "status-warning"}`}>
          {effectiveLabel}
        </span>
      </div>

      <div className={styles.summary}>
        {manual ? (
          <p>
            手动值 {rateText(manual.secondsPerLap)}（{rangeText(manual.low, manual.high)}）秒/圈，修订 {data.revision}。
            未显式填写手动倍率的策略会采用它；{manual.locked ? "已锁定，自动学习不会覆盖。" : "当前未锁定。"}
          </p>
        ) : reliableAuto && overall?.secondsPerLap !== null && overall !== null ? (
          <p>
            自动值 {rateText(overall.secondsPerLap)}（{rangeText(overall.low, overall.high)}）秒/圈。
          </p>
        ) : (
          <p>当前范围暂无可靠自动倍率；样本数量、证据与原因见下方。</p>
        )}
        <p className={styles.scopeLine}>
          当前范围：{label} · {isWet ? "湿地" : "干地"}（赛道 {trackName}）
        </p>
      </div>

      <div className={styles.details}>
        <h3>自动学习（{label} · {isWet ? "湿地" : "干地"}）</h3>
        {overall ? (
          <>
            <p className={styles.reason}>{overall.reason}</p>
            <p className={styles.meta}>
              方法 {overall.methodVersion} · 计算于 {new Date(overall.computedAt).toLocaleString("zh-CN", { hour12: false })}
            </p>
            {overall.evidence.length > 0 && (
              <ul className={styles.evidence} aria-label="自动倍率证据">
                {overall.evidence.slice(0, 8).map((item) => (
                  <li key={`${item.sessionId}-${item.stintIndex}`}>
                    场次 {item.sessionId.slice(0, 8)}… · stint {item.stintIndex}（L{item.startLap}–{item.endLap}）· 干净圈{" "}
                    {item.cleanLaps.join(", ")} · {rateText(item.secondsPerLap)} 秒/圈
                  </li>
                ))}
              </ul>
            )}
            {compoundScopes.length > 0 && (
              <ul className={styles.scopes} aria-label="配方范围">
                {compoundScopes.map((scope) => (
                  <li key={scope.scopeKey}>{scopeSummary(scope)}</li>
                ))}
              </ul>
            )}
            <details className={styles.limitations}>
              <summary>方法与局限</summary>
              <ul>
                {overall.limitations.map((item) => (
                  <li key={item}>{item}</li>
                ))}
              </ul>
            </details>
          </>
        ) : (
          <p>
            当前赛程与干湿范围没有自动学习记录；还没有匹配当前赛程与干湿的自动学习结果。
            主机可点击“重新学习倍率”从已结束真实场次重新计算。
          </p>
        )}
        {data.automatic.length > applicable.length && (
          <p className={styles.meta}>还有 {data.automatic.length - applicable.length} 个其他赛程/干湿范围，未显示在当前策略输入下。</p>
        )}
        {data.diagnostics.length > 0 && (
          <p className={styles.diagnostics} role="status">
            有 {data.diagnostics.length} 个自动倍率记录损坏，已隔离并保留原文件；其余范围仍可使用。
          </p>
        )}
      </div>

      {isHost ? (
        <form className={styles.form} onSubmit={submitManual}>
          <h3>手动倍率与重新学习（仅主机）</h3>
          <div className={styles.fields}>
            <label htmlFor="rate-manual-seconds">
              赛道手动倍率中心值（秒/圈）
              <input
                id="rate-manual-seconds"
                inputMode="decimal"
                value={seconds}
                onChange={(event) => setSeconds(event.target.value)}
                placeholder="例如 0.05"
              />
            </label>
            <label htmlFor="rate-manual-low">
              赛道手动倍率下限
              <input
                id="rate-manual-low"
                inputMode="decimal"
                value={low}
                onChange={(event) => setLow(event.target.value)}
                placeholder="例如 0.04"
              />
            </label>
            <label htmlFor="rate-manual-high">
              赛道手动倍率上限
              <input
                id="rate-manual-high"
                inputMode="decimal"
                value={high}
                onChange={(event) => setHigh(event.target.value)}
                placeholder="例如 0.06"
              />
            </label>
          </div>
          <label className={styles.check} htmlFor="rate-manual-locked">
            <input
              id="rate-manual-locked"
              type="checkbox"
              checked={locked}
              onChange={(event) => setLocked(event.target.checked)}
            />
            锁定赛道手动倍率
          </label>
          {filled && !valid && (
            <p className={styles.validation} role="status">
              手动倍率必须为 0～0.5 秒/圈，且下限 ≤ 中心值 ≤ 上限。
            </p>
          )}
          {message && <p className="status-pill status-ok" role="status">{message}</p>}
          {(actionError ?? errorMessage) && (
            <p className={styles.error} role="alert">{actionError ?? errorMessage}</p>
          )}
          <div className={styles.actions}>
            <button type="submit" className="button button-primary" disabled={!manualCanSave}>
              {saveManual.isPending ? "正在保存…" : "保存赛道手动倍率"}
            </button>
            {manual && (
              <button
                type="button"
                className="button button-secondary"
                disabled={clearManual.isPending}
                onClick={submitClear}
              >
                {clearManual.isPending ? "正在清除…" : "清除赛道手动倍率"}
              </button>
            )}
            <button
              type="button"
              className="button button-secondary"
              disabled={recompute.isPending}
              onClick={submitRecompute}
            >
              {recompute.isPending ? "正在重新学习…" : "重新学习倍率"}
            </button>
          </div>
          <small className={styles.note}>
            保存的赛道手动倍率会在策略工作台的“手动损耗倍率”三值留空时自动采用；锁定后自动学习永不覆盖。
            重新学习只更新自动范围，不会改写手动值或锁定。
          </small>
        </form>
      ) : (
        <p className={styles.remoteNote}>
          赛道手动倍率保存、清除与重新学习仅主机可用；当前设备只读。
        </p>
      )}
    </section>
  );
}
