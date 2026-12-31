import type {
  AiChatRequest,
  AiChatResponseDto,
  AiConnectionTestDto,
  AiConversationListDto,
  AiConversationRecordDto,
  ApiError,
  AiStatusDto,
  BootstrapResponse,
  ClearManualRateRequest,
  CreatePerformanceSnapshotRequest,
  CreateSetupTestRecordRequest,
  DataDirectoryInfoDto,
  DisclaimerDto,
  DriverPreferenceDto,
  DriverProfileDto,
  GameTitle,
  GenerateSetupRequest,
  GenerateStrategyRequest,
  LiveTicketResponse,
  OpenDataDirectoryResultDto,
  PerformanceHistoryDto,
  PerformanceSnapshotDto,
  PublicAiStatusDto,
  PreparedPlanDto,
  PreparedPlanStateDto,
  RacePlanStateDto,
  ReminderDto,
  ReminderListDto,
  SavePreparedPlanRequest,
  RecomputeRatesRequest,
  RecomputeRatesResultDto,
  SettingsDto,
  SessionHistoryDetailDto,
  SessionHistoryListDto,
  SessionReviewSummaryDto,
  SessionDeletedDto,
  SetupHistoryDto,
  SetupCatalogDto,
  SetupTestHistoryDto,
  SetupTestRecordDeletedDto,
  SetupTestRecordDto,
  SetupVersionDeletedDto,
  SetupVersionDto,
  StrategyHistoryDto,
  StrategyProposalListDto,
  StrategyProposalAdoptionDto,
  StrategyProposalDto,
  StrategyTrialRequest,
  StrategyTrialResultDto,
  StrategyVersionDeletedDto,
  StrategyVersionDto,
  UpdateDriverPreferenceRequest,
  UpdateAiConfigRequest,
  TelemetryStatusDto,
  TrackCatalogDto,
  TrackRatesDto,
  UpdateManualRateRequest,
  UpdateSettingsRequest,
} from "./contracts";

export class ApiRequestError extends Error {
  readonly status: number;
  readonly code: string;
  readonly nextAction: string;
  readonly correlationId: string;

  constructor(status: number, error: ApiError) {
    super(error.message);
    this.name = "ApiRequestError";
    this.status = status;
    this.code = error.code;
    this.nextAction = error.nextAction;
    this.correlationId = error.correlationId;
  }
}

async function parseResponse<T>(response: Response): Promise<T> {
  if (!response.ok) {
    let error: ApiError | null = null;
    try {
      error = (await response.json()) as ApiError;
    } catch {
      error = null;
    }
    throw new ApiRequestError(
      response.status,
      error ?? {
        code: "UNKNOWN_ERROR",
        message: "操作未完成。",
        nextAction: "请稍后重试。",
        correlationId: response.headers.get("X-Correlation-Id") ?? "未知",
      },
    );
  }
  return (await response.json()) as T;
}

export async function getJson<T>(path: string): Promise<T> {
  const response = await fetch(path, {
    method: "GET",
    headers: { Accept: "application/json" },
    credentials: "same-origin",
    cache: "no-store",
  });
  return parseResponse<T>(response);
}

export async function sendJson<TResponse, TBody>(
  path: string,
  method: "POST" | "PUT" | "PATCH" | "DELETE",
  body: TBody,
  csrfToken: string,
): Promise<TResponse> {
  const response = await fetch(path, {
    method,
    headers: {
      Accept: "application/json",
      "Content-Type": "application/json",
      "X-PitWall-CSRF": csrfToken,
    },
    credentials: "same-origin",
    body: JSON.stringify(body),
  });
  return parseResponse<TResponse>(response);
}

export const api = {
  bootstrap: () => getJson<BootstrapResponse>("/api/v1/bootstrap"),
  disclaimer: () => getJson<DisclaimerDto>("/api/v1/disclaimer"),
  hostSettings: () => getJson<SettingsDto>("/api/v1/host/settings"),
  updateHostSettings: (body: UpdateSettingsRequest, csrfToken: string) =>
    sendJson<SettingsDto, UpdateSettingsRequest>("/api/v1/host/settings", "PUT", body, csrfToken),
  dataDirectoryInfo: () => getJson<DataDirectoryInfoDto>("/api/v1/host/data-directory"),
  openDataDirectory: (csrfToken: string) =>
    sendJson<OpenDataDirectoryResultDto, Record<string, never>>(
      "/api/v1/host/data-directory/open",
      "POST",
      {},
      csrfToken,
    ),
  confirmDisclaimer: (version: string, hash: string, csrfToken: string) =>
    sendJson<{ confirmed: boolean }, { version: string; hash: string }>(
      "/api/v1/system/disclaimer/confirm",
      "POST",
      { version, hash },
      csrfToken,
    ),
  exitApplication: (csrfToken: string) =>
    sendJson<{ accepted: boolean }, Record<string, never>>(
      "/api/v1/system/exit",
      "POST",
      {},
      csrfToken,
    ),
  restartService: (csrfToken: string) =>
    sendJson<{ accepted: boolean }, Record<string, never>>(
      "/api/v1/system/restart",
      "POST",
      {},
      csrfToken,
    ),
  telemetryStatus: () => getJson<TelemetryStatusDto>("/api/v1/telemetry/status"),
  startTelemetry: (csrfToken: string) =>
    sendJson<TelemetryStatusDto, Record<string, never>>(
      "/api/v1/host/telemetry/start",
      "POST",
      {},
      csrfToken,
    ),
  stopTelemetry: (csrfToken: string) =>
    sendJson<TelemetryStatusDto, Record<string, never>>(
      "/api/v1/host/telemetry/stop",
      "POST",
      {},
      csrfToken,
    ),
  liveTicket: (csrfToken: string) =>
    sendJson<LiveTicketResponse, Record<string, never>>(
      "/api/v1/live/ticket",
      "POST",
      {},
      csrfToken,
    ),
  performanceHistory: (game: GameTitle, season: string, team: string) =>
    getJson<PerformanceHistoryDto>(
      `/api/v1/garage/performance?game=${game}&season=${encodeURIComponent(season)}&team=${encodeURIComponent(team)}`,
    ),
  savePerformance: (request: CreatePerformanceSnapshotRequest, csrfToken: string) =>
    sendJson<PerformanceSnapshotDto, CreatePerformanceSnapshotRequest>(
      "/api/v1/garage/performance",
      "POST",
      request,
      csrfToken,
    ),
  generateSetup: (request: GenerateSetupRequest, csrfToken: string) =>
    sendJson<SetupVersionDto, GenerateSetupRequest>("/api/v1/setups/generate", "POST", request, csrfToken),
  setupCatalog: (game: GameTitle) =>
    getJson<SetupCatalogDto>(`/api/v1/setups/catalog?game=${game}`),
  trackCatalog: (game: GameTitle) =>
    getJson<TrackCatalogDto>(`/api/v1/tracks/catalog?game=${game}`),
  saveSetup: (request: GenerateSetupRequest, csrfToken: string) =>
    sendJson<SetupVersionDto, GenerateSetupRequest>("/api/v1/setups", "POST", request, csrfToken),
  setupHistory: (game: GameTitle, trackName: string) =>
    getJson<SetupHistoryDto>(
      `/api/v1/setups?game=${game}&track=${encodeURIComponent(trackName)}`,
    ),
  copySetup: (versionId: string, game: GameTitle, trackName: string, csrfToken: string) =>
    sendJson<SetupVersionDto, Record<string, never>>(
      `/api/v1/setups/${encodeURIComponent(versionId)}/copy?game=${game}&track=${encodeURIComponent(trackName)}`,
      "POST",
      {},
      csrfToken,
    ),
  deleteSetupVersion: (versionId: string, game: GameTitle, trackName: string, csrfToken: string) =>
    sendJson<SetupVersionDeletedDto, Record<string, never>>(
      `/api/v1/setups/${encodeURIComponent(versionId)}?game=${game}&track=${encodeURIComponent(trackName)}`,
      "DELETE",
      {},
      csrfToken,
    ),
  setupTestHistory: (filters: { game?: GameTitle; track?: string; setupId?: string }) => {
    const query = new URLSearchParams();
    if (filters.game) query.set("game", filters.game);
    if (filters.track) query.set("track", filters.track);
    if (filters.setupId) query.set("setupId", filters.setupId);
    const suffix = query.size > 0 ? `?${query.toString()}` : "";
    return getJson<SetupTestHistoryDto>(`/api/v1/setup-tests${suffix}`);
  },
  createSetupTest: (request: CreateSetupTestRecordRequest, csrfToken: string) =>
    sendJson<SetupTestRecordDto, CreateSetupTestRecordRequest>(
      "/api/v1/setup-tests",
      "POST",
      request,
      csrfToken,
    ),
  deleteSetupTest: (recordId: string, csrfToken: string) =>
    sendJson<SetupTestRecordDeletedDto, Record<string, never>>(
      `/api/v1/setup-tests/${encodeURIComponent(recordId)}`,
      "DELETE",
      {},
      csrfToken,
    ),
  profile: (game: GameTitle, wet: "all" | "dry" | "wet") =>
    getJson<DriverProfileDto>(`/api/v1/profile?game=${game}&wet=${wet}`),
  preferences: (game: GameTitle) =>
    getJson<DriverPreferenceDto>(`/api/v1/profile/preferences?game=${game}`),
  savePreferences: (request: UpdateDriverPreferenceRequest, csrfToken: string) =>
    sendJson<DriverPreferenceDto, UpdateDriverPreferenceRequest>(
      "/api/v1/profile/preferences",
      "PUT",
      request,
      csrfToken,
    ),
  clearProfile: (game: GameTitle, csrfToken: string) =>
    sendJson<DriverProfileDto, { game: GameTitle; confirmed: boolean }>(
      "/api/v1/profile/clear",
      "POST",
      { game, confirmed: true },
      csrfToken,
    ),
  generateStrategy: (request: GenerateStrategyRequest, csrfToken: string) =>
    sendJson<StrategyVersionDto, GenerateStrategyRequest>("/api/v1/strategies/generate", "POST", request, csrfToken),
  saveStrategy: (request: GenerateStrategyRequest, csrfToken: string) =>
    sendJson<StrategyVersionDto, GenerateStrategyRequest>("/api/v1/strategies", "POST", request, csrfToken),
  strategyHistory: (game: GameTitle, trackName: string) =>
    getJson<StrategyHistoryDto>(`/api/v1/strategies?game=${game}&track=${encodeURIComponent(trackName)}`),
  preparedPlan: (game: GameTitle, trackName: string) =>
    getJson<PreparedPlanStateDto>(`/api/v1/preparation?game=${game}&track=${encodeURIComponent(trackName)}`),
  savePreparedPlan: (request: SavePreparedPlanRequest, csrfToken: string) =>
    sendJson<PreparedPlanDto, SavePreparedPlanRequest>("/api/v1/preparation/ready", "POST", request, csrfToken),
  racePlan: () => getJson<RacePlanStateDto>("/api/v1/race-plan"),
  evaluateRacePlan: (csrfToken: string) =>
    sendJson<RacePlanStateDto, Record<string, never>>("/api/v1/race-plan/evaluate", "POST", {}, csrfToken),
  setRacePlanLocks: (lockedFields: string[], csrfToken: string) =>
    sendJson<RacePlanStateDto, { lockedFields: string[] }>(
      "/api/v1/race-plan/locks",
      "POST",
      { lockedFields },
      csrfToken,
    ),
  restoreRacePlan: (versionId: string, csrfToken: string) =>
    sendJson<RacePlanStateDto, { versionId: string }>(
      "/api/v1/race-plan/restore",
      "POST",
      { versionId },
      csrfToken,
    ),
  copyStrategy: (versionId: string, game: GameTitle, trackName: string, csrfToken: string) =>
    sendJson<StrategyVersionDto, Record<string, never>>(
      `/api/v1/strategies/${encodeURIComponent(versionId)}/copy?game=${game}&track=${encodeURIComponent(trackName)}`,
      "POST",
      {},
      csrfToken,
    ),
  deleteStrategyVersion: (versionId: string, game: GameTitle, trackName: string, csrfToken: string) =>
    sendJson<StrategyVersionDeletedDto, Record<string, never>>(
      `/api/v1/strategies/${encodeURIComponent(versionId)}?game=${game}&track=${encodeURIComponent(trackName)}`,
      "DELETE",
      {},
      csrfToken,
    ),
  history: () => getJson<SessionHistoryListDto>("/api/v1/history"),
  historyDetail: (sessionId: string) =>
    getJson<SessionHistoryDetailDto>(`/api/v1/history/${encodeURIComponent(sessionId)}`),
  generateHistorySummary: (sessionId: string, csrfToken: string) =>
    sendJson<SessionReviewSummaryDto, Record<string, never>>(
      `/api/v1/history/${encodeURIComponent(sessionId)}/ai-summary`,
      "POST",
      {},
      csrfToken,
    ),
  deleteHistorySession: (sessionId: string, csrfToken: string) =>
    sendJson<SessionDeletedDto, { confirmed: boolean }>(
      `/api/v1/history/${encodeURIComponent(sessionId)}`,
      "DELETE",
      { confirmed: true },
      csrfToken,
    ),
  aiPublicStatus: () => getJson<PublicAiStatusDto>("/api/v1/ai/status"),
  aiHostStatus: () => getJson<AiStatusDto>("/api/v1/host/ai/status"),
  updateAiConfig: (request: UpdateAiConfigRequest, csrfToken: string) =>
    sendJson<AiStatusDto, UpdateAiConfigRequest>("/api/v1/host/ai/config", "PUT", request, csrfToken),
  testAi: (csrfToken: string) =>
    sendJson<AiConnectionTestDto, Record<string, never>>("/api/v1/host/ai/test", "POST", {}, csrfToken),
  chatWithEngineer: (request: AiChatRequest, csrfToken: string) =>
    sendJson<AiChatResponseDto, AiChatRequest>("/api/v1/ai/chat", "POST", request, csrfToken),
  runTrial: (request: StrategyTrialRequest, csrfToken: string) =>
    sendJson<StrategyTrialResultDto, StrategyTrialRequest>("/api/v1/ai/trials", "POST", request, csrfToken),
  adoptProposal: (proposalId: string, csrfToken: string) =>
    sendJson<StrategyProposalAdoptionDto, Record<string, never>>(
      `/api/v1/ai/proposals/${encodeURIComponent(proposalId)}/adopt`,
      "POST",
      {},
      csrfToken,
    ),
  ignoreProposal: (proposalId: string, csrfToken: string) =>
    sendJson<StrategyProposalDto, Record<string, never>>(
      `/api/v1/ai/proposals/${encodeURIComponent(proposalId)}/ignore`,
      "POST",
      {},
      csrfToken,
    ),
  rates: (game: GameTitle, trackName: string) =>
    getJson<TrackRatesDto>(`/api/v1/rates?game=${game}&track=${encodeURIComponent(trackName)}`),
  updateManualRate: (request: UpdateManualRateRequest, csrfToken: string) =>
    sendJson<TrackRatesDto, UpdateManualRateRequest>("/api/v1/host/rates/manual", "PUT", request, csrfToken),
  clearManualRate: (request: ClearManualRateRequest, csrfToken: string) =>
    sendJson<TrackRatesDto, ClearManualRateRequest>(
      "/api/v1/host/rates/manual/clear",
      "POST",
      request,
      csrfToken,
    ),
  recomputeRates: (request: RecomputeRatesRequest, csrfToken: string) =>
    sendJson<RecomputeRatesResultDto, RecomputeRatesRequest>(
      "/api/v1/host/rates/recompute",
      "POST",
      request,
      csrfToken,
    ),
  reminders: () => getJson<ReminderListDto>("/api/v1/reminders"),
  ackReminder: (reminderId: string, csrfToken: string) =>
    sendJson<ReminderDto, Record<string, never>>(
      `/api/v1/reminders/${encodeURIComponent(reminderId)}/ack`,
      "POST",
      {},
      csrfToken,
    ),
  aiConversations: () => getJson<AiConversationListDto>("/api/v1/host/ai/conversations"),
  aiConversation: (conversationId: string) =>
    getJson<AiConversationRecordDto>(
      `/api/v1/host/ai/conversations/${encodeURIComponent(conversationId)}`,
    ),
  aiProposals: () => getJson<StrategyProposalListDto>("/api/v1/host/ai/proposals"),
};
