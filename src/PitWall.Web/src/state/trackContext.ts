import { useEffect } from "react";
import { create } from "zustand";
import { createJSONStorage, persist } from "zustand/middleware";
import type { GameTitle, TrackCatalogDto, TrackDto } from "../api/contracts";
import { useTrackCatalog } from "../api/queries";

interface TrackContextState {
  game: GameTitle | null;
  trackName: string | null;
  select: (game: GameTitle, trackName: string | null) => void;
  clear: () => void;
}

/**
 * One shared track selection for the whole app. It is session-scoped for the same reason as
 * the setup/strategy readiness draft: the authoritative data stays on the host, while a
 * reload within the same tab keeps the working context across tabs/pages.
 */
export const useTrackContextStore = create<TrackContextState>()(
  persist(
    (set) => ({
      game: null,
      trackName: null,
      select: (game, trackName) => set({ game, trackName }),
      clear: () => set({ game: null, trackName: null }),
    }),
    {
      name: "pitwall-track-context",
      storage: createJSONStorage(() => sessionStorage),
      partialize: (state) => ({ game: state.game, trackName: state.trackName }),
    },
  ),
);

export interface PendingTrackBaseline {
  game: GameTitle;
  trackName: string;
  weather: "Dry" | "Wet";
  name: string;
  source: string;
  verificationNote: string;
  values: Record<string, number>;
}

interface BaselineTransferState {
  pending: PendingTrackBaseline | null;
  setPending: (pending: PendingTrackBaseline) => void;
  clear: () => void;
}

/**
 * A verified baseline selected on the tracks page is handed to the setup workbench as a
 * draft only. It is deliberately not persisted to the host until the user saves a version.
 */
export const useBaselineTransferStore = create<BaselineTransferState>()((set) => ({
  pending: null,
  setPending: (pending) => set({ pending }),
  clear: () => set({ pending: null }),
}));

export interface TrackContext {
  catalog: TrackCatalogDto | undefined;
  tracks: TrackDto[];
  track: TrackDto | null;
  trackName: string | null;
  setTrackName: (trackName: string) => void;
  loading: boolean;
  error: Error | null;
  needsSelection: boolean;
}

/**
 * Resolve the shared selection against the current game's catalog. On first use in a
 * browser session the first track is chosen for convenience; when the current game
 * changes, a previous selection is never carried across—the user must pick again.
 */
export function useTrackContext(game: GameTitle): TrackContext {
  const query = useTrackCatalog(game);
  const catalog = query.data;
  const storedGame = useTrackContextStore((state) => state.game);
  const storedTrack = useTrackContextStore((state) => state.trackName);
  const select = useTrackContextStore((state) => state.select);

  useEffect(() => {
    if (!catalog) return;
    if (storedGame === null) {
      select(game, catalog.tracks[0]?.name ?? null);
      return;
    }
    if (storedGame !== game) {
      // Keep the selection only when the exact same track also exists in the new
      // game's catalog; otherwise clear it and require a fresh choice.
      const stillValid =
        storedTrack !== null && catalog.tracks.some((item) => item.name === storedTrack);
      select(game, stillValid ? storedTrack : null);
      return;
    }
    if (storedTrack !== null && !catalog.tracks.some((item) => item.name === storedTrack)) {
      select(game, null);
    }
  }, [catalog, game, storedGame, storedTrack, select]);

  const tracks = catalog?.tracks ?? [];
  const isCurrentGame = storedGame === game;
  const validName =
    isCurrentGame && storedTrack !== null && tracks.some((item) => item.name === storedTrack)
      ? storedTrack
      : null;
  const track = validName ? tracks.find((item) => item.name === validName) ?? null : null;
  return {
    catalog,
    tracks,
    track,
    trackName: validName,
    setTrackName: (trackName: string) => {
      if (tracks.some((item) => item.name === trackName)) {
        select(game, trackName);
      }
    },
    loading: query.isLoading,
    error: query.error,
    needsSelection: catalog !== undefined && validName === null,
  };
}
