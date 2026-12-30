import { useEffect, useMemo, useState, type FormEvent } from "react";
import { ApiRequestError } from "../api/client";
import type { GenerateStrategyRequest, StrategyPlanDto, StrategyVersionDto } from "../api/contracts";
import { useGenerateStrategy, useSaveStrategy } from "../api/queries";
import { useUiStore } from "../state/uiStore";
import { usePreparationStore } from "../state/preparationStore";
import { RatePanel } from "./RatePanel";
import styles from "./StrategyWorkbench.module.css";

const tracks = ["巴林国际赛道", "上海国际赛车场", "银石", "蒙扎", "新加坡滨海湾", "未收录测试赛道"];
const lapsFor: Record<GenerateStrategyRequest["raceLength"], number> = {
  FiveLaps: 5,
  Percent25: 20,
  Percent50: 40,
  Percent100: 80,
};

function optionalNumber(value: string): number | null {
  const trimmed = value.trim();
  if (!trimmed) return null;
  const parsed = Number(trimmed);
  return Number.isFinite(parsed) ? parsed : null;
}

function messageOf(error: unknown): string | null {
  if (error instanceof ApiRequestError) return `${error.message} ${error.nextAction}`;
  return error ? "操作未完成，请重试。" : null;
}

function timeText(seconds: number): string {
  const minutes = Math.floor(seconds / 60);
  const rest = seconds - minutes * 60;
  return minutes > 0 ? `${minutes}:${rest.toFixed(2).padStart(5, "0")}` : `${rest.toFixed(2)} 秒`;
}

function PlanCard({ plan }: { plan: StrategyPlanDto }) {
  return (
    <article className={styles.plan} aria-label={plan.role}>
      <header className={styles.planHeader}>
        <div>
          <h4>{plan.role}</h4>
          <p>{plan.stopCount === 0 ? "0 停" : `${plan.stopCount} 次进站`} · 起手 {plan.startingTyre}</p>
        </div>
        <span className="status-pill status-neutral">置信 {Math.round(plan.confidence * 100)}%</span>
      </header>
      <div className={styles.time}>
        <strong>{timeText(plan.expectedTimeSeconds)}</strong>
        <span>区间 {timeText(plan.lowTimeSeconds)} ～ {timeText(plan.highTimeSeconds)}</span>
      </div>
      <dl className={styles.planFacts}>
        <div><dt>轮胎序列</dt><dd>{plan.tyreTarget}</dd></div>
        <div><dt>进站窗口</dt><dd>{plan.pitWindows}</dd></div>
        <div><dt>燃油目标</dt><dd>{plan.fuelTarget}</dd></div>
        <div><dt>适用规则</dt><dd>{plan.ruleNotes}</dd></div>
        <div><dt>降雨预案</dt><dd>{plan.rainPlan}</dd></div>
        <div><dt>安全车 / VSC</dt><dd>{plan.safetyCarPlan}</dd></div>
      </dl>
      <p className={styles.rationale}>{plan.rationale}</p>
    </article>
  );
}

export function StrategyWorkbench({ csrfToken }: { csrfToken: string }) {
  const [trackName, setTrackName] = useState("巴林国际赛道");
  const [raceKind, setRaceKind] = useState<"Sprint" | "Race">("Race");
  const [raceLength, setRaceLength] = useState<GenerateStrategyRequest["raceLength"]>("Percent25");
  const [totalLaps, setTotalLaps] = useState("20");
  const [isWet, setIsWet] = useState(false);
  const [samePerformance, setSamePerformance] = useState<"Enabled" | "Unconfirmed">("Enabled");
  const [risk, setRisk] = useState<GenerateStrategyRequest["risk"]>("Balanced");
  const [preferenceRisk, setPreferenceRisk] = useState<GenerateStrategyRequest["preferenceRisk"]>("Balanced");
  const [preferencePriority, setPreferencePriority] = useState<GenerateStrategyRequest["preferencePriority"]>("Balanced");
  const [baseLap, setBaseLap] = useState("90");
  const [pitLoss, setPitLoss] = useState("22");
  const [fuelPerLap, setFuelPerLap] = useState("1.8");
  const [rate, setRate] = useState("");
  const [rateLow, setRateLow] = useState("");
  const [rateHigh, setRateHigh] = useState("");
  const [rateLocked, setRateLocked] = useState(true);
  const [preview, setPreview] = useState<StrategyVersionDto | null>(null);
  const [previewKey, setPreviewKey] = useState("");
  const [savedStrategyId, setSavedStrategyId] = useState<string | null>(null);
  const [savedVersion, setSavedVersion] = useState<StrategyVersionDto | null>(null);
  const generate = useGenerateStrategy(csrfToken);
  const save = useSaveStrategy(csrfToken, "F1_25", trackName);
  const setTrialBase = useUiStore((state) => state.setTrialBase);
  const request: GenerateStrategyRequest = useMemo(
    () => ({
      game: "F1_25",
      raceKind,
      raceLength,
      totalLaps: Number(totalLaps),
      isWet,
      trackName,
      samePerformance,
      performanceSeason: null,
      performanceTeam: null,
      performanceSnapshotId: null,
      risk,
      preferenceRisk,
      preferencePriority,
      baseLapSeconds: Number(baseLap),
      pitLaneLossSeconds: Number(pitLoss),
      fuelPerLapKg: optionalNumber(fuelPerLap),
      manualRateSeconds: optionalNumber(rate),
      manualRateLow: optionalNumber(rateLow),
      manualRateHigh: optionalNumber(rateHigh),
      manualRateLocked: rateLocked,
      strategyId: null,
    }),
    [raceKind, raceLength, totalLaps, isWet, trackName, samePerformance, risk, preferenceRisk, preferencePriority, baseLap, pitLoss, fuelPerLap, rate, rateLow, rateHigh, rateLocked],
  );
  const currentKey = JSON.stringify(request);
  const stale = preview !== null && previewKey !== currentKey;
  const rateFilled = [rate, rateLow, rateHigh].filter((value) => value.trim()).length;
  const rateIncomplete = rateFilled > 0 && rateFilled < 3;
  const inputInvalid = !Number.isFinite(request.totalLaps) || request.totalLaps < 2 ||
    !Number.isFinite(request.baseLapSeconds) || request.baseLapSeconds <= 0 || Number(pitLoss) < 0;
  const errorMessage = messageOf(generate.error ?? save.error);
  const setStrategyReadiness = usePreparationStore((state) => state.setStrategy);
  const strategySavedCurrent = savedVersion !== null && !stale;
  const strategyPerformanceReady = samePerformance === "Enabled";
  const strategyPerformanceLabel = strategyPerformanceReady
    ? "同性能开启；不引用车辆性能快照"
    : "同性能未确认（策略会被阻止）";

  useEffect(() => {
    setStrategyReadiness({
      trackName,
      raceKind,
      raceLength,
      isWet,
      samePerformance,
      savedCurrent: strategySavedCurrent,
      savedVersionNumber: savedVersion?.versionNumber ?? null,
      savedVersionId: savedVersion?.id ?? null,
      strategyId: savedVersion?.strategyId ?? null,
      totalLaps: request.totalLaps,
      performanceSnapshotId: request.performanceSnapshotId ?? null,
      performanceLabel: strategyPerformanceLabel,
      performanceReady: strategyPerformanceReady,
    });
  }, [
    trackName,
    raceKind,
    raceLength,
    isWet,
    samePerformance,
    strategySavedCurrent,
    savedVersion?.versionNumber,
    savedVersion?.id,
    savedVersion?.strategyId,
    request.totalLaps,
    request.performanceSnapshotId,
    strategyPerformanceLabel,
    strategyPerformanceReady,
    setStrategyReadiness,
  ]);

  const chooseLength = (value: GenerateStrategyRequest["raceLength"]) => {
    setRaceLength(value);
    setTotalLaps(String(lapsFor[value]));
  };
  const submitGenerate = (event: FormEvent) => {
    event.preventDefault();
    save.reset();
    generate.mutate(request, {
      onSuccess: (version) => {
        setPreview(version);
        setPreviewKey(currentKey);
        setSavedVersion(null);
      },
    });
  };
  const submitSave = () => {
    generate.reset();
    save.mutate(
      { ...request, strategyId: savedStrategyId },
      {
        onSuccess: (version) => {
          setPreview(version);
          setPreviewKey(currentKey);
          setSavedStrategyId(version.strategyId);
          setSavedVersion(version);
          setTrialBase({
            baseVersionId: version.id,
            strategyId: version.strategyId,
            versionNumber: version.versionNumber,
            trackName: version.trackName,
            request: { ...request, strategyId: version.strategyId },
          });
        },
      },
    );
  };

  return (
    <section id="strategy-workbench" className={`surface ${styles.workbench}`} aria-labelledby="strategy-workbench-title">
      <div className={styles.header}>
        <div>
          <p className="eyebrow">STRATEGY DESK · ENGINE BASELINE</p>
          <h2 id="strategy-workbench-title">比赛策略与主/备选</h2>
          <p>在可用进站次数与轮胎组合中按预计总时间排序。缺失损耗倍率时明确“暂无可靠数据”并放宽区间，不呈现假精确预测。</p>
        </div>
        <span className="status-pill status-warning">推算值 · 不保证成绩</span>
      </div>

      <form className={styles.form} onSubmit={submitGenerate}>
        <div className={styles.grid}>
          <label htmlFor="strategy-track">赛道
            <select id="strategy-track" value={trackName} onChange={(event) => setTrackName(event.target.value)}>
              {tracks.map((track) => <option key={track}>{track}</option>)}
            </select>
          </label>
          <label htmlFor="strategy-kind">赛制
            <select id="strategy-kind" value={raceKind} onChange={(event) => setRaceKind(event.target.value as "Sprint" | "Race")}>
              <option value="Race">正赛</option>
              <option value="Sprint">冲刺赛</option>
            </select>
          </label>
          <label htmlFor="strategy-length">赛程
            <select id="strategy-length" value={raceLength} onChange={(event) => chooseLength(event.target.value as GenerateStrategyRequest["raceLength"])}>
              <option value="FiveLaps">5 圈</option>
              <option value="Percent25">25%</option>
              <option value="Percent50">50%</option>
              <option value="Percent100">100%</option>
            </select>
          </label>
          <label htmlFor="strategy-laps">总圈数
            <input id="strategy-laps" type="number" min="2" value={totalLaps} onChange={(event) => setTotalLaps(event.target.value)} />
          </label>
          <label htmlFor="strategy-risk">风险偏好
            <select id="strategy-risk" value={risk} onChange={(event) => setRisk(event.target.value as typeof risk)}>
              <option value="Conservative">保守</option>
              <option value="Balanced">均衡</option>
              <option value="Aggressive">激进</option>
            </select>
          </label>
          <label htmlFor="strategy-pref-risk">驾驶取向
            <select id="strategy-pref-risk" value={preferenceRisk} onChange={(event) => setPreferenceRisk(event.target.value as typeof preferenceRisk)}>
              <option value="Conservative">保守</option>
              <option value="Balanced">均衡</option>
              <option value="Aggressive">激进</option>
            </select>
          </label>
          <label htmlFor="strategy-pref-priority">首要目标
            <select id="strategy-pref-priority" value={preferencePriority} onChange={(event) => setPreferencePriority(event.target.value as typeof preferencePriority)}>
              <option value="Balanced">均衡</option>
              <option value="Tyres">优先保胎</option>
              <option value="Fuel">优先省油</option>
            </select>
          </label>
          <label htmlFor="strategy-same">同性能
            <select id="strategy-same" value={samePerformance} onChange={(event) => setSamePerformance(event.target.value as "Enabled" | "Unconfirmed")}>
              <option value="Enabled">开启（差异不入算）</option>
              <option value="Unconfirmed">未确认（会被阻止）</option>
            </select>
          </label>
          <label htmlFor="strategy-base">基准圈速（秒）
            <input id="strategy-base" inputMode="decimal" value={baseLap} onChange={(event) => setBaseLap(event.target.value)} />
          </label>
          <label htmlFor="strategy-pit">进站损失（秒）
            <input id="strategy-pit" inputMode="decimal" value={pitLoss} onChange={(event) => setPitLoss(event.target.value)} />
          </label>
          <label htmlFor="strategy-fuel">每圈油耗（kg，可空）
            <input id="strategy-fuel" inputMode="decimal" value={fuelPerLap} onChange={(event) => setFuelPerLap(event.target.value)} placeholder="未知" />
          </label>
          <label className={styles.check} htmlFor="strategy-wet">
            <input id="strategy-wet" type="checkbox" checked={isWet} onChange={(event) => setIsWet(event.target.checked)} />
            湿地条件
          </label>
        </div>

        <fieldset className={styles.rateFieldset}>
          <legend>手动损耗倍率（秒/圈，三值同时留空表示无可靠数据）</legend>
          <label htmlFor="rate-seconds">中心值<input id="rate-seconds" inputMode="decimal" value={rate} onChange={(event) => setRate(event.target.value)} placeholder="未知" /></label>
          <label htmlFor="rate-low">下限<input id="rate-low" inputMode="decimal" value={rateLow} onChange={(event) => setRateLow(event.target.value)} placeholder="未知" /></label>
          <label htmlFor="rate-high">上限<input id="rate-high" inputMode="decimal" value={rateHigh} onChange={(event) => setRateHigh(event.target.value)} placeholder="未知" /></label>
          <label className={styles.check} htmlFor="rate-locked">
            <input id="rate-locked" type="checkbox" checked={rateLocked} onChange={(event) => setRateLocked(event.target.checked)} />
            锁定手动倍率
          </label>
        </fieldset>

        <p className={styles.hint}>
          关闭同性能并引用车辆性能快照的能力已在后端 API 实现；当前界面开放“开启/未确认”，不提供无性能引用的关闭选项。
        </p>
        {(rateIncomplete || inputInvalid) && (
          <p className={styles.notice} role="status">
            {rateIncomplete ? "手动倍率必须同时填写中心值、下限和上限，或全部留空。" : "请检查总圈数（至少 2）、基准圈速（正数）与进站损失（非负）。"}
          </p>
        )}
        {errorMessage && <p className={styles.error} role="alert">{errorMessage}</p>}
        <div className={styles.actions}>
          <button type="submit" className="button button-primary" disabled={generate.isPending || rateIncomplete || inputInvalid}>
            {generate.isPending ? "正在搜索方案…" : "生成主/备选策略"}
          </button>
        </div>
      </form>

      <RatePanel
        csrfToken={csrfToken}
        trackName={trackName}
        raceLength={raceLength}
        isWet={isWet}
      />

      {preview && (
        <div className={styles.result}>
          <div className={styles.resultHeader}>
            <div>
              <h3>
                {preview.raceKind === "Sprint" ? "冲刺赛" : "正赛"} · {preview.totalLaps} 圈 · {preview.isWet ? "湿地" : "干地"}
              </h3>
              <p>{preview.explanation}</p>
            </div>
            <span className={`status-pill ${preview.degradationReliable ? "status-info" : "status-warning"}`}>
              倍率：{preview.degradationSource}
            </span>
          </div>
          <p className={styles.rateReason}>{preview.degradationReason}</p>
          {stale && <p className={styles.notice} role="status">输入已变化，这份策略预览已过期。请重新生成后再保存。</p>}
          {preview.missingBasis.length > 0 && (
            <ul className={styles.missing}>
              {preview.missingBasis.map((item) => <li key={item}>{item}</li>)}
            </ul>
          )}
          <div className={styles.plans}>
            <PlanCard plan={preview.primary} />
            <PlanCard plan={preview.backup} />
          </div>
          <div className={styles.saveBar}>
            <button type="button" className="button button-primary" onClick={submitSave} disabled={save.isPending || stale}>
              {save.isPending ? "正在保存…" : "保存为新策略版本"}
            </button>
            {savedVersion && (
              <span className="status-pill status-ok" role="status">
                已保存 {savedVersion.strategyId.slice(0, 8)}… · 版本 {savedVersion.versionNumber}
                {savedVersion.parentVersionId ? " · 保留父版本" : ""}
              </span>
            )}
          </div>
          {savedVersion && (
            <p className={styles.hint} role="status">
              工程师面板已将该版本设为试算基准（版本 {savedVersion.versionNumber}）。后续提问会基于这个已保存版本试算；输入再次修改不会自动改变基准。
            </p>
          )}
          <p className={styles.disclaimer}>{preview.disclaimer}</p>
          <p className={styles.hint}>PitWall 只调整自己的建议，不会操作游戏。</p>
        </div>
      )}
    </section>
  );
}
