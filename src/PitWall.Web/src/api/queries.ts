import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./client";
import type {
  AiChatRequest,
  AiChatResponseDto,
  AiConnectionTestDto,
  AiConversationListDto,
  AiConversationRecordDto,
  AiStatusDto,
  BootstrapResponse,
  ClearManualRateRequest,
  CreatePerformanceSnapshotRequest,
  CreateSetupTestRecordRequest,
  DriverPreferenceDto,
  DriverProfileDto,
  GameTitle,
  GenerateSetupRequest,
  GenerateStrategyRequest,
  PublicAiStatusDto,
  PreparedPlanDto,
  PreparedPlanStateDto,
  RacePlanStateDto,
  ReminderDto,
  ReminderListDto,
  RecomputeRatesRequest,
  RecomputeRatesResultDto,
  SavePreparedPlanRequest,
  SettingsDto,
  SessionHistoryDetailDto,
  SessionHistoryListDto,
  StrategyHistoryDto,
  StrategyProposalListDto,
  StrategyProposalAdoptionDto,
  StrategyProposalDto,
  StrategyTrialRequest,
  StrategyTrialResultDto,
  TelemetryStatusDto,
  TrackRatesDto,
  UpdateManualRateRequest,
  UpdateSettingsRequest,
  UpdateAiConfigRequest,
} from "./contracts";

export const queryKeys = {
  bootstrap: ["bootstrap"] as const,
  disclaimer: ["disclaimer"] as const,
  hostSettings: ["host", "settings"] as const,
  dataDirectory: ["host", "data-directory"] as const,
  telemetry: ["telemetry", "status"] as const,
  profile: (game: GameTitle, wet: "all" | "dry" | "wet") => ["profile", game, wet] as const,
  preferences: (game: GameTitle) => ["preferences", game] as const,
  performance: (game: GameTitle, season: string, team: string) =>
    ["garage", "performance", game, season, team] as const,
  setups: (game: GameTitle, track: string) => ["setups", game, track] as const,
  setupCatalog: (game: GameTitle) => ["setups", "catalog", game] as const,
  trackCatalog: (game: GameTitle) => ["tracks", "catalog", game] as const,
  setupTests: (game: GameTitle, track: string) => ["setup-tests", game, track] as const,
  strategies: (game: GameTitle, track: string) => ["strategies", game, track] as const,
  history: ["history"] as const,
  historyDetail: (sessionId: string) => ["history", "detail", sessionId] as const,
  aiPublic: ["ai", "public"] as const,
  aiHost: ["ai", "host"] as const,
  aiConversations: ["ai", "conversations"] as const,
  aiConversation: (conversationId: string) => ["ai", "conversations", conversationId] as const,
  aiProposals: ["ai", "proposals"] as const,
  reminders: ["reminders"] as const,
  rates: (game: GameTitle, trackName: string) => ["rates", game, trackName] as const,
  preparation: (game: GameTitle, trackName: string) => ["preparation", game, trackName] as const,
  racePlan: ["race-plan"] as const,
};

export function useBootstrap() {
  return useQuery({
    queryKey: queryKeys.bootstrap,
    queryFn: api.bootstrap,
    staleTime: 0,
    refetchInterval: (query) =>
      query.state.status === "success" && !query.state.data?.confirmation.confirmed ? 3000 : false,
  });
}

export function useDisclaimer() {
  return useQuery({
    queryKey: queryKeys.disclaimer,
    queryFn: api.disclaimer,
    staleTime: Number.POSITIVE_INFINITY,
  });
}

export function useConfirmDisclaimer(bootstrap: BootstrapResponse) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () => {
      const document = await queryClient.fetchQuery({
        queryKey: queryKeys.disclaimer,
        queryFn: api.disclaimer,
      });
      return api.confirmDisclaimer(document.version, document.hash, bootstrap.csrfToken);
    },
    onSuccess: async () => {
      const latest = await api.bootstrap();
      queryClient.setQueryData(queryKeys.bootstrap, latest);
    },
  });
}

export function useExitApplication(bootstrap: BootstrapResponse) {
  return useMutation({
    mutationFn: () => api.exitApplication(bootstrap.csrfToken),
  });
}

export function useRestartHost(bootstrap: BootstrapResponse) {
  return useMutation({
    mutationFn: () => api.restartService(bootstrap.csrfToken),
  });
}

export function useHostSettings(enabled: boolean) {
  return useQuery({
    queryKey: queryKeys.hostSettings,
    queryFn: api.hostSettings,
    enabled,
  });
}

export function useTrackCatalog(game: GameTitle) {
  return useQuery({
    queryKey: queryKeys.trackCatalog(game),
    queryFn: () => api.trackCatalog(game),
    staleTime: 5 * 60_000,
  });
}

export function useDataDirectoryInfo() {
  return useQuery({
    queryKey: queryKeys.dataDirectory,
    queryFn: api.dataDirectoryInfo,
  });
}

export function useOpenDataDirectory(csrfToken: string) {
  return useMutation({
    mutationFn: () => api.openDataDirectory(csrfToken),
  });
}

export function useUpdateHostSettings(bootstrap: BootstrapResponse) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: UpdateSettingsRequest) => api.updateHostSettings(request, bootstrap.csrfToken),
    onSuccess: (settings: SettingsDto) => {
      queryClient.setQueryData(queryKeys.hostSettings, settings);
    },
    onError: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.hostSettings });
    },
  });
}

export function useTelemetryStatus() {
  return useQuery({
    queryKey: queryKeys.telemetry,
    queryFn: api.telemetryStatus,
    refetchInterval: 2000,
  });
}

export function useStartTelemetry(csrfToken: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => api.startTelemetry(csrfToken),
    onSuccess: (status: TelemetryStatusDto) => {
      queryClient.setQueryData(queryKeys.telemetry, status);
    },
    onError: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.telemetry });
    },
  });
}

export function useStopTelemetry(csrfToken: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => api.stopTelemetry(csrfToken),
    onSuccess: (status: TelemetryStatusDto) => {
      queryClient.setQueryData(queryKeys.telemetry, status);
    },
    onError: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.telemetry });
    },
  });
}

export function usePerformanceHistory(game: GameTitle, season: string, team: string) {
  return useQuery({
    queryKey: queryKeys.performance(game, season, team),
    queryFn: () => api.performanceHistory(game, season, team),
    enabled: team.trim().length > 0,
  });
}

export function useSavePerformance(csrfToken: string, game: GameTitle, season: string, team: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreatePerformanceSnapshotRequest) => api.savePerformance(request, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.performance(game, season, team) });
    },
  });
}

export function useGenerateSetup(csrfToken: string) {
  return useMutation({
    mutationFn: (request: GenerateSetupRequest) => api.generateSetup(request, csrfToken),
  });
}

export function useSetupCatalog(game: GameTitle) {
  return useQuery({
    queryKey: queryKeys.setupCatalog(game),
    queryFn: () => api.setupCatalog(game),
    staleTime: Number.POSITIVE_INFINITY,
  });
}

export function useSaveSetup(csrfToken: string, game: GameTitle, track: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: GenerateSetupRequest) => api.saveSetup(request, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.setups(game, track) });
    },
  });
}

export function useSetupHistory(game: GameTitle, track: string) {
  return useQuery({
    queryKey: queryKeys.setups(game, track),
    queryFn: () => api.setupHistory(game, track),
    enabled: track.length > 0,
  });
}

export function useCopySetup(csrfToken: string, game: GameTitle, track: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (versionId: string) => api.copySetup(versionId, game, track, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.setups(game, track) });
    },
  });
}

export function useDeleteSetupVersion(csrfToken: string, game: GameTitle, track: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (versionId: string) => api.deleteSetupVersion(versionId, game, track, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.setups(game, track) });
    },
  });
}

export function useSetupTests(game: GameTitle, track: string) {
  return useQuery({
    queryKey: queryKeys.setupTests(game, track),
    queryFn: () => api.setupTestHistory({ game, track }),
    enabled: track.length > 0,
  });
}

export function useCreateSetupTest(csrfToken: string, game: GameTitle, track: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateSetupTestRecordRequest) => api.createSetupTest(request, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.setupTests(game, track) });
    },
  });
}

export function useDeleteSetupTest(csrfToken: string, game: GameTitle, track: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (recordId: string) => api.deleteSetupTest(recordId, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.setupTests(game, track) });
    },
  });
}

export function useProfile(game: GameTitle, wet: "all" | "dry" | "wet") {
  return useQuery({
    queryKey: queryKeys.profile(game, wet),
    queryFn: () => api.profile(game, wet),
  });
}

export function usePreferences(game: GameTitle) {
  return useQuery({
    queryKey: queryKeys.preferences(game),
    queryFn: () => api.preferences(game),
  });
}

export function useSavePreferences(csrfToken: string, game: GameTitle) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: {
      game: GameTitle;
      revision: number;
      riskAppetite: DriverPreferenceDto["riskAppetite"];
      priority: DriverPreferenceDto["priority"];
    }) => api.savePreferences(request, csrfToken),
    onSuccess: (preference: DriverPreferenceDto) => {
      queryClient.setQueryData(queryKeys.preferences(game), preference);
    },
  });
}

export function useClearProfile(csrfToken: string, game: GameTitle) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => api.clearProfile(game, csrfToken),
    onSuccess: async (profile: DriverProfileDto) => {
      for (const wet of ["all", "dry", "wet"] as const) {
        queryClient.setQueryData(queryKeys.profile(game, wet), profile);
      }
      await queryClient.invalidateQueries({ queryKey: ["profile", game] });
    },
  });
}

export function useGenerateStrategy(csrfToken: string) {
  return useMutation({
    mutationFn: (request: GenerateStrategyRequest) => api.generateStrategy(request, csrfToken),
  });
}

export function useSaveStrategy(csrfToken: string, game: GameTitle, track: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: GenerateStrategyRequest) => api.saveStrategy(request, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.strategies(game, track) });
    },
  });
}

export function useStrategyHistory(game: GameTitle, track: string) {
  return useQuery({
    queryKey: queryKeys.strategies(game, track),
    queryFn: (): Promise<StrategyHistoryDto> => api.strategyHistory(game, track),
    enabled: track.length > 0,
  });
}

export function useCopyStrategy(csrfToken: string, game: GameTitle, track: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (versionId: string) => api.copyStrategy(versionId, game, track, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.strategies(game, track) });
    },
  });
}

export function useDeleteStrategyVersion(csrfToken: string, game: GameTitle, track: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (versionId: string) => api.deleteStrategyVersion(versionId, game, track, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.strategies(game, track) });
    },
  });
}

export function useHistory() {
  return useQuery({
    queryKey: queryKeys.history,
    queryFn: (): Promise<SessionHistoryListDto> => api.history(),
  });
}

export function useHistoryDetail(sessionId: string | null) {
  return useQuery({
    queryKey: queryKeys.historyDetail(sessionId ?? "none"),
    queryFn: (): Promise<SessionHistoryDetailDto> => api.historyDetail(sessionId!),
    enabled: sessionId !== null,
  });
}

export function useGenerateHistorySummary(csrfToken: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (sessionId: string) => api.generateHistorySummary(sessionId, csrfToken),
    onSuccess: (summary, sessionId) => {
      queryClient.setQueryData<SessionHistoryDetailDto>(queryKeys.historyDetail(sessionId), (current) =>
        current ? { ...current, reviewSummary: summary } : current,
      );
    },
  });
}

export function useDeleteHistorySession(csrfToken: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (sessionId: string) => api.deleteHistorySession(sessionId, csrfToken),
    onSuccess: async (_deleted, sessionId) => {
      queryClient.removeQueries({ queryKey: queryKeys.historyDetail(sessionId) });
      await queryClient.invalidateQueries({ queryKey: queryKeys.history });
      await queryClient.invalidateQueries({ queryKey: ["profile"] });
      await queryClient.invalidateQueries({ queryKey: ["rates"] });
    },
  });
}

export function usePreparedPlan(game: GameTitle, track: string) {
  return useQuery({
    queryKey: queryKeys.preparation(game, track),
    queryFn: (): Promise<PreparedPlanStateDto> => api.preparedPlan(game, track),
    enabled: track.length > 0,
  });
}

export function useSavePreparedPlan(csrfToken: string, game: GameTitle, track: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: SavePreparedPlanRequest): Promise<PreparedPlanDto> =>
      api.savePreparedPlan(request, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.preparation(game, track) });
    },
  });
}

export function useRacePlan() {
  return useQuery({
    queryKey: queryKeys.racePlan,
    queryFn: (): Promise<RacePlanStateDto> => api.racePlan(),
    refetchInterval: 2000,
  });
}

export function useEvaluateRacePlan(csrfToken: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => api.evaluateRacePlan(csrfToken),
    onSuccess: (state) => {
      queryClient.setQueryData(queryKeys.racePlan, state);
    },
  });
}

export function useSetRacePlanLocks(csrfToken: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (lockedFields: string[]) => api.setRacePlanLocks(lockedFields, csrfToken),
    onSuccess: (state) => {
      queryClient.setQueryData(queryKeys.racePlan, state);
    },
  });
}

export function useRestoreRacePlan(csrfToken: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (versionId: string) => api.restoreRacePlan(versionId, csrfToken),
    onSuccess: (state) => {
      queryClient.setQueryData(queryKeys.racePlan, state);
    },
  });
}

export function usePublicAiStatus() {
  return useQuery({
    queryKey: queryKeys.aiPublic,
    queryFn: (): Promise<PublicAiStatusDto> => api.aiPublicStatus(),
    refetchInterval: 5000,
  });
}

export function useAiHostStatus(enabled: boolean) {
  return useQuery({
    queryKey: queryKeys.aiHost,
    queryFn: (): Promise<AiStatusDto> => api.aiHostStatus(),
    enabled,
  });
}

export function useUpdateAiConfig(csrfToken: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: UpdateAiConfigRequest) => api.updateAiConfig(request, csrfToken),
    onSuccess: async (status: AiStatusDto) => {
      queryClient.setQueryData(queryKeys.aiHost, status);
      await queryClient.invalidateQueries({ queryKey: queryKeys.aiPublic });
    },
  });
}

export function useTestAi(csrfToken: string) {
  return useMutation({
    mutationFn: (): Promise<AiConnectionTestDto> => api.testAi(csrfToken),
  });
}

export function useAskEngineer(csrfToken: string) {
  return useMutation({
    mutationFn: (request: AiChatRequest): Promise<AiChatResponseDto> => api.chatWithEngineer(request, csrfToken),
  });
}

export function useRunTrial(csrfToken: string) {
  return useMutation({
    mutationFn: (request: StrategyTrialRequest): Promise<StrategyTrialResultDto> =>
      api.runTrial(request, csrfToken),
  });
}

export function useAdoptProposal(csrfToken: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (proposalId: string): Promise<StrategyProposalAdoptionDto> =>
      api.adoptProposal(proposalId, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["strategies"] });
    },
  });
}

export function useIgnoreProposal(csrfToken: string) {
  return useMutation({
    mutationFn: (proposalId: string): Promise<StrategyProposalDto> =>
      api.ignoreProposal(proposalId, csrfToken),
  });
}

export function useTrackRates(game: GameTitle, trackName: string) {
  return useQuery({
    queryKey: queryKeys.rates(game, trackName),
    queryFn: (): Promise<TrackRatesDto> => api.rates(game, trackName),
    enabled: trackName.length > 0,
    refetchInterval: 10_000,
  });
}

export function useSaveManualRate(csrfToken: string, game: GameTitle, trackName: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: UpdateManualRateRequest): Promise<TrackRatesDto> =>
      api.updateManualRate(request, csrfToken),
    onSuccess: (data) => {
      queryClient.setQueryData(queryKeys.rates(game, trackName), data);
    },
  });
}

export function useClearManualRate(csrfToken: string, game: GameTitle, trackName: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ClearManualRateRequest): Promise<TrackRatesDto> =>
      api.clearManualRate(request, csrfToken),
    onSuccess: (data) => {
      queryClient.setQueryData(queryKeys.rates(game, trackName), data);
    },
  });
}

export function useRecomputeRates(csrfToken: string, game: GameTitle, trackName: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: RecomputeRatesRequest): Promise<RecomputeRatesResultDto> =>
      api.recomputeRates(request, csrfToken),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.rates(game, trackName) });
    },
  });
}

export function useAiConversations(enabled: boolean) {
  return useQuery({
    queryKey: queryKeys.aiConversations,
    queryFn: (): Promise<AiConversationListDto> => api.aiConversations(),
    enabled,
  });
}

export function useAiConversation(conversationId: string | null, enabled: boolean) {
  return useQuery({
    queryKey: queryKeys.aiConversation(conversationId ?? "none"),
    queryFn: (): Promise<AiConversationRecordDto> => api.aiConversation(conversationId!),
    enabled: enabled && conversationId !== null,
  });
}

export function useAiProposals(enabled: boolean) {
  return useQuery({
    queryKey: queryKeys.aiProposals,
    queryFn: (): Promise<StrategyProposalListDto> => api.aiProposals(),
    enabled,
  });
}

export function useReminders() {
  return useQuery({
    queryKey: queryKeys.reminders,
    queryFn: (): Promise<ReminderListDto> => api.reminders(),
    refetchInterval: 1000,
  });
}

export function useAckReminder(csrfToken: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (reminderId: string): Promise<ReminderDto> => api.ackReminder(reminderId, csrfToken),
    onSuccess: (updated) => {
      queryClient.setQueryData<ReminderListDto>(queryKeys.reminders, (current) =>
        current
          ? {
              ...current,
              reminders: current.reminders.map((reminder) =>
                reminder.id === updated.id ? updated : reminder,
              ),
            }
          : current,
      );
    },
  });
}
