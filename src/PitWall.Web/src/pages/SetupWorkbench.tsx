import { useEffect, useMemo, useRef, useState, type CSSProperties, type FormEvent } from "react";
import { ApiRequestError } from "../api/client";
import type {
  GameTitle,
  GenerateSetupRequest,
  SetupCatalogParameterDto,
  SetupObjective,
  SetupSuggestionDto,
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
  useSetupCatalog,
  useSetupTests,
} from "../api/queries";
import { usePreparationStore } from "../state/preparationStore";
import { useBaselineTransferStore, useTrackContext } from "../state/trackContext";
import { gameLabel } from "../telemetry/presentation";
import { TrackSelector } from "../ui/TrackSelector";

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

function formatNumber(value: number, decimals: number): string {
  return decimals > 0 ? value.toFixed(decimals) : String(Math.round(value));
}

function formatCatalogValue(definition: SetupCatalogParameterDto, value: number): string {
  const numeric = formatNumber(value, definition.decimals);
  if (!definition.unit) return numeric;
  if (definition.unit === "%" || definition.unit === "°") return `${numeric}${definition.unit}`;
  return `${numeric} ${definition.unit}`;
}

function formatDelta(definition: SetupCatalogParameterDto, delta: number): string {
  const sign = delta > 0 ? "+" : "-";
  return `${sign}${formatCatalogValue(definition, Math.abs(delta))}`;
}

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

function SetupRadar({
  metrics,
}: {
  metrics: Array<{
    key: string;
    name: string;
    current: number | null;
    recommended: number | null;
    target: number | null;
  }>;
}) {
  const valid = metrics.filter((metric) => metric.recommended !== null || metric.target !== null);
  if (valid.length < 3) {
    return <p className="dim" style={{ fontSize: 11 }}>当前预览没有足够的三项以上模型指标，暂不绘制雷达图。</p>;
  }
  const center = 120;
  const radius = 82;
  const angle = (index: number) => -Math.PI / 2 + (index * 2 * Math.PI) / valid.length;
  const point = (index: number, value: number): [number, number] => {
    const r = (Math.max(0, Math.min(100, value)) / 100) * radius;
    return [center + Math.cos(angle(index)) * r, center + Math.sin(angle(index)) * r];
  };
  const polygon = (getter: (metric: (typeof valid)[number]) => number | null) =>
    valid
      .map((metric, index) => point(index, getter(metric) ?? 0).join(","))
      .join(" ");
  const recommendedPoints = polygon((metric) => metric.recommended ?? metric.target);
  const currentPoints = polygon((metric) => metric.current);
  const hasCurrent = valid.some((metric) => metric.current !== null);

  return (
    <div className="radar-wrap">
      <svg viewBox="0 0 240 240" role="img" aria-label="推荐调教模型指标雷达图">
        {[25, 50, 75, 100].map((level) => (
          <polygon
            key={level}
            points={valid.map((_, index) => point(index, level).join(",")).join(" ")}
            fill="none"
            stroke="var(--line-soft)"
            strokeWidth="1"
          />
        ))}
        {valid.map((metric, index) => {
          const [x, y] = point(index, 100);
          return (
            <line
              key={metric.key}
              x1={center}
              y1={center}
              x2={x}
              y2={y}
              stroke="var(--line-soft)"
              strokeWidth="1"
            />
          );
        })}
        {hasCurrent && (
          <polygon
            points={currentPoints}
            fill="rgba(245, 165, 36, 0.08)"
            stroke="var(--amber)"
            strokeWidth="1.2"
            strokeDasharray="3 3"
          />
        )}
        <polygon
          points={recommendedPoints}
          fill="rgba(45, 212, 232, 0.14)"
          stroke="var(--cyan)"
          strokeWidth="1.8"
        />
        {valid.map((metric, index) => {
          const [x, y] = point(index, 112);
          return (
            <text
              key={`label-${metric.key}`}
              x={x}
              y={y}
              textAnchor="middle"
              dominantBaseline="middle"
              fontSize="8"
              fill="var(--muted)"
            >
              {metric.name}
            </text>
          );
        })}
      </svg>
    </div>
  );
}

export function SetupWorkbench({
  csrfToken,
  isHost,
  game,
}: {
  csrfToken: string;
  isHost: boolean;
  game: GameTitle;
}) {
  const catalogQuery = useSetupCatalog(game);
  const catalog = catalogQuery.data;
  const trackContext = useTrackContext(game);
  const trackName = trackContext.trackName ?? "";
  const setTrackName = trackContext.setTrackName;
  const pendingBaseline = useBaselineTransferStore((state) => state.pending);
  const clearPendingBaseline = useBaselineTransferStore((state) => state.clear);
  const [baselineNotice, setBaselineNotice] = useState<string | null>(null);
  const definitionsByKey = useMemo(
    () => new Map((catalog?.parameters ?? []).map((definition) => [definition.parameter, definition])),
    [catalog],
  );
  const groups = useMemo(() => {
    const grouped = new Map<string, SetupCatalogParameterDto[]>();
    for (const definition of catalog?.parameters ?? []) {
      const items = grouped.get(definition.group) ?? [];
      items.push(definition);
      grouped.set(definition.group, items);
    }
    return [...grouped.entries()];
  }, [catalog]);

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
  const [preview, setPreview] = useState<SetupVersionDto | null>(null);
  const [previewKey, setPreviewKey] = useState("");
  const [savedSetupId, setSavedSetupId] = useState<string | null>(null);
  const [savedVersion, setSavedVersion] = useState<SetupVersionDto | null>(null);
  const [objective, setObjective] = useState<"" | SetupObjective>("");
  const [selectedSymptoms, setSelectedSymptoms] = useState<SetupSymptom[]>([]);
  // 当前值只保存用户真实操作产生的条目；没有条目 = 未设置，绝不用目录端点或截图样例填充。
  const [currentValues, setCurrentValues] = useState<Record<string, number>>({});
  const [lockedValues, setLockedValues] = useState<Record<string, number>>({});
  const recordTrack = trackName;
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
  const performanceQuery = usePerformanceHistory(game, season.trim(), team.trim());
  const generate = useGenerateSetup(csrfToken);
  const save = useSaveSetup(csrfToken, game, trackName);
  const setupTests = useSetupTests(game, recordTrack);
  const createTest = useCreateSetupTest(csrfToken, game, recordTrack);
  const deleteTest = useDeleteSetupTest(csrfToken, game, recordTrack);
  const snapshots = performanceQuery.data?.snapshots ?? [];
  const setSetupReadiness = usePreparationStore((state) => state.setSetup);
  const selectedSnapshot = snapshots.find((item) => item.id === performanceId) ?? null;
  const totalCount = catalog?.parameters.length ?? 0;
  const filledCount = Object.keys(currentValues).length;
  const started = filledCount > 0;
  const completeCurrentValues = useMemo(() => {
    if (!catalog || totalCount === 0) return null;
    const values: Record<string, number> = {};
    for (const definition of catalog.parameters) {
      const value = currentValues[definition.parameter];
      if (value === undefined) return null;
      values[definition.parameter] = value;
    }
    return values;
  }, [catalog, currentValues, totalCount]);
  const currentComplete = !started || completeCurrentValues !== null;
  const missingCount = Math.max(0, totalCount - filledCount);

  useEffect(() => {
    // 保存的方案、测试与性能快照按游戏隔离；切换当前游戏时丢弃旧页面的预览和当前值草稿。
    setPreview(null);
    setPreviewKey("");
    setSavedSetupId(null);
    setSavedVersion(null);
    setCurrentValues({});
    setLockedValues({});
    setPerformanceId("");
  }, [game]);

  useEffect(() => {
    if (snapshots.length > 0 && !snapshots.some((item) => item.id === performanceId)) {
      setPerformanceId(snapshots[snapshots.length - 1].id);
    }
    if (snapshots.length === 0 && performanceId) setPerformanceId("");
  }, [snapshots, performanceId]);

  useEffect(() => {
    if (!pendingBaseline || !catalog || trackContext.trackName === null) return;
    if (pendingBaseline.game !== game || pendingBaseline.trackName !== trackContext.trackName) return;
    const applied: Record<string, number> = {};
    let keptLocks = 0;
    for (const definition of catalog.parameters) {
      const value = pendingBaseline.values[definition.parameter];
      if (value === undefined) continue;
      if (definition.parameter in lockedValues) {
        keptLocks += 1;
        continue;
      }
      applied[definition.parameter] = value;
    }
    setCurrentValues((current) => ({ ...current, ...applied }));
    setPreview(null);
    setPreviewKey("");
    setBaselineNotice(
      `已将${pendingBaseline.weather === "Dry" ? "干地" : "湿地"}基准“${pendingBaseline.name}”带入当前值（${Object.keys(applied).length} 项${keptLocks > 0 ? `，${keptLocks} 项锁定值保持原值` : ""}）；尚未保存为版本。`,
    );
    clearPendingBaseline();
  }, [pendingBaseline, catalog, game, trackContext.trackName, lockedValues, clearPendingBaseline]);

  const previousTrack = useRef<string | null>(null);
  useEffect(() => {
    if (previousTrack.current !== null && previousTrack.current !== trackName) {
      // 共享赛道选择变化后，旧赛道的预览/已保存版本不再适用于新上下文，避免串用。
      setPreview(null);
      setPreviewKey("");
      setSavedSetupId(null);
      setSavedVersion(null);
    }
    previousTrack.current = trackName;
  }, [trackName]);

  const request: GenerateSetupRequest = useMemo(
    () => ({
      game,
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
      lockedValues,
      setupId: null,
      objective: objective || null,
      currentValues: completeCurrentValues,
      symptoms: selectedSymptoms,
    }),
    [
      game, trackName, orientation, preference, isWet, samePerformance, season, team, performanceId,
      balance, braking, traction, lockedValues, objective, completeCurrentValues, selectedSymptoms,
    ],
  );
  // 草稿也进入 key：用户开始拖动任意一项时，旧预览立即标记过期，即使当前值尚未填完。
  const currentKey = JSON.stringify({ request, currentDraft: currentValues });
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
      game,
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
    if (!currentComplete || !catalog || trackContext.trackName === null) return;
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
    if (!currentComplete || previewStale || trackContext.trackName === null) return;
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

  const setCurrentValue = (definition: SetupCatalogParameterDto, raw: number) => {
    const rounded = Number(formatNumber(raw, definition.decimals));
    setCurrentValues((current) => ({ ...current, [definition.parameter]: rounded }));
    setLockedValues((current) =>
      definition.parameter in current ? { ...current, [definition.parameter]: rounded } : current,
    );
  };

  const toggleLock = (definition: SetupCatalogParameterDto) => {
    setLockedValues((current) => {
      if (definition.parameter in current) {
        const next = { ...current };
        delete next[definition.parameter];
        return next;
      }

      const value = currentValues[definition.parameter];
      return value === undefined ? current : { ...current, [definition.parameter]: value };
    });
  };

  const clearCurrentValues = () => {
    setCurrentValues({});
    setLockedValues({});
  };

  const formatValue = (parameter: string, value: number | null): string => {
    if (value === null) return "未覆盖";
    const definition = definitionsByKey.get(parameter);
    return definition ? formatCatalogValue(definition, value) : String(value);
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
    <div id="setup-workbench" role="region" aria-labelledby="setup-workbench-title">
    <form onSubmit={submitGenerate}>
      <div className="setup-workspace">
        <section className="card setup-sheet">
          <div className="card-head">
            <div>
              <span className="eyebrow">SETUP LAB · UNIFIED F1 CATALOG</span>
              <h2 id="setup-workbench-title">调教生成与版本</h2>
              <div className="sub">
                {gameLabel(game)} · {trackName} · {isWet ? "湿地" : "干地"} · {orientation === "Race" ? "正赛" : "排位"} · 目标{" "}
                {objective ? objectiveLabels[objective] : "自动推导"}
              </div>
            </div>
            <span className="badge warn">
              {catalog?.stepsVerified ? "目录已核对" : "档位未核对 · 临时步进"}
            </span>
          </div>

          {baselineNotice && (
            <div className="card-body" style={{ paddingTop: 0, paddingBottom: 4 }}>
              <p className="notice" role="status">{baselineNotice}</p>
            </div>
          )}

          <div className="setup-toolbar" role="group" aria-label="调教取向快捷预设">
            <button
              type="button"
              className={`pill ${orientation === "Qualifying" ? "active" : ""}`}
              onClick={() => {
                setOrientation("Qualifying");
                setObjective("QualifyingPace");
                setPreference("Balanced");
              }}
            >
              单圈
            </button>
            <button
              type="button"
              className={`pill ${orientation === "Race" && !isWet ? "active" : ""}`}
              onClick={() => {
                setOrientation("Race");
                setObjective("RaceBalance");
                setPreference("Balanced");
                setIsWet(false);
              }}
            >
              正赛
            </button>
            <button
              type="button"
              className={`pill ${objective === "Balanced" ? "active" : ""}`}
              onClick={() => setObjective("Balanced")}
            >
              平衡
            </button>
            <button
              type="button"
              className={`pill ${isWet ? "active" : ""}`}
              onClick={() => {
                setIsWet(true);
                setObjective("WetStability");
              }}
            >
              湿地
            </button>
            <button
              type="button"
              className={`pill ${objective === "TyreManagement" ? "active" : ""}`}
              onClick={() => {
                setObjective("TyreManagement");
                setPreference("Conservative");
              }}
            >
              保胎
            </button>
            <span className="spacer" />
            <span className="badge">F1 系列 · 21 项 · {gameLabel(game)}</span>
          </div>

          <div className="card-body" style={{ paddingBottom: 0 }}>
            <div className="form-grid" style={{ display: "grid", gridTemplateColumns: "repeat(4, minmax(0, 1fr))", gap: 10 }}>
              <TrackSelector
                id="setup-track"
                game={game}
                trackName={trackContext.trackName}
                tracks={trackContext.tracks}
                onChange={setTrackName}
              />
              <label className="field" htmlFor="setup-orientation">
                <span>取向</span>
                <select
                  id="setup-orientation"
                  className="select"
                  value={orientation}
                  onChange={(event) => setOrientation(event.target.value as "Race" | "Qualifying")}
                >
                  <option value="Race">正赛</option>
                  <option value="Qualifying">排位</option>
                </select>
              </label>
              <label className="field" htmlFor="setup-preference">
                <span>驾驶偏好</span>
                <select
                  id="setup-preference"
                  className="select"
                  value={preference}
                  onChange={(event) => setPreference(event.target.value as typeof preference)}
                >
                  <option value="Conservative">保守</option>
                  <option value="Balanced">均衡</option>
                  <option value="Aggressive">激进</option>
                </select>
              </label>
              <label className="field" htmlFor="setup-wet">
                <span>天气条件</span>
                <span className="row" style={{ minHeight: 34 }}>
                  <span className="switch">
                    <input
                      id="setup-wet"
                      type="checkbox"
                      checked={isWet}
                      onChange={(event) => setIsWet(event.target.checked)}
                    />
                    <span />
                  </span>
                  <span style={{ fontSize: 12, color: "var(--text-2)" }}>湿地条件</span>
                </span>
              </label>
            </div>
            <p className="dim" style={{ fontSize: 10.5, marginTop: 8, lineHeight: 1.6 }}>
              当前游戏：{gameLabel(game)}（跟随顶栏；在“数据与设置 → 默认游戏”切换）。F1 系列共用同一套 21 项调教目录，
              保存的方案、测试与车辆性能仍按游戏隔离。F1 23 使用 26 条主赛道目录（可搜索中文、英文、分站与别名），
              F1 24／F1 25 保留各自既有名称清单；切换游戏后需要重新选择新游戏的赛道。
            </p>
          </div>

          {catalogQuery.isLoading && (
            <div className="card-body"><p className="dim">正在读取调校目录…</p></div>
          )}
          {catalogQuery.isError && (
            <div className="card-body">
              <p className="notice bad" role="alert">{messageOf(catalogQuery.error) ?? "读取调校目录失败，请重试。"}</p>
            </div>
          )}
          {catalog && (
            <>
              <div className="card-body" style={{ paddingBottom: 6 }}>
                <p className="notice" role="note" style={{ fontSize: 10.5, lineHeight: 1.6 }}>
                  目录版本 {catalog.version}。{catalog.verificationNote}
                </p>
              </div>
              {groups.map(([group, items]) => (
                <div key={group} className="setup-group" aria-label={`${group}调教参数`}>
                  <div className="setup-group-head">{group} · {items.length} 项</div>
                  {items.map((definition) => {
                    const value = currentValues[definition.parameter];
                    const hasValue = value !== undefined;
                    const isLocked = definition.parameter in lockedValues;
                    const fill = hasValue && definition.maximum > definition.minimum
                      ? Math.max(0, Math.min(100, ((value - definition.minimum) / (definition.maximum - definition.minimum)) * 100))
                      : 0;
                    // Keep the native thumb at a legal midpoint while unset (it is hidden by CSS):
                    // that way the first click/drag/keyboard step actually changes the native value and
                    // emits a real value instead of silently staying at the minimum.
                    const midpoint = Number(formatNumber(
                      definition.minimum + Math.round((definition.maximum - definition.minimum) / 2 / definition.step) * definition.step,
                      definition.decimals,
                    ));
                    const sliderValue = hasValue ? value : midpoint;
                    const suggestion = preview && !previewStale
                      ? preview.suggestions.find((item) => item.parameter === definition.parameter)
                      : undefined;
                    const sliderStyle = { "--fill": `${fill}%` } as CSSProperties;
                    const displayValue = hasValue ? formatCatalogValue(definition, value) : "未设置";
                    const minTick = definition.minimumLabel ?? formatCatalogValue(definition, definition.minimum);
                    const maxTick = definition.maximumLabel ?? formatCatalogValue(definition, definition.maximum);
                    return (
                      <div
                        key={definition.parameter}
                        className={`setup-row ${isLocked ? "locked" : ""} ${hasValue ? "" : "unset"}`}
                        data-parameter={definition.parameter}
                      >
                        <div className="param-name" title={`${definition.direction}。${definition.reason}`}>
                          {definition.name}
                          <small>{minTick} – {maxTick}</small>
                        </div>
                        <div className="slider-wrap">
                          <input
                            className="slider"
                            type="range"
                            min={definition.minimum}
                            max={definition.maximum}
                            step={definition.step}
                            value={sliderValue}
                            style={sliderStyle}
                            aria-label={`${definition.name} 当前值`}
                            aria-valuetext={hasValue ? displayValue : "未设置"}
                            title={`${definition.direction}；${definition.stepSource}`}
                            onChange={(event) => setCurrentValue(definition, Number(event.target.value))}
                            onPointerDown={() => {
                              if (!hasValue) setCurrentValue(definition, midpoint);
                            }}
                            onKeyDown={(event) => {
                              if (!hasValue && [
                                "ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown",
                                "Home", "End", "PageUp", "PageDown",
                              ].includes(event.key)) {
                                setCurrentValue(definition, midpoint);
                              }
                            }}
                          />
                          <div className="slider-ticks" aria-hidden="true">
                            <span>{minTick}</span>
                            <span>{maxTick}</span>
                          </div>
                        </div>
                        <div className="param-value">
                          <span>{displayValue}</span>
                          {suggestion && (
                            suggestion.value !== null ? (
                              <span className="rec">
                                建议 {formatCatalogValue(definition, suggestion.value)}
                                {hasValue && value !== suggestion.value
                                  ? ` · 差值 ${formatDelta(definition, suggestion.value - value)}`
                                  : ""}
                              </span>
                            ) : (
                              <span className="rec uncovered">未覆盖</span>
                            )
                          )}
                        </div>
                        <button
                          type="button"
                          className={`lock-btn ${isLocked ? "on" : ""}`}
                          aria-label={isLocked ? `解除锁定 ${definition.name}` : `锁定 ${definition.name}`}
                          aria-pressed={isLocked}
                          title={
                            hasValue
                              ? isLocked
                                ? "已锁定，点击解除"
                                : "锁定当前值"
                              : "先设置当前值后可锁定"
                          }
                          disabled={!hasValue}
                          onClick={() => toggleLock(definition)}
                        >
                          {isLocked ? "●" : "○"}
                        </button>
                      </div>
                    );
                  })}
                </div>
              ))}
            </>
          )}

          <div className="card-body" style={{ borderTop: "1px solid var(--line-soft)" }}>
            <div className="row-between" style={{ gap: 12 }}>
              <p className="dim" style={{ fontSize: 10.5, lineHeight: 1.6, margin: 0 }}>
                当前值由你设置：滑条首次拖动、点击或键盘调整时才写入真实值；未操作前显示“未设置”，不会用截图样例或默认值预填。
                已填 {filledCount} / {totalCount}
                {started && !currentComplete ? `，还差 ${missingCount} 项才能生成` : ""}。已锁定 {Object.keys(lockedValues).length} 项。
              </p>
              {started && (
                <button type="button" className="btn btn-sm" onClick={clearCurrentValues}>
                  清空当前值
                </button>
              )}
            </div>
            {started && !currentComplete && (
              <p className="notice warn" role="status" style={{ marginTop: 8 }}>
                当前值还差 {missingCount} 项。请把 21 项填写完整；或点击“清空当前值”，在没有任何当前值的情况下只生成推荐。
              </p>
            )}
            {disabledPerformance && (
              <p className="notice warn" role="status">
                同性能关闭时必须先在车库为该赛季/车队保存车辆性能快照并选中，系统不会代选性能。
              </p>
            )}
            {errorMessage && (
              <p className="notice bad" role="alert">
                {errorMessage}
              </p>
            )}
            <div className="row-between" style={{ marginTop: 12 }}>
              <div className="row">
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={
                    generate.isPending ||
                    disabledPerformance ||
                    !currentComplete ||
                    !catalog ||
                    trackContext.trackName === null
                  }
                >
                  {generate.isPending ? "正在生成…" : "生成调教建议"}
                </button>
                <span className="dim" style={{ fontSize: 10.5 }}>
                  只生成本地建议，不写入游戏；结果不会自动覆盖当前值或已保存版本。
                </span>
              </div>
              <span className={`badge ${performanceReady ? "good" : "warn"}`}>
                {performanceReady ? "同性能条件就绪" : "同性能条件待补"}
              </span>
            </div>
            {savedVersion && (
              <p className="dim" style={{ fontSize: 10.5, marginTop: 8 }} role="status">
                已保存 {savedVersion.setupId.slice(0, 8)}… · 版本 {savedVersion.versionNumber}
                {savedVersion.parentVersionId ? " · 保留父版本" : ""}
              </p>
            )}
          </div>
        </section>

        <div className="setup-summary">
          <section className="card" aria-labelledby="setup-recommendation-title">
            <div className="card-head">
              <div>
                <span className="eyebrow">RECOMMENDATION</span>
                <h2 id="setup-recommendation-title" style={{ marginTop: 4 }}>推荐调教</h2>
                <div className="sub">只基于版本化 21 项目录、当前输入与模型依据</div>
              </div>
              <span className={`badge ${preview ? (previewStale ? "warn" : "info") : "info"}`}>
                {preview ? (previewStale ? "已过期" : "推算值") : "未生成"}
              </span>
            </div>
            <div className="card-body">
              {preview ? (
                <>
                  <div className="row-between" style={{ alignItems: "flex-start" }}>
                    <div>
                      <h3>
                        {preview.orientation === "Race" ? "正赛" : "排位"} · {preview.isWet ? "湿地" : "干地"}
                      </h3>
                      <p className="muted" style={{ fontSize: 11.5, lineHeight: 1.6, marginTop: 4 }}>
                        {preview.tradeoffSummary}
                      </p>
                    </div>
                    {savedVersion && (
                      <span className="badge good" role="status">
                        已保存 v{savedVersion.versionNumber}
                      </span>
                    )}
                  </div>
                  {previewStale && (
                    <p className="notice warn" role="status" style={{ marginTop: 10 }}>
                      输入已变化，这份预览已过期。雷达图与推荐值仍是上次后端真实返回的结果，不会随滑条重建；请重新生成后再保存。
                    </p>
                  )}
                  {preview.analysis ? (
                    <>
                      <SetupRadar metrics={preview.analysis.metrics} />
                      <div className="row-between" style={{ marginTop: 4 }}>
                        <div>
                          <div className="eyebrow">MODEL PROFILE</div>
                          <div className="muted" style={{ fontSize: 10.5, marginTop: 4 }}>
                            目标 {objectiveLabels[preview.analysis.objective]} · 模型 {preview.analysis.modelVersion}
                          </div>
                        </div>
                        <span className="badge warn">待实际练习校准</span>
                      </div>
                      <p className="dim" style={{ fontSize: 10.5, marginTop: 8 }}>
                        本次推荐 {preview.suggestions.filter((item) => item.value !== null).length} 项有值，
                        {preview.suggestions.filter((item) => item.value === null).length} 项未覆盖；雷达只来自真实后端预览指标，不是实时滑条联动。
                      </p>
                    </>
                  ) : (
                    <div className="empty" style={{ marginTop: 12, padding: "26px 14px" }}>
                      <strong>暂无模型指标</strong>
                      <p>该预览没有返回工程指标，不绘制替代或示意图形。</p>
                    </div>
                  )}
                  <div className="setup-save">
                    <button
                      type="button"
                      className="btn btn-primary"
                      style={{ width: "100%" }}
                      onClick={submitSave}
                      disabled={save.isPending || previewStale || trackContext.trackName === null}
                    >
                      {save.isPending ? "正在保存…" : "保存为新版本"}
                    </button>
                  </div>
                </>
              ) : (
                <div className="empty" style={{ padding: "40px 16px" }}>
                  <strong>还没有推荐调教</strong>
                  <p>在左侧拖动滑条或保持空白输入，生成后显示推荐值、工程指标与依据。当前值不会被样例预填。</p>
                </div>
              )}
            </div>
          </section>

          <section className="card" aria-labelledby="setup-constraints-title">
            <div className="card-head">
              <div>
                <span className="eyebrow">INPUTS &amp; CONSTRAINTS</span>
                <h2 id="setup-constraints-title" style={{ marginTop: 4 }}>输入与约束</h2>
                <div className="sub">目标、当前值、症状、反馈、同性能与锁定</div>
              </div>
            </div>
            <div className="card-body stack-sm">
              <label className="field" htmlFor="setup-objective">
                <span>调教目标</span>
                <select
                  id="setup-objective"
                  className="select"
                  value={objective}
                  onChange={(event) => setObjective(event.target.value as "" | SetupObjective)}
                >
                  <option value="">自动推导</option>
                  {objectives.map(([value, label]) => (
                    <option key={value} value={value}>{label}</option>
                  ))}
                </select>
              </label>

              <label className="row" htmlFor="setup-same-performance" style={{ gap: 8, fontSize: 11 }}>
                <span className="muted">同性能</span>
                <select
                  id="setup-same-performance"
                  className="select"
                  value={samePerformance}
                  onChange={(event) => setSamePerformance(event.target.value as typeof samePerformance)}
                >
                  <option value="Unconfirmed">未确认</option>
                  <option value="Enabled">开启</option>
                  <option value="Disabled">关闭</option>
                </select>
              </label>
              <p className="dim" style={{ fontSize: 10.5 }}>{performanceLabel}</p>

              <div className="form-grid" style={{ display: "grid", gridTemplateColumns: "repeat(3, minmax(0, 1fr))", gap: 8 }}>
                <label className="field" htmlFor="setup-season">
                  <span>性能赛季</span>
                  <input id="setup-season" className="input" value={season} onChange={(event) => setSeason(event.target.value)} />
                </label>
                <label className="field" htmlFor="setup-team">
                  <span>性能车队</span>
                  <input
                    id="setup-team"
                    className="input"
                    value={team}
                    onChange={(event) => setTeam(event.target.value)}
                    placeholder="关闭同性能时必填"
                  />
                </label>
                <label className="field" htmlFor="setup-performance">
                  <span>车辆性能快照</span>
                  <select
                    id="setup-performance"
                    className="select"
                    value={performanceId}
                    onChange={(event) => setPerformanceId(event.target.value)}
                    disabled={!team.trim()}
                  >
                    <option value="">请选择已保存快照</option>
                    {snapshots.map((snapshot) => (
                      <option key={snapshot.id} value={snapshot.id}>
                        v{snapshot.versionNumber} · 第 {snapshot.round} 轮 · 综合 {snapshot.overall ?? "未知"}
                      </option>
                    ))}
                  </select>
                </label>
              </div>

              <fieldset style={{ border: 0, padding: 0, margin: 0 }}>
                <legend className="muted" style={{ fontSize: 10.5, marginBottom: 6 }}>驾驶症状（可选，可多选）</legend>
                <div className="row" style={{ gap: 6 }}>
                  {symptoms.map(([value, label]) => (
                    <label key={value} className={`check-pill ${selectedSymptoms.includes(value) ? "on" : ""}`}>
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

              <p className="dim" style={{ fontSize: 10.5, lineHeight: 1.65, margin: 0 }}>
                当前值在左侧每一行的滑条上直接填写；填了任意一项后必须填完 21 项才能生成。锁定使用每一行的锁图标：
                可同时锁定多个参数，再次点击解除；只有已填写当前值的行才能锁定，锁定的当前值不会被推荐覆盖。
              </p>

              <div className="form-grid" style={{ display: "grid", gridTemplateColumns: "repeat(3, minmax(0, 1fr))", gap: 8 }}>
                <label className="field" htmlFor="feedback-balance">
                  <span>平衡（负=转向过度，正=转向不足）</span>
                  <select id="feedback-balance" className="select" value={balance} onChange={(event) => setBalance(Number(event.target.value))}>
                    {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
                  </select>
                </label>
                <label className="field" htmlFor="feedback-braking">
                  <span>刹车稳定性</span>
                  <select id="feedback-braking" className="select" value={braking} onChange={(event) => setBraking(Number(event.target.value))}>
                    {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
                  </select>
                </label>
                <label className="field" htmlFor="feedback-traction">
                  <span>出弯牵引</span>
                  <select id="feedback-traction" className="select" value={traction} onChange={(event) => setTraction(Number(event.target.value))}>
                    {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
                  </select>
                </label>
              </div>
            </div>
          </section>
        </div>
      </div>
    </form>

      {preview && (
        <section className="card pad" style={{ marginTop: 18 }} aria-label="调教预览详情与依据">
          <div className="row-between">
            <div>
              <span className="eyebrow">MODEL ANALYSIS</span>
              <h3 style={{ marginTop: 4 }}>
                调教预览 · {preview.orientation === "Race" ? "正赛" : "排位"} · {preview.isWet ? "湿地" : "干地"}
              </h3>
            </div>
            <span className="badge warn">推算值</span>
          </div>
          {preview.analysis && (
            <section className="analysis" aria-labelledby="setup-analysis-title" style={{ marginTop: 14 }}>
              <div className="row-between">
                <div>
                  <h4 id="setup-analysis-title">模型评估与症状诊断</h4>
                  <p className="muted" style={{ fontSize: 11.5, marginTop: 4 }}>
                    模型 {preview.analysis.modelVersion} · 目标 {objectiveLabels[preview.analysis.objective]}
                    （{preview.analysis.objectiveSource}）。以下为工程指数和相对变化，不是圈速或游戏物理预测。
                  </p>
                </div>
                <span className="badge warn">待实际练习校准</span>
              </div>

              <div className="table-wrap" style={{ marginTop: 14 }}>
                <table className="table">
                  <caption className="sr-only">模型工程指标（0–100 指数，非圈速）</caption>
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

              <div className="analysisColumns" style={{ marginTop: 14 }}>
                <div>
                  <h5>参数敏感度</h5>
                  <ul className="modelList" aria-label="参数敏感度">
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
                  <ul className="modelList">
                    {preview.analysis.assumptions.map((item) => <li key={item}>{item}</li>)}
                  </ul>
                </div>
              </div>

              <p className="calibration">{preview.analysis.calibrationNote}
                {preview.analysis.calibrationSampleIds.length > 0 &&
                  ` 已冻结引用 ${preview.analysis.calibrationSampleIds.length} 条校准记录。`}
              </p>

              <div className="diagnoses" aria-label="症状诊断">
                {preview.analysis.diagnoses.length === 0 ? (
                  <p className="confidenceNote">未选择驾驶症状；仍可通过目标与当前调教比较看到模型权衡。</p>
                ) : (
                  preview.analysis.diagnoses.map((diagnosis) => (
                    <section key={diagnosis.symptom} className="diagnosis">
                      <h5>{diagnosis.name}</h5>
                      <p>{diagnosis.observation}</p>
                      <p><strong>{diagnosis.conclusion}</strong>（模型置信参考 {Math.round(diagnosis.confidence * 100)}%）</p>
                      {diagnosis.actions.length > 0 && (
                        <ul className="modelList" aria-label={`${diagnosis.name}调整方向`}>
                          {diagnosis.actions.map((action) => (
                            <li key={action.parameter}>
                              {action.name}：{action.direction}，{formatValue(action.parameter, action.fromValue)} → {formatValue(action.parameter, action.toValue)}
                              {action.blockedByLock ? "（锁定阻止）" : action.applied ? "（模型已采用）" : "（保持）"}。{action.note}
                            </li>
                          ))}
                        </ul>
                      )}
                      <ul className="limitations">
                        {diagnosis.limitations.map((item) => <li key={item}>{item}</li>)}
                      </ul>
                    </section>
                  ))
                )}
              </div>
            </section>
          )}
          {preview.missingBasis.length > 0 && (
            <ul className="missing">
              {preview.missingBasis.map((item) => <li key={item}>{item}</li>)}
            </ul>
          )}
          <div className="table-wrap" style={{ marginTop: 14 }}>
            <table className="table">
              <caption className="sr-only">调教建议明细与依据</caption>
              <thead>
                <tr><th>项目</th><th>建议值</th><th>区间</th><th>置信</th><th>锁定</th><th>理由与取舍</th></tr>
              </thead>
              <tbody>
                {preview.suggestions.map((suggestion: SetupSuggestionDto) => (
                  <tr key={suggestion.parameter}>
                    <th scope="row">{suggestion.name}</th>
                    <td>{formatValue(suggestion.parameter, suggestion.value)}</td>
                    <td>
                      {suggestion.low !== null && suggestion.high !== null
                        ? `${formatValue(suggestion.parameter, suggestion.low)}～${formatValue(suggestion.parameter, suggestion.high)}`
                        : "—"}
                    </td>
                    <td>{suggestion.confidence === null ? "—" : `${Math.round(suggestion.confidence * 100)}%`}</td>
                    <td>
                      {suggestion.locked ? "已锁定" : suggestion.value === null ? "—" : "可调"}
                      {suggestion.wouldHaveBeen !== null && ` · 未采用 ${formatValue(suggestion.parameter, suggestion.wouldHaveBeen)}`}
                    </td>
                    <td>{suggestion.reason}<br /><small>{suggestion.tradeoff} · {suggestion.source}</small></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="confidenceNote">{preview.confidenceNote}</p>
          <p className="disclaimer">{preview.disclaimer}</p>
        </section>
      )}

      <section id="setup-tests" className="card pad" style={{ marginTop: 18 }} aria-labelledby="setup-tests-title">
        <div className="row-between">
          <div>
            <span className="eyebrow">TEST LOG</span>
            <h2 id="setup-tests-title" style={{ marginTop: 4 }}>实际测试记录</h2>
            <p className="muted" style={{ fontSize: 11.5, lineHeight: 1.6, marginTop: 4, maxWidth: 920 }}>
              测试记录保存当时有值的调教字段快照；仅主机的非模拟、已勾选且同一版本链/模型/目标的至少 3 条可比记录，
              才会小幅提高之后生成的置信度。圈速不作因果证明，旧版本结果也不会被追溯改写。
            </p>
          </div>
            <span className="badge neutral">当前赛道：{recordTrack || "待选择"}</span>
        </div>

        {isHost && savedVersion ? (
          <form className="testForm" onSubmit={submitTest} style={{ marginTop: 14 }}>
            <p className="notice" role="note">
              记录对象：已保存版本 v{savedVersion.versionNumber}（{savedVersion.trackName} · {savedVersion.isWet ? "湿地" : "干地"}）。
              调教快照由服务端按版本 ID 固化，只保存有值的字段；未覆盖字段保持未设置，不接受前端改写。
            </p>
            <div className="testGrid">
              <label className="field" htmlFor="test-weather">
                测试天气
                <select id="test-weather" className="select" value={testWeather} onChange={(event) => setTestWeather(event.target.value as SetupTestWeather)}>
                  {(Object.keys(weatherLabels) as SetupTestWeather[]).map((value) => (
                    <option key={value} value={value}>{weatherLabels[value]}</option>
                  ))}
                </select>
              </label>
              <label className="field" htmlFor="test-air">
                气温（°C，可留空）
                <input id="test-air" className="input" type="number" step="1" value={testAir} onChange={(event) => setTestAir(event.target.value)} />
              </label>
              <label className="field" htmlFor="test-track-temperature">
                赛道温度（°C，可留空）
                <input
                  id="test-track-temperature"
                  className="input"
                  type="number"
                  step="1"
                  value={testTrack}
                  onChange={(event) => setTestTrack(event.target.value)}
                />
              </label>
              <label className="field" htmlFor="test-lap">
                圈速（秒）
                <input
                  id="test-lap"
                  className="input mono"
                  type="number"
                  step="0.001"
                  min="0.001"
                  max="3600"
                  value={testLapSeconds}
                  onChange={(event) => setTestLapSeconds(event.target.value)}
                  placeholder="例如 91.245"
                />
              </label>
              <label className="field" htmlFor="test-balance">
                平衡（负=转向过度，正=转向不足）
                <select id="test-balance" className="select" value={testBalance} onChange={(event) => setTestBalance(Number(event.target.value))}>
                  {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
                </select>
              </label>
              <label className="field" htmlFor="test-braking">
                刹车稳定性
                <select id="test-braking" className="select" value={testBraking} onChange={(event) => setTestBraking(Number(event.target.value))}>
                  {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
                </select>
              </label>
              <label className="field" htmlFor="test-traction">
                出弯牵引
                <select id="test-traction" className="select" value={testTraction} onChange={(event) => setTestTraction(Number(event.target.value))}>
                  {[-2, -1, 0, 1, 2].map((value) => <option key={value} value={value}>{value}</option>)}
                </select>
              </label>
            </div>
            <label className="row" htmlFor="test-include" style={{ gap: 8, fontSize: 11 }}>
              <input
                id="test-include"
                type="checkbox"
                checked={testInclude}
                onChange={(event) => setTestInclude(event.target.checked)}
              />
              参与未来置信度校准（至少 3 条可比记录才生效，仅影响置信度）
            </label>
            <label className="field" htmlFor="test-note">
              备注（可留空）
              <textarea
                id="test-note"
                className="input"
                rows={2}
                maxLength={1000}
                value={testNote}
                onChange={(event) => setTestNote(event.target.value)}
                placeholder="轮胎、交通、天气或驾驶感受"
              />
            </label>
            <div className="row">
              <button type="submit" className="btn btn-primary" disabled={createTest.isPending || testLapSeconds.trim() === ""}>
                {createTest.isPending ? "正在保存记录…" : "保存测试记录"}
              </button>
            </div>
          </form>
        ) : (
          <p className="notice" role="status" style={{ marginTop: 12 }}>
            {isHost
              ? "请先生成并保存一个调教版本，才能把实际测试关联到该版本。"
              : "远端只读：仅主机可新增或删除测试记录。"}
          </p>
        )}

        {testError && <p className="notice bad" role="alert" style={{ marginTop: 12 }}>{testError}</p>}
        {testMessage && <p className="notice" role="status" style={{ marginTop: 12 }}>{testMessage}</p>}
        {setupTests.isLoading && <p className="dim" style={{ marginTop: 12 }}>正在读取测试记录…</p>}
        {setupTests.isError && <p className="notice bad" role="alert" style={{ marginTop: 12 }}>{messageOf(setupTests.error)}</p>}
        {setupTests.data && setupTests.data.diagnostics.length > 0 && (
          <ul className="missing" aria-label="测试记录读取诊断">
            {setupTests.data.diagnostics.map((item) => <li key={item}>{item}</li>)}
          </ul>
        )}
        {setupTests.data && setupTests.data.records.length === 0 ? (
          <p className="dim" style={{ marginTop: 12 }}>当前赛道还没有测试记录。</p>
        ) : setupTests.data ? (
          <div className="table-wrap" style={{ marginTop: 14 }}>
            <table className="table">
              <caption className="sr-only">调教测试记录（显示当时固化的调教版本快照）</caption>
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
                      <br /><small>{record.setup.catalogVersion}{record.setup.modelVersion ? ` · ${record.setup.modelVersion}` : " · 无模型标记"}</small>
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
                              className="btn btn-primary btn-sm"
                              onClick={() => confirmDeleteTest(record.id)}
                              disabled={deleteTest.isPending}
                            >
                              确认删除记录
                            </button>
                            <button type="button" className="btn btn-sm" onClick={() => setConfirmDeleteId(null)}>取消</button>
                          </>
                        ) : (
                          <button
                            type="button"
                            className="btn btn-sm"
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
    </div>
  );
}
