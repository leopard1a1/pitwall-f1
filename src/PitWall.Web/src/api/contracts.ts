export type GameTitle = "F1_25" | "F1_24" | "F1_23";
export type ListenScope = "Loopback" | "Lan";
export type TelemetrySupportKind = "LocalPlan" | "LiveTelemetry";

export interface GameTelemetrySupportDto {
  game: GameTitle;
  displayName: string;
  supportKind: TelemetrySupportKind;
  liveTelemetryEnabled: boolean;
  optionLabel: string;
  hint: string;
  codecVersion: string;
  protocolSource: string;
  syntheticFrameVerified: boolean;
  realCaptureSigned: boolean;
}

export interface ApiError {
  code: string;
  message: string;
  nextAction: string;
  correlationId: string;
}

export interface Confirmation {
  required: boolean;
  confirmed: boolean;
  version: string;
  acceptedAt: string | null;
}

export interface BootstrapResponse {
  isHost: boolean;
  csrfToken: string;
  confirmation: Confirmation;
  productName: string;
  subtitle: string;
  appVersion: string;
  hasProductionBrandAssets: boolean;
  telemetryGames: GameTelemetrySupportDto[];
}

export interface DisclaimerDto {
  version: string;
  hash: string;
  title: string;
  keyPoints: string[];
  fullText: string;
  shortText: string;
}

export interface SettingsDto {
  schemaVersion: number;
  revision: number;
  defaultGame: GameTitle;
  webPort: number;
  telemetryPort: number;
  listenScope: ListenScope;
  autoSwitchToLive: boolean;
  lastReceiveEnabled: boolean;
  disclaimerVersion: string;
  disclaimerHash: string;
  disclaimerAcceptedAt: string | null;
  racePlanThresholds: RacePlanThresholds;
}

export interface RacePlanThresholds {
  tyreAgeTolerance: number;
  pitWindowMargin: number;
  fuelReserveMarginKg: number;
  paceDeviationMinSamples: number;
  paceDeviationToleranceSeconds: number;
  fuelMinSamples: number;
  fuelSampleWindow: number;
  fuelSampleMaxKgPerLap: number;
}

export interface UpdateSettingsRequest {
  revision: number;
  defaultGame: GameTitle;
  webPort: number;
  telemetryPort: number;
  listenScope: ListenScope;
  autoSwitchToLive: boolean;
  lastReceiveEnabled: boolean;
  racePlanThresholds?: RacePlanThresholds;
}

export type TelemetryConnectionState = "Stopped" | "Waiting" | "Connected" | "Interrupted";

export interface TelemetrySessionDto {
  sessionId: string | null;
  hasActiveSession: boolean;
  complete: boolean;
  trackName: string;
  sessionType: string;
  raceLength: string;
  totalLaps: number;
  currentLap: number;
  position: number | null;
  lastLapMs: number | null;
  bestLapMs: number | null;
  tyreCompound: number | null;
  tyreAgeLaps: number | null;
  fuelKg: number | null;
  trackTemperatureC: number | null;
  airTemperatureC: number | null;
  weather: number | null;
  safetyCarStatus: number | null;
  tyreCompoundName?: string | null;
}

export interface TelemetryStatusDto {
  receiving: boolean;
  game: GameTitle;
  connectionState: TelemetryConnectionState;
  listenAddress: string;
  port: number;
  lastValidAt: string | null;
  lastErrorAt: string | null;
  lastError: string | null;
  acceptedFrames: number;
  rejectedFrames: number;
  droppedFrames: number;
  simulated: boolean;
  session: TelemetrySessionDto | null;
}

export interface LiveTicketResponse {
  ticket: string;
  expiresAt: string;
}

export interface CreatePerformanceSnapshotRequest {
  game: GameTitle;
  season: string;
  team: string;
  aerodynamics: number | null;
  chassis: number | null;
  powerUnit: number | null;
  reliability: number | null;
  overall: number | null;
  round: number;
  lockedFields: string[];
  previousSnapshotId: string | null;
}

export interface PerformanceSnapshotDto {
  id: string;
  versionNumber: number;
  game: GameTitle;
  season: string;
  team: string;
  aerodynamics: number | null;
  chassis: number | null;
  powerUnit: number | null;
  reliability: number | null;
  overall: number | null;
  source: string;
  lockedFields: string[];
  createdAt: string;
  round: number;
  previousSnapshotId: string | null;
  staleReason: string | null;
}

export interface PerformanceHistoryDto {
  snapshots: PerformanceSnapshotDto[];
  diagnostics: string[];
}

export interface GenerateSetupRequest {
  game: GameTitle;
  trackName: string;
  orientation: "Race" | "Qualifying";
  driverPreference: "Conservative" | "Balanced" | "Aggressive";
  isWet: boolean;
  samePerformance: "Enabled" | "Disabled" | "Unconfirmed";
  performanceSeason: string | null;
  performanceTeam: string | null;
  performanceSnapshotId: string | null;
  feedbackBalance: number;
  feedbackBrakingStability: number;
  feedbackTraction: number;
  feedbackNote: string | null;
  lockedValues: Record<string, number>;
  setupId: string | null;
  objective?: SetupObjective | null;
  currentValues?: Record<string, number> | null;
  symptoms?: SetupSymptom[] | null;
}

export type SetupObjective = "Balanced" | "QualifyingPace" | "RaceBalance" | "TyreManagement" | "WetStability";
export type SetupSymptom =
  | "LowSpeedUndersteer"
  | "HighSpeedUndersteer"
  | "EntryOversteer"
  | "ExitOversteer"
  | "BrakeLockup"
  | "KerbBounce"
  | "LowStraightSpeed"
  | "TyreOverheating"
  | "HighSpeedInstability";
export type SetupTestWeather = "Dry" | "Damp" | "Wet";

export interface SetupSuggestionDto {
  parameter: string;
  name: string;
  value: number | null;
  low: number | null;
  high: number | null;
  confidence: number | null;
  locked: boolean;
  wouldHaveBeen: number | null;
  reason: string;
  tradeoff: string;
  source: string;
}

export interface SetupCatalogParameterDto {
  parameter: string;
  group: string;
  name: string;
  unit: string;
  decimals: number;
  minimum: number;
  maximum: number;
  step: number;
  minimumLabel: string | null;
  maximumLabel: string | null;
  direction: string;
  reason: string;
  tradeoff: string;
  stepsVerified: boolean;
  stepSource: string;
}

export interface SetupCatalogDto {
  game: GameTitle;
  version: string;
  stepsVerified: boolean;
  verificationNote: string;
  parameters: SetupCatalogParameterDto[];
}

export interface TrackFactDto {
  key: string;
  label: string;
  value: string | null;
  unit: string;
  source: string;
  isProvided: boolean;
  isModelValue: boolean;
}

export interface TrackCharacteristicDto {
  key: string;
  label: string;
  unit: string;
  value: number;
  source: string;
  isModelValue: boolean;
  note: string;
}

export interface TrackBaselineDto {
  weather: string;
  name: string;
  source: string;
  verificationNote: string;
  verifiedAt: string | null;
  values: Record<string, number>;
}

export interface TrackDto {
  id: string;
  order: number;
  name: string;
  originalName: string;
  grandPrix: string;
  country: string;
  city: string;
  isAdditional: boolean;
  trackType: string;
  aliases: string[];
  lengthMetres: number | null;
  turns: number | null;
  standardLaps: number | null;
  facts: TrackFactDto[];
  characteristicsComplete: boolean;
  characteristics: TrackCharacteristicDto[];
  dryBaseline: TrackBaselineDto | null;
  wetBaseline: TrackBaselineDto | null;
  dryBaselineNote: string;
  wetBaselineNote: string;
}

export interface TrackCatalogDto {
  game: GameTitle;
  version: string;
  verificationNote: string;
  tracks: TrackDto[];
  dryBaselineCount: number;
  wetBaselineCount: number;
}

export interface SetupVersionDto {
  id: string;
  setupId: string;
  versionNumber: number;
  parentVersionId: string | null;
  game: GameTitle;
  trackName: string;
  createdAt: string;
  orientation: string;
  isWet: boolean;
  samePerformance: string;
  performanceSnapshotId: string | null;
  catalogVersion: string;
  inputFingerprint: string;
  suggestions: SetupSuggestionDto[];
  tradeoffSummary: string;
  confidenceNote: string;
  disclaimer: string;
  missingBasis: string[];
  analysis?: SetupAnalysisDto | null;
}

export interface SetupMetricDto {
  key: string;
  name: string;
  current: number | null;
  recommended: number;
  delta: number | null;
  target: number;
  note: string;
}

export interface SetupSensitivityDto {
  parameter: string;
  name: string;
  influence: number;
  direction: string;
  note: string;
}

export interface SetupDiagnosisActionDto {
  parameter: string;
  name: string;
  direction: string;
  fromValue: number | null;
  toValue: number;
  applied: boolean;
  blockedByLock: boolean;
  note: string;
}

export interface SetupDiagnosisDto {
  symptom: SetupSymptom;
  name: string;
  observation: string;
  conclusion: string;
  actions: SetupDiagnosisActionDto[];
  limitations: string[];
  confidence: number;
}

export interface SetupAnalysisDto {
  modelVersion: string;
  objective: SetupObjective;
  objectiveSource: string;
  metrics: SetupMetricDto[];
  sensitivities: SetupSensitivityDto[];
  diagnoses: SetupDiagnosisDto[];
  calibrationSampleIds: string[];
  assumptions: string[];
  calibrationNote: string;
  confidenceAdjustment: number;
}

export interface SetupHistoryDto {
  versions: SetupVersionDto[];
  diagnostics: string[];
}

export interface SetupVersionDeletedDto {
  versionId: string;
  setupId: string;
  versionNumber: number;
  game: GameTitle;
  trackName: string;
  deletedAt: string;
  auditLog: string;
}

export interface SetupTestSetupSnapshotDto {
  game: GameTitle;
  trackName: string;
  setupId: string;
  setupVersionId: string;
  versionNumber: number;
  catalogVersion: string;
  modelVersion: string | null;
  isWet: boolean;
  orientation: string;
  objective: SetupObjective;
  values: Record<string, number>;
}

export interface SetupTestRecordDto {
  id: string;
  recordedAt: string;
  setup: SetupTestSetupSnapshotDto;
  weather: SetupTestWeather;
  airTemperatureC: number | null;
  trackTemperatureC: number | null;
  lapTimeMs: number;
  feedbackBalance: number;
  feedbackBrakingStability: number;
  feedbackTraction: number;
  note: string | null;
  includeInCalibration: boolean;
  simulated: boolean;
  schemaVersion: number;
}

export interface SetupTestHistoryDto {
  records: SetupTestRecordDto[];
  diagnostics: string[];
}

export interface CreateSetupTestRecordRequest {
  setupVersionId: string;
  game: GameTitle;
  trackName: string;
  weather: SetupTestWeather;
  airTemperatureC: number | null;
  trackTemperatureC: number | null;
  lapTimeMs: number;
  feedbackBalance: number;
  feedbackBrakingStability: number;
  feedbackTraction: number;
  note: string | null;
  includeInCalibration: boolean;
}

export interface SetupTestRecordDeletedDto {
  recordId: string;
  weather: SetupTestWeather;
  lapTimeMs: number;
  deletedAt: string;
  auditLog: string;
}

export interface ProfileDimensionDto {
  dimension: string;
  name: string;
  status: "Available" | "InsufficientSamples" | "UnsupportedByGameData";
  value: number | null;
  band: string;
  sampleLaps: number;
  sampleSessions: number;
  confidence: number;
  basis: string[];
  limitations: string[];
}

export interface DriverProfileDto {
  id: string;
  game: GameTitle;
  generatedAt: string;
  clearedAt: string | null;
  validLapCount: number;
  sessionCount: number;
  overallConfidence: number;
  overallBand: string;
  dimensions: ProfileDimensionDto[];
  diagnostics: string[];
}

export interface DriverPreferenceDto {
  game: GameTitle;
  revision: number;
  riskAppetite: "Conservative" | "Balanced" | "Aggressive";
  priority: "Tyres" | "Fuel" | "Balanced";
}

export interface UpdateDriverPreferenceRequest {
  game: GameTitle;
  revision: number;
  riskAppetite: DriverPreferenceDto["riskAppetite"];
  priority: DriverPreferenceDto["priority"];
}

export interface GenerateStrategyRequest {
  game: GameTitle;
  raceKind: "Sprint" | "Race";
  raceLength: "FiveLaps" | "Percent25" | "Percent50" | "Percent100";
  totalLaps: number;
  isWet: boolean;
  trackName: string;
  samePerformance: "Enabled" | "Disabled" | "Unconfirmed";
  performanceSeason: string | null;
  performanceTeam: string | null;
  performanceSnapshotId: string | null;
  risk: "Conservative" | "Balanced" | "Aggressive";
  preferenceRisk: "Conservative" | "Balanced" | "Aggressive";
  preferencePriority: "Tyres" | "Fuel" | "Balanced";
  baseLapSeconds: number;
  pitLaneLossSeconds: number;
  fuelPerLapKg: number | null;
  manualRateSeconds: number | null;
  manualRateLow: number | null;
  manualRateHigh: number | null;
  manualRateLocked: boolean;
  strategyId: string | null;
}

export interface StrategyStintDto {
  startLap: number;
  endLap: number;
  compound: "Soft" | "Medium" | "Hard" | "Intermediate" | "Wet";
}

export interface StrategyPlanDto {
  role: string;
  stopCount: number;
  stints: StrategyStintDto[];
  expectedTimeSeconds: number;
  lowTimeSeconds: number;
  highTimeSeconds: number;
  confidence: number;
  startingTyre: string;
  pitWindows: string;
  tyreTarget: string;
  fuelTarget: string;
  rainPlan: string;
  safetyCarPlan: string;
  ruleNotes: string;
  rationale: string;
}

export interface StrategyVersionDto {
  id: string;
  strategyId: string;
  versionNumber: number;
  parentVersionId: string | null;
  game: GameTitle;
  raceKind: string;
  raceLength: string;
  totalLaps: number;
  isWet: boolean;
  trackName: string;
  createdAt: string;
  samePerformance: string;
  performanceSnapshotId: string | null;
  risk: string;
  degradationReliable: boolean;
  degradationSecondsPerLap: number | null;
  degradationSource: string;
  degradationReason: string;
  inputFingerprint: string;
  primary: StrategyPlanDto;
  backup: StrategyPlanDto;
  explanation: string;
  disclaimer: string;
  missingBasis: string[];
}

export interface StrategyHistoryDto {
  versions: StrategyVersionDto[];
  diagnostics: string[];
}

export interface StrategyVersionDeletedDto {
  versionId: string;
  strategyId: string;
  versionNumber: number;
  game: GameTitle;
  trackName: string;
  deletedAt: string;
  auditLog: string;
}

export interface SessionHistoryItemDto {
  id: string;
  game: GameTitle;
  trackName: string;
  sessionType: string;
  raceLength: string;
  startedAt: string;
  endedAt: string | null;
  status: "Active" | "Ended" | "Archived" | "RecoveredIncomplete" | "StoppedIncomplete";
  simulated: boolean;
  complete: boolean;
  committedLapCount: number;
  eventCount: number;
  rawSegmentCount: number;
  weatherCode: number | null;
  airTemperatureC: number | null;
  trackTemperatureC: number | null;
  incompleteReason: string | null;
}

export interface StoredLapDto {
  lapNumber: number;
  lapTimeMs: number | null;
  sector1Ms: number | null;
  sector2Ms: number | null;
  valid: boolean;
  actualTyreCompound: number;
  tyresAgeLaps: number;
  fuelRemainingKg: number | null;
  completedAt: string;
  simulated: boolean;
  source: string;
  tyreCompoundName?: string | null;
}

export interface StoredEventDto {
  sequence: number;
  type: string;
  occurredAt: string;
  detail: string | null;
  simulated: boolean;
}

export interface StoredSegmentDto {
  index: number;
  fileName: string;
  lengthBytes: number;
  frameCount: number;
  createdAt: string;
}

export interface SessionHistoryDetailDto {
  session: SessionHistoryItemDto;
  laps: StoredLapDto[];
  events: StoredEventDto[];
  rawSegments: StoredSegmentDto[];
  snapshots?: SessionEmbeddedSnapshotDto | null;
  reviewSummary?: SessionReviewSummaryDto | null;
}

export interface SessionReviewEvidenceDto {
  id: string;
  source: string;
  observedAt: string;
  quality: string;
  text: string;
}

export interface SessionReviewSummaryDto {
  sessionId: string;
  generatedAt: string;
  usedFallback: boolean;
  state: string;
  model: string | null;
  answer: string;
  evidenceIds: string[];
  evidence: SessionReviewEvidenceDto[];
  limitations: string[];
  error: string | null;
}

export interface DataDirectoryUsageDto {
  name: string;
  bytes: number;
  files: number;
}

export interface DataDirectoryInfoDto {
  dataRoot: string;
  totalBytes: number;
  totalFiles: number;
  directories: DataDirectoryUsageDto[];
  diagnostics: string[];
  generatedAt: string;
}

export interface OpenDataDirectoryResultDto {
  accepted: boolean;
  dataRoot: string;
}

export interface SessionEmbeddedSnapshotDto {
  schemaVersion: number;
  capturedAt: string;
  game: GameTitle;
  trackName: string;
  sessionId: string;
  readyPlan: PreparedPlanDto | null;
  setup: SetupVersionDto | null;
  strategy: StrategyVersionDto | null;
  racePlans: RacePlanVersionDto[];
  notes: string[];
  performance?: PerformanceSnapshotDto | null;
}

export interface SessionHistoryListDto {
  sessions: SessionHistoryItemDto[];
  diagnostics: string[];
}

export interface SessionDeletedDto {
  sessionId: string;
  game: GameTitle;
  trackName: string;
  status: string;
  startedAt: string;
  endedAt: string | null;
  lapsRemoved: number;
  eventsRemoved: number;
  segmentsRemoved: number;
  deletedAt: string;
  rateRecomputed: boolean;
  rateSummary: string;
  diagnostics: string[];
  auditLog: string;
  racePlanVersionsRemoved?: number;
}

export interface SavePreparedPlanRequest {
  game: GameTitle;
  trackName: string;
  raceKind: "Sprint" | "Race";
  raceLength: "FiveLaps" | "Percent25" | "Percent50" | "Percent100";
  totalLaps: number;
  isWet: boolean;
  samePerformance: "Enabled" | "Disabled" | "Unconfirmed";
  performanceSeason: string | null;
  performanceTeam: string | null;
  performanceSnapshotId: string | null;
  setupVersionId: string;
  strategyVersionId: string;
  confirmed: boolean;
}

export interface PreparedPlanDto {
  id: string;
  revision: number;
  game: GameTitle;
  trackName: string;
  raceKind: "Sprint" | "Race";
  raceLength: "FiveLaps" | "Percent25" | "Percent50" | "Percent100";
  totalLaps: number;
  isWet: boolean;
  samePerformance: "Enabled" | "Disabled" | "Unconfirmed";
  performanceSnapshotId: string | null;
  setupVersionId: string;
  setupId: string;
  setupVersionNumber: number;
  strategyVersionId: string;
  strategyId: string;
  strategyVersionNumber: number;
  createdAt: string;
  checks: string[];
  nonBlocking: string[];
  performanceSeason?: string | null;
  performanceTeam?: string | null;
}

export interface PreparedPlanStateDto {
  current: PreparedPlanDto | null;
  history: PreparedPlanDto[];
  diagnostics: string[];
}

export type RacePlanStatus =
  | "Waiting"
  | "OnPlan"
  | "InWindow"
  | "PitDue"
  | "ConditionsChanged"
  | "ManualDecision";

export interface RacePlanVersionDto {
  id: string;
  versionNumber: number;
  parentVersionId: string | null;
  sessionId: string;
  game: GameTitle;
  trackName: string;
  basePreparedPlanId: string;
  basePreparedPlanRevision: number;
  baseStrategyVersionId: string;
  baseStrategyId: string;
  baseStrategyVersionNumber: number;
  status: RacePlanStatus;
  headline: string;
  action: string;
  reason: string;
  plannedPitLap: number | null;
  windowStart: number | null;
  windowEnd: number | null;
  tyreCompound: string | null;
  currentLap: number;
  totalLaps: number;
  expectedTyreAge: number | null;
  actualTyreCompound: number | null;
  actualTyreCompoundName?: string | null;
  tyreAgeLaps: number | null;
  fuelKg: number | null;
  weather: number | null;
  safetyCarStatus: number | null;
  advisories: string[];
  blockedChanges: string[];
  lockedFields: string[];
  trigger: string;
  source: string;
  createdAt: string;
  disclaimer: string;
  thresholds?: RacePlanThresholds;
}

export interface RacePlanStateDto {
  sessionId: string | null;
  ready: boolean;
  notReadyReason: string | null;
  current: RacePlanVersionDto | null;
  history: RacePlanVersionDto[];
  supportedLocks: string[];
  lastEvaluatedAt: string | null;
  createdNewVersion: boolean;
  notes: string[];
}

export interface AiStatusDto {
  mode: "Unconnected" | "Local" | "External";
  baseUrl: string | null;
  model: string | null;
  timeoutSeconds: number;
  revision: number;
  hasApiKey: boolean;
  state: "Unconfigured" | "Available" | "Unavailable";
  message: string | null;
}

export interface PublicAiStatusDto {
  mode: "Unconnected" | "Local" | "External";
  model: string | null;
  state: "Unconfigured" | "Available" | "Unavailable";
  message: string | null;
}

export interface UpdateAiConfigRequest {
  revision: number;
  mode: "Unconnected" | "Local" | "External";
  baseUrl: string | null;
  model: string | null;
  timeoutSeconds: number;
  apiKey: string | null;
  clearApiKey: boolean;
}

export interface AiConnectionTestDto {
  success: boolean;
  message: string;
}

export interface AiChatRequest {
  question: string;
  page: string;
  conversationId?: string | null;
  trialContext?: StrategyTrialChatContext | null;
}

export interface AiChatResponseDto {
  answer: string;
  evidenceIds: string[];
  model: string | null;
  usedFallback: boolean;
  state: string;
  generatedAt: string;
  error: string | null;
  conversationId?: string | null;
  proposal?: StrategyProposalDto | null;
  trial?: StrategyTrialResultDto | null;
}

export type ProposalStatus = "Pending" | "Adopted" | "Ignored" | "Expired" | "Rejected";

export interface StrategyTrialAdjustmentsDto {
  risk: "Conservative" | "Balanced" | "Aggressive" | null;
  lapDeltaSeconds: number | null;
  pitLaneDeltaSeconds: number | null;
  fuelPerLapKg: number | null;
  degradationSecondsPerLap: number | null;
  degradationLow: number | null;
  degradationHigh: number | null;
  preferencePriority: "Tyres" | "Fuel" | "Balanced" | null;
  extraLaps?: number | null;
  pitAtLap?: number | null;
  nextCompound?: "Soft" | "Medium" | "Hard" | "Intermediate" | "Wet" | null;
}

export interface StrategyTrialChatContext {
  baseVersionId: string;
  baseRequest: GenerateStrategyRequest;
}

export interface StrategyTrialRequest {
  baseVersionId: string;
  baseRequest: GenerateStrategyRequest;
  adjustments: StrategyTrialAdjustmentsDto;
}

export interface StrategyTrialResultDto {
  baseVersionId: string;
  strategyId: string;
  baseVersionNumber: number;
  game: GameTitle;
  trackName: string;
  adjustments: StrategyTrialAdjustmentsDto;
  appliedChanges: string[];
  basePrimary: StrategyPlanDto;
  baseBackup: StrategyPlanDto;
  trialPrimary: StrategyPlanDto;
  trialBackup: StrategyPlanDto;
  primaryDeltaSeconds: number;
  backupDeltaSeconds: number;
  lowDeltaSeconds: number;
  highDeltaSeconds: number;
  stopsChanged: boolean;
  startingTyreChanged: boolean;
  degradationReliable: boolean;
  degradationSource: string;
  locksApplied: string[];
  limitations: string[];
  notice: string;
  disclaimer: string;
  generatedAt: string;
}

export interface StrategyProposalDto {
  id: string;
  strategyId: string;
  baseVersionId: string;
  baseVersionNumber: number;
  game: GameTitle;
  trackName: string;
  createdAt: string;
  expiresAt: string;
  status: ProposalStatus;
  adjustments: StrategyTrialAdjustmentsDto;
  answer: string;
  evidenceIds: string[];
  model: string | null;
  trial: StrategyTrialResultDto | null;
  limitations: string[];
  adoptedVersionId: string | null;
  adoptedVersionNumber: number | null;
  decidedAt: string | null;
  reason: string | null;
}

export interface StrategyProposalAdoptionDto {
  proposal: StrategyProposalDto;
  version: StrategyVersionDto;
}

export interface StintRateEvidenceDto {
  sessionId: string;
  stintIndex: number;
  startLap: number;
  endLap: number;
  cleanLaps: number[];
  secondsPerLap: number;
}

export interface LearnedDegradationRateDto {
  schemaVersion: number;
  scopeKey: string;
  game: GameTitle;
  trackName: string;
  sessionType: string;
  raceLength: string;
  isWet: boolean;
  compound: string | null;
  reliable: boolean;
  secondsPerLap: number | null;
  low: number;
  high: number;
  sampleStints: number;
  sampleLaps: number;
  methodVersion: string;
  computedAt: string;
  limitations: string[];
  evidence: StintRateEvidenceDto[];
  reason: string;
}

export interface ManualDegradationRateDto {
  secondsPerLap: number;
  low: number;
  high: number;
  locked: boolean;
  updatedAt: string;
}

export interface TrackRatesDto {
  game: GameTitle;
  trackName: string;
  revision: number;
  updatedAt: string | null;
  manual: ManualDegradationRateDto | null;
  automatic: LearnedDegradationRateDto[];
  diagnostics: string[];
}

export interface UpdateManualRateRequest {
  game: GameTitle;
  trackName: string;
  revision: number;
  secondsPerLap: number;
  low: number;
  high: number;
  locked: boolean;
}

export interface ClearManualRateRequest {
  game: GameTitle;
  trackName: string;
  revision: number;
}

export interface RecomputeRatesRequest {
  game: GameTitle;
  trackName: string;
}

export interface RecomputeRatesResultDto {
  game: GameTitle;
  trackName: string;
  sessionsScanned: number;
  sessionsEligible: number;
  learned: LearnedDegradationRateDto[];
  diagnostics: string[];
}

export interface AiConversationTurnDto {
  sequence: number;
  at: string;
  question: string;
  page: string;
  answer: string;
  evidenceIds: string[];
  model: string | null;
  usedFallback: boolean;
  state: string;
  error: string | null;
  proposalId: string | null;
  proposalStatus: ProposalStatus | null;
  trial: StrategyTrialResultDto | null;
}

export interface AiConversationDecisionDto {
  sequence: number;
  at: string;
  proposalId: string;
  decision: string;
  adoptedVersionId: string | null;
  adoptedVersionNumber: number | null;
  reason: string | null;
}

export interface AiConversationRecordDto {
  schemaVersion: number;
  id: string;
  startedAt: string;
  updatedAt: string;
  title: string;
  turns: AiConversationTurnDto[];
  decisions: AiConversationDecisionDto[];
}

export interface AiConversationSummaryDto {
  id: string;
  startedAt: string;
  updatedAt: string;
  title: string;
  turnCount: number;
  decisionCount: number;
}

export interface AiConversationListDto {
  conversations: AiConversationSummaryDto[];
  diagnostics: string[];
}

export interface StrategyProposalListDto {
  proposals: StrategyProposalDto[];
  diagnostics: string[];
}

export type ReminderSeverity = "Info" | "Warning" | "Critical";

export interface ReminderDto {
  id: string;
  dedupeKey: string;
  type: string;
  severity: ReminderSeverity;
  title: string;
  detail: string;
  basis: string;
  suggestedAction: string;
  occurredAt: string;
  active: boolean;
  acknowledged: boolean;
}

export interface ReminderListDto {
  reminders: ReminderDto[];
  observedAt: string;
  ruleVersion: string;
}
