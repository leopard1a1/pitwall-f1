import { expect, test, type Page } from "@playwright/test";
import { spawn, type ChildProcess } from "node:child_process";
import { createSocket } from "node:dgram";
import { mkdirSync, rmSync } from "node:fs";
import { resolve } from "node:path";
import { root } from "../state";

interface SupportHost {
  url: string;
  dataRoot: string;
  child: ChildProcess;
}

let localHost: SupportHost;
let promotedHost: SupportHost;

test.describe.configure({ mode: "serial" });

test.beforeAll(async () => {
  localHost = await startHost("local", []);
  promotedHost = await startHost("promoted", ["--support-live", "F1_24"]);
});

test.afterAll(async () => {
  for (const host of [localHost, promotedHost]) {
    if (host) {
      host.child.kill();
      rmSync(host.dataRoot, { recursive: true, force: true });
    }
  }
});

test("生产目录在数据设置、顶栏和实时页显示本地方案，收到对应 F1 24 数据也只给出专门拒绝", async ({ page }) => {
  await confirm(page, localHost.url);
  const port = await freeUdpPort();
  await setGameAndPort(page, localHost.url, "F1_25", "F1_24", port);

  const context = page.getByLabel("当前比赛上下文");
  await expect(context.getByText("F1 24 · 本地方案")).toBeVisible();
  await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "该游戏未启用实时遥测" })).toBeVisible();
  await expect(page.getByLabel("数据连接状态：该游戏未启用实时遥测").first()).toBeVisible();
  await expect(page.getByText("正常接收")).toHaveCount(0);
  await expect(page.getByText("等待数据")).toHaveCount(0);

  await page.getByRole("button", { name: "开始接收" }).click();
  await expect
    .poll(
      async () => {
        await sendUdp(port, f124Session(7001));
        return page.getByText(/当前选择的是 F1 24 · 本地方案/).count();
      },
      { timeout: 10_000, intervals: [250] },
    )
    .toBeGreaterThan(0);
  await expect(page.getByText(/不会作为有效遥测接收，也不会创建场次或圈速/)).toBeVisible();
  await expect(page.getByText("有效帧 0")).toBeVisible();
  await expect(page.getByLabel("数据连接状态：该游戏未启用实时遥测").first()).toBeVisible();
  await page.getByRole("button", { name: "停止接收" }).click();
  await expect(page.getByRole("button", { name: "开始接收" })).toBeVisible();

  await page.goto(`${localHost.url}/data?section=connection`);
  await expect(page.getByRole("heading", { level: 1, name: "数据与设置" })).toBeVisible();
  const game = page.getByLabel("默认游戏");
  await expect(game.getByRole("option", { name: "F1 25 · 实时遥测" })).toHaveCount(1);
  await expect(game.getByRole("option", { name: "F1 24 · 本地方案" })).toHaveCount(1);
  await expect(game.getByRole("option", { name: "F1 23 · 实时遥测" })).toHaveCount(1);
});

test("测试注入双通过目录后，顶栏与实时页状态切换为 F1 24 实时遥测并接收该游戏场次", async ({ page }) => {
  await confirm(page, promotedHost.url);
  const port = await freeUdpPort();
  await setGameAndPort(page, promotedHost.url, "F1_25", "F1_24", port);

  const context = page.getByLabel("当前比赛上下文");
  await expect(context.getByText("F1 24 · 实时遥测")).toBeVisible();
  await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "该游戏未启用实时遥测" })).toHaveCount(0);
  await expect(page.getByRole("heading", { level: 2, name: "已停止" })).toBeVisible();

  await page.getByRole("button", { name: "开始接收" }).click();
  await expect
    .poll(
      async () => {
        await sendUdp(port, f124Session(7002));
        return page.getByLabel("数据连接状态：接收中").count();
      },
      { timeout: 10_000, intervals: [250] },
    )
    .toBeGreaterThan(0);
  await expect(page.getByText("巴林国际赛道").first()).toBeVisible();
  await expect(context.getByText("F1 24 · 实时遥测")).toBeVisible();

  await page.getByRole("button", { name: "停止接收" }).click();
  await page
    .getByRole("alertdialog", { name: "确认停止接收" })
    .getByRole("button", { name: "确认停止并封存场次" })
    .click();
  await expect(page.getByRole("button", { name: "开始接收" })).toBeVisible();
});

async function confirm(page: Page, url: string): Promise<void> {
  await page.goto(url);
  const dialog = page.getByRole("dialog", { name: "使用前须知" });
  await expect(dialog).toBeVisible();
  await dialog.getByText("查看完整免责声明").click();
  await dialog.getByRole("button", { name: "我已阅读并了解" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "总览" })).toBeVisible();
}

async function setGameAndPort(
  page: Page,
  url: string,
  original: string,
  next: string,
  port: number,
): Promise<void> {
  await page.goto(`${url}/data?section=connection`);
  await expect(page.getByRole("heading", { level: 1, name: "数据与设置" })).toBeVisible();
  const game = page.getByLabel("默认游戏");
  await expect(game).toHaveValue(original);
  await game.selectOption(next);
  await page.getByLabel("游戏数据端口（UDP）").fill(String(port));
  await page.getByRole("button", { name: "保存设置" }).click();
  await expect(page.getByText("设置已保存到主机数据目录。")).toBeVisible();
  await page.goto(`${url}/live`);
  await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
}

function f124Session(uid: number): Buffer {
  const data = Buffer.alloc(753);
  data.writeUInt16LE(2024, 0);
  data[2] = 24;
  data[3] = 1;
  data[5] = 1;
  data[6] = 1;
  data.writeBigUInt64LE(BigInt(uid), 7);
  data.writeFloatLE(10, 15);
  data[27] = 0;
  data[28] = 255;
  data[29] = 1;
  data[30] = 33;
  data[31] = 24;
  data[32] = 20;
  data.writeUInt16LE(5412, 33);
  data[35] = 15;
  data[36] = 3;
  data[37] = 1;
  data.writeUInt16LE(900, 38);
  data.writeUInt16LE(1800, 40);
  data[153] = 0;
  data[695] = 1;
  data.writeUInt32LE(600, 696);
  data[700] = 4;
  return data;
}

async function sendUdp(port: number, frame: Buffer): Promise<void> {
  const socket = createSocket("udp4");
  try {
    await new Promise<void>((resolveSend, reject) => {
      socket.send(frame, port, "127.0.0.1", (error) => (error ? reject(error) : resolveSend()));
    });
  } finally {
    socket.close();
  }
}

function freeUdpPort(): Promise<number> {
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

async function startHost(name: string, supportArgs: string[]): Promise<SupportHost> {
  const dataRoot = resolve(root, ".playwright", `support-e2e-${name}`);
  rmSync(dataRoot, { recursive: true, force: true });
  mkdirSync(dataRoot, { recursive: true });
  const hostDll = resolve(root, "tools/PitWall.TestHost/bin/Release/net10.0/PitWall.TestHost.dll");
  const webRoot = resolve(root, "src/PitWall.Server/wwwroot");
  const child = spawn(
    process.env.DOTNET ?? "dotnet",
    [hostDll, "--data-root", dataRoot, "--web-root", webRoot, "--urls", "http://127.0.0.1:0", "--simulated", ...supportArgs],
    { cwd: root, env: process.env, stdio: ["ignore", "pipe", "pipe"] },
  );
  try {
    const address = await waitForAddress(child);
    const url = `http://127.0.0.1:${new URL(address).port}`;
    for (let attempt = 0; attempt < 60; attempt++) {
      try {
        const response = await fetch(`${url}/api/v1/bootstrap`);
        if (response.ok) {
          const body = (await response.json()) as { telemetryGames?: Array<{ game: string; optionLabel: string }> };
          const labels = body.telemetryGames?.map((item) => `${item.game}=${item.optionLabel}`).join(",");
          const expected = name === "promoted" ? "F1_24=F1 24 · 实时遥测" : "F1_24=F1 24 · 本地方案";
          if (!labels?.includes(expected)) {
            throw new Error(`Unexpected support catalog for ${name}: ${labels}`);
          }
          return { url, dataRoot, child };
        }
      } catch (error) {
        if (attempt === 59) throw error;
      }
      await new Promise((resolveDelay) => setTimeout(resolveDelay, 150));
    }
    throw new Error(`TestHost ${name} did not answer bootstrap.`);
  } catch (error) {
    child.kill();
    throw error;
  }
}

function waitForAddress(child: ChildProcess): Promise<string> {
  return new Promise((resolveAddress, reject) => {
    let stdout = "";
    let stderr = "";
    const timer = setTimeout(
      () => reject(new Error(`Support TestHost did not start in 20s.\n${stdout}\n${stderr}`)),
      20_000,
    );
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
      reject(new Error(`Support TestHost exited (${code}) before listening.\n${stdout}\n${stderr}`));
    });
  });
}
