import { create } from "zustand";
import type { GenerateStrategyRequest } from "../api/contracts";

export interface TrialBase {
  baseVersionId: string;
  strategyId: string;
  versionNumber: number;
  trackName: string;
  request: GenerateStrategyRequest;
}

interface UiState {
  engineerCollapsed: boolean;
  engineerOpenOnMobile: boolean;
  trialBase: TrialBase | null;
  toggleEngineerCollapsed: () => void;
  toggleEngineerOnMobile: () => void;
  closeEngineerOnMobile: () => void;
  setTrialBase: (base: TrialBase | null) => void;
}

export const useUiStore = create<UiState>((set) => ({
  engineerCollapsed: true,
  engineerOpenOnMobile: false,
  trialBase: null,
  toggleEngineerCollapsed: () =>
    set((state) => ({ engineerCollapsed: !state.engineerCollapsed })),
  toggleEngineerOnMobile: () =>
    set((state) => ({ engineerOpenOnMobile: !state.engineerOpenOnMobile })),
  closeEngineerOnMobile: () => set({ engineerOpenOnMobile: false }),
  setTrialBase: (trialBase) => set({ trialBase }),
}));
