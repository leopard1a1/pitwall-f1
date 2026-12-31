import { vi } from "vitest";
import type {
  AiChatRequest,
  AiChatResponseDto,
  AiConnectionTestDto,
  AiConversationRecordDto,
  AiConversationSummaryDto,
  AiStatusDto,
  BootstrapResponse,
  CreatePerformanceSnapshotRequest,
  CreateSetupTestRecordRequest,
  DataDirectoryInfoDto,
  DisclaimerDto,
  DriverPreferenceDto,
  DriverProfileDto,
  GameTitle,
  GenerateSetupRequest,
  GenerateStrategyRequest,
  PerformanceSnapshotDto,
  PreparedPlanDto,
  RacePlanStateDto,
  RacePlanVersionDto,
  RecomputeRatesRequest,
  RecomputeRatesResultDto,
  ReminderDto,
  ReminderListDto,
  SavePreparedPlanRequest,
  SessionHistoryDetailDto,
  SessionHistoryItemDto,
  SessionReviewSummaryDto,
  SettingsDto,
  SetupVersionDto,
  SetupTestRecordDto,
  StrategyProposalAdoptionDto,
  StrategyProposalDto,
  StrategyTrialResultDto,
  StrategyVersionDto,
  TrackRatesDto,
  UpdateDriverPreferenceRequest,
  UpdateAiConfigRequest,
  UpdateManualRateRequest,
  TelemetryStatusDto,
  UpdateSettingsRequest,
} from "../api/contracts";
import { DisclaimerCatalogFixture } from "./fixtures";
import { makeTrackCatalog } from "./trackCatalogFixture";
import type { TrackCatalogDto } from "../api/contracts";
import {
  coveredParameters,
  makeSetupCatalog,
  UNIFIED_CATALOG_VERSION,
  UNIFIED_MODEL_VERSION,
} from "./setupCatalogFixture";

const setupSymptomNames: Record<string, string> = {
  LowSpeedUndersteer: "低速推头",
  HighSpeedUndersteer: "高速推头",
  EntryOversteer: "入弯甩尾",
  ExitOversteer: "出弯甩尾",
  BrakeLockup: "刹车锁死",
  KerbBounce: "路肩弹跳",
  LowStraightSpeed: "直道偏慢",
  TyreOverheating: "轮胎过热",
  HighSpeedInstability: "高速不稳",
};

function appendRacePlanVersion(
  state: RacePlanStateDto,
  base: RacePlanVersionDto,
  overrides: Partial<RacePlanVersionDto>,
): RacePlanStateDto {
  const versionNumber = state.current ? state.current.versionNumber + 1 : 1;
  const version: RacePlanVersionDto = {
    ...base,
    ...overrides,
    id: `race-plan-version-${versionNumber}`,
    versionNumber,
    createdAt: "2026-12-29T12:10:00Z",
  };
  return {
    ...state,
    current: version,
    history: [version, ...state.history],
    createdNewVersion: true,
    lastEvaluatedAt: version.createdAt,
  };
}

export interface RecordedRequest {
  path: string;
  method: string;
  headers: Headers;
  body: unknown;
}

export class FakePitWallApi {
  bootstrap: BootstrapResponse;
  disclaimer: DisclaimerDto;
  settings: SettingsDto;
  telemetry: TelemetryStatusDto;
  performance: PerformanceSnapshotDto[] = [];
  setups: SetupVersionDto[] = [];
  setupTests: SetupTestRecordDto[] = [];
  strategies: StrategyVersionDto[] = [];
  historySessions: SessionHistoryItemDto[] = [];
  historyDetails: Record<string, SessionHistoryDetailDto> = {};
  historySummaryResponse: SessionReviewSummaryDto | null = null;
  dataDirectoryInfo: DataDirectoryInfoDto = {
    dataRoot: "C:\\PitWall\\data",
    totalBytes: 3_145_728,
    totalFiles: 12,
    directories: [
      { name: "比赛记录", bytes: 2_097_152, files: 8 },
      { name: "设置", bytes: 1_048_576, files: 4 },
    ],
    diagnostics: [],
    generatedAt: "2026-12-30T01:00:00Z",
  };
  openedDataDirectory: string | null = null;
  preparedPlans: PreparedPlanDto[] = [];
  racePlan: RacePlanStateDto = {
    sessionId: null,
    ready: false,
    notReadyReason: "尚未开始接收游戏数据；实时计划等待有效数据。",
    current: null,
    history: [],
    supportedLocks: ["pitWindow"],
    lastEvaluatedAt: null,
    createdNewVersion: false,
    notes: [],
  };
  racePlanEvaluateCreatesVersion = true;
  aiChatGate: Promise<void> | null = null;
  aiStatus: AiStatusDto = {
    mode: "Unconnected",
    baseUrl: null,
    model: null,
    timeoutSeconds: 30,
    revision: 0,
    hasApiKey: false,
    state: "Unconfigured",
    message: "未配置工程师 AI。",
  };
  aiChatResponse: AiChatResponseDto = {
    answer: "内置规则摘要（非 AI）：当前没有配置工程师 AI。",
    evidenceIds: ["telemetry.connection", "app.rule"],
    model: null,
    usedFallback: true,
    state: "Unconfigured",
    generatedAt: "2026-12-29T10:00:00Z",
    error: "未配置工程师 AI。",
  };
  chatError: { status: number; code: string; message: string; nextAction: string } | null = null;
  aiTrialResult: StrategyTrialResultDto | null = null;
  rates: TrackRatesDto = {
    game: "F1_25",
    trackName: "巴林国际赛道",
    revision: 0,
    updatedAt: null,
    manual: null,
    automatic: [],
    diagnostics: [],
  };
  recomputeResult: RecomputeRatesResultDto | null = null;
  aiConversationsList: AiConversationSummaryDto[] = [];
  aiConversationDetails: Record<string, AiConversationRecordDto> = {};
  aiProposalsList: StrategyProposalDto[] = [];
  aiRecordDiagnostics: string[] = [];
  reminders: ReminderListDto = {
    reminders: [],
    observedAt: "2026-12-29T12:00:00Z",
    ruleVersion: "reminders-v1",
  };
  profile: DriverProfileDto;
  preference: DriverPreferenceDto = {
    game: "F1_25",
    revision: 0,
    riskAppetite: "Balanced",
    priority: "Balanced",
  };
  readonly requests: RecordedRequest[] = [];
  readonly fetch: ReturnType<typeof vi.fn>;
  forceConfirmError: { status: number; body: unknown } | null = null;
  trackCatalogBuilder: ((game: GameTitle) => TrackCatalogDto) | null = null;

  constructor(options: { isHost?: boolean; confirmed?: boolean } = {}) {
    const isHost = options.isHost ?? true;
    const confirmed = options.confirmed ?? false;
    this.bootstrap = makeBootstrap({ isHost, confirmed });
    this.disclaimer = DisclaimerCatalogFixture;
    this.settings = makeSettings(confirmed ? 1 : 0);
    this.telemetry = {
      receiving: false,
      game: "F1_25",
      connectionState: "Stopped",
      listenAddress: "127.0.0.1",
      port: 20777,
      lastValidAt: null,
      lastErrorAt: null,
      lastError: null,
      acceptedFrames: 0,
      rejectedFrames: 0,
      droppedFrames: 0,
      simulated: true,
      session: null,
    };
    this.profile = emptyProfile();
    this.fetch = vi.fn(this.handle);
    vi.stubGlobal("fetch", this.fetch);
  }

  private handle = async (input: RequestInfo | URL, init?: RequestInit): Promise<Response> => {
    const path = typeof input === "string" ? input : input instanceof URL ? input.pathname : input.url;
    const method = (init?.method ?? "GET").toUpperCase();
    const headers = new Headers(init?.headers);
    const body = typeof init?.body === "string" ? (JSON.parse(init.body) as unknown) : null;
    this.requests.push({ path, method, headers, body });

    if (path === "/api/v1/bootstrap" && method === "GET") {
      return json(this.bootstrap);
    }
    if (path === "/api/v1/disclaimer" && method === "GET") {
      return json(this.disclaimer);
    }
    if (path === "/api/v1/system/disclaimer/confirm" && method === "POST") {
      this.requireCsrf(headers);
      if (this.forceConfirmError) {
        return json(this.forceConfirmError.body, this.forceConfirmError.status);
      }
      const request = body as { version: string; hash: string };
      if (
        request.version !== this.disclaimer.version ||
        request.hash !== this.disclaimer.hash
      ) {
        return problem(409, "DISCLAIMER_CHANGED", "免责声明已更新，请重新阅读。", "刷新后重试。");
      }
      this.bootstrap = {
        ...this.bootstrap,
        confirmation: {
          ...this.bootstrap.confirmation,
          required: false,
          confirmed: true,
          acceptedAt: "2026-12-29T10:00:00Z",
        },
      };
      this.settings = {
        ...this.settings,
        revision: this.settings.revision + 1,
        disclaimerAcceptedAt: "2026-12-29T10:00:00Z",
      };
      return json({ confirmed: true });
    }
    if (path === "/api/v1/system/exit" && method === "POST") {
      this.requireCsrf(headers);
      return json({ accepted: true }, 202);
    }
    if (path === "/api/v1/system/restart" && method === "POST") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "重启本机服务只允许在主机上执行。", "请在主机操作。");
      }
      if (this.telemetry.receiving) {
        return problem(409, "RECEIVER_ACTIVE", "接收进行中，不能重启本机服务。", "请先停止接收。");
      }
      return json({ accepted: true }, 202);
    }
    if (path === "/api/v1/host/data-directory" && method === "GET") {
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "数据目录信息只允许在主机查看。", "请在主机浏览器中打开 PitWall。");
      }
      return json(this.dataDirectoryInfo);
    }
    if (path === "/api/v1/host/data-directory/open" && method === "POST") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "打开数据目录只允许在主机执行。", "请在主机浏览器中打开 PitWall。");
      }
      this.openedDataDirectory = this.dataDirectoryInfo.dataRoot;
      return json({ accepted: true, dataRoot: this.dataDirectoryInfo.dataRoot });
    }
    if (path === "/api/v1/host/settings" && method === "GET") {
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "修改主机设置只允许在主机上执行。", "请在主机操作。");
      }
      if (!this.bootstrap.confirmation.confirmed) {
        return problem(428, "DISCLAIMER_NOT_CONFIRMED", "需要先确认。", "请确认。");
      }
      return json(this.settings);
    }
    if (path.startsWith("/api/v1/tracks/catalog?") && method === "GET") {
      const url = new URL(path, "http://pitwall.local");
      const game = (url.searchParams.get("game") ?? "F1_25") as GameTitle;
      return json(this.trackCatalogBuilder ? this.trackCatalogBuilder(game) : makeTrackCatalog(game));
    }
    if (path === "/api/v1/host/settings" && method === "PUT") {
      this.requireCsrf(headers);
      const request = body as UpdateSettingsRequest;
      if (request.revision !== this.settings.revision) {
        return problem(409, "SETTINGS_CONFLICT", "设置已被其他操作修改。", "刷新后重试。");
      }
      this.settings = { ...this.settings, ...request, revision: this.settings.revision + 1 };
      this.telemetry = { ...this.telemetry, game: request.defaultGame };
      return json(this.settings);
    }
    if (path === "/api/v1/telemetry/status" && method === "GET") {
      return json(this.telemetry);
    }
    if (path === "/api/v1/host/telemetry/start" && method === "POST") {
      this.requireCsrf(headers);
      this.telemetry = {
        ...this.telemetry,
        receiving: true,
        connectionState: "Waiting",
        port: this.settings.telemetryPort,
        acceptedFrames: 0,
        rejectedFrames: 0,
        droppedFrames: 0,
        lastValidAt: null,
        lastError: null,
      };
      return json(this.telemetry);
    }
    if (path === "/api/v1/host/telemetry/stop" && method === "POST") {
      this.requireCsrf(headers);
      this.telemetry = {
        ...this.telemetry,
        receiving: false,
        connectionState: "Stopped",
        session: this.telemetry.session
          ? { ...this.telemetry.session, hasActiveSession: false }
          : null,
      };
      return json(this.telemetry);
    }
    if (path === "/api/v1/live/ticket" && method === "POST") {
      this.requireCsrf(headers);
      return json({ ticket: "test-live-ticket", expiresAt: "2026-12-29T10:01:00Z" });
    }
    if (path.startsWith("/api/v1/garage/performance?") && method === "GET") {
      const url = new URL(path, "http://pitwall.local");
      const season = url.searchParams.get("season") ?? "";
      const team = url.searchParams.get("team") ?? "";
      return json({
        snapshots: this.performance.filter((item) => item.season === season && item.team === team),
        diagnostics: [],
      });
    }
    if (path === "/api/v1/garage/performance" && method === "POST") {
      this.requireCsrf(headers);
      const request = body as CreatePerformanceSnapshotRequest;
      const previous = this.performance.filter((item) => item.season === request.season && item.team === request.team);
      const snapshot: PerformanceSnapshotDto = {
        id: `perf-${previous.length + 1}`,
        versionNumber: previous.length + 1,
        game: request.game,
        season: request.season,
        team: request.team,
        aerodynamics: request.aerodynamics,
        chassis: request.chassis,
        powerUnit: request.powerUnit,
        reliability: request.reliability,
        overall: request.overall,
        source: "Manual",
        lockedFields: request.lockedFields,
        createdAt: "2026-12-29T10:00:00Z",
        round: request.round,
        previousSnapshotId: previous.at(-1)?.id ?? null,
        staleReason: null,
      };
      this.performance.push(snapshot);
      return json(snapshot);
    }
    const setupCopy = path.match(/^\/api\/v1\/setups\/([^/?]+)\/copy\?/);
    if (setupCopy && method === "POST") {
      this.requireCsrf(headers);
      const source = this.setups.find(
        (item) => item.id === decodeURIComponent(setupCopy[1] ?? ""),
      );
      if (!source) {
        return problem(404, "SETUP_VERSION_NOT_FOUND", "未找到要复制的调教版本。", "请刷新调教库并重新选择版本。");
      }
      const created: SetupVersionDto = {
        ...source,
        id: `setup-version-${this.setups.length + 1}-copy`,
        setupId: `setup-${this.setups.length + 1}-copy`,
        versionNumber: 1,
        parentVersionId: source.id,
        createdAt: "2026-12-29T11:00:00Z",
      };
      this.setups.push(created);
      return json(created);
    }
    const setupDelete = path.match(/^\/api\/v1\/setups\/([^/?]+)\?/);
    if (setupDelete && method === "DELETE") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "删除车库版本只允许在运行 PitWall 的主机上执行。", "请在主机浏览器中打开 PitWall 后再试。");
      }
      const id = decodeURIComponent(setupDelete[1] ?? "");
      const target = this.setups.find((item) => item.id === id);
      if (!target) {
        return problem(404, "SETUP_VERSION_NOT_FOUND", "未找到要删除的调教版本。", "请刷新调教库后重试。");
      }
      const chain = this.setups.filter((item) => item.setupId === target.setupId);
      const latestVersion = Math.max(...chain.map((item) => item.versionNumber));
      if (latestVersion === target.versionNumber) {
        return problem(
          409,
          "SETUP_VERSION_REFERENCED",
          `调教版本 v${target.versionNumber} 仍被引用，不能删除：当前版本引用（调教链 ${target.setupId.slice(0, 8)}… 的最新版本 v${target.versionNumber}，当前备战与就绪默认引用）。`,
          "只能删除已被新版本取代的旧版本；请先保存新版本，再删除旧版本。",
        );
      }
      this.setups = this.setups.filter((item) => item.id !== id);
      return json({
        versionId: target.id,
        setupId: target.setupId,
        versionNumber: target.versionNumber,
        game: target.game,
        trackName: target.trackName,
        deletedAt: "2026-12-29T11:30:00Z",
        auditLog: "garage-deletions.jsonl",
      });
    }
    if ((path === "/api/v1/setups/generate" || path === "/api/v1/setups") && method === "POST") {
      this.requireCsrf(headers);
      const request = body as GenerateSetupRequest;
      if (request.samePerformance === "Unconfirmed") {
        return problem(409, "SAME_PERFORMANCE_UNCONFIRMED", "同性能状态尚未确认。", "请先明确选择。");
      }
      if (request.samePerformance === "Disabled" && !request.performanceSnapshotId) {
        return problem(400, "PERFORMANCE_REQUIRED", "同性能关闭时必须选择车辆性能快照。", "请先录入或选择车辆性能快照。");
      }
      const isSave = path === "/api/v1/setups";
      const chain = isSave && request.setupId
        ? this.setups.filter((item) => item.setupId === request.setupId)
        : [];
      const versionNumber = isSave ? chain.length + 1 : 0;
      const currentFront = request.currentValues?.FrontWing ?? null;
      const objective = request.objective ??
        (request.isWet ? "WetStability" : request.orientation === "Qualifying" ? "QualifyingPace" : "RaceBalance");
      const baseRecommendations: Record<string, number> = {
        FrontWing: 25,
        RearWing: 25,
        OnThrottleDifferential: 75,
        OffThrottleDifferential: 75,
        FrontAntiRollBar: 11,
        RearAntiRollBar: 11,
        FrontRideHeight: 40,
        RearRideHeight: 40,
        FrontBrakeDistributionPercent: 56,
      };
      const catalog = makeSetupCatalog(request.game);
      const recommendations = new Map<string, number>();
      for (const parameter of catalog.parameters) {
        const base = baseRecommendations[parameter.parameter];
        const locked = request.lockedValues[parameter.parameter];
        if (coveredParameters.has(parameter.parameter) && base !== undefined) {
          recommendations.set(parameter.parameter, locked ?? base);
        }
      }
      const recommendedFront = recommendations.get("FrontWing") ?? 25;
      const version: SetupVersionDto = {
        id: isSave ? `setup-version-${this.setups.length + 1}` : "preview-1",
        setupId: isSave ? request.setupId ?? `setup-${this.setups.length + 1}` : "setup-preview",
        versionNumber,
        parentVersionId: chain.at(-1)?.id ?? null,
        game: request.game,
        trackName: request.trackName,
        createdAt: "2026-12-29T10:00:00Z",
        orientation: request.orientation,
        isWet: request.isWet,
        samePerformance: request.samePerformance,
        performanceSnapshotId: request.performanceSnapshotId,
        catalogVersion: UNIFIED_CATALOG_VERSION,
        inputFingerprint: "test-fingerprint",
        suggestions: catalog.parameters.map((parameter) => {
          const base = baseRecommendations[parameter.parameter];
          const lockedValue = request.lockedValues[parameter.parameter];
          if (!coveredParameters.has(parameter.parameter) || base === undefined) {
            return {
              parameter: parameter.parameter,
              name: parameter.name,
              value: null,
              low: null,
              high: null,
              confidence: null,
              locked: lockedValue !== undefined,
              wouldHaveBeen: null,
              reason: `当前模型没有“${parameter.name}”的调校依据，手动生成不给出推荐值，标记为未覆盖。`,
              tradeoff: parameter.tradeoff,
              source: "未覆盖 · 无模型依据",
            };
          }

          const value = lockedValue ?? base;
          const wouldHaveBeen = lockedValue !== undefined && lockedValue !== base ? base : null;
          return {
            parameter: parameter.parameter,
            name: parameter.name,
            value,
            low: value,
            high: value,
            confidence: 0.8,
            locked: lockedValue !== undefined,
            wouldHaveBeen,
            reason: lockedValue !== undefined
              ? `${parameter.name}已锁定，未采用变更。`
              : `${parameter.name}影响车辆平衡。`,
            tradeoff: parameter.tradeoff,
            source: `推算 · ${UNIFIED_CATALOG_VERSION} · ${UNIFIED_MODEL_VERSION}`,
          };
        }),
        tradeoffSummary: "整体平衡取舍。",
        confidenceNote: "置信度受依据完整度影响。",
        disclaimer: "辅助估算，不保证游戏内效果。",
        missingBasis: [],
        analysis: {
          modelVersion: UNIFIED_MODEL_VERSION,
          objective,
          objectiveSource: request.objective ? "用户选择" : "自动推导",
          metrics: [
            {
              key: "balance",
              name: "平衡",
              current: currentFront === null ? null : 50,
              recommended: 50,
              delta: currentFront === null ? null : 0,
              target: 50,
              note: "50 为模型中性；仅工程指数。",
            },
          ],
          sensitivities: [
            {
              parameter: "FrontWing",
              name: "前翼气动设置",
              influence: 1,
              direction: "提高更有利",
              note: "相对模型综合分的一个步进敏感度；不是圈速秒数。",
            },
          ],
          diagnoses: (request.symptoms ?? []).map((symptom) => ({
            symptom,
            name: setupSymptomNames[symptom] ?? symptom,
            observation: `已记录驾驶感受“${setupSymptomNames[symptom] ?? symptom}”；这是主观症状。`,
            conclusion: "模型采用 1 项方向调整；其余项目受锁定或综合取舍影响。",
            actions: [
              {
                parameter: "FrontWing",
                name: "前翼气动设置",
                direction: "提高",
                fromValue: currentFront,
                toValue: recommendedFront,
                applied: true,
                blockedByLock: false,
                note: `模型综合权衡后从 ${currentFront ?? "模型中性种子"} 调整为 ${recommendedFront}。`,
              },
            ],
            limitations: ["模型仅覆盖 9 项与旧方向同义的参数；其余 12 项未覆盖。"],
            confidence: 0.75,
          })),
          calibrationSampleIds: [],
          assumptions: ["模型使用固定工程系数；不是游戏物理模拟。"],
          calibrationNote: "没有同一版本链、条件与模型版本可比的测试记录；本次未校准置信度。",
          confidenceAdjustment: 0,
        },
      };
      if (isSave) this.setups.push(version);
      return json(version);
    }
    if (path.startsWith("/api/v1/setups/catalog?") && method === "GET") {
      const url = new URL(path, "http://pitwall.local");
      const game = (url.searchParams.get("game") ?? "F1_25") as GenerateSetupRequest["game"];
      return json(makeSetupCatalog(game));
    }
    if (path.startsWith("/api/v1/setups?") && method === "GET") {
      const url = new URL(path, "http://pitwall.local");
      const track = url.searchParams.get("track") ?? "";
      return json({
        versions: [...this.setups].reverse().filter((item) => item.trackName === track),
        diagnostics: [],
      });
    }
    if (path.startsWith("/api/v1/setup-tests?") && method === "GET") {
      const url = new URL(path, "http://pitwall.local");
      const track = url.searchParams.get("track") ?? "";
      return json({
        records: [...this.setupTests].reverse().filter((item) => item.setup.trackName === track),
        diagnostics: [],
      });
    }
    if (path === "/api/v1/setup-tests" && method === "POST") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "测试记录只允许在主机上写入。", "请在主机浏览器中操作。");
      }
      const request = body as CreateSetupTestRecordRequest;
      const source = this.setups.find((item) => item.id === request.setupVersionId);
      if (!source) {
        return problem(404, "SETUP_VERSION_NOT_FOUND", "未找到要记录测试的调教版本。", "请重新选择已保存的版本。");
      }
      const record: SetupTestRecordDto = {
        id: `setup-test-${this.setupTests.length + 1}`,
        recordedAt: "2026-12-29T12:30:00Z",
        setup: {
          game: source.game,
          trackName: source.trackName,
          setupId: source.setupId,
          setupVersionId: source.id,
          versionNumber: source.versionNumber,
          catalogVersion: source.catalogVersion,
          modelVersion: source.analysis?.modelVersion ?? null,
          isWet: source.isWet,
          orientation: source.orientation,
          objective: source.analysis?.objective ??
            (source.isWet ? "WetStability" : source.orientation === "Qualifying" ? "QualifyingPace" : "RaceBalance"),
          values: Object.fromEntries(
            source.suggestions
              .filter((item): item is typeof item & { value: number } => item.value !== null)
              .map((item) => [item.parameter, item.value]),
          ),
        },
        weather: request.weather,
        airTemperatureC: request.airTemperatureC,
        trackTemperatureC: request.trackTemperatureC,
        lapTimeMs: request.lapTimeMs,
        feedbackBalance: request.feedbackBalance,
        feedbackBrakingStability: request.feedbackBrakingStability,
        feedbackTraction: request.feedbackTraction,
        note: request.note,
        includeInCalibration: request.includeInCalibration,
        simulated: false,
        schemaVersion: 1,
      };
      this.setupTests.push(record);
      return json(record);
    }
    const setupTestDelete = path.match(/^\/api\/v1\/setup-tests\/([^/?]+)$/);
    if (setupTestDelete && method === "DELETE") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "删除测试记录只允许在主机上执行。", "请在主机浏览器中操作。");
      }
      const id = decodeURIComponent(setupTestDelete[1] ?? "");
      const target = this.setupTests.find((item) => item.id === id);
      if (!target) {
        return problem(404, "SETUP_TEST_RECORD_NOT_FOUND", "未找到要删除的调教测试记录。", "请刷新后重试。");
      }
      this.setupTests = this.setupTests.filter((item) => item.id !== id);
      return json({
        recordId: id,
        weather: target.weather,
        lapTimeMs: target.lapTimeMs,
        deletedAt: "2026-12-29T12:35:00Z",
        auditLog: "setup-test-deletions.jsonl",
      });
    }
    if (path.startsWith("/api/v1/profile?") && method === "GET") {
      return json(this.profile);
    }
    if (path.startsWith("/api/v1/profile/preferences") && method === "GET") {
      return json(this.preference);
    }
    if (path === "/api/v1/profile/preferences" && method === "PUT") {
      this.requireCsrf(headers);
      const request = body as UpdateDriverPreferenceRequest;
      if (request.revision !== this.preference.revision) {
        return problem(409, "PREFERENCE_CONFLICT", "驾驶偏好已被其他操作修改。", "请刷新后重试。");
      }
      this.preference = {
        game: request.game,
        revision: this.preference.revision + 1,
        riskAppetite: request.riskAppetite,
        priority: request.priority,
      };
      return json(this.preference);
    }
    if (path === "/api/v1/profile/clear" && method === "POST") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "清空驾驶画像只允许在主机上执行。", "请在主机操作。");
      }
      this.profile = {
        ...emptyProfile(),
        clearedAt: "2026-12-29T10:00:00Z",
      };
      return json(this.profile);
    }
    if (path.startsWith("/api/v1/strategies?") && method === "GET") {
      const url = new URL(path, "http://pitwall.local");
      const track = url.searchParams.get("track") ?? "";
      return json({
        versions: [...this.strategies].reverse().filter((item) => item.trackName === track),
        diagnostics: [],
      });
    }
    const strategyCopy = path.match(/^\/api\/v1\/strategies\/([^/?]+)\/copy\?/);
    if (strategyCopy && method === "POST") {
      this.requireCsrf(headers);
      const source = this.strategies.find(
        (item) => item.id === decodeURIComponent(strategyCopy[1] ?? ""),
      );
      if (!source) {
        return problem(404, "STRATEGY_VERSION_NOT_FOUND", "未找到要复制的策略版本。", "请刷新策略库并重新选择版本。");
      }
      const created: StrategyVersionDto = {
        ...source,
        id: `strategy-version-${this.strategies.length + 1}-copy`,
        strategyId: `strategy-${this.strategies.length + 1}-copy`,
        versionNumber: 1,
        parentVersionId: source.id,
        createdAt: "2026-12-29T11:00:00Z",
      };
      this.strategies.push(created);
      return json(created);
    }
    const strategyDelete = path.match(/^\/api\/v1\/strategies\/([^/?]+)\?/);
    if (strategyDelete && method === "DELETE") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "删除车库版本只允许在运行 PitWall 的主机上执行。", "请在主机浏览器中打开 PitWall 后再试。");
      }
      const id = decodeURIComponent(strategyDelete[1] ?? "");
      const target = this.strategies.find((item) => item.id === id);
      if (!target) {
        return problem(404, "STRATEGY_VERSION_NOT_FOUND", "未找到要删除的策略版本。", "请刷新策略库后重试。");
      }
      const chain = this.strategies.filter((item) => item.strategyId === target.strategyId);
      const latestVersion = Math.max(...chain.map((item) => item.versionNumber));
      if (latestVersion === target.versionNumber) {
        return problem(
          409,
          "STRATEGY_VERSION_REFERENCED",
          `策略版本 v${target.versionNumber} 仍被引用，不能删除：当前版本引用（策略链 ${target.strategyId.slice(0, 8)}… 的最新版本 v${target.versionNumber}，当前备战与 AI 试算基准）。`,
          "只能删除已被新版本取代的旧版本；请先保存新版本，再删除旧版本。",
        );
      }
      this.strategies = this.strategies.filter((item) => item.id !== id);
      return json({
        versionId: target.id,
        strategyId: target.strategyId,
        versionNumber: target.versionNumber,
        game: target.game,
        trackName: target.trackName,
        deletedAt: "2026-12-29T11:30:00Z",
        auditLog: "garage-deletions.jsonl",
      });
    }
    if ((path === "/api/v1/strategies/generate" || path === "/api/v1/strategies") && method === "POST") {
      this.requireCsrf(headers);
      const request = body as GenerateStrategyRequest;
      if (request.samePerformance === "Unconfirmed") {
        return problem(409, "SAME_PERFORMANCE_UNCONFIRMED", "同性能状态尚未确认。", "请先明确选择。");
      }
      const isSave = path === "/api/v1/strategies";
      const chain = isSave && request.strategyId
        ? this.strategies.filter((item) => item.strategyId === request.strategyId)
        : [];
      const reliable = request.manualRateSeconds !== null;
      const primaryStops = request.raceKind === "Sprint" || request.totalLaps <= 5 ? 0 : 1;
      const makePlan = (role: string, stops: number, offset: number) => ({
        role,
        stopCount: stops,
        stints: [{ startLap: 1, endLap: request.totalLaps, compound: "Medium" as const }],
        expectedTimeSeconds: request.totalLaps * request.baseLapSeconds + stops * request.pitLaneLossSeconds + offset,
        lowTimeSeconds: request.totalLaps * request.baseLapSeconds + stops * request.pitLaneLossSeconds + offset - 3,
        highTimeSeconds: request.totalLaps * request.baseLapSeconds + stops * request.pitLaneLossSeconds + offset + 4,
        confidence: reliable ? 0.7 : 0.45,
        startingTyre: "Medium",
        pitWindows: stops === 0 ? "无需进站（0 停）" : "第 9–11 圈",
        tyreTarget: "中性胎 L1-20",
        fuelTarget: "约 1.80 kg/圈",
        rainPlan: "降雨时准备半雨胎。",
        safetyCarPlan: "安全车期间保养轮胎与燃油。",
        ruleNotes:
          request.raceKind === "Sprint"
            ? "冲刺赛不强制进站；是否停站由赛程、规则与条件决定。"
            : request.totalLaps <= 5
              ? "短程不预设必然进站；本方案可包含 0 停。"
              : "干地正赛以至少一次停站作为规则基线；具体规则以当前游戏版本为准。",
        rationale: "按预计总时间与风险偏好排序。",
      });
      const version: StrategyVersionDto = {
        id: isSave ? `strategy-version-${this.strategies.length + 1}` : "strategy-preview-1",
        strategyId: isSave ? request.strategyId ?? `strategy-${this.strategies.length + 1}` : "strategy-preview",
        versionNumber: isSave ? chain.length + 1 : 0,
        parentVersionId: chain.at(-1)?.id ?? null,
        game: request.game,
        raceKind: request.raceKind,
        raceLength: request.raceLength,
        totalLaps: request.totalLaps,
        isWet: request.isWet,
        trackName: request.trackName,
        createdAt: "2026-12-29T10:00:00Z",
        samePerformance: request.samePerformance,
        performanceSnapshotId: null,
        risk: request.risk,
        degradationReliable: reliable,
        degradationSecondsPerLap: reliable ? request.manualRateSeconds : null,
        degradationSource: reliable ? "手动倍率" : "暂无可靠数据",
        degradationReason: reliable ? "手动值已锁定。" : "暂无可靠数据：需要至少 3 个可比 stint 且 10 个干净绿旗圈。",
        inputFingerprint: "strategy-test-fingerprint",
        primary: makePlan("主方案", primaryStops, 0),
        backup: makePlan("备选方案", primaryStops, 2.5),
        explanation: "按预计总时间排序。",
        disclaimer: "辅助估算，不保证游戏内效果。",
        missingBasis: reliable ? [] : ["暂无可靠数据：需要至少 3 个可比 stint 且 10 个干净绿旗圈。"],
      };
      if (isSave) this.strategies.push(version);
      return json(version);
    }
    if (path === "/api/v1/race-plan" && method === "GET") {
      return json(this.racePlan);
    }
    if (path === "/api/v1/race-plan/evaluate" && method === "POST") {
      this.requireCsrf(headers);
      if (!this.racePlan.ready || !this.racePlan.current || !this.racePlanEvaluateCreatesVersion) {
        return json({ ...this.racePlan, createdNewVersion: false });
      }
      const current = this.racePlan.current;
      this.racePlan = appendRacePlanVersion(this.racePlan, current, {
        status: "PitDue",
        headline: "重新评估后的计划",
        action: "重新评估产生的实时建议（人工确认）。",
        reason: "手动重新评估：依据实时读数与基础策略。",
        source: "Manual",
        trigger: "manual",
        parentVersionId: current.id,
      });
      return json(this.racePlan);
    }
    if (path === "/api/v1/race-plan/locks" && method === "POST") {
      this.requireCsrf(headers);
      const request = body as { lockedFields?: string[] };
      const fields = request.lockedFields ?? [];
      if (!this.racePlan.ready || !this.racePlan.current) {
        return problem(409, "RACE_PLAN_NOT_READY", "实时计划尚未就绪，不能修改锁定。", "请先确保比赛数据已连接且已保存就绪方案，并等待实时计划生成。");
      }
      if (fields.some((field) => !this.racePlan.supportedLocks.includes(field))) {
        return problem(400, "RACE_PLAN_LOCK_INVALID", "只支持锁定进站窗口（pitWindow）。", "请使用支持的决策字段，未知字段不会被保存。");
      }
      const current = this.racePlan.current;
      const added = fields.filter((field) => !current.lockedFields.includes(field));
      if (added.includes("pitWindow") && current.windowStart === null) {
        return problem(409, "RACE_PLAN_LOCK_UNAVAILABLE", "当前计划没有可供锁定的进站窗口（例如尚未收到圈数或当前为最后一段）。", "请在出现计划进站窗口后再锁定，或保持未锁定。");
      }
      const locking = added.length > 0;
      this.racePlan = appendRacePlanVersion(this.racePlan, current, {
        lockedFields: [...fields],
        parentVersionId: current.id,
        source: "Manual",
        trigger: locking ? "lock" : "unlock",
        reason: `${current.reason} 手动${locking ? "锁定进站窗口" : "解除锁定进站窗口"}。`,
      });
      return json(this.racePlan);
    }
    if (path === "/api/v1/race-plan/restore" && method === "POST") {
      this.requireCsrf(headers);
      const request = body as { versionId?: string };
      if (!this.racePlan.ready || !this.racePlan.current) {
        return problem(409, "RACE_PLAN_NOT_READY", "实时计划尚未就绪，不能恢复旧版。", "请先确保比赛数据已连接且已保存就绪方案。");
      }
      const target = this.racePlan.history.find((item) => item.id === request.versionId);
      if (!target) {
        return problem(404, "RACE_PLAN_VERSION_NOT_FOUND", "未找到要恢复的实时计划版本。", "请刷新实时计划历史后重试。");
      }
      const current = this.racePlan.current;
      if (
        current.lockedFields.includes("pitWindow") &&
        (target.windowStart !== current.windowStart ||
          target.windowEnd !== current.windowEnd ||
          target.plannedPitLap !== current.plannedPitLap)
      ) {
        return problem(409, "RACE_PLAN_LOCK_CONFLICT", "恢复旧版会改变已锁定的进站窗口；锁未被破坏，恢复未执行。", "请先明确解除进站窗口锁定，再恢复旧版。");
      }
      this.racePlan = appendRacePlanVersion(this.racePlan, target, {
        lockedFields: [...current.lockedFields],
        parentVersionId: current.id,
        source: "Restore",
        trigger: "restore",
        reason: `恢复旧版 v${target.versionNumber}；以旧内容生成新的当前版本，保留中间历史。`,
      });
      return json(this.racePlan);
    }
    if (path.startsWith("/api/v1/preparation?") && method === "GET") {
      const url = new URL(path, "http://pitwall.local");
      const game = url.searchParams.get("game") ?? "F1_25";
      const track = url.searchParams.get("track") ?? "";
      const plans = this.preparedPlans
        .filter((item) => item.game === game && item.trackName === track)
        .sort((left, right) => right.revision - left.revision);
      return json({ current: plans[0] ?? null, history: plans, diagnostics: [] });
    }
    if (path === "/api/v1/preparation/ready" && method === "POST") {
      this.requireCsrf(headers);
      const request = body as SavePreparedPlanRequest;
      if (!request.confirmed) {
        return problem(400, "PREPARATION_CONFIRM_REQUIRED", "标记就绪需要明确确认。", "请在备战页就绪检查中点击“保存就绪方案”。");
      }
      const existing = this.preparedPlans.filter(
        (item) => item.game === request.game && item.trackName === request.trackName,
      );
      const revision = existing.reduce((max, item) => Math.max(max, item.revision), 0) + 1;
      const plan: PreparedPlanDto = {
        id: `prepared-${revision}`,
        revision,
        game: request.game,
        trackName: request.trackName,
        raceKind: request.raceKind,
        raceLength: request.raceLength,
        totalLaps: request.totalLaps,
        isWet: request.isWet,
        samePerformance: request.samePerformance,
        performanceSnapshotId: request.performanceSnapshotId,
        setupVersionId: request.setupVersionId,
        setupId: "setup-chain",
        setupVersionNumber: 1,
        strategyVersionId: request.strategyVersionId,
        strategyId: "strategy-chain",
        strategyVersionNumber: 1,
        createdAt: "2026-12-29T12:00:00Z",
        checks: [
          "游戏数据已连接（F1_25，端口 20777；模拟/测试源：是）。",
          "同性能：开启（不参与计算）。",
          `赛道与干湿一致：${request.trackName} · ${request.isWet ? "湿地" : "干地"}。`,
          "调教 setup-c… · v1 为该调教链最新版本。",
          "策略 strateg… · v1 为该策略链最新版本。",
        ],
        nonBlocking: [
          "工程师 AI 可用性不阻断就绪；不可用时内置算法继续工作。",
          "语音能力尚未实现，不阻断就绪。",
          "自动切换实时视图属于页面导航偏好，不阻断就绪。",
        ],
      };
      this.preparedPlans.push(plan);
      return json(plan);
    }
    if (path === "/api/v1/history" && method === "GET") {
      return json({
        sessions: [...this.historySessions].sort((left, right) => right.startedAt.localeCompare(left.startedAt)),
        diagnostics: [],
      });
    }
    if (
      path.startsWith("/api/v1/history/") &&
      path.endsWith("/ai-summary") &&
      method === "POST"
    ) {
      this.requireCsrf(headers);
      const id = decodeURIComponent(
        path.slice("/api/v1/history/".length, -"/ai-summary".length),
      );
      const detail = this.historyDetails[id];
      if (!detail) {
        return problem(404, "SESSION_NOT_FOUND", "未找到该场比赛记录。", "请刷新历史列表后重试。");
      }
      if (detail.session.status === "Active") {
        return problem(
          409,
          "SESSION_ACTIVE",
          "该场次仍在记录中，不能生成赛后总结。",
          "请先停止接收并等待场次封存，再生成赛后总结。",
        );
      }
      const summary: SessionReviewSummaryDto = this.historySummaryResponse ?? {
        sessionId: id,
        generatedAt: "2026-12-29T12:30:00Z",
        usedFallback: true,
        state: "Unconfigured",
        model: null,
        answer: "内置规则摘要（非 AI）：已提交圈与事件记录已读取；未配置工程师 AI。",
        evidenceIds: ["session:status", "events:pits"],
        evidence: [
          {
            id: "session:status",
            source: "场次清单",
            observedAt: "2026-12-29T10:00:00Z",
            quality: "不完整",
            text: "状态：StoppedIncomplete；未完成原因：用户停止接收；不得视为正常完赛。",
          },
          {
            id: "events:pits",
            source: "遥测 PlayerPitEntry",
            observedAt: "2026-12-29T10:00:00Z",
            quality: "游戏状态采样",
            text: "没有记录到 PlayerPitEntry；旧场次可能未采集该事件，不能据此判定没有进站。",
          },
        ],
        limitations: ["总结只使用已提交圈、事件与内嵌副本。"],
        error: "内置算法继续工作；未连接工程师 AI。",
      };
      detail.reviewSummary = summary;
      return json(summary);
    }
    if (path.startsWith("/api/v1/history/") && method === "DELETE") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "删除比赛只允许在运行 PitWall 的主机上执行。", "请在主机浏览器中打开 PitWall 后再试。");
      }
      const id = decodeURIComponent(path.slice("/api/v1/history/".length));
      const session = this.historySessions.find((item) => item.id === id);
      if (!session) {
        return problem(404, "SESSION_NOT_FOUND", "未找到该场比赛记录。", "请刷新历史列表后重试。");
      }
      const request = body as { confirmed?: boolean };
      if (!request?.confirmed) {
        return problem(400, "DELETE_CONFIRMATION_REQUIRED", "删除比赛记录需要明确确认。", "请在页内确认后再删除；取消不会改动任何资料。");
      }
      if (session.status === "Active") {
        return problem(409, "SESSION_ACTIVE", "该场次正在记录中，不能删除。", "请先停止接收并等待场次封存，再在历史页删除。");
      }
      this.historySessions = this.historySessions.filter((item) => item.id !== id);
      delete this.historyDetails[id];
      return json({
        sessionId: id,
        game: session.game,
        trackName: session.trackName,
        status: session.status,
        startedAt: session.startedAt,
        endedAt: session.endedAt,
        lapsRemoved: session.committedLapCount,
        eventsRemoved: session.eventCount,
        segmentsRemoved: session.rawSegmentCount,
        deletedAt: "2026-12-29T12:00:00Z",
        rateRecomputed: true,
        rateSummary: "已清除 0 个旧自动倍率范围并按剩余场次重建：扫描 0 场、可用 0 场、得到 0 个范围。",
        diagnostics: [],
        auditLog: "history-deletions.jsonl",
        racePlanVersionsRemoved: 2,
      });
    }
    if (path.startsWith("/api/v1/history/") && method === "GET") {
      const id = decodeURIComponent(path.slice("/api/v1/history/".length));
      const detail = this.historyDetails[id];
      return detail ? json(detail) : problem(404, "SESSION_NOT_FOUND", "未找到该场比赛记录。", "请刷新历史列表。");
    }
    if (path === "/api/v1/ai/status" && method === "GET") {
      return json({
        mode: this.aiStatus.mode,
        model: this.aiStatus.model,
        state: this.aiStatus.state,
        message: this.aiStatus.message,
      });
    }
    if (path === "/api/v1/host/ai/status" && method === "GET") {
      return this.bootstrap.isHost
        ? json(this.aiStatus)
        : problem(403, "HOST_ONLY", "AI 配置只允许在主机上执行。", "请在主机操作。");
    }
    if (path === "/api/v1/host/ai/config" && method === "PUT") {
      this.requireCsrf(headers);
      const request = body as UpdateAiConfigRequest;
      if (request.revision !== this.aiStatus.revision) {
        return problem(409, "AI_CONFIG_CONFLICT", "AI 配置已被其他操作修改。", "请刷新后重试。");
      }
      const hasKey = request.apiKey ? true : request.clearApiKey ? false : this.aiStatus.hasApiKey;
      this.aiStatus = {
        mode: request.mode,
        baseUrl: request.baseUrl,
        model: request.model,
        timeoutSeconds: request.timeoutSeconds,
        revision: this.aiStatus.revision + 1,
        hasApiKey: hasKey,
        state: request.mode === "Unconnected" ? "Unconfigured" : "Available",
        message: request.mode === "Unconnected" ? "未配置工程师 AI。" : "AI 配置已保存；密钥不回显。",
      };
      return json(this.aiStatus);
    }
    if (path === "/api/v1/host/ai/test" && method === "POST") {
      this.requireCsrf(headers);
      const result: AiConnectionTestDto =
        this.aiStatus.mode !== "Unconnected" && this.aiStatus.state === "Available"
          ? { success: true, message: "连接成功；模型返回了有效响应。" }
          : { success: false, message: "未配置工程师 AI，无法测试连接。" };
      return json(result);
    }
    if (path === "/api/v1/ai/chat" && method === "POST") {
      this.requireCsrf(headers);
      if (this.chatError) {
        return problem(this.chatError.status, this.chatError.code, this.chatError.message, this.chatError.nextAction);
      }
      if (this.aiChatGate) {
        await this.aiChatGate;
      }
      const request = body as AiChatRequest;
      return json({
        ...this.aiChatResponse,
        conversationId: this.aiChatResponse.conversationId ?? request.conversationId ?? null,
      });
    }
    if (path === "/api/v1/ai/trials" && method === "POST") {
      this.requireCsrf(headers);
      if (!this.aiTrialResult) {
        return problem(400, "TRIAL_UNAVAILABLE", "未配置试算结果。", "请重试。");
      }
      return json(this.aiTrialResult);
    }
    if (path.startsWith("/api/v1/ai/proposals/") && method === "POST") {
      this.requireCsrf(headers);
      const segments = path.split("/");
      const proposalId = decodeURIComponent(segments[5] ?? "");
      const action = segments[6];
      const proposal = this.aiChatResponse.proposal;
      if (!proposal || proposal.id !== proposalId) {
        return problem(404, "PROPOSAL_NOT_FOUND", "未找到该提案。", "请刷新对话或提案列表后重试。");
      }
      if (action === "adopt") {
        if (proposal.status !== "Pending") {
          return problem(409, "PROPOSAL_NOT_PENDING", "提案已不在待定状态。", "只有待定提案可以操作。");
        }
        const base = this.strategies.find((item) => item.id === proposal.baseVersionId);
        if (!base) {
          return problem(409, "PROPOSAL_EXPIRED", "提案基准已有新版本。", "请重新发起试算。");
        }
        const chain = this.strategies.filter((item) => item.strategyId === proposal.strategyId);
        const nextVersionNumber = chain.reduce((max, item) => Math.max(max, item.versionNumber), 0) + 1;
        const version: StrategyVersionDto = {
          ...base,
          id: `adopted-${nextVersionNumber}-${proposal.id}`,
          versionNumber: nextVersionNumber,
          parentVersionId: base.id,
          createdAt: "2026-12-29T12:34:00Z",
          primary: {
            ...base.primary,
            expectedTimeSeconds: base.primary.expectedTimeSeconds + (proposal.trial?.primaryDeltaSeconds ?? 0),
          },
          backup: {
            ...base.backup,
            expectedTimeSeconds: base.backup.expectedTimeSeconds + (proposal.trial?.backupDeltaSeconds ?? 0),
          },
          inputFingerprint: `${base.inputFingerprint}-adopted-${proposal.id}`,
        };
        this.strategies.push(version);
        const adopted: StrategyProposalDto = {
          ...proposal,
          status: "Adopted",
          adoptedVersionId: version.id,
          adoptedVersionNumber: nextVersionNumber,
          decidedAt: "2026-12-29T12:34:00Z",
          reason: "用户确认采用，已生成新策略版本。",
        };
        this.aiChatResponse = { ...this.aiChatResponse, proposal: adopted };
        const result: StrategyProposalAdoptionDto = { proposal: adopted, version };
        return json(result);
      }
      if (action === "ignore") {
        if (proposal.status === "Ignored") {
          return json(proposal);
        }
        if (proposal.status !== "Pending") {
          return problem(409, "PROPOSAL_NOT_PENDING", "提案已不在待定状态。", "只有待定提案可以操作。");
        }
        const ignored: StrategyProposalDto = {
          ...proposal,
          status: "Ignored",
          decidedAt: "2026-12-29T12:34:00Z",
          reason: "用户忽略提案；当前方案未变。",
        };
        this.aiChatResponse = { ...this.aiChatResponse, proposal: ignored };
        return json(ignored);
      }
      return problem(404, "NOT_FOUND", "接口不存在。", "请刷新页面。");
    }
    if (path === "/api/v1/reminders" && method === "GET") {
      return json(this.reminders);
    }
    if (path.startsWith("/api/v1/reminders/") && path.endsWith("/ack") && method === "POST") {
      this.requireCsrf(headers);
      const id = decodeURIComponent(path.split("/")[4] ?? "");
      const reminder = this.reminders.reminders.find((item) => item.id === id);
      if (!reminder) {
        return problem(404, "REMINDER_NOT_FOUND", "未找到该提醒。", "请刷新提醒后重试。");
      }
      const updated: ReminderDto = { ...reminder, acknowledged: true };
      this.reminders = {
        ...this.reminders,
        reminders: this.reminders.reminders.map((item) => (item.id === id ? updated : item)),
      };
      return json(updated);
    }
    if (path === "/api/v1/host/ai/conversations" && method === "GET") {
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "对话记录仅主机可查看。", "请在主机操作。");
      }
      return json({ conversations: this.aiConversationsList, diagnostics: this.aiRecordDiagnostics });
    }
    if (path.startsWith("/api/v1/host/ai/conversations/") && method === "GET") {
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "对话记录仅主机可查看。", "请在主机操作。");
      }
      const id = decodeURIComponent(path.slice("/api/v1/host/ai/conversations/".length));
      const detail = this.aiConversationDetails[id];
      return detail
        ? json(detail)
        : problem(404, "CONVERSATION_NOT_FOUND", "未找到该对话记录。", "请刷新对话列表后重试。");
    }
    if (path === "/api/v1/host/ai/proposals" && method === "GET") {
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "提案记录仅主机可查看。", "请在主机操作。");
      }
      return json({ proposals: this.aiProposalsList, diagnostics: [] });
    }
    if (path.startsWith("/api/v1/rates?") && method === "GET") {
      return json(this.rates);
    }
    if (path === "/api/v1/host/rates/manual" && method === "PUT") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "赛道倍率只允许主机管理。", "请在主机操作。");
      }
      const request = body as UpdateManualRateRequest;
      if (request.revision !== this.rates.revision) {
        return problem(409, "RATE_CONFLICT", "损耗倍率配置已被修改，请刷新后重试。", "请刷新后重试。");
      }
      this.rates = {
        ...this.rates,
        revision: this.rates.revision + 1,
        updatedAt: "2026-12-29T12:00:00Z",
        manual: {
          secondsPerLap: request.secondsPerLap,
          low: request.low,
          high: request.high,
          locked: request.locked,
          updatedAt: "2026-12-29T12:00:00Z",
        },
      };
      return json(this.rates);
    }
    if (path === "/api/v1/host/rates/manual/clear" && method === "POST") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "赛道倍率只允许主机管理。", "请在主机操作。");
      }
      const request = body as { revision: number };
      if (request.revision !== this.rates.revision) {
        return problem(409, "RATE_CONFLICT", "损耗倍率配置已被修改，请刷新后重试。", "请刷新后重试。");
      }
      this.rates = {
        ...this.rates,
        revision: this.rates.revision + 1,
        updatedAt: "2026-12-29T12:00:00Z",
        manual: null,
      };
      return json(this.rates);
    }
    if (path === "/api/v1/host/rates/recompute" && method === "POST") {
      this.requireCsrf(headers);
      if (!this.bootstrap.isHost) {
        return problem(403, "HOST_ONLY", "赛道倍率只允许主机管理。", "请在主机操作。");
      }
      const request = body as RecomputeRatesRequest;
      const result: RecomputeRatesResultDto = this.recomputeResult ?? {
        game: request.game,
        trackName: request.trackName,
        sessionsScanned: 0,
        sessionsEligible: 0,
        learned: [],
        diagnostics: [],
      };
      if (this.recomputeResult) {
        this.rates = { ...this.rates, automatic: [...result.learned] };
      }
      return json(result);
    }
    return problem(404, "NOT_FOUND", "接口不存在。", "刷新页面。");
  };

  private requireCsrf(headers: Headers) {
    if (headers.get("X-PitWall-CSRF") !== this.bootstrap.csrfToken) {
      throw new Error("CSRF header was not sent.");
    }
  }
}

function emptyProfile(): DriverProfileDto {
  return {
    id: "profile-F1_25",
    game: "F1_25",
    generatedAt: "2026-12-29T10:00:00Z",
    clearedAt: null,
    validLapCount: 0,
    sessionCount: 0,
    overallConfidence: 0,
    overallBand: "样本不足",
    dimensions: [
      {
        dimension: "LapTimeConsistency",
        name: "圈速稳定性",
        status: "InsufficientSamples",
        value: null,
        band: "样本不足",
        sampleLaps: 0,
        sampleSessions: 0,
        confidence: 0,
        basis: [],
        limitations: ["至少需要 10 个有效圈与 2 场真实数据。"],
      },
      {
        dimension: "Aggression",
        name: "激进 / 保守",
        status: "UnsupportedByGameData",
        value: null,
        band: "该游戏接口数据不支持",
        sampleLaps: 0,
        sampleSessions: 0,
        confidence: 0,
        basis: [],
        limitations: ["当前规范数据包不提供判断该维度所需的行为字段，不以圈速猜测。"],
      },
    ],
    diagnostics: [],
  };
}

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json", "X-Correlation-Id": "pw-test" },
  });
}

function problem(status: number, code: string, message: string, nextAction: string): Response {
  return json(
    { code, message, nextAction, correlationId: "pw-test" },
    status,
  );
}

export function makeBootstrap(options: { isHost: boolean; confirmed: boolean }): BootstrapResponse {
  return {
    isHost: options.isHost,
    csrfToken: "test-csrf",
    confirmation: {
      required: !options.confirmed,
      confirmed: options.confirmed,
      version: "1.0",
      acceptedAt: options.confirmed ? "2026-12-29T10:00:00Z" : null,
    },
    productName: "PitWall · F1 工程师台",
    subtitle: "F1 工程师台",
    appVersion: "1.1.0",
    hasProductionBrandAssets: true,
    telemetryGames: makeTelemetrySupport(),
  };
}

export function makeTelemetrySupport(
  promoted: ReadonlyArray<"F1_24" | "F1_23"> = ["F1_23"],
): BootstrapResponse["telemetryGames"] {
  return [
    {
      game: "F1_25",
      displayName: "F1 25",
      supportKind: "LiveTelemetry",
      liveTelemetryEnabled: true,
      optionLabel: "F1 25 · 实时遥测",
      hint: "F1 25 使用既有入口与标签；真实抓包签收尚未完成。",
      codecVersion: "f1-25-udp/1",
      protocolSource: "F1 25 UDP specification",
      syntheticFrameVerified: true,
      realCaptureSigned: false,
    },
    ...(["F1_24", "F1_23"] as const).map((game) => {
      const live = promoted.includes(game);
      const displayName = game === "F1_24" ? "F1 24" : "F1 23";
      return {
        game,
        displayName,
        supportKind: live ? ("LiveTelemetry" as const) : ("LocalPlan" as const),
        liveTelemetryEnabled: live,
        optionLabel: `${displayName} · ${live ? "实时遥测" : "本地方案"}`,
        hint: live
          ? `${displayName} 已通过本游戏合成与真实抓包验证。`
          : `${displayName} 目前仅作为本地方案默认游戏；收到的 UDP 数据不会作为有效遥测解析。`,
        codecVersion: game === "F1_24" ? "f1-24-udp/1" : "f1-23-udp/1",
        protocolSource: `${displayName} 公开 UDP 规范`,
        syntheticFrameVerified: true,
        realCaptureSigned: live,
      };
    }),
  ];
}

export function makeSettings(revision: number): SettingsDto {
  return {
    schemaVersion: 1,
    revision,
    defaultGame: "F1_25",
    webPort: 8710,
    telemetryPort: 20777,
    listenScope: "Loopback",
    autoSwitchToLive: true,
    lastReceiveEnabled: false,
    disclaimerVersion: "1.0",
    disclaimerHash: DisclaimerCatalogFixture.hash,
    disclaimerAcceptedAt: revision > 0 ? "2026-12-29T10:00:00Z" : null,
    racePlanThresholds: {
      tyreAgeTolerance: 3,
      pitWindowMargin: 1,
      fuelReserveMarginKg: 0.5,
      paceDeviationMinSamples: 3,
      paceDeviationToleranceSeconds: 0.75,
      fuelMinSamples: 2,
      fuelSampleWindow: 5,
      fuelSampleMaxKgPerLap: 10,
    },
  };
}
