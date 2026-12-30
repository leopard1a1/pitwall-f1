import { spawn, type ChildProcess } from "node:child_process";
import { createSocket } from "node:dgram";
import { mkdirSync, rmSync, writeFileSync } from "node:fs";
import { networkInterfaces } from "node:os";
import { resolve } from "node:path";
import { root, stateFile } from "./state";

export default async function globalSetup(): Promise<void> {
  const workspace = resolve(root, ".playwright");
  const dataRoot = resolve(workspace, "e2e-data");
  mkdirSync(workspace, { recursive: true });
  rmSync(dataRoot, { recursive: true, force: true });
  rmSync(stateFile, { force: true });
  const telemetryPort = await findFreeUdpPort();
  const settingsDirectory = resolve(dataRoot, "设置");
  mkdirSync(settingsDirectory, { recursive: true });
  writeFileSync(
    resolve(settingsDirectory, "settings.json"),
    JSON.stringify({
      schemaVersion: 1,
      revision: 0,
      defaultGame: "F1_25",
      webPort: 8710,
      telemetryPort,
      listenScope: "Loopback",
      autoSwitchToLive: true,
      lastReceiveEnabled: false,
      disclaimerVersion: null,
      disclaimerHash: null,
      disclaimerAcceptedAt: null,
    }),
    "utf8",
  );

  const dotnet = process.env.DOTNET ?? "dotnet";
  const hostDll = resolve(root, "tools/PitWall.TestHost/bin/Release/net10.0/PitWall.TestHost.dll");
  const webRoot = resolve(root, "src/PitWall.Server/wwwroot");
  const child = spawn(
    dotnet,
    [hostDll, "--data-root", dataRoot, "--web-root", webRoot, "--urls", "http://0.0.0.0:0", "--simulated"],
    { cwd: root, env: process.env, stdio: ["ignore", "pipe", "pipe"] },
  );

  try {
    const address = await waitForAddress(child);
    const port = new URL(address).port;
    const lanIp = firstLanIpv4();
    if (!lanIp) throw new Error("No non-loopback IPv4 address is available for LAN E2E.");
    const lanUrl = `http://${lanIp}:${port}`;
    const url = `http://127.0.0.1:${port}`;
    await waitForBootstrap(url);
    writeFileSync(
      stateFile,
      JSON.stringify({ url, lanUrl, telemetryPort, pid: child.pid, dataRoot } satisfies {
        url: string;
        lanUrl: string;
        telemetryPort: number;
        pid: number;
        dataRoot: string;
      }),
    );
  } catch (error) {
    child.kill();
    throw error;
  }
}

function findFreeUdpPort(): Promise<number> {
  const socket = createSocket("udp4");
  return new Promise((resolvePort, reject) => {
    socket.once("error", reject);
    socket.bind(0, "127.0.0.1", () => {
      const address = socket.address();
      const port = typeof address === "string" ? 0 : address.port;
      socket.close(() => resolvePort(port));
    });
  });
}

function waitForAddress(child: ChildProcess): Promise<string> {
  return new Promise((resolveAddress, reject) => {
    let stdout = "";
    let stderr = "";
    const timer = setTimeout(() => reject(new Error(`TestHost did not start in 20s.\n${stdout}\n${stderr}`)), 20_000);
    child.stdout?.setEncoding("utf8");
    child.stderr?.setEncoding("utf8");
    child.stderr?.on("data", (chunk: string) => {
      stderr += chunk;
    });
    child.stdout?.on("data", (chunk: string) => {
      stdout += chunk;
      const match = /PITWALL_URL=(.+)/.exec(stdout);
      if (match) {
        clearTimeout(timer);
        resolveAddress(match[1].trim());
      }
    });
    child.once("exit", (code) => {
      clearTimeout(timer);
      reject(new Error(`TestHost exited (${code}) before listening.\n${stdout}\n${stderr}`));
    });
  });
}

async function waitForBootstrap(baseUrl: string): Promise<void> {
  for (let attempt = 0; attempt < 60; attempt++) {
    try {
      const response = await fetch(`${baseUrl}/api/v1/bootstrap`);
      if (response.ok) return;
    } catch {
      // Listener is still initializing.
    }
    await new Promise((resolveDelay) => setTimeout(resolveDelay, 150));
  }
  throw new Error("TestHost did not answer /api/v1/bootstrap.");
}

function firstLanIpv4(): string | undefined {
  for (const addresses of Object.values(networkInterfaces())) {
    for (const address of addresses ?? []) {
      if (address.family === "IPv4" && !address.internal && !address.address.startsWith("169.254.")) {
        return address.address;
      }
    }
  }
  return undefined;
}
