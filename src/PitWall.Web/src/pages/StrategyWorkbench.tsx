import { useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { ApiRequestError } from "../api/client";
import type { GameTitle, GenerateStrategyRequest, StrategyPlanDto, StrategyVersionDto } from "../api/contracts";
import { useGenerateStrategy, useSaveStrategy } from "../api/queries";
import { useUiStore } from "../state/uiStore";
import { usePreparationStore } from "../state/preparationStore";
import { useTrackContext } from "../state/trackContext";
import { TrackSelector } from "../ui/TrackSelector";
import { RatePanel } from "./RatePanel";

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

function PlanCard({ plan, recommended = false }: { plan: StrategyPlanDto; recommended?: boolean }) {
  return (
    <article className={`plan-card ${recommended ? "best" : ""}`} aria-label={plan.role}>
      <div className="plan-card-head">
        <div>
          <div className="label">
            {plan.role}
            {recommended && <span className="badge good" style={{ marginLeft: 6 }}>主方案</span>}
          </div>
          <div className="meta">
            {plan.stopCount === 0 ? "0 停" : `${plan.stopCount} 次进站`} · 起手 {plan.startingTyre}
          </div>
        </div>
        <div className="plan-time">
          {timeText(plan.expectedTimeSeconds)}
          <small>区间 {timeText(plan.lowTimeSeconds)} ～ {timeText(plan.highTimeSeconds)}</small>
        </div>
      </div>
      <div className="plan-stats">
        <div className="plan-stat">
          <div className="k">置信度</div>
          <div className="v mono">{Math.round(plan.confidence * 100)}%</div>
        </div>
        <div className="plan-stat">
          <div className="k">进站次数</div>
          <div className="v mono">{plan.stopCount}</div>
        </div>
        <div className="plan-stat">
          <div className="k">轮胎序列</div>
          <div className="v">{plan.tyreTarget}</div>
        </div>
        <div className="plan-stat">
          <div className="k">进站窗口</div>
          <div className="v">{plan.pitWindows}</div>
        </div>
      </div>
      <div className="data-list">
        <div className="data-row"><span className="k">燃油目标</span><span className="v">{plan.fuelTarget}</span></div>
        <div className="data-row"><span className="k">适用规则</span><span className="v">{plan.ruleNotes}</span></div>
        <div className="data-row"><span className="k">降雨预案</span><span className="v">{plan.rainPlan}</span></div>
        <div className="data-row"><span className="k">安全车 / VSC</span><span className="v">{plan.safetyCarPlan}</span></div>
      </div>
      <p className="muted" style={{ fontSize: 11, lineHeight: 1.6 }}>{plan.rationale}</p>
    </article>
  );
}

export function StrategyWorkbench({ csrfToken, game }: { csrfToken: string; game: GameTitle }) {
  const trackContext = useTrackContext(game);
  const trackName = trackContext.trackName ?? "";
  const setTrackName = trackContext.setTrackName;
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
  const save = useSaveStrategy(csrfToken, game, trackName);
  const setTrialBase = useUiStore((state) => state.setTrialBase);
  const request: GenerateStrategyRequest = useMemo(
    () => ({
      game,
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
    [game, raceKind, raceLength, totalLaps, isWet, trackName, samePerformance, risk, preferenceRisk, preferencePriority, baseLap, pitLoss, fuelPerLap, rate, rateLow, rateHigh, rateLocked],
  );
  const currentKey = JSON.stringify(request);
  const stale = preview !== null && previewKey !== currentKey;
  const rateFilled = [rate, rateLow, rateHigh].filter((value) => value.trim()).length;
  const rateIncomplete = rateFilled > 0 && rateFilled < 3;
  const inputInvalid = !Number.isFinite(request.totalLaps) || request.totalLaps < 2 ||
    !Number.isFinite(request.baseLapSeconds) || request.baseLapSeconds <= 0 || Number(pitLoss) < 0 ||
    trackName.trim() === "";
  const errorMessage = messageOf(generate.error ?? save.error);
  const setStrategyReadiness = usePreparationStore((state) => state.setStrategy);
  const strategySavedCurrent = savedVersion !== null && !stale;
  const strategyPerformanceReady = samePerformance === "Enabled";
  const strategyPerformanceLabel = strategyPerformanceReady
    ? "同性能开启；不引用车辆性能快照"
    : "同性能未确认（策略会被阻止）";

  useEffect(() => {
    setStrategyReadiness({
      game,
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
    game,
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

  const previousTrack = useRef<string | null>(null);
  useEffect(() => {
    if (previousTrack.current !== null && previousTrack.current !== trackName) {
      setPreview(null);
      setPreviewKey("");
      setSavedStrategyId(null);
      setSavedVersion(null);
    }
    previousTrack.current = trackName;
  }, [trackName]);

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
    <section id="strategy-workbench" aria-labelledby="strategy-workbench-title">
      <h2 id="strategy-workbench-title" className="sr-only">比赛策略与主/备选</h2>
      <div className="plan-layout">
        <div className="card">
          <div className="card-head">
            <div>
              <span className="eyebrow">STRATEGY DESK · ENGINE BASELINE</span>
              <h3 style={{ marginTop: 4 }}>策略参数</h3>
              <div className="sub">轮胎、燃油、进站与天气</div>
            </div>
            <span className="badge info">INPUT</span>
          </div>
          <form id="strategy-generate-form" className="card-body plan-form" onSubmit={submitGenerate}>
            <div className="form-grid">
              <TrackSelector
                id="strategy-track"
                game={game}
                trackName={trackContext.trackName}
                tracks={trackContext.tracks}
                onChange={setTrackName}
              />
              <label className="field" htmlFor="strategy-kind">
                赛制
                <select id="strategy-kind" className="select" value={raceKind} onChange={(event) => setRaceKind(event.target.value as "Sprint" | "Race")}>
                  <option value="Race">正赛</option>
                  <option value="Sprint">冲刺赛</option>
                </select>
              </label>
              <label className="field" htmlFor="strategy-length">
                赛程
                <select id="strategy-length" className="select" value={raceLength} onChange={(event) => chooseLength(event.target.value as GenerateStrategyRequest["raceLength"])}>
                  <option value="FiveLaps">5 圈</option>
                  <option value="Percent25">25%</option>
                  <option value="Percent50">50%</option>
                  <option value="Percent100">100%</option>
                </select>
              </label>
              <label className="field" htmlFor="strategy-laps">
                总圈数
                <input id="strategy-laps" className="input mono" type="number" min="2" value={totalLaps} onChange={(event) => setTotalLaps(event.target.value)} />
              </label>
              <label className="field" htmlFor="strategy-risk">
                风险偏好
                <select id="strategy-risk" className="select" value={risk} onChange={(event) => setRisk(event.target.value as typeof risk)}>
                  <option value="Conservative">保守</option>
                  <option value="Balanced">均衡</option>
                  <option value="Aggressive">激进</option>
                </select>
              </label>
              <label className="field" htmlFor="strategy-pref-risk">
                驾驶取向
                <select id="strategy-pref-risk" className="select" value={preferenceRisk} onChange={(event) => setPreferenceRisk(event.target.value as typeof preferenceRisk)}>
                  <option value="Conservative">保守</option>
                  <option value="Balanced">均衡</option>
                  <option value="Aggressive">激进</option>
                </select>
              </label>
              <label className="field" htmlFor="strategy-pref-priority">
                首要目标
                <select id="strategy-pref-priority" className="select" value={preferencePriority} onChange={(event) => setPreferencePriority(event.target.value as typeof preferencePriority)}>
                  <option value="Balanced">均衡</option>
                  <option value="Tyres">优先保胎</option>
                  <option value="Fuel">优先省油</option>
                </select>
              </label>
              <label className="field" htmlFor="strategy-same">
                同性能
                <select id="strategy-same" className="select" value={samePerformance} onChange={(event) => setSamePerformance(event.target.value as "Enabled" | "Unconfirmed")}>
                  <option value="Enabled">开启（差异不入算）</option>
                  <option value="Unconfirmed">未确认（会被阻止）</option>
                </select>
              </label>
              <label className="field" htmlFor="strategy-base">
                基准圈速（秒）
                <input id="strategy-base" className="input mono" inputMode="decimal" value={baseLap} onChange={(event) => setBaseLap(event.target.value)} />
              </label>
              <label className="field" htmlFor="strategy-pit">
                进站损失（秒）
                <input id="strategy-pit" className="input mono" inputMode="decimal" value={pitLoss} onChange={(event) => setPitLoss(event.target.value)} />
              </label>
              <label className="field" htmlFor="strategy-fuel">
                每圈油耗（kg，可空）
                <input id="strategy-fuel" className="input mono" inputMode="decimal" value={fuelPerLap} onChange={(event) => setFuelPerLap(event.target.value)} placeholder="未知" />
              </label>
              <label className="row" htmlFor="strategy-wet" style={{ gap: 8, fontSize: 11, alignSelf: "end", minHeight: 34 }}>
                <span className="switch">
                  <input id="strategy-wet" type="checkbox" checked={isWet} onChange={(event) => setIsWet(event.target.checked)} />
                  <span />
                </span>
                湿地条件
              </label>
            </div>

            <fieldset style={{ border: 0, padding: 0, margin: 0, display: "grid", gap: 8 }}>
              <legend className="muted" style={{ fontSize: 10.5 }}>手动损耗倍率（秒/圈，三值同时留空表示无可靠数据）</legend>
              <div className="form-grid" style={{ display: "grid", gridTemplateColumns: "repeat(4, minmax(0, 1fr))", gap: 8 }}>
                <label className="field" htmlFor="rate-seconds">中心值<input id="rate-seconds" className="input mono" inputMode="decimal" value={rate} onChange={(event) => setRate(event.target.value)} placeholder="未知" /></label>
                <label className="field" htmlFor="rate-low">下限<input id="rate-low" className="input mono" inputMode="decimal" value={rateLow} onChange={(event) => setRateLow(event.target.value)} placeholder="未知" /></label>
                <label className="field" htmlFor="rate-high">上限<input id="rate-high" className="input mono" inputMode="decimal" value={rateHigh} onChange={(event) => setRateHigh(event.target.value)} placeholder="未知" /></label>
                <label className="row" htmlFor="rate-locked" style={{ gap: 6, fontSize: 11, alignSelf: "end", minHeight: 34 }}>
                  <input id="rate-locked" type="checkbox" checked={rateLocked} onChange={(event) => setRateLocked(event.target.checked)} />
                  锁定手动倍率
                </label>
              </div>
            </fieldset>

            <p className="dim" style={{ fontSize: 10.5, lineHeight: 1.6 }}>
              关闭同性能并引用车辆性能快照的能力已在后端 API 实现；当前界面开放“开启/未确认”，不提供无性能引用的关闭选项。
            </p>
            {(rateIncomplete || inputInvalid) && (
              <p className="notice warn" role="status">
                {trackName.trim() === ""
                  ? "请先选择当前游戏的赛道。"
                  : rateIncomplete
                    ? "手动倍率必须同时填写中心值、下限和上限，或全部留空。"
                    : "请检查总圈数（至少 2）、基准圈速（正数）与进站损失（非负）。"}
              </p>
            )}
            {errorMessage && <p className="notice bad" role="alert">{errorMessage}</p>}
            <button type="submit" className="btn btn-primary" style={{ width: "100%" }} disabled={generate.isPending || rateIncomplete || inputInvalid}>
              {generate.isPending ? "正在搜索方案…" : "生成主/备选策略"}
            </button>
            <p className="notice">
              在可用进站次数与轮胎组合中按预计总时间排序。缺失损耗倍率时明确“暂无可靠数据”并放宽区间，不呈现假精确预测。
            </p>
          </form>
        </div>

        <div className="stack">
          {preview ? (
            <div className="card" aria-label="比赛策略结果">
              <div className="card-head">
                <div>
                  <span className="eyebrow">STRATEGY RESULT</span>
                  <h3 style={{ marginTop: 4 }}>
                    {preview.raceKind === "Sprint" ? "冲刺赛" : "正赛"} · {preview.totalLaps} 圈 · {preview.isWet ? "湿地" : "干地"}
                  </h3>
                  <div className="sub">{preview.explanation}</div>
                </div>
                <span className={`badge ${preview.degradationReliable ? "info" : "warn"}`}>
                  倍率：{preview.degradationSource}
                </span>
              </div>
              <div className="card-body stack-sm">
                <p className="muted" style={{ fontSize: 11.5, lineHeight: 1.6 }}>{preview.degradationReason}</p>
                {stale && <p className="notice warn" role="status">输入已变化，这份策略预览已过期。请重新生成后再保存。</p>}
                {preview.missingBasis.length > 0 && (
                  <ul className="missing">
                    {preview.missingBasis.map((item) => <li key={item}>{item}</li>)}
                  </ul>
                )}
                <div className="plan-cards">
                  <PlanCard plan={preview.primary} recommended />
                  <PlanCard plan={preview.backup} />
                </div>
                <div className="saveBar">
                  <button type="button" className="btn btn-primary" onClick={submitSave} disabled={save.isPending || stale}>
                    {save.isPending ? "正在保存…" : "保存为新策略版本"}
                  </button>
                  {savedVersion && (
                    <span className="badge good" role="status">
                      已保存 {savedVersion.strategyId.slice(0, 8)}… · 版本 {savedVersion.versionNumber}
                      {savedVersion.parentVersionId ? " · 保留父版本" : ""}
                    </span>
                  )}
                </div>
                {savedVersion && (
                  <p className="notice" role="status">
                    工程师面板已将该版本设为试算基准（版本 {savedVersion.versionNumber}）。后续提问会基于这个已保存版本试算；输入再次修改不会自动改变基准。
                  </p>
                )}
                <p className="dim" style={{ fontSize: 10.5, lineHeight: 1.6 }}>{preview.disclaimer}</p>
                <p className="dim" style={{ fontSize: 10.5 }}>PitWall 只调整自己的建议，不会操作游戏。</p>
              </div>
            </div>
          ) : (
            <div className="card">
              <div className="card-body">
                <div className="empty" style={{ padding: "48px 18px" }}>
                  <strong>还没有比赛计划</strong>
                  <p>设定起步条件、赛程与风险偏好，生成主/备选方案。当前引擎按既有规则返回主方案与备选方案，不补造第三套。</p>
                  <button
                    type="submit"
                    form="strategy-generate-form"
                    className="btn btn-primary btn-sm"
                    disabled={trackName.trim() === ""}
                  >
                    生成计划
                  </button>
                </div>
              </div>
            </div>
          )}
        </div>
      </div>

      <div style={{ marginTop: 18 }}>
        {trackName.trim() === "" ? (
          <p className="notice">请先选择当前游戏的赛道，再查看赛道损耗倍率。</p>
        ) : (
          <RatePanel
            csrfToken={csrfToken}
            game={game}
            trackName={trackName}
            raceLength={raceLength}
            isWet={isWet}
          />
        )}
      </div>
    </section>
  );
}
