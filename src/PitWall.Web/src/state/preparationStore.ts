import { create } from "zustand";
import { createJSONStorage, persist } from "zustand/middleware";
import type { GameTitle, GenerateStrategyRequest } from "../api/contracts";

export interface SetupReadinessState {
  game?: GameTitle;
  trackName: string;
  isWet: boolean;
  savedCurrent: boolean;
  savedVersionNumber: number | null;
  savedVersionId: string | null;
  setupId: string | null;
  orientation: "Race" | "Qualifying";
  performanceSnapshotId: string | null;
  performanceLabel: string;
  performanceReady: boolean;
  samePerformance: string;
}

export interface StrategyReadinessState {
  game?: GameTitle;
  trackName: string;
  raceKind: "Sprint" | "Race";
  raceLength: GenerateStrategyRequest["raceLength"];
  isWet: boolean;
  samePerformance: string;
  savedCurrent: boolean;
  savedVersionNumber: number | null;
  savedVersionId: string | null;
  strategyId: string | null;
  totalLaps: number;
  performanceSnapshotId: string | null;
  performanceLabel: string;
  performanceReady: boolean;
}

interface PreparationState {
  setup: SetupReadinessState | null;
  strategy: StrategyReadinessState | null;
  setSetup: (setup: SetupReadinessState | null) => void;
  setStrategy: (strategy: StrategyReadinessState | null) => void;
}

export const usePreparationStore = create<PreparationState>()(
  persist(
    (set) => ({
      setup: null,
      strategy: null,
      setSetup: (setup) => set({ setup }),
      setStrategy: (strategy) => set({ strategy }),
    }),
    {
      name: "pitwall-preparation-readiness",
      storage: createJSONStorage(() => sessionStorage),
      partialize: (state) => ({ setup: state.setup, strategy: state.strategy }),
    },
  ),
);
