import { useEffect, useMemo, useState, type FormEvent } from "react";
import { ApiRequestError } from "../api/client";
import type {
  GenerateSetupRequest,
  SetupObjective,
  SetupSymptom,
  SetupTestWeather,
  SetupVersionDto,
} from "../api/contracts";
import {
  useCreateSetupTest,
  useDeleteSetupTest,
  useGenerateSetup,
  usePerformanceHistory,
  useSaveSetup,
  useSetupTests,
} from "../api/queries";
import { usePreparationStore } from "../state/preparationStore";
import styles from "./SetupWorkbench.module.css";

const tracks = ["巴林国际赛道", "上海国际赛车场", "银石", "蒙扎", "新加坡滨海湾", "未收录测试赛道"];
const lockParameters: Array<[string, string]> = [
  ["FrontWing", "前翼"],
  ["RearWing", "后翼"],
  ["OnThrottleDifferential", "油门差速"],
  ["OffThrottleDifferential", "收油差速"],
  ["FrontAntiRollBar", "前防倾杆"],
  ["RearAntiRollBar", "后防倾杆"],
  ["FrontRideHeight", "前离地高度"],
  ["RearRideHeight", "后离地高度"],
  ["BrakeBiasPercent", "刹车偏置"],
  ["FrontTyrePressurePsi", "前轮胎压"],
  ["RearTyrePressurePsi", "后轮胎压"],
];
const objectives: Array<[SetupObjective, string]> = [
  ["Balanced", "综合平衡"],
  ["QualifyingPace", "单圈"],
  ["RaceBalance", "正赛平衡"],
  ["TyreManagement", "保胎"],
  ["WetStability", "湿地稳定"],
];
const symptoms: Array<[SetupSymptom, string]> = [
  ["LowSpeedUndersteer", "低速推头"],
  ["HighSpeedUndersteer", "高速推头"],
  ["EntryOversteer", "入弯甩尾"],
  ["ExitOversteer", "出弯甩尾"],
  ["BrakeLockup", "刹车锁死"],
  ["KerbBounce", "路肩弹跳"],
  ["LowStraightSpeed", "直道偏慢"],
  ["TyreOverheating", "轮胎过热"],
  ["HighSpeedInstability", "高速不稳"],
];
const weatherLabels: Record<SetupTestWeather, string> = { Dry: "干地", Damp: "湿滑", Wet: "雨地" };
const objectiveLabels: Record<SetupObjective, string> = {
  Balanced: "综合平衡",
  QualifyingPace: "单圈",
  RaceBalance: "正赛平衡",
  TyreManagement: "保胎",
  WetStability: "湿地稳定",
};

function formatModelValue(value: number | null, digits = 1): string {
  if (value === null) return "未提供";
  return Number.isInteger(value) ? String(value) : value.toFixed(digits);
}

function formatLap(ms: number): string {
  const totalSeconds = ms / 1000;
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds - minutes * 60;
  return minutes > 0 ? `${minutes}:${seconds.toFixed(3).padStart(6, "0")}` : `${seconds.toFixed(3)} 秒`;
}

function messageOf(error: unknown): string | null {
  if (error instanceof ApiRequestError) return `${error.message} ${error.nextAction}`;
  return error ? "操作未完成，请重试。" : null;
}

export function SetupWorkbench({ csrfToken, isHost }: { csrfToken: string; isHost: boolean }) {
  const [trackName, setTrackName] = useState("巴林国际赛道");
  const [isWet, setIsWet] = useState(false);
  const [orientation, setOrientation] = useState<"Race" | "Qualifying">("Race");
  const [preference, setPreference] = useState<"Conservative" | "Balanced" | "Aggressive">("Balanced");
  const [samePerformance, setSamePerformance] = useState<"Enabled" | "Disabled" | "Unconfirmed">("Enabled");
  const [season, setSeason] = useState("2026");
  const [team, setTeam] = useState("");
  const [performanceId, setPerformanceId] = useState("");
  const [balance, setBalance] = useState(0);
  const [braking, setBraking] = useState(0);
  const [traction, setTraction] = useState(0);
  const [lockEnabled, setLockEnabled] = useState(false);
  const [lockParameter, setLockParameter] = useState("FrontWing");
  const [lockValue, setLockValue] = useState("1");
  const [preview, setPreview] = useState<SetupVersionDto | null>(null);
  const [previewKey, setPreviewKey] = useState("");
  const [savedSetupId, setSavedSetupId] = useState<string | null>(null);
  const [savedVersion, setSavedVersion] = useState<SetupVersionDto | null>(null);
  const [objective, setObjective] = useState<"" | SetupObjective>("");
  const [selectedSymptoms, setSelectedSymptoms] = useState<SetupSymptom[]>([]);
  const [currentEnabled, setCurrentEnabled] = useState(false);
  const [currentValues, setCurrentValues] = useState<Record<string, string>>({});
  const [recordTrack, setRecordTrack] = useState(trackName);
  const [testWeather, setTestWeather] = useState<SetupTestWeather>("Dry");
  const [testAir, setTestAir] = useState("");
  const [testTrack, setTestTrack] = useState("");
  const [testLapSeconds, setTestLapSeconds] = useState("");
  const [testBalance, setTestBalance] = useState(0);
  const [testBraking, setTestBraking] = useState(0);
  const [testTraction, setTestTraction] = useState(0);
  const [testNote, setTestNote] = useState("");
  const [testInclude, setTestInclude] = useState(true);
  const [testMessage, setTestMessage] = useState<string | null>(null);
  const [testError, setTestError] = useState<string | null>(null);
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);
  const performanceQuery = usePerformanceHistory("F1_25", season.trim(), team.trim());
  const generate = useGenerateSetup(csrfToken);
  const save = useSaveSetup(csrfToken, "F1_25", trackName);
  const setupTests = useSetupTests("F1_25", recordTrack);
  const createTest = useCreateSetupTest(csrfToken, "F1_25", recordTrack);
  const deleteTest = useDeleteSetupTest(csrfToken, "F1_25", recordTrack);
  const snapshots = performanceQuery.data?.snapshots ?? [];
  const setSetupReadiness = usePreparationStore((state) => state.setSetup);
  const selectedSnapshot = snapshots.find((item) => item.id === performanceId) ?? null;
  const parsedCurrentValues = useMemo(() => {
    if (!currentEnabled) return null;
    const values: Record<string, number> = {};
    for (const [parameter] of lockParameters) {
      const raw = currentValues[parameter]?.trim() ?? "";
      const value = Number(raw);
      if (raw.length === 0 || !Number.isFinite(value)) return null;
      values[parameter] = value;
    }
    return values;
  }, [currentEnabled, currentValues]);
  const currentComplete = !currentEnabled || parsedCurrentValues !== null;

  useEffect(() => {
    if (snapshots.length > 0 && !snapshots.some((item) => item.id === performanceId)) {
      setPerformanceId(snapshots[snapshots.length - 1].id);
    }
    if (snapshots.length === 0 && performanceId) setPerformanceId("");
  }, [snapshots, performanceId]);

  useEffect(() => {
    setRecordTrack(savedVersion?.trackName ?? trackName);
  }, [savedVersion, trackName]);

  const request: GenerateSetupRequest = useMemo(
    () => ({
      game: "F1_25",
      trackName,
      orientation,
      driverPreference: preference,
      isWet,
      samePerformance,
      performanceSeason: samePerformance === "Disabled" ? season.trim() : null,
      performanceTeam: samePerformance === "Disabled" ? team.trim() : null,
      performanceSnapshotId: samePerformance === "Disabled" ? performanceId || null : null,
      feedbackBalance: balance,
      feedbackBrakingStability: braking,
      feedbackTraction: traction,
      feedbackNote: null,
      lockedValues: lockEnabled ? { [lockParameter]: Number(lockValue) } : {},
      setupId: null,
      objective: objective || null,
      currentValues: parsedCurrentValues,
      symptoms: selectedSymptoms,
    }),
    [
      trackName, orientation, preference, isWet, samePerformance, season, team, performanceId,
      balance, braking, traction, lockEnabled, lockParameter, lockValue, objective, parsedCurrentValues,
      selectedSymptoms,
    ],
  );
  const currentKey = JSON.stringify(request);
  const previewStale = preview !== null && previewKey !== currentKey;
  const disabledPerformance = samePerformance === "Disabled" && (!team.trim() || !performanceId);
  const errorMessage = messageOf(generate.error ?? save.error);
  const setupSavedCurrent = savedVersion !== null && preview !== null && previewKey === currentKey && !previewStale;
  const performanceReady = samePerformance === "Enabled" || (samePerformance === "Disabled" && !disabledPerformance);
  const performanceLabel =
    samePerformance === "Enabled"
      ? "同性能开启；不引用车辆性能快照"
      : samePerformance === "Disabled"
        ? disabledPerformance
          ? "同性能关闭但缺少车辆性能快照（需在车库保存并选中）"
          : `同性能关闭；引用 ${team.trim()}${selectedSnapshot ? ` · v${selectedSnapshot.versionNumber} · 第 ${selectedSnapshot.round} 轮` : " · 已选快照"}`
        : "同性能未确认";

  useEffect(() => {
    setSetupReadiness({
      trackName,
      isWet,
      savedCurrent: setupSavedCurrent,
      savedVersionNumber: savedVersion?.versionNumber ?? null,
      savedVersionId: savedVersion?.id ?? null,
      setupId: savedVersion?.setupId ?? null,
      orientation: request.orientation,
      performanceSnapshotId: request.performanceSnapshotId ?? null,
      performanceLabel,
      performanceReady,
      samePerformance,
    });
  }, [
    trackName,
    isWet,
    setupSavedCurrent,
    savedVersion?.versionNumber,
    savedVersion?.id,
    savedVersion?.setupId,
    request.orientation,
    request.performanceSnapshotId,
    performanceLabel,
    performanceReady,
    samePerformance,
    setSetupReadiness,
  ]);

  const submitGenerate = (event: FormEvent) => {
    event.preventDefault();
    save.reset();
    generate.mutate({ ...request, setupId: savedSetupId }, {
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
      { ...request, setupId: savedSetupId },
      {
        onSuccess: (version) => {
          setPreview(version);
          setPreviewKey(currentKey);
          setSavedSetupId(version.setupId);
          setSavedVersion(version);
        },
      },
    );
  };

  const submitTest = (event: FormEvent) => {
    event.preventDefault();
    setTestError(null);
    setTestMessage(null);
    if (!savedVersion) {
      setTestError("请先保存一个调教版本，再记录实际测试。");
      return;
    }

    const lapSeconds = Number(testLapSeconds);
    const lapTimeMs = Math.round(lapSeconds * 1000);
    if (!Number.isFinite(lapSeconds) || lapTimeMs <= 0 || lapTimeMs > 3_600_000) {
      setTestError("圈速必须是大于 0 且不超过 3600 秒的数字。");
      return;
    }

    const air = testAir.trim() === "" ? null : Number(testAir);
    const trackTemperature = testTrack.trim() === "" ? null : Number(testTrack);
    if (
      (air !== null && (!Number.isInteger(air) || air < -50 || air > 80)) ||
      (trackTemperature !== null && (!Number.isInteger(trackTemperature) || trackTemperature < -50 || trackTemperature > 100))
    ) {
      setTestError("气温必须是 -50～80°C 的整数，赛道温度必须是 -50～100°C 的整数，或留空。");
      return;
    }

    createTest.mutate(
      {
        setupVersionId: savedVersion.id,
        game: savedVersion.game,
        trackName: savedVersion.trackName,
        weather: testWeather,
        airTemperatureC: air,
        trackTemperatureC: trackTemperature,
        lapTimeMs,
        feedbackBalance: testBalance,
        feedbackBrakingStability: testBraking,
        feedbackTraction: testTraction,
        note: testNote.trim() === "" ? null : testNote.trim(),
        includeInCalibration: testInclude,
      },
      {
        onSuccess: () => {
          setTestMessage(`已记录测试；后续生成最多按可比记录小幅调整置信度，不改写此版本 v${savedVersion.versionNumber}。`);
          setTestLapSeconds("");
          setTestNote("");
        },
        onError: (error) => setTestError(messageOf(error) ?? "测试记录保存失败，请重试。"),
      },
    );
  };

  const confirmDeleteTest = (recordId: string) => {
    setTestError(null);
    setTestMessage(null);
    deleteTest.mutate(recordId, {
      onSuccess: () => {
        setConfirmDeleteId(null);
        setTestMessage("测试记录已删除；旧调教版本的分析与已冻结引用保持不变。");
      },
      onError: (error) => setTestError(messageOf(error) ?? "测试记录删除失败，请重试。"),
    });
  };

  return (
    <section id="setup-workbench" className={`surface ${styles.workbench}`} aria-labelledby="setup-workbench-title">
      <div className={styles.header}>
        <div>
          <p className="eyebrow">SETUP LAB · PROVISIONAL CATALOG</p>
          <h2 id="setup-workbench-title">调教生成与版本</h2>
          <p>只使用版本化目录范围生成带理由与取舍的建议。锁定参数不会被覆盖；结果只是本地建议，不会写入游戏。</p>
        </div>
        <span className="status-pill status-warning"> 目录来源待游戏核对</span>
      </div>

      <form className={styles.form} onSubmit={submitGenerate}>
        <div className={styles.grid}>
          <label htmlFor="setup-track">
            赛道
            <select id="setup-track" value={trackName} onChange={(event) => setTrackName(event.target.value)}>
              {tracks.map((track) => (
                <option key={track}>{track}</option>
              ))}
            </select>
          </label>
          <label htmlFor="setup-orientation">
            取向
            <select id="setup-orientation" value={orientation} onChange={(event) => setOrientation(event.target.value as "Race" | "Qualifying")}>
              <option value="Race">正赛</option>
              <option value="Qualifying">排位</option>
            </select>
          </label>
          <label htmlFor="setup-preference">
            驾驶偏好
            <select id="setup-preference" value={preference} onChange={(event) => setPreference(event.target.value as typeof preference)}>
              <option value="Conservative">保守</option>
              <option value="Balanced">均衡</option>
              <option value="Aggressive">激进</option>
            </select>
          </label>
          <label htmlFor="setup-same-performance">
            同性能
            <select
              id="setup-same-performance"
              value={samePerformance}
              onChange={(event) => setSamePerformance(event.target.value as typeof samePerformance)}
            >
              <option value="Unconfirmed">未确认</option>
              <option value="Enabled">开启</option>
              <option value="Disabled">关闭</option>
            </select>
          </label>
          <label className={styles.check} htmlFor="setup-wet">
            <input id="setup-wet" type="checkbox" checked={isWet} onChange={(event) => setIsWet(event.target.checked)} />
            湿地条件
          </label>
          <label htmlFor="setup-season">
            性能赛季
            <input id="setup-season" value={season} onChange={(event) => setSeason(event.target.value)} />
          </label>
          <label htmlFor="setup-team">
            性能车队（关闭同性能时必填）
            <input id="setup-team" value={team} onChange={(event) => setTeam(event.target.value)} placeholder="先录入车辆性能快照" />
          </label>
          <label htmlFor="setup-performance">
            车辆性能快照
            <select id="setup-performance" value={performanceId} onChange={(event) => setPerformanceId(event.target.value)} disabled={!team.trim()}>
              <option value="">请选择已保存快照</option>
              {snapshots.map((snapshot) => (
                <option key={snapshot.id} value={snapshot.id}>
                  v{snapshot.versionNumber} · 第 {snapshot.round} 轮 · 综合 {snapshot.overall ?? "未知"}
                </option>
              ))}
            </select>
          </label>
        </div>

        <div className={styles.modelInputs}>
          <div className={styles.modelInputHeader}>
            <div>
              <h3>目标、当前调教与症状</h3>
              <p>目标未选择时按干湿、取向自动推导。当前调教是可选的完整基线；症状只改变模型搜索权重，不替代实际练习。</p>
            </div>
            <label htmlFor="setup-objective">
              调教目标
              <select
                id="setup-objective"
                value={objective}
                onChange={(event) => setObjective(event.target.value as "" | SetupObjective)}
              >
                <option value="">自动推导</option>
                {objectives.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
              </select>
            </label>
          </div>
          <fieldset className={styles.symptomGroup}>
            <legend>驾驶症状（可选，可多选）</legend>
            <div className={styles.symptomGrid}>
              {symptoms.map(([value, label]) => (
                <label key={value} className={styles.check}>
                  <input
                    type="checkbox"
                    checked={selectedSymptoms.includes(value)}
                    onChange={(event) =>
                      setSelectedSymptoms((current) =>
                        event.target.checked ? [...current, value] : current.filter((item) => item !== value),
                      )
                    }
                  />
                  {label}
                </label>
              ))}
            </div>
          </fieldset>
          <label className={styles.check} htmlFor="setup-current-enabled">
            <input
              id="setup-current-enabled"
              type="checkbox"
              checked={currentEnabled}
              onChange={(event) => setCurrentEnabled(event.target.checked)}
            />
            提供当前调教值（11 项完整填写后才会比较变化）
          </label>
          {currentEnabled && (
            <div className={styles.currentGrid} aria-label="当前调教值">
              {lockParameters.map(([value, label]) => (
                <label key={value} htmlFor={`current-${value}`}>
                  {label}
                  <input
                    id={`current-${value}`}
                    type="number"
                    step="any"
                    value={currentValues[value] ?? ""}
                    onChange={(event) => setCurrentValues((current) => ({ ...current, [value]: event.target.value }))}
                    placeholder="车辆当前值"
                  />
                </label>
              ))}
            </div>
          )}
          {currentEnabled && !currentComplete && (
            <p className={styles.notice} role="status">请完整填写 11 项当前调教值，或取消勾选后仅评估推荐值。</p>
          )}
        </div>

        <div className={styles.feedbackRow}>
          <label htmlFor="feedback-balance">
            平衡（负=转向过度，正=转向不足）
            <select id="feedback-balance" value={balance} onChange={(event) => setBalance(Number(event.target.value))}>
              {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
            </select>
          </label>
          <label htmlFor="feedback-braking">
            刹车稳定性
            <select id="feedback-braking" value={braking} onChange={(event) => setBraking(Number(event.target.value))}>
              {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
            </select>
          </label>
          <label htmlFor="feedback-traction">
            出弯牵引
            <select id="feedback-traction" value={traction} onChange={(event) => setTraction(Number(event.target.value))}>
              {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
            </select>
          </label>
          <label className={styles.check} htmlFor="setup-lock-enabled">
            <input id="setup-lock-enabled" type="checkbox" checked={lockEnabled} onChange={(event) => setLockEnabled(event.target.checked)} />
            锁定一个调教项
          </label>
          <label htmlFor="setup-lock-parameter">
            锁定项目
            <select
              id="setup-lock-parameter"
              value={lockParameter}
              onChange={(event) => setLockParameter(event.target.value)}
              disabled={!lockEnabled}
            >
              {lockParameters.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
          </label>
          <label htmlFor="setup-lock-value">
            锁定值
            <input
              id="setup-lock-value"
              type="number"
              step="any"
              value={lockValue}
              onChange={(event) => setLockValue(event.target.value)}
              disabled={!lockEnabled}
            />
          </label>
        </div>

        {disabledPerformance && (
          <p className={styles.notice} role="status">
            同性能关闭时必须先在车库为该赛季/车队保存车辆性能快照并选中，系统不会代选性能。
          </p>
        )}
        {errorMessage && <p className={styles.error} role="alert">{errorMessage}</p>}
        <div className={styles.actions}>
          <button
            type="submit"
            className="button button-primary"
            disabled={generate.isPending || disabledPerformance || !currentComplete}
          >
            {generate.isPending ? "正在生成…" : "生成调教建议"}
          </button>
        </div>
      </form>

      {preview && (
        <div className={styles.result}>
          <div className={styles.resultHeader}>
            <div>
              <h3>
                调教预览 · {preview.orientation === "Race" ? "正赛" : "排位"} · {preview.isWet ? "湿地" : "干地"}
              </h3>
              <p>{preview.tradeoffSummary}</p>
            </div>
            <span className="status-pill status-warning">推算值</span>
          </div>
          {previewStale && (
            <p className={styles.notice} role="status">输入已变化，这份预览已过期。请重新生成后再保存。</p>
          )}
          {preview.analysis && (
            <section className={styles.analysis} aria-labelledby="setup-analysis-title">
              <div className={styles.analysisHeader}>
                <div>
                  <h4 id="setup-analysis-title">模型评估与症状诊断</h4>
                  <p>
                    模型 {preview.analysis.modelVersion} · 目标 {objectiveLabels[preview.analysis.objective]}
                    （{preview.analysis.objectiveSource}）。以下为工程指数和相对变化，不是圈速或游戏物理预测。
                  </p>
                </div>
                <span className="status-pill status-warning">待实际练习校准</span>
              </div>

              <div className={styles.tableWrap}>
                <table>
                  <caption>模型工程指标（0–100 指数，非圈速）</caption>
                  <thead>
                    <tr><th>指标</th><th>当前</th><th>推荐</th><th>变化</th><th>目标</th><th>说明</th></tr>
                  </thead>
                  <tbody>
                    {preview.analysis.metrics.map((metric) => (
                      <tr key={metric.key}>
                        <th scope="row">{metric.name}</th>
                        <td>{formatModelValue(metric.current)}</td>
                        <td>{formatModelValue(metric.recommended)}</td>
                        <td>
                          {metric.delta === null
                            ? "未提供当前值"
                            : `${metric.delta > 0 ? "+" : ""}${formatModelValue(metric.delta)}`}
                        </td>
                        <td>{formatModelValue(metric.target)}</td>
                        <td>{metric.note}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <div className={styles.analysisColumns}>
                <div>
                  <h5>参数敏感度</h5>
                  <ul className={styles.modelList} aria-label="参数敏感度">
                    {preview.analysis.sensitivities.map((item) => (
                      <li key={item.parameter}>
                        <strong>{item.name}</strong>：相对影响 {Math.round(item.influence * 100)}%，{item.direction}。
                        <small>{item.note}</small>
                      </li>
                    ))}
                  </ul>
                </div>
                <div>
                  <h5>模型依据与限制</h5>
                  <ul className={styles.modelList}>
                    {preview.analysis.assumptions.map((item) => <li key={item}>{item}</li>)}
                  </ul>
                </div>
              </div>

              <p className={styles.calibration}>
                {preview.analysis.calibrationNote}
                {preview.analysis.calibrationSampleIds.length > 0 &&
                  ` 已冻结引用 ${preview.analysis.calibrationSampleIds.length} 条校准记录。`}
              </p>

              <div className={styles.diagnoses} aria-label="症状诊断">
                {preview.analysis.diagnoses.length === 0 ? (
                  <p className={styles.confidenceNote}>未选择驾驶症状；仍可通过目标与当前调教比较看到模型权衡。</p>
                ) : (
                  preview.analysis.diagnoses.map((diagnosis) => (
                    <section key={diagnosis.symptom} className={styles.diagnosis}>
                      <h5>{diagnosis.name}</h5>
                      <p>{diagnosis.observation}</p>
                      <p><strong>{diagnosis.conclusion}</strong>（模型置信参考 {Math.round(diagnosis.confidence * 100)}%）</p>
                      {diagnosis.actions.length > 0 && (
                        <ul className={styles.modelList} aria-label={`${diagnosis.name}调整方向`}>
                          {diagnosis.actions.map((action) => (
                            <li key={action.parameter}>
                              {action.name}：{action.direction}，{formatModelValue(action.fromValue)} → {formatModelValue(action.toValue)}
                              {action.blockedByLock ? "（锁定阻止）" : action.applied ? "（模型已采用）" : "（保持）"}。{action.note}
                            </li>
                          ))}
                        </ul>
                      )}
                      <ul className={styles.limitations}>
                        {diagnosis.limitations.map((item) => <li key={item}>{item}</li>)}
                      </ul>
                    </section>
                  ))
                )}
              </div>
            </section>
          )}
          {preview.missingBasis.length > 0 && (
            <ul className={styles.missing}>
              {preview.missingBasis.map((item) => <li key={item}>{item}</li>)}
            </ul>
          )}
          <div className={styles.tableWrap}>
            <table>
              <caption>调教建议明细与依据</caption>
              <thead>
                <tr><th>项目</th><th>建议值</th><th>区间</th><th>置信</th><th>锁定</th><th>理由与取舍</th></tr>
              </thead>
              <tbody>
                {preview.suggestions.map((suggestion) => (
                  <tr key={suggestion.parameter}>
                    <th scope="row">{suggestion.name}</th>
                    <td>{suggestion.value}</td>
                    <td>{suggestion.low}～{suggestion.high}</td>
                    <td>{Math.round(suggestion.confidence * 100)}%</td>
                    <td>{suggestion.locked ? "已锁定" : "可调"}{suggestion.wouldHaveBeen !== null && ` · 未采用 ${suggestion.wouldHaveBeen}`}</td>
                    <td>{suggestion.reason}<br /><small>{suggestion.tradeoff} · {suggestion.source}</small></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className={styles.confidenceNote}>{preview.confidenceNote}</p>
          <div className={styles.saveBar}>
            <button type="button" className="button button-primary" onClick={submitSave} disabled={save.isPending || previewStale}>
              {save.isPending ? "正在保存…" : "保存为新版本"}
            </button>
            {savedVersion && (
              <span role="status" className="status-pill status-ok">
                已保存 {savedVersion.setupId.slice(0, 8)}… · 版本 {savedVersion.versionNumber}
                {savedVersion.parentVersionId ? " · 保留父版本" : ""}
              </span>
            )}
          </div>
          <p className={styles.disclaimer}>{preview.disclaimer}</p>
        </div>
      )}

      <section className={styles.testRecords} aria-labelledby="setup-tests-title">
        <div className={styles.resultHeader}>
          <div>
            <h3 id="setup-tests-title">实际测试记录</h3>
            <p>
              测试记录保存当时调教值快照；仅主机的非模拟、已勾选且同一版本链/模型/目标的至少 3 条可比记录，
              才会小幅提高之后生成的置信度。圈速不作因果证明，旧版本结果也不会被追溯改写。
            </p>
          </div>
          <span className="status-pill status-neutral">当前赛道：{recordTrack}</span>
        </div>

        {isHost && savedVersion ? (
          <form className={styles.testForm} onSubmit={submitTest}>
            <p className={styles.recordTarget}>
              记录对象：已保存版本 v{savedVersion.versionNumber}（{savedVersion.trackName} · {savedVersion.isWet ? "湿地" : "干地"}）。
              调教快照由服务端按版本 ID 固化，不接受前端改写。
            </p>
            <div className={styles.testGrid}>
              <label htmlFor="test-weather">
                测试天气
                <select id="test-weather" value={testWeather} onChange={(event) => setTestWeather(event.target.value as SetupTestWeather)}>
                  {(Object.keys(weatherLabels) as SetupTestWeather[]).map((value) => (
                    <option key={value} value={value}>{weatherLabels[value]}</option>
                  ))}
                </select>
              </label>
              <label htmlFor="test-air">
                气温（°C，可留空）
                <input id="test-air" type="number" step="1" value={testAir} onChange={(event) => setTestAir(event.target.value)} />
              </label>
              <label htmlFor="test-track-temperature">
                赛道温度（°C，可留空）
                <input
                  id="test-track-temperature"
                  type="number"
                  step="1"
                  value={testTrack}
                  onChange={(event) => setTestTrack(event.target.value)}
                />
              </label>
              <label htmlFor="test-lap">
                圈速（秒）
                <input
                  id="test-lap"
                  type="number"
                  step="0.001"
                  min="0.001"
                  max="3600"
                  value={testLapSeconds}
                  onChange={(event) => setTestLapSeconds(event.target.value)}
                  placeholder="例如 91.245"
                />
              </label>
              <label htmlFor="test-balance">
                平衡（负=转向过度，正=转向不足）
                <select id="test-balance" value={testBalance} onChange={(event) => setTestBalance(Number(event.target.value))}>
                  {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
                </select>
              </label>
              <label htmlFor="test-braking">
                刹车稳定性
                <select id="test-braking" value={testBraking} onChange={(event) => setTestBraking(Number(event.target.value))}>
                  {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
                </select>
              </label>
              <label htmlFor="test-traction">
                出弯牵引
                <select id="test-traction" value={testTraction} onChange={(event) => setTestTraction(Number(event.target.value))}>
                  {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
                </select>
              </label>
            </div>
            <label className={styles.check} htmlFor="test-include">
              <input
                id="test-include"
                type="checkbox"
                checked={testInclude}
                onChange={(event) => setTestInclude(event.target.checked)}
              />
              参与未来置信度校准（至少 3 条可比记录才生效，仅影响置信度）
            </label>
            <label htmlFor="test-note">
              备注（可留空）
              <textarea
                id="test-note"
                rows={2}
                maxLength={1000}
                value={testNote}
                onChange={(event) => setTestNote(event.target.value)}
                placeholder="轮胎、交通、天气或驾驶感受"
              />
            </label>
            <div className={styles.actions}>
              <button type="submit" className="button button-primary" disabled={createTest.isPending || testLapSeconds.trim() === ""}>
                {createTest.isPending ? "正在保存记录…" : "保存测试记录"}
              </button>
            </div>
          </form>
        ) : (
          <p className={styles.notice} role="status">
            {isHost
              ? "请先生成并保存一个调教版本，才能把实际测试关联到该版本。"
              : "远端只读：仅主机可新增或删除测试记录。"}
          </p>
        )}

        {testError && <p className={styles.error} role="alert">{testError}</p>}
        {testMessage && <p className={styles.success} role="status">{testMessage}</p>}
        {setupTests.isLoading && <p className={styles.confidenceNote}>正在读取测试记录…</p>}
        {setupTests.isError && <p className={styles.error} role="alert">{messageOf(setupTests.error)}</p>}
        {setupTests.data && setupTests.data.diagnostics.length > 0 && (
          <ul className={styles.missing} aria-label="测试记录读取诊断">
            {setupTests.data.diagnostics.map((item) => <li key={item}>{item}</li>)}
          </ul>
        )}
        {setupTests.data && setupTests.data.records.length === 0 ? (
          <p className={styles.confidenceNote}>当前赛道还没有测试记录。</p>
        ) : setupTests.data ? (
          <div className={styles.tableWrap}>
            <table>
              <caption>调教测试记录（显示当时固化的调教版本快照）</caption>
              <thead>
                <tr>
                  <th>时间</th><th>调教版本</th><th>天气/温度</th><th>圈速</th><th>反馈</th>
                  <th>备注</th><th>校准</th>{isHost && <th>操作</th>}
                </tr>
              </thead>
              <tbody>
                {setupTests.data.records.map((record) => (
                  <tr key={record.id}>
                    <td>{new Date(record.recordedAt).toLocaleString("zh-CN")}</td>
                    <td>
                      v{record.setup.versionNumber} · {objectiveLabels[record.setup.objective]}
                      <br /><small>{record.setup.catalogVersion}{record.setup.modelVersion ? ` · ${record.setup.modelVersion}` : " · 旧版无模型标记"}</small>
                    </td>
                    <td>
                      {weatherLabels[record.weather]}
                      <br /><small>气温 {record.airTemperatureC ?? "未填"}°C · 赛道 {record.trackTemperatureC ?? "未填"}°C</small>
                    </td>
                    <td>{formatLap(record.lapTimeMs)}</td>
                    <td>平衡 {record.feedbackBalance} · 制动 {record.feedbackBrakingStability} · 牵引 {record.feedbackTraction}</td>
                    <td>{record.note ?? "—"}</td>
                    <td>{record.includeInCalibration ? "参与（需≥3条可比）" : "不参与"}</td>
                    {isHost && (
                      <td>
                        {confirmDeleteId === record.id ? (
                          <>
                            <button
                              type="button"
                              className="button button-danger"
                              onClick={() => confirmDeleteTest(record.id)}
                              disabled={deleteTest.isPending}
                            >
                              确认删除记录
                            </button>
                            <button type="button" className="button" onClick={() => setConfirmDeleteId(null)}>取消</button>
                          </>
                        ) : (
                          <button
                            type="button"
                            className="button"
                            onClick={() => setConfirmDeleteId(record.id)}
                            aria-label={`删除 ${record.id} 的测试记录`}
                          >
                            删除记录
                          </button>
                        )}
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : null}
      </section>
    </section>
  );
}
