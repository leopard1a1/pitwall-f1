import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterEach, vi } from "vitest";
import { useBaselineTransferStore, useTrackContextStore } from "../state/trackContext";

afterEach(() => {
  cleanup();
  sessionStorage.clear();
  useTrackContextStore.setState({ game: null, trackName: null });
  useBaselineTransferStore.setState({ pending: null });
  vi.unstubAllGlobals();
});

Object.defineProperty(window, "matchMedia", {
  writable: true,
  value: vi.fn().mockImplementation((query: string) => ({
    matches: false,
    media: query,
    onchange: null,
    addListener: vi.fn(),
    removeListener: vi.fn(),
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
    dispatchEvent: vi.fn(),
  })),
});
