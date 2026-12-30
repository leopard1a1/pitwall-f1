import { rmSync, readFileSync } from "node:fs";
import { stateFile } from "./state";

export default async function globalTeardown(): Promise<void> {
  try {
    const state = JSON.parse(readFileSync(stateFile, "utf8")) as { pid?: number };
    if (state.pid) process.kill(state.pid);
  } catch {
    // The server may have already stopped through its own exit path.
  }
  rmSync(stateFile, { force: true });
}

