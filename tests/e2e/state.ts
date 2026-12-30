import { readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
export const root = resolve(here, "../..");
export const stateFile = resolve(root, ".playwright/e2e-state.json");

export interface E2EState {
  url: string;
  lanUrl: string;
  telemetryPort: number;
  pid: number;
  dataRoot: string;
}

export function readState(): E2EState {
  return JSON.parse(readFileSync(stateFile, "utf8")) as E2EState;
}
