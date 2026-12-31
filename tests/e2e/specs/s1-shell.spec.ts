import { expect, test, type Page } from "@playwright/test";
import { spawnSync } from "node:child_process";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { createServer } from "node:http";
import { join, resolve } from "node:path";
import { readState, root } from "../state";

const state = readState();

test.describe.configure({ mode: "serial" });

async function openEngineer(page: Page) {
  const panel = page.getByRole("complementary", { name: "工程师面板" });
  if (await panel.isVisible().catch(() => false)) {
    return panel;
  }

  await page.getByRole("button", { name: "打开 AI 工程师", exact: true }).click();
  await expect(panel).toBeVisible();
  return panel;
}

const setupCurrentSamples: Record<string, number> = {
  "前翼气动设置": 25,
  "尾翼气动设置": 25,
  "油门差速器调节": 55,
  "非油门差速器调节": 55,
  "前轮垂直倾角": -3.00,
  "后轮垂直倾角": -1.50,
  "前轮前束": 0.05,
  "后轮前束": 0.25,
  "前悬挂": 40,
  "后悬挂": 13,
  "前防倾杆": 6,
  "后防倾杆": 6,
  "前轮车身高度": 40,
  "后轮车身高度": 40,
  "刹车压力": 100,
  "前轮刹车分配": 56,
  "右前胎压": 22.7,
  "左前胎压": 22.7,
  "右后胎压": 20.3,
  "左后胎压": 20.3,
  "载油量": 20,
};

// Native range controls only emit a value change when the thumb moves. Dispatch pointerdown
// first (the UI writes a legal midpoint on first interaction) and then set the real value the
// same way the browser does, so the controlled React slider receives a genuine input event.
async function setSetupCurrentValues(page: Page, overrides: Record<string, number> = {}) {
  for (const [name, sample] of Object.entries(setupCurrentSamples)) {
    const slider = page.getByRole("slider", { name: `${name} 当前值`, exact: true });
    await slider.dispatchEvent("pointerdown");
    await slider.evaluate((element, next) => {
      const input = element as HTMLInputElement;
      const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")?.set;
      setter?.call(input, String(next));
      input.dispatchEvent(new Event("input", { bubbles: true }));
      input.dispatchEvent(new Event("change", { bubbles: true }));
    }, overrides[name] ?? sample);
  }
}

test("本机完成首次确认、进入总览，刷新后确认仍然存在", async ({ page }) => {
  const runtimeErrors: string[] = [];
  page.on("pageerror", (error) => runtimeErrors.push(error.message));
  page.on("console", (message) => {
    if (message.type() === "error") runtimeErrors.push(message.text());
  });

  await page.goto(state.url);
  const dialog = page.getByRole("dialog", { name: "使用前须知" });
  await expect(dialog).toBeVisible();
  await expect(dialog.getByRole("listitem")).toHaveCount(4);
  await expect(dialog.getByText(/DeepSeek Harness 辅助生成/)).toBeVisible();
  await dialog.getByText("查看完整免责声明").click();
  await expect(dialog.getByText(/7\. 数据与责任/)).toBeVisible();
  const websocketPromise = page.waitForEvent("websocket", {
    predicate: (socket) => socket.url().includes("/hub/live"),
  });
  await dialog.getByRole("button", { name: "我已阅读并了解" }).click();
  const websocket = await websocketPromise;
  let receivedTelemetryFrame = false;
  websocket.on("framereceived", (event) => {
    if (typeof event.payload === "string" && event.payload.includes('"telemetry"')) {
      receivedTelemetryFrame = true;
    }
  });

  await expect(page.getByRole("heading", { level: 1, name: "总览" })).toBeVisible();
  await expect(page.getByRole("navigation", { name: "主导航" })).toBeVisible();
  await expect(page.getByText("非官方粉丝工具 · DeepSeek Harness 辅助生成")).toBeVisible();
  await expect(await openEngineer(page)).toBeVisible();
  await expect(page.getByText("内置算法继续工作")).toBeVisible();
  await expect.poll(() => receivedTelemetryFrame, { timeout: 7_000 }).toBe(true);

  await page.reload();
  await expect(page.getByRole("heading", { level: 1, name: "总览" })).toBeVisible();
  await expect(page.getByRole("dialog", { name: "使用前须知" })).toHaveCount(0);
  expect(runtimeErrors).toEqual([]);

  // 离线提醒随实时能力移到 /live，不再位于总览。
  await page.goto(`${state.url}/live`);
  await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
  const reminders = page.getByRole("region", { name: "离线提醒" });
  await expect(reminders).toBeVisible();
  await expect(reminders.getByRole("heading", { name: "离线提醒（0）" })).toBeVisible();
  await expect(reminders.getByText(/当前没有活跃提醒。提醒只在收到有效游戏数据/)).toBeVisible();
});

test("G1 工程师面板打开后切七页保持打开与内容，桌面主导航仍可操作", async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(state.url);
  await expect(page.getByRole("heading", { level: 1, name: "总览" })).toBeVisible();

  const panel = await openEngineer(page);
  await expect(page.getByRole("button", { name: "关闭 AI 工程师", exact: true })).toHaveAttribute(
    "aria-expanded",
    "true",
  );
  await expect(panel.getByRole("heading", { name: "工程师面板" })).toBeVisible();
  await expect(panel.getByText("内置算法继续工作")).toBeVisible();
  await expect(panel.getByText("未连接 AI", { exact: true })).toBeVisible();
  await expect(panel.getByRole("textbox")).toHaveCount(0);
  await expect(panel.getByRole("button", { name: "关闭工程师面板" })).toBeVisible();
  await expect(page.locator("dialog, [role='dialog'], [role='alertdialog']")).toHaveCount(0);

  // Mark the mounted panel node so a remount caused by page navigation would be detectable.
  await panel.evaluate((node) => {
    (node as HTMLElement).dataset.g1PanelToken = "kept";
  });

  const primaryNav = page.getByRole("navigation", { name: "主导航" });
  const pages = [
    { label: "总览", path: "/", heading: "总览" },
    { label: "调教", path: "/setup", heading: "调教工作台" },
    { label: "赛道", path: "/tracks", heading: "赛道情报" },
    { label: "计划", path: "/plan", heading: "比赛计划" },
    { label: "实时", path: "/live", heading: "实时工程师" },
    { label: "数据", path: "/data", heading: "数据与设置" },
    { label: "声明与帮助", path: "/help", heading: "声明与帮助" },
  ] as const;
  for (const item of pages) {
    await primaryNav.getByRole("link", { name: item.label, exact: true }).click();
    await expect(page).toHaveURL(new URL(item.path, state.url).toString());
    await expect(page.getByRole("heading", { level: 1, name: item.heading, exact: true })).toBeVisible();
    await expect(primaryNav.getByRole("link", { name: item.label, exact: true })).toHaveAttribute(
      "aria-current",
      "page",
    );
    await expect(panel).toBeVisible();
    expect(await panel.evaluate((node) => (node as HTMLElement).dataset.g1PanelToken ?? null)).toBe("kept");
    await expect(panel.getByRole("heading", { name: "工程师面板" })).toBeVisible();
    await expect(panel.getByText("内置算法继续工作")).toBeVisible();
    await expect(panel.getByRole("textbox")).toHaveCount(0);
    await expect(page.getByRole("button", { name: "关闭 AI 工程师", exact: true })).toHaveAttribute(
      "aria-expanded",
      "true",
    );
  }

  // 关闭面板后主导航仍可用，打开/关闭按钮状态准确反映面板可见性。
  await panel.getByRole("button", { name: "关闭工程师面板" }).click();
  await expect(panel).toBeHidden();
  await expect(page.getByRole("button", { name: "打开 AI 工程师", exact: true })).toHaveAttribute(
    "aria-expanded",
    "false",
  );
  await primaryNav.getByRole("link", { name: "总览", exact: true }).click();
  await expect(page).toHaveURL(new URL("/", state.url).toString());
  await expect(page.getByRole("heading", { level: 1, name: "总览", exact: true })).toBeVisible();
});

test("G1 计划分区、数据分区与声明页入口使用新导航", async ({ page }) => {
  await page.goto(`${state.url}/plan`);
  await expect(page.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
  const planTabs = page.getByRole("navigation", { name: "计划分区" });
  await expect(planTabs.getByRole("button", { name: "比赛策略" })).toHaveAttribute("aria-current", "page");
  await expect(planTabs.getByRole("button", { name: "就绪检查" })).not.toHaveAttribute("aria-current", "page");
  await expect(page.getByRole("region", { name: "比赛策略与主/备选" })).toBeVisible();
  await expect(page.getByLabel("备战页面")).toHaveCount(0);

  await planTabs.getByRole("button", { name: "就绪检查" }).click();
  await expect(page).toHaveURL(`${state.url}/plan?view=readiness`);
  await expect(planTabs.getByRole("button", { name: "就绪检查" })).toHaveAttribute("aria-current", "page");
  await expect(page.getByRole("heading", { level: 2, name: "就绪检查" })).toBeVisible();
  const readiness = page.getByRole("region", { name: "就绪检查" });
  await expect(readiness).toBeVisible();
  await expect(readiness.getByRole("link", { name: "前往实时" })).toHaveAttribute("href", "/live");
  await expect(readiness.getByRole("link", { name: "前往调教" })).toHaveAttribute("href", "/setup");
  await expect(readiness.getByRole("link", { name: "前往策略" })).toHaveAttribute(
    "href",
    "/plan?view=strategy",
  );
  await expect(readiness.getByRole("link", { name: "配置 AI" })).toHaveAttribute(
    "href",
    "/data?section=ai&view=model",
  );
  await expect(readiness.getByRole("link", { name: "查看语音设置" })).toHaveAttribute(
    "href",
    "/data?section=ai&view=voice",
  );
  await expect(readiness.getByRole("link", { name: "打开连接设置" })).toHaveAttribute(
    "href",
    "/data?section=connection",
  );

  await planTabs.getByRole("button", { name: "比赛策略" }).click();
  await expect(page).toHaveURL(`${state.url}/plan?view=strategy`);
  await expect(planTabs.getByRole("button", { name: "比赛策略" })).toHaveAttribute("aria-current", "page");
  await expect(page.getByRole("region", { name: "比赛策略与主/备选" })).toBeVisible();

  await page.goto(`${state.url}/data`);
  await expect(page.getByRole("heading", { level: 1, name: "数据与设置" })).toBeVisible();
  const dataNav = page.getByRole("navigation", { name: "数据分区" });
  for (const [label, path] of [
    ["游戏与连接", "/data?section=connection"],
    ["AI 与语音", "/data?section=ai"],
    ["项目与备份", "/data?section=backup"],
    ["记录与车库", "/data?section=records"],
  ] as const) {
    await expect(dataNav.getByRole("link", { name: label, exact: true })).toHaveAttribute("href", path);
  }
  await dataNav.getByRole("link", { name: "记录与车库", exact: true }).click();
  await expect(page).toHaveURL(`${state.url}/data?section=records`);
  await expect(page.getByRole("heading", { level: 1, name: "历史" })).toBeVisible();
  const recordNav = page.getByRole("navigation", { name: "记录与车库分区" });
  await expect(recordNav.getByRole("link", { name: "历史与复盘" })).toHaveAttribute("aria-current", "page");
  await expect(recordNav.getByRole("link", { name: "测试与校准（前往调教页）" })).toHaveAttribute(
    "href",
    "/setup#setup-tests",
  );
  await recordNav.getByRole("link", { name: "车库" }).click();
  await expect(page).toHaveURL(`${state.url}/data?section=records&view=garage`);
  await expect(page.getByRole("heading", { level: 1, name: "车库" })).toBeVisible();
  await recordNav.getByRole("link", { name: "驾驶画像" }).click();
  await expect(page).toHaveURL(`${state.url}/data?section=records&view=profile`);
  await expect(page.getByRole("heading", { level: 1, name: "我的驾驶" })).toBeVisible();
  await recordNav.getByRole("link", { name: "AI 对话与提案" }).click();
  await expect(page).toHaveURL(`${state.url}/data?section=records&view=ai-records`);
  await expect(page.getByRole("heading", { level: 1, name: "对话与提案记录" })).toBeVisible();

  await page.goto(`${state.url}/data?section=ai&view=model`);
  await expect(page.getByRole("heading", { level: 1, name: "数据与设置" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "AI 模型" })).toBeVisible();
  const aiNav = page.getByRole("navigation", { name: "AI 与语音分区" });
  await expect(aiNav.getByRole("link", { name: "AI 模型" })).toHaveAttribute("aria-current", "page");
  await aiNav.getByRole("link", { name: "语音与按键" }).click();
  await expect(page).toHaveURL(`${state.url}/data?section=ai&view=voice`);
  await expect(page.getByRole("heading", { level: 2, name: "语音与按键" })).toBeVisible();

  await page.goto(`${state.url}/data?section=connection`);
  await expect(page.getByRole("heading", { level: 1, name: "数据与设置" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "游戏与连接" })).toBeVisible();
  await page.goto(`${state.url}/data?section=backup`);
  await expect(page.getByRole("heading", { level: 1, name: "数据与设置" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "数据与备份" })).toBeVisible();

  await page.goto(`${state.url}/help`);
  await expect(page.getByRole("heading", { level: 1, name: "声明与帮助" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "完整免责声明" })).toBeVisible();
  await expect(page.getByRole("link", { name: "游戏与连接", exact: true })).toHaveAttribute(
    "href",
    "/data?section=connection",
  );
  await expect(page.getByRole("link", { name: "AI 与语音", exact: true })).toHaveAttribute(
    "href",
    "/data?section=ai&view=model",
  );
  await expect(page.getByRole("link", { name: "项目与备份", exact: true })).toHaveAttribute(
    "href",
    "/data?section=backup",
  );
  await expect(page.getByRole("link", { name: "记录", exact: true })).toHaveAttribute(
    "href",
    "/data?section=records&view=ai-records",
  );
  await expect(page.getByRole("link", { name: "免责声明", exact: true })).toHaveAttribute("href", "/help");
});

test("G1 旧地址客户端重定向到新路径并显示新标题", async ({ page }) => {
  const redirects = [
    { from: "/prepare", to: "/plan?view=readiness", heading: "比赛计划" },
    { from: "/prepare?view=setup", to: "/setup", heading: "调教工作台" },
    { from: "/prepare?view=strategy", to: "/plan", heading: "比赛计划" },
    { from: "/history", to: "/data?section=records&view=history", heading: "历史" },
    { from: "/garage", to: "/data?section=records&view=garage", heading: "车库" },
    { from: "/profile", to: "/data?section=records&view=profile", heading: "我的驾驶" },
    { from: "/records", to: "/data?section=records&view=ai-records", heading: "对话与提案记录" },
    { from: "/settings?section=about", to: "/help", heading: "声明与帮助" },
    { from: "/settings?section=connection", to: "/data?section=connection", heading: "数据与设置" },
    { from: "/settings?section=ai", to: "/data?section=ai&view=model", heading: "数据与设置" },
    { from: "/settings?section=voice", to: "/data?section=ai&view=voice", heading: "数据与设置" },
    { from: "/settings?section=data", to: "/data?section=backup", heading: "数据与设置" },
    { from: "/settings", to: "/data?section=connection", heading: "数据与设置" },
  ] as const;
  for (const item of redirects) {
    await page.goto(`${state.url}${item.from}`);
    await expect(page).toHaveURL(`${state.url}${item.to}`);
    await expect(page.getByRole("heading", { level: 1, name: item.heading, exact: true })).toBeVisible();
    await expect(page.getByRole("heading", { level: 1, name: /驾驶台|备战/ })).toHaveCount(0);
  }
});

test("真实局域网来源不能调用主机接口，旧设置地址落到只读记录且无主机入口", async ({ browser }) => {
  const context = await browser.newContext({ locale: "zh-CN" });
  const page = await context.newPage();
  await page.goto(state.lanUrl);

  await expect(page.getByRole("heading", { level: 1, name: "总览" })).toBeVisible();
  await page.goto(`${state.lanUrl}/settings?section=connection`);
  await expect(page).toHaveURL(`${state.lanUrl}/data?section=records&view=history`);
  await expect(page.getByRole("heading", { level: 1, name: "历史" })).toBeVisible();
  await expect(page.getByRole("link", { name: "记录与车库", exact: true })).toHaveAttribute(
    "aria-current",
    "page",
  );
  await expect(page.getByRole("link", { name: "游戏与连接", exact: true })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "AI 与语音", exact: true })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "项目与备份", exact: true })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "AI 模型", exact: true })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "关于与免责声明" })).toHaveCount(0);
  await expect(page.getByText(/DEV.*开发占位/)).toHaveCount(0);

  await page.goto(`${state.lanUrl}/help`);
  await expect(page.getByRole("heading", { level: 1, name: "声明与帮助" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "完整免责声明" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "主机设置入口" })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "游戏与连接", exact: true })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "AI 与语音", exact: true })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "项目与备份", exact: true })).toHaveCount(0);
  await expect(page.getByText(/DEV.*开发占位/)).toHaveCount(0);

  const direct = await page.evaluate(async () => {
    const response = await fetch("/api/v1/host/settings");
    const body = (await response.json()) as { code: string };
    return { status: response.status, code: body.code };
  });
  expect(direct).toEqual({ status: 403, code: "HOST_ONLY" });

  const exit = await page.evaluate(async () => {
    const bootstrap = (await (await fetch("/api/v1/bootstrap")).json()) as { csrfToken: string };
    const response = await fetch("/api/v1/system/exit", {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        "X-PitWall-CSRF": bootstrap.csrfToken,
      },
      body: "{}",
    });
    const body = (await response.json()) as { code: string };
    return { status: response.status, code: body.code };
  });
  expect(exit).toEqual({ status: 403, code: "HOST_ONLY" });
  await context.close();
});

test("1440/1024/768/390 与 200% 等效视口下七页无横向溢出且主导航/移动导航可用", async ({ page }) => {
  test.slow();
  const pages = [
    { label: "总览", path: "/", heading: "总览" },
    { label: "调教", path: "/setup", heading: "调教工作台" },
    { label: "赛道", path: "/tracks", heading: "赛道情报" },
    { label: "计划", path: "/plan", heading: "比赛计划" },
    { label: "实时", path: "/live", heading: "实时工程师" },
    { label: "数据", path: "/data", heading: "数据与设置" },
    { label: "声明与帮助", path: "/help", heading: "声明与帮助" },
  ] as const;
  await page.goto(state.url);
  await expect(page.getByRole("heading", { level: 1, name: "总览" })).toBeVisible();

  const viewports = [
    { width: 1440, height: 900 },
    { width: 1024, height: 900 },
    { width: 768, height: 900 },
    // 1440×900 桌面在浏览器 200% 缩放下的等效 CSS 视口。
    { width: 720, height: 450 },
    { width: 390, height: 900 },
  ];

  for (const { width, height } of viewports) {
    await page.setViewportSize({ width, height });
    const mobile = width <= 700;
    for (const item of pages) {
      const nav = page.getByRole("navigation", { name: mobile ? "移动端主导航" : "主导航" });
      if (!mobile) {
        await expect(page.getByRole("navigation", { name: "移动端主导航" })).toBeHidden();
      }
      await expect(nav).toBeVisible();
      await expect(nav.getByRole("link")).toHaveCount(7);
      for (const link of pages) {
        await expect(nav.getByRole("link", { name: link.label, exact: true })).toBeVisible();
      }

      // Clicking the visible primary/mobile navigation must reach each new page.
      await nav.getByRole("link", { name: item.label, exact: true }).click();
      await expect(page).toHaveURL(new URL(item.path, state.url).toString());
      await expect(page.getByRole("heading", { level: 1, name: item.heading, exact: true })).toBeVisible();
      await expect
        .poll(async () => page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth))
        .toBe(true);

      await expect(page.getByRole("button", { name: "打开 AI 工程师", exact: true })).toBeVisible();
      const fab = page.getByRole("button", { name: "打开工程师面板", exact: true });
      await expect(fab).toHaveCount(0);
    }
  }

  // The global engineer panel opens from the topbar entry at every width; no floating FAB is used.
  const opener = page.getByRole("button", { name: "打开 AI 工程师", exact: true });
  await expect(opener).toBeVisible();
  await opener.click();
  const panel = page.getByRole("complementary", { name: "工程师面板" });
  await expect(panel).toBeVisible();
  await expect(panel.getByRole("heading", { name: "工程师面板" })).toBeVisible();
  await expect(panel.getByText("内置算法继续工作")).toBeVisible();
  await expect(panel.getByRole("textbox")).toHaveCount(0);
  await expect(panel.getByRole("button", { name: "关闭工程师面板" })).toBeVisible();
  await panel.getByRole("button", { name: "关闭工程师面板" }).click();
  await expect(panel).toBeHidden();
});

test("本机开始真实 UDP 接收，SignalR 显示场次，停止后场次以未完成封存并落盘", async ({ page }) => {
  await page.goto(`${state.url}/live`);
  await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
  await page.getByRole("button", { name: "开始接收" }).click();
  await expect(page.getByRole("button", { name: "停止接收" })).toBeVisible();
  await expect(page.getByRole("banner").getByLabel("数据连接状态：监听等待")).toBeVisible();

  const labDll = resolve(root, "tools/PitWall.ProtocolLab/bin/Release/net10.0/PitWall.ProtocolLab.dll");
  const sent = spawnSync(
    process.env.DOTNET ?? "dotnet",
    [labDll, "--host", "127.0.0.1", "--port", String(state.telemetryPort), "--mode", "session"],
    { cwd: root, encoding: "utf8" },
  );
  expect(sent.status, sent.stderr).toBe(0);

  await expect(page.getByRole("heading", { name: "巴林国际赛道 · 正赛" })).toBeVisible({ timeout: 7_000 });
  await expect(page.getByRole("banner").getByLabel("数据连接状态：接收中")).toBeVisible();
  await expect(page.getByText("当前圈 / 总圈数", { exact: true })).toBeVisible();
  await expect(page.getByText("0 / 20", { exact: true })).toBeVisible();
  await expect(page.getByText(/测试源数据/)).toBeVisible();

  await page.getByRole("button", { name: "停止接收" }).click();
  const confirm = page.getByRole("alertdialog", { name: "确认停止接收" });
  await expect(confirm).toContainText("未完成（手动停止）");
  await confirm.getByRole("button", { name: "确认停止并封存场次" }).click();
  await expect(page.getByRole("button", { name: "开始接收" })).toBeVisible();
  await expect(page.getByText("已封存 · 未完成")).toBeVisible();

  const manifests = findManifests(state.dataRoot);
  expect(manifests).toHaveLength(1);
  const manifest = JSON.parse(readFileSync(manifests[0], "utf8")) as {
    status: string;
    simulated: boolean;
    trackName: string;
    endedAt: string | null;
  };
  expect(manifest.status).toBe("StoppedIncomplete");
  expect(manifest.simulated).toBe(true);
  expect(manifest.trackName).toBe("巴林国际赛道");
  expect(manifest.endedAt).not.toBeNull();
});

test("调教页显示 21 项滑条、逐行锁定前翼并在真实后端保存为不可变版本", async ({ page }) => {
  await page.goto(`${state.url}/setup`);
  await expect(page.getByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
  await expect(page.getByRole("heading", { name: "调教生成与版本" })).toBeVisible();
  await expect(page.getByRole("slider")).toHaveCount(21);
  await expect(page.getByRole("slider", { name: "载油量 当前值", exact: true })).toHaveAttribute("aria-valuetext", "未设置");
  await expect(page.getByText("档位未核对 · 临时步进")).toBeVisible();
  await expect(page.getByText(/F1 23 使用 26 条主赛道目录/)).toBeVisible();
  await page.getByRole("button", { name: "生成调教建议" }).click();
  await expect(page.getByRole("table", { name: "调教建议明细与依据" })).toBeVisible();
  await expect(page.getByText("辅助估算，不保证游戏内效果。")).toBeVisible();

  await setSetupCurrentValues(page, { "前翼气动设置": 1 });
  await expect(page.getByText(/这份预览已过期/)).toBeVisible();
  await expect(page.getByRole("button", { name: "保存为新版本" })).toBeDisabled();
  await page.getByRole("button", { name: "锁定 前翼气动设置" }).click();
  await page.getByRole("button", { name: "锁定 尾翼气动设置" }).click();
  await expect(page.getByRole("button", { name: "解除锁定 前翼气动设置" })).toBeVisible();
  await expect(page.getByRole("button", { name: "解除锁定 尾翼气动设置" })).toBeVisible();
  await page.getByRole("button", { name: "生成调教建议" }).click();
  const suggestionTable = page.getByRole("table", { name: "调教建议明细与依据" });
  await expect(suggestionTable.getByRole("row", { name: /^前翼气动设置/ })).toContainText("已锁定 · 未采用 24");
  await expect(suggestionTable.getByRole("row", { name: /^尾翼气动设置/ })).toContainText("已锁定 · 未采用");
  await page.getByRole("button", { name: "保存为新版本" }).click();
  await expect(page.getByRole("region", { name: "调教生成与版本" }).getByText(/已保存 .*版本 1/)).toBeVisible();

  const files = findFiles(state.dataRoot, "v0001.json").filter((path) => path.includes("调教方案"));
  expect(files.length).toBeGreaterThanOrEqual(1);
  const setup = JSON.parse(readFileSync(files[0], "utf8")) as {
    versionNumber: number;
    disclaimer: string;
    setupId: string;
    suggestions: Array<{ parameter: string; value: number | null; locked: boolean; wouldHaveBeen: number | null }>;
  };
  expect(setup.versionNumber).toBe(1);
  expect(setup.disclaimer).toBe("辅助估算，不保证游戏内效果。");
  expect(setup.setupId.length).toBeGreaterThan(0);
  expect(setup.suggestions).toHaveLength(21);
  expect(setup.suggestions.filter((item) => item.value === null)).toHaveLength(12);
  const frontWing = setup.suggestions.find((item) => item.parameter === "FrontWing");
  expect(frontWing).toMatchObject({ value: 1, locked: true });
  expect(frontWing?.wouldHaveBeen).not.toBeNull();
  const rearWing = setup.suggestions.find((item) => item.parameter === "RearWing");
  expect(rearWing).toMatchObject({ value: 25, locked: true });
});

test("我的驾驶对真实后端保存独立偏好，主机清空画像后偏好保留", async ({ page }) => {
  await page.goto(`${state.url}/data?section=records&view=profile`);
  await expect(page.getByRole("heading", { level: 1, name: "我的驾驶" })).toBeVisible();
  await expect(page.getByRole("heading", { name: /驾驶画像 · 总体样本不足/ })).toBeVisible();
  await expect(page.getByRole("article", { name: "激进 / 保守" })).toContainText("数据不支持");

  await page.getByLabel("驾驶取向").selectOption("Aggressive");
  await page.getByLabel("首要目标").selectOption("Tyres");
  await page.getByRole("button", { name: "保存偏好" }).click();
  await expect(page.getByText(/偏好已保存 · 修订/)).toBeVisible();

  await page.getByRole("button", { name: "清空驾驶画像" }).click();
  const confirm = page.getByRole("alertdialog", { name: "确认清空驾驶画像" });
  await expect(confirm).toContainText("不会删除历史比赛或个人偏好");
  await confirm.getByRole("button", { name: "确认清空画像" }).click();
  await expect(page.getByText("画像已清空，历史与偏好保留")).toBeVisible();
  await expect(page.getByLabel("驾驶取向")).toHaveValue("Aggressive");
  await page.reload();
  await expect(page.getByLabel("驾驶取向")).toHaveValue("Aggressive");
  await expect(page.getByLabel("首要目标")).toHaveValue("Tyres");
});

test("计划页生成主备选策略并保存真实版本，缺少可靠倍率时明确提示", async ({ page }) => {
  await page.goto(`${state.url}/plan`);
  await expect(page.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
  await expect(page.getByRole("heading", { name: "比赛策略与主/备选" })).toBeVisible();
  await page.getByRole("button", { name: "生成主/备选策略" }).click();
  await expect(page.getByRole("article", { name: "主方案" })).toBeVisible();
  await expect(page.getByRole("article", { name: "备选方案" })).toBeVisible();
  await expect(page.getByText("倍率：暂无可靠数据")).toBeVisible();
  await expect(page.getByText(/至少 3 个可比 stint/).first()).toBeVisible();
  await expect(page.getByText("辅助估算，不保证游戏内效果。")).toBeVisible();
  await page.getByRole("button", { name: "保存为新策略版本" }).click();
  await expect(page.getByRole("region", { name: "比赛策略与主/备选" }).getByText(/已保存 .*版本 1/)).toBeVisible();

  const files = findFiles(state.dataRoot, "v0001.json").filter((path) => path.includes("比赛策略"));
  expect(files).toHaveLength(1);
  const strategy = JSON.parse(readFileSync(files[0], "utf8")) as {
    versionNumber: number;
    disclaimer: string;
    degradation: { reliable: boolean; source: string };
    primary: { role: string; ruleNotes: string };
    backup: { role: string };
    primaryPlan?: never;
  };
  expect(strategy.versionNumber).toBe(1);
  expect(strategy.disclaimer).toBe("辅助估算，不保证游戏内效果。");
  expect(strategy.degradation.reliable).toBe(false);
  expect(strategy.degradation.source).toBe("暂无可靠数据");
  expect(strategy.primary.role).toBe("主方案");
  expect(strategy.primary.ruleNotes).toContain("干地正赛");
  expect(strategy.backup.role).toBe("备选方案");
});

test("历史页读取真实封存场次，未完成/测试标记和原始段可见且不伪造完赛", async ({ page }) => {
  await page.goto(`${state.url}/data?section=records&view=history`);
  await expect(page.getByRole("heading", { level: 1, name: "历史" })).toBeVisible();
  const row = page.getByRole("button", { name: /巴林国际赛道/ });
  await expect(row).toBeVisible();
  await expect(row).toContainText("手动停止 · 未完成");
  await expect(row).toContainText("测试/模拟");
  await row.click();
  await expect(page.getByRole("heading", { name: "巴林国际赛道 · 正赛" })).toBeVisible();
  await expect(page.getByText(/本场未收到有效完赛信号/)).toBeVisible();
  await expect(page.getByText("SessionDetected")).toBeVisible();
  await expect(page.getByText("seg-000001.jsonl.gz")).toBeVisible();
  const embedded = page.getByRole("region", { name: "采集时内嵌副本" });
  await expect(embedded).toBeVisible();
  await expect(embedded.getByText("场次关闭时没有已保存的就绪方案；未内嵌调教/策略副本。")).toBeVisible();
  await expect(embedded.getByText("关闭时没有实时计划版本；未内嵌实时计划历史。")).toBeVisible();
  await expect(embedded.getByText(/本场内嵌副本没有车辆性能快照记录/)).toBeVisible();
  await expect(embedded.getByText(/以上为场次关闭时内嵌的本地副本/)).toBeVisible();
  await expect(
    page.getByText(/赛后总结可在下方单独生成；AI 不可用时显示内置规则摘要（非 AI），因此此处不伪造未捕获内容/),
  ).toBeVisible();
  const execution = page.getByRole("region", { name: "计划与实际执行对照" });
  await expect(execution).toBeVisible();
  await expect(
    execution.getByText("缺少内嵌策略副本，无法形成计划与实际执行对照；不推断执行结果。"),
  ).toBeVisible();
  const summary = page.getByRole("region", { name: "赛后总结" });
  await expect(summary.getByText(/尚未生成赛后总结/)).toBeVisible();
  await summary.getByRole("button", { name: "生成赛后总结" }).click();
  await expect(summary.getByText("内置规则摘要（非 AI）")).toBeVisible();
  await expect(summary.getByRole("list", { name: "总结依据" })).toContainText("events:pits");
  await expect(summary.getByRole("button", { name: "重新生成总结" })).toBeVisible();
});

test("主机保存 AI 配置只写不回显密钥，连接失败可读且工程师对话降级内置事实摘要", async ({ page }) => {
  const canary = "sk-e2e-canary-55129";
  await page.goto(`${state.url}/data?section=ai&view=model`);
  await expect(page.getByRole("heading", { level: 1, name: "数据与设置" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "AI 模型" })).toBeVisible();
  await page.getByLabel(/服务类型/).selectOption("External");
  await expect(page.getByRole("note")).toContainText("最小事实包会发送给该服务");
  await page.getByLabel(/兼容接口基础地址/).fill("http://127.0.0.1:1/v1");
  await page.getByLabel(/模型名/).fill("e2e-model");
  const keyInput = page.getByLabel(/API 密钥（只写不回显）/);
  await keyInput.fill(canary);
  await page.getByRole("button", { name: "保存 AI 配置" }).click();
  await expect(page.getByText("AI 配置已保存；密钥不回显。")).toBeVisible();
  await expect(keyInput).toHaveValue("");
  await expect(keyInput).toHaveAttribute("placeholder", "已保存密钥；留空表示不修改");
  await expect(page.getByText(/配置修订 1/)).toBeVisible();
  await expect(page.locator("body")).not.toContainText(canary);

  await page.getByRole("button", { name: "测试连接" }).click();
  await expect(page.getByText(/连接测试：无法连接 AI 服务/)).toBeVisible();
  await expect(page.locator("body")).not.toContainText(canary);

  const aiConfigPath = join(state.dataRoot, "设置", "ai.json");
  const secretPath = join(state.dataRoot, "设置", "ai-secret.dpapi");
  expect(existsSync(aiConfigPath)).toBe(true);
  expect(existsSync(secretPath)).toBe(true);
  const configText = readFileSync(aiConfigPath, "utf8");
  expect(configText).toContain("External");
  expect(configText).toContain("e2e-model");
  expect(configText).not.toContain(canary);
  expect(readFileSync(secretPath).toString("utf8")).not.toContain(canary);

  await page.goto(state.url);
  const panel = await openEngineer(page);
  const question = panel.getByLabel("向工程师提问");
  await expect(question).toBeVisible();
  await expect(panel.getByText(/外部接口 · e2e-model/)).toBeVisible();
  await question.fill("当前连接怎么样？");
  await panel.getByRole("button", { name: "发送" }).click();
  await expect(panel.getByText(/内置规则摘要（非 AI）：/)).toBeVisible();
  await expect(panel.getByText("内置规则摘要（非 AI）", { exact: true })).toBeVisible();
  await expect(panel.getByText(/依据：telemetry.connection/)).toBeVisible();
  await expect(panel.getByText(/无法连接 AI 服务/)).toBeVisible();
  await expect(page.locator("body")).not.toContainText(canary);
});

test("保存策略后通过兼容 AI 端点生成试算提案，页面采用后追加 v2 并写入对话与决策", async ({ page }) => {
  const aiRequests: Array<{ url: string; body: string }> = [];
  const server = createServer((request, response) => {
    let body = "";
    request.on("data", (chunk) => {
      body += chunk;
    });
    request.on("end", () => {
      aiRequests.push({ url: request.url ?? "", body });
      const content = JSON.stringify({
        answer: "可以把基准圈速提高 0.5 秒/圈做试算，结果由内置引擎计算。",
        evidenceIds: ["strategy.base", "strategy.trial.scope"],
        proposal: { lapDeltaSeconds: 0.5 },
      });
      response.writeHead(200, { "Content-Type": "application/json; charset=utf-8" });
      response.end(JSON.stringify({ choices: [{ message: { content } }] }));
    });
  });
  await new Promise<void>((resolveListen) => server.listen(0, "127.0.0.1", resolveListen));
  const address = server.address();
  if (!address || typeof address === "string") throw new Error("fake AI server did not bind");
  try {
    await page.goto(`${state.url}/data?section=ai&view=model`);
    await expect(page.getByRole("heading", { level: 1, name: "数据与设置" })).toBeVisible();
    await page.getByLabel(/服务类型/).selectOption("Local");
    await page.getByLabel(/兼容接口基础地址/).fill(`http://127.0.0.1:${address.port}/v1`);
    await page.getByLabel(/模型名/).fill("e2e-local-model");
    await page.getByRole("button", { name: "保存 AI 配置" }).click();
    await expect(page.getByText("AI 配置已保存；密钥不回显。")).toBeVisible();
    await expect(page.getByText(/当前状态 可用/)).toBeVisible();

    await page.goto(`${state.url}/plan`);
    await expect(page.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
    await page.getByRole("button", { name: "生成主/备选策略" }).click();
    await expect(page.getByRole("article", { name: "主方案" })).toBeVisible();
    await page.getByRole("button", { name: "保存为新策略版本" }).click();
    await expect(page.getByRole("region", { name: "比赛策略与主/备选" }).getByText(/已保存 .*版本 1/)).toBeVisible();
    await expect(page.getByText(/工程师面板已将该版本设为试算基准/)).toBeVisible();

    const panel = await openEngineer(page);
    await expect(panel.getByLabel("向工程师提问")).toBeVisible();
    await expect(panel.getByText(/试算基准：已保存策略/)).toBeVisible();
    await panel.getByText("参数试算（内置引擎，不调用 AI）").click();
    await panel.getByLabel("基准圈速调整（秒/圈）").fill("0.5");
    await panel.getByRole("button", { name: "运行内置试算" }).click();
    await expect(panel.getByText("内置试算（未调用 AI）")).toBeVisible();
    const builtinTrial = panel.getByRole("group", { name: "试算结果" });
    await expect(builtinTrial).toHaveCount(1);
    await expect(builtinTrial).toContainText("试算（当前方案未变）");
    await expect(builtinTrial).toContainText("基准圈速：90.00 → 90.50 秒/圈");
    expect(aiRequests).toHaveLength(0);
    expect(findFiles(state.dataRoot, "v0002.json").filter((path) => path.includes("比赛策略"))).toHaveLength(0);

    await panel.getByLabel("向工程师提问").fill("把基准圈速提高 0.5 秒会怎样？");
    await panel.getByRole("button", { name: "发送" }).click();
    await expect(panel.getByText("AI 生成，仅供参考")).toBeVisible();
    const trialGroups = panel.getByRole("group", { name: "试算结果" });
    await expect(trialGroups).toHaveCount(2);
    await expect(trialGroups.last()).toContainText("试算（当前方案未变）");
    await expect(trialGroups.last()).toContainText("基准圈速：90.00 → 90.50 秒/圈");
    const proposalGroup = panel.getByRole("group", { name: "AI 提案" });
    await expect(proposalGroup).toContainText("AI 提案 · 待采用");

    await panel.getByRole("button", { name: "采用并生成新版本" }).click();
    await expect(panel.getByText("已采用：生成策略版本 2。")).toBeVisible();
    await expect(panel.getByText(/试算基准：已保存策略 .* 版本 2/)).toBeVisible();

    const chatCall = aiRequests.find((entry) => entry.url === "/v1/chat/completions");
    expect(chatCall).toBeDefined();
    const payload = JSON.parse(chatCall!.body) as {
      model: string;
      messages: Array<{ role: string; content: string }>;
    };
    expect(payload.model).toBe("e2e-local-model");
    expect(payload.messages[0]?.content).toContain("strategy.base");
    expect(payload.messages[0]?.content).toContain("strategy.trial.scope");
    expect(payload.messages.at(-1)?.content).toContain("把基准圈速提高 0.5 秒会怎样？");

    const strategyFiles = findFiles(state.dataRoot, "v0002.json").filter((path) => path.includes("比赛策略"));
    expect(strategyFiles).toHaveLength(1);
    const adopted = JSON.parse(readFileSync(strategyFiles[0], "utf8")) as {
      id: string;
      strategyId: string;
      parentVersionId: string | null;
      versionNumber: number;
      primary: { expectedTimeSeconds: number };
      disclaimer: string;
    };
    const base = JSON.parse(readFileSync(join(strategyFiles[0], "..", "v0001.json"), "utf8")) as {
      id: string;
      strategyId: string;
      primary: { expectedTimeSeconds: number };
    };
    expect(adopted.versionNumber).toBe(2);
    expect(adopted.strategyId).toBe(base.strategyId);
    expect(adopted.parentVersionId).toBe(base.id);
    expect(adopted.id).not.toBe(base.id);
    expect(adopted.primary.expectedTimeSeconds - base.primary.expectedTimeSeconds).toBeCloseTo(10, 6);
    expect(adopted.disclaimer).toBe("辅助估算，不保证游戏内效果。");

    const conversations = findJsonFiles(join(state.dataRoot, "对话和汇报记录"))
      .filter((path) => !path.includes("提案"))
      .map((path) =>
        JSON.parse(readFileSync(path, "utf8")) as {
          turns: Array<{ proposalId?: string | null; trial?: unknown; usedFallback?: boolean }>;
          decisions: Array<{ decision: string; adoptedVersionNumber?: number | null }>;
        },
      );
    const adoptedConversation = conversations.find((record) =>
      record.decisions.some((decision) => decision.decision === "Adopted"),
    );
    expect(adoptedConversation).toBeDefined();
    const lastTurn = adoptedConversation!.turns.at(-1);
    expect(lastTurn?.proposalId).toBeTruthy();
    expect(lastTurn?.trial).toBeTruthy();
    expect(lastTurn?.usedFallback).toBe(false);
    expect(adoptedConversation!.decisions.at(-1)).toMatchObject({
      decision: "Adopted",
      adoptedVersionNumber: 2,
    });
  } finally {
    await new Promise<void>((resolveClose) => {
      server.close(() => resolveClose());
      server.closeAllConnections();
    });
  }
});

test("计划页保存锁定赛道手动倍率并跨刷新保持，策略自动采用，清除后恢复无可靠数据", async ({ page }) => {
  await page.goto(`${state.url}/plan`);
  await expect(page.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
  const ratePanel = page.getByRole("region", { name: "赛道损耗倍率" });
  await expect(ratePanel.getByText("当前生效：暂无可靠数据")).toBeVisible();
  await ratePanel.getByLabel("赛道手动倍率中心值（秒/圈）").fill("0.08");
  await ratePanel.getByLabel("赛道手动倍率下限").fill("0.06");
  await ratePanel.getByLabel("赛道手动倍率上限").fill("0.10");
  await ratePanel.getByLabel("锁定赛道手动倍率").check();
  await ratePanel.getByRole("button", { name: "保存赛道手动倍率" }).click();
  await expect(ratePanel.getByText(/赛道手动倍率已保存（已锁定）/)).toBeVisible();
  await expect(ratePanel.getByText("当前生效：手动倍率 · 已锁定")).toBeVisible();
  await expect(ratePanel.getByText(/手动值 0\.080（0\.060–0\.100）秒\/圈，修订 1/)).toBeVisible();

  await page.reload();
  const reloadedPanel = page.getByRole("region", { name: "赛道损耗倍率" });
  await expect(reloadedPanel.getByText("当前生效：手动倍率 · 已锁定")).toBeVisible();
  await expect(reloadedPanel.getByLabel("赛道手动倍率中心值（秒/圈）")).toHaveValue("0.080");
  await expect(reloadedPanel.getByLabel("赛道手动倍率下限")).toHaveValue("0.060");
  await expect(reloadedPanel.getByLabel("赛道手动倍率上限")).toHaveValue("0.100");
  await expect(reloadedPanel.getByLabel("锁定赛道手动倍率")).toBeChecked();

  await page.getByRole("button", { name: "生成主/备选策略" }).click();
  await expect(page.getByRole("article", { name: "主方案" })).toBeVisible();
  await expect(page.getByText("倍率：手动倍率")).toBeVisible();
  await expect(page.getByText(/手动值已锁定，自动更新永不覆盖/)).toBeVisible();

  const profilePath = join(state.dataRoot, "赛道与损耗倍率", "F1 25", "巴林国际赛道", "profile.v1.json");
  expect(existsSync(profilePath)).toBe(true);
  const profile = JSON.parse(readFileSync(profilePath, "utf8")) as {
    revision: number;
    manual: { secondsPerLap: number; low: number; high: number; locked: boolean } | null;
  };
  expect(profile.revision).toBe(1);
  expect(profile.manual).toMatchObject({ secondsPerLap: 0.08, low: 0.06, high: 0.1, locked: true });

  await reloadedPanel.getByRole("button", { name: "清除赛道手动倍率" }).click();
  await expect(reloadedPanel.getByText(/已清除赛道手动倍率/)).toBeVisible();
  await expect(reloadedPanel.getByText("当前生效：暂无可靠数据")).toBeVisible();
  await page.reload();
  const clearedPanel = page.getByRole("region", { name: "赛道损耗倍率" });
  await expect(clearedPanel.getByText("当前生效：暂无可靠数据")).toBeVisible();
  await expect(clearedPanel.getByLabel("赛道手动倍率中心值（秒/圈）")).toHaveValue("");
  const cleared = JSON.parse(readFileSync(profilePath, "utf8")) as { revision: number; manual: unknown };
  expect(cleared.revision).toBe(2);
  expect(cleared.manual).toBeNull();
});

test("主机记录页展示真实对话轮次/试算/采用决策与提案列表，远端只读且无管理入口", async ({ page, browser }) => {
  await page.goto(state.url);
  await expect(page.getByRole("link", { name: "记录", exact: true })).toBeVisible();
  await page.goto(`${state.url}/data?section=records&view=ai-records`);
  await expect(page).toHaveURL(`${state.url}/data?section=records&view=ai-records`);
  await expect(page.getByRole("heading", { level: 1, name: "对话与提案记录" })).toBeVisible();
  const list = page.getByRole("region", { name: "对话记录列表" });
  await expect(list.getByRole("button", { name: /当前连接怎么样？/ })).toBeVisible();
  const adoptedRow = list.getByRole("button", { name: /把基准圈速提高 0.5 秒会怎样？/ });
  await expect(adoptedRow).toBeVisible();
  await adoptedRow.click();

  const detail = page.getByRole("region", { name: "对话详情" });
  await expect(detail.getByRole("heading", { name: "把基准圈速提高 0.5 秒会怎样？" })).toBeVisible();
  await expect(detail.getByText(/你：把基准圈速提高 0.5 秒会怎样？/)).toBeVisible();
  await expect(detail.getByText(/工程师：可以把基准圈速提高 0.5 秒\/圈做试算/)).toBeVisible();
  await expect(detail.getByText("AI 生成，仅供参考")).toBeVisible();
  await expect(detail.getByText(/依据：strategy\.base、strategy\.trial\.scope/)).toBeVisible();
  await expect(detail.getByText("试算（当前方案未变）")).toBeVisible();
  await expect(detail.getByText("基准圈速：90.00 → 90.50 秒/圈")).toBeVisible();
  await expect(detail.getByText("已采用为策略版本 2")).toBeVisible();
  await expect(detail.getByText(/用户确认采用，已生成新策略版本。/)).toBeVisible();

  const proposals = page.getByRole("region", { name: "AI 提案列表" });
  await expect(proposals.getByRole("heading", { name: /AI 提案（\d+）/ })).toBeVisible();
  await expect(proposals.getByRole("article", { name: /提案 / }).first()).toBeVisible();
  await expect(proposals.getByText("已采用为策略版本 2")).toBeVisible();
  await expect(proposals.getByText("基准圈速 +0.50 秒 / 圈")).toBeVisible();

  const remoteContext = await browser.newContext({ locale: "zh-CN" });
  const remotePage = await remoteContext.newPage();
  try {
    await remotePage.goto(`${state.lanUrl}/data?section=records&view=ai-records`);
    await expect(remotePage.getByRole("heading", { level: 1, name: "对话与提案记录" })).toBeVisible();
    await expect(remotePage.getByText(/对话与提案记录仅主机可查看；当前设备只读/)).toBeVisible();
    await expect(remotePage.getByRole("button", { name: "刷新记录" })).toHaveCount(0);
    await expect(remotePage.getByRole("region", { name: "对话详情" })).toHaveCount(0);
    await expect(remotePage.getByRole("link", { name: "记录", exact: true })).toHaveCount(0);
  } finally {
    await remoteContext.close();
  }
});

test("车库策略库保护当前版本，复制为新链 v1 并保留父引用，确认删除旧版本且写入诊断日志", async ({ page }) => {
  type StrategyFile = {
    id: string;
    strategyId: string;
    versionNumber: number;
    parentVersionId: string | null;
  };
  const strategyFiles = () =>
    findJsonFiles(state.dataRoot).filter((path) => path.includes("比赛策略"));
  const beforeWorkbench = new Set(strategyFiles());

  await page.goto(`${state.url}/plan`);
  await expect(page.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
  await page.getByRole("button", { name: "生成主/备选策略" }).click();
  await expect(page.getByRole("article", { name: "主方案" })).toBeVisible();
  await page.getByRole("button", { name: "保存为新策略版本" }).click();
  await expect(page.getByRole("region", { name: "比赛策略与主/备选" }).getByText(/已保存 .*版本 1/)).toBeVisible();
  await page.getByRole("button", { name: "生成主/备选策略" }).click();
  await expect(page.getByRole("article", { name: "主方案" })).toBeVisible();
  await page.getByRole("button", { name: "保存为新策略版本" }).click();
  await expect(page.getByRole("region", { name: "比赛策略与主/备选" }).getByText(/已保存 .*版本 2/)).toBeVisible();

  const newFiles = strategyFiles().filter((path) => !beforeWorkbench.has(path));
  expect(newFiles).toHaveLength(2);
  const versionOneFile = newFiles.find((path) => path.endsWith("v0001.json"))!;
  const versionTwoFile = newFiles.find((path) => path.endsWith("v0002.json"))!;
  const versionOne = JSON.parse(readFileSync(versionOneFile, "utf8")) as StrategyFile;
  const versionTwo = JSON.parse(readFileSync(versionTwoFile, "utf8")) as StrategyFile;
  expect(versionOne.versionNumber).toBe(1);
  expect(versionOne.strategyId).toBe(versionTwo.strategyId);
  expect(versionTwo.versionNumber).toBe(2);
  expect(versionTwo.parentVersionId).toBe(versionOne.id);
  await page.goto(`${state.url}/data?section=records&view=garage`);
  await expect(page.getByRole("heading", { level: 1, name: "车库" })).toBeVisible();
  const library = page.getByRole("region", { name: "策略库" });
  const table = library.getByRole("table", { name: "策略版本历史（旧版本不可修改）" });
  await expect(table).toBeVisible();
  const oldRow = table.getByRole("row", { name: `策略版本 v1 · ${versionOne.id}` });
  const latestRow = table.getByRole("row", { name: `策略版本 v2 · ${versionTwo.id}` });
  await expect(oldRow).toHaveCount(1);
  await expect(latestRow).toHaveCount(1);
  await expect(oldRow).toContainText("旧版本");
  await expect(latestRow).toContainText("当前版本 · 受保护");
  await expect(latestRow.getByRole("button", { name: "删除旧版本" })).toHaveCount(0);

  const beforeCopy = new Set(strategyFiles());
  await latestRow.getByRole("button", { name: "复制为新方案" }).click();
  await expect(library.getByRole("status")).toContainText(/已复制为新方案 .*· v1（父版本 .*）；原方案 v2 未修改。/);
  await expect.poll(() => strategyFiles().filter((path) => !beforeCopy.has(path)).length).toBe(1);
  const copiedFile = strategyFiles().find((path) => !beforeCopy.has(path))!;
  const copied = JSON.parse(readFileSync(copiedFile, "utf8")) as StrategyFile;
  expect(copied.versionNumber).toBe(1);
  expect(copied.id).not.toBe(versionTwo.id);
  expect(copied.strategyId).not.toBe(versionTwo.strategyId);
  expect(copied.parentVersionId).toBe(versionTwo.id);
  expect(existsSync(versionOneFile)).toBe(true);
  expect(existsSync(versionTwoFile)).toBe(true);

  await oldRow.getByRole("button", { name: "删除旧版本" }).click();
  const confirmation = oldRow.getByRole("group", { name: "确认删除策略版本 v1" });
  await expect(confirmation).toBeVisible();
  await expect(confirmation).toContainText("确认删除旧版本 v1？删除后不可恢复；当前版本 v2 仍保留。");
  await oldRow.getByRole("button", { name: "取消" }).click();
  await expect(confirmation).toHaveCount(0);
  await expect(oldRow).toHaveCount(1);
  expect(existsSync(versionOneFile)).toBe(true);

  await oldRow.getByRole("button", { name: "删除旧版本" }).click();
  await oldRow.getByRole("button", { name: "确认删除" }).click();
  await expect(library.getByRole("status")).toHaveText("已删除旧版本 v1；当前版本仍保留，删除已写入诊断日志。");
  await expect(table.getByRole("row", { name: `策略版本 v1 · ${versionOne.id}` })).toHaveCount(0);
  await expect(table.getByRole("row", { name: `策略版本 v2 · ${versionTwo.id}` })).toHaveCount(1);
  await expect.poll(() => existsSync(versionOneFile)).toBe(false);
  expect(existsSync(versionTwoFile)).toBe(true);
  expect(existsSync(copiedFile)).toBe(true);

  const logPath = join(state.dataRoot, "日志和备份", "logs", "garage-deletions.jsonl");
  await expect.poll(() => existsSync(logPath)).toBe(true);
  const entries = readFileSync(logPath, "utf8")
    .trim()
    .split(/\r?\n/)
    .map((line) => JSON.parse(line) as {
      kind: string;
      game: string;
      trackName: string;
      chainId: string;
      versionId: string;
      versionNumber: number;
    });
  const entry = entries.find((item) => item.versionId === versionOne.id);
  expect(entry).toMatchObject({
    kind: "strategy",
    game: "F1_25",
    trackName: "巴林国际赛道",
    chainId: versionOne.strategyId,
    versionNumber: 1,
  });
});

test("车库调教库保护当前版本，复制为新链 v1 并保留父引用，确认删除旧版本且写入诊断日志", async ({ page }) => {
  type SetupFile = {
    id: string;
    setupId: string;
    versionNumber: number;
    parentVersionId: string | null;
  };
  const setupFiles = () =>
    findJsonFiles(state.dataRoot).filter((path) => path.includes("调教方案"));
  const beforeWorkbench = new Set(setupFiles());

  await page.goto(`${state.url}/setup`);
  await expect(page.getByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
  await page.getByRole("button", { name: "生成调教建议" }).click();
  await expect(page.getByRole("table", { name: "调教建议明细与依据" })).toBeVisible();
  await page.getByRole("button", { name: "保存为新版本" }).click();
  await expect(page.getByRole("region", { name: "调教生成与版本" }).getByText(/已保存 .*版本 1/)).toBeVisible();
  await page.getByRole("button", { name: "生成调教建议" }).click();
  await expect(page.getByRole("table", { name: "调教建议明细与依据" })).toBeVisible();
  await page.getByRole("button", { name: "保存为新版本" }).click();
  await expect(page.getByRole("region", { name: "调教生成与版本" }).getByText(/已保存 .*版本 2/)).toBeVisible();

  const newFiles = setupFiles().filter((path) => !beforeWorkbench.has(path));
  expect(newFiles).toHaveLength(2);
  const versionOneFile = newFiles.find((path) => path.endsWith("v0001.json"))!;
  const versionTwoFile = newFiles.find((path) => path.endsWith("v0002.json"))!;
  const versionOne = JSON.parse(readFileSync(versionOneFile, "utf8")) as SetupFile;
  const versionTwo = JSON.parse(readFileSync(versionTwoFile, "utf8")) as SetupFile;
  expect(versionOne.versionNumber).toBe(1);
  expect(versionOne.setupId).toBe(versionTwo.setupId);
  expect(versionTwo.versionNumber).toBe(2);
  expect(versionTwo.parentVersionId).toBe(versionOne.id);

  await page.goto(`${state.url}/data?section=records&view=garage`);
  await expect(page.getByRole("heading", { level: 1, name: "车库" })).toBeVisible();
  const library = page.getByRole("region", { name: "调教库" });
  const table = library.getByRole("table", { name: "调教版本历史（旧版本不可修改）" });
  await expect(table).toBeVisible();
  const oldRow = table.getByRole("row", { name: `调教版本 v1 · ${versionOne.id}` });
  const latestRow = table.getByRole("row", { name: `调教版本 v2 · ${versionTwo.id}` });
  await expect(oldRow).toHaveCount(1);
  await expect(latestRow).toHaveCount(1);
  await expect(oldRow).toContainText("旧版本");
  await expect(latestRow).toContainText("当前版本 · 受保护");
  await expect(latestRow.getByRole("button", { name: "删除旧版本" })).toHaveCount(0);

  const beforeCopy = new Set(setupFiles());
  await latestRow.getByRole("button", { name: "复制为新方案" }).click();
  await expect(library.getByRole("status")).toContainText(/已复制为新方案 .*· v1（父版本 .*）；原方案 v2 未修改。/);
  await expect.poll(() => setupFiles().filter((path) => !beforeCopy.has(path)).length).toBe(1);
  const copiedFile = setupFiles().find((path) => !beforeCopy.has(path))!;
  const copied = JSON.parse(readFileSync(copiedFile, "utf8")) as SetupFile;
  expect(copied.versionNumber).toBe(1);
  expect(copied.id).not.toBe(versionTwo.id);
  expect(copied.setupId).not.toBe(versionTwo.setupId);
  expect(copied.parentVersionId).toBe(versionTwo.id);
  expect(existsSync(versionOneFile)).toBe(true);
  expect(existsSync(versionTwoFile)).toBe(true);

  await oldRow.getByRole("button", { name: "删除旧版本" }).click();
  const confirmation = oldRow.getByRole("group", { name: "确认删除调教版本 v1" });
  await expect(confirmation).toBeVisible();
  await expect(confirmation).toContainText("确认删除旧版本 v1？删除后不可恢复；当前版本 v2 仍保留。");
  await oldRow.getByRole("button", { name: "取消" }).click();
  await expect(confirmation).toHaveCount(0);
  await expect(oldRow).toHaveCount(1);
  expect(existsSync(versionOneFile)).toBe(true);

  await oldRow.getByRole("button", { name: "删除旧版本" }).click();
  await oldRow.getByRole("button", { name: "确认删除" }).click();
  await expect(library.getByRole("status")).toHaveText("已删除旧版本 v1；当前版本仍保留，删除已写入诊断日志。");
  await expect(table.getByRole("row", { name: `调教版本 v1 · ${versionOne.id}` })).toHaveCount(0);
  await expect(table.getByRole("row", { name: `调教版本 v2 · ${versionTwo.id}` })).toHaveCount(1);
  await expect.poll(() => existsSync(versionOneFile)).toBe(false);
  expect(existsSync(versionTwoFile)).toBe(true);
  expect(existsSync(copiedFile)).toBe(true);

  const logPath = join(state.dataRoot, "日志和备份", "logs", "garage-deletions.jsonl");
  await expect.poll(() => existsSync(logPath)).toBe(true);
  const entries = readFileSync(logPath, "utf8")
    .trim()
    .split(/\r?\n/)
    .map((line) => JSON.parse(line) as {
      kind: string;
      game: string;
      trackName: string;
      chainId: string;
      versionId: string;
      versionNumber: number;
    });
  const entry = entries.find((item) => item.versionId === versionOne.id);
  expect(entry).toMatchObject({
    kind: "setup",
    game: "F1_25",
    trackName: "巴林国际赛道",
    chainId: versionOne.setupId,
    versionNumber: 1,
  });
});

test("计划就绪检查逐项列出缺口，真实连接并保存调教/策略后就绪，修改策略输入使就绪失效", async ({ page }) => {
  const labDll = resolve(root, "tools/PitWall.ProtocolLab/bin/Release/net10.0/PitWall.ProtocolLab.dll");
  const dotnet = process.env.DOTNET ?? "dotnet";
  let pumping = true;
  const pump = (async () => {
    while (pumping) {
      spawnSync(dotnet, [labDll, "--host", "127.0.0.1", "--port", String(state.telemetryPort), "--mode", "session", "--uid", "991001"], {
        cwd: root,
        encoding: "utf8",
      });
      await new Promise((resolveDelay) => setTimeout(resolveDelay, 350));
    }
  })();
  try {
    // This readiness flow stays on /plan while race frames arrive, so it explicitly disables
    // the in-page auto-switch preference first. The dedicated race-lifecycle E2E covers both modes.
    await page.goto(`${state.url}/data?section=connection`);
    const readinessAutoSwitch = page.getByRole("checkbox", { name: /自动进入实时视图/ });
    await expect(readinessAutoSwitch).toBeVisible();
    if (await readinessAutoSwitch.isChecked()) {
      await readinessAutoSwitch.uncheck();
      await page.getByRole("button", { name: "保存设置" }).click();
      await expect(page.getByText("设置已保存到主机数据目录。")).toBeVisible();
    }
    await page.goto(`${state.url}/live`);
    await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
    await page.getByRole("button", { name: "开始接收" }).click();
    await expect(page.getByRole("banner").getByLabel("数据连接状态：接收中")).toBeVisible({ timeout: 10_000 });

    // The readiness panel reads both workbenches from the preparation store. In the seven-page
    // shell /setup owns the setup workbench, so mount it once (without saving) before inspecting
    // the initially incomplete readiness state on /plan.
    await page.goto(`${state.url}/setup`);
    await expect(page.getByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
    await expect(page.getByRole("region", { name: "调教生成与版本" })).toBeVisible();

    await page.goto(`${state.url}/plan?view=readiness`);
    await expect(page.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
    await expect(page.getByRole("heading", { level: 2, name: "就绪检查" })).toBeVisible();
    const planTabs = page.getByRole("navigation", { name: "计划分区" });
    await expect(planTabs.getByRole("button", { name: "就绪检查" })).toHaveAttribute("aria-current", "page");
    await expect(planTabs.getByRole("button", { name: "比赛策略" })).not.toHaveAttribute("aria-current", "page");
    await expect(page.getByLabel("备战页面")).toHaveCount(0);
    const readiness = page.getByRole("region", { name: "就绪检查" });
    await expect(readiness).toBeVisible();
    await expect(readiness.getByText(/尚未就绪 · \d+ 项待补齐/)).toBeVisible();
    await expect(readiness.getByText("当前调教尚未保存为版本；请先生成并保存。")).toBeVisible();
    await expect(readiness.getByText("当前策略尚未保存为版本；请先生成并保存。")).toBeVisible();
    await expect(readiness.getByRole("link", { name: "前往调教" })).toHaveAttribute("href", "/setup");
    await expect(readiness.getByRole("link", { name: "前往策略" })).toHaveAttribute("href", "/plan?view=strategy");
    await expect(readiness.getByRole("link", { name: "前往实时" })).toHaveAttribute("href", "/live");
    await expect(readiness.getByRole("link", { name: "配置 AI" })).toHaveAttribute(
      "href",
      "/data?section=ai&view=model",
    );
    await expect(readiness.getByRole("link", { name: "查看语音设置" })).toHaveAttribute(
      "href",
      "/data?section=ai&view=voice",
    );
    await expect(readiness.getByRole("link", { name: "打开连接设置" })).toHaveAttribute(
      "href",
      "/data?section=connection",
    );
    await expect(readiness.getByRole("button", { name: /开始比赛|发送到游戏/ })).toHaveCount(0);

    // From readiness, the jump link opens the separate /setup page.
    await readiness.getByRole("link", { name: "前往调教" }).click();
    await expect(page).toHaveURL(`${state.url}/setup`);
    await expect(page.getByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
    await page.getByRole("button", { name: "生成调教建议" }).click();
    await expect(page.getByRole("table", { name: "调教建议明细与依据" })).toBeVisible();
    await page.getByRole("button", { name: "保存为新版本" }).click();
    await expect(page.getByRole("region", { name: "调教生成与版本" }).getByText(/已保存 .*版本 1/)).toBeVisible();
    // Returning to readiness requires re-entering /plan?view=readiness.
    await page.goto(`${state.url}/plan?view=readiness`);
    await expect(page).toHaveURL(`${state.url}/plan?view=readiness`);
    await expect(readiness.getByText("尚未就绪 · 1 项待补齐")).toBeVisible();
    await expect(readiness.getByText("调教已保存 · 版本 1（巴林国际赛道 · 干地）。")).toBeVisible();

    // Switch to the strategy section with the plan tabs (no legacy select anymore).
    await planTabs.getByRole("button", { name: "比赛策略" }).click();
    await expect(page).toHaveURL(`${state.url}/plan?view=strategy`);
    await expect(planTabs.getByRole("button", { name: "比赛策略" })).toHaveAttribute("aria-current", "page");
    await expect(page.getByRole("region", { name: "比赛策略与主/备选" })).toBeVisible();
    await page.getByRole("button", { name: "生成主/备选策略" }).click();
    await expect(page.getByRole("article", { name: "主方案" })).toBeVisible();
    await page.getByRole("button", { name: "保存为新策略版本" }).click();
    await expect(page.getByRole("region", { name: "比赛策略与主/备选" }).getByText(/已保存 .*版本 1/)).toBeVisible();
    await planTabs.getByRole("button", { name: "就绪检查" }).click();
    await expect(page).toHaveURL(`${state.url}/plan?view=readiness`);
    await expect(readiness.getByText("保存就绪 · 等待游戏进入冲刺赛或正赛")).toBeVisible({ timeout: 10_000 });
    await expect(readiness.getByText("保存就绪", { exact: true })).toBeVisible();
    await expect(readiness.getByRole("button", { name: "保存就绪方案" })).toBeEnabled();
    await expect(readiness.getByRole("button", { name: /开始比赛|发送到游戏/ })).toHaveCount(0);
    await readiness.getByRole("button", { name: "保存就绪方案" }).click();
    await expect(readiness.getByText("就绪方案已保存为修订 1；PitWall 不向游戏发送任何指令。")).toBeVisible({ timeout: 10_000 });
    await expect(readiness.getByText(/已保存就绪方案 · 修订 1/)).toBeVisible();
    const planDirectory = join(state.dataRoot, "备战方案", "F1 25", "巴林国际赛道");
    const planFileV1 = join(planDirectory, "v0001.json");
    expect(existsSync(planFileV1)).toBe(true);
    const planV1 = JSON.parse(readFileSync(planFileV1, "utf8")) as {
      revision: number;
      setupVersionId: string;
      setupVersionNumber: number;
      strategyVersionId: string;
      strategyVersionNumber: number;
      totalLaps: number;
      isWet: boolean;
      samePerformance: string;
      checks: string[];
      nonBlocking: string[];
    };
    expect(planV1).toMatchObject({
      revision: 1,
      setupVersionNumber: 1,
      strategyVersionNumber: 1,
      totalLaps: 20,
      isWet: false,
      samePerformance: "Enabled",
    });
    expect(planV1.setupVersionId).toHaveLength(32);
    expect(planV1.strategyVersionId).toHaveLength(32);
    expect(planV1.checks).toHaveLength(5);
    expect(planV1.checks[0]).toContain("游戏数据已连接");
    expect(planV1.nonBlocking).toHaveLength(3);

    await planTabs.getByRole("button", { name: "比赛策略" }).click();
    await expect(page).toHaveURL(`${state.url}/plan?view=strategy`);
    await page.getByLabel("风险偏好").selectOption("Aggressive");
    await planTabs.getByRole("button", { name: "就绪检查" }).click();
    await expect(page).toHaveURL(`${state.url}/plan?view=readiness`);
    await expect(readiness.getByRole("alert")).toContainText(/就绪已失效：.*当前策略已保存且未过期/);
    await expect(readiness.getByText("尚未就绪 · 1 项待补齐")).toBeVisible();
    await expect(readiness.getByText("已保存版本 1，但当前输入已变化；需重新生成并保存。")).toBeVisible();

    await planTabs.getByRole("button", { name: "比赛策略" }).click();
    await expect(page).toHaveURL(`${state.url}/plan?view=strategy`);
    await page.getByRole("button", { name: "生成主/备选策略" }).click();
    await expect(page.getByRole("article", { name: "主方案" })).toBeVisible();
    await page.getByRole("button", { name: "保存为新策略版本" }).click();
    await expect(page.getByRole("region", { name: "比赛策略与主/备选" }).getByText(/已保存 .*版本 2/)).toBeVisible();
    await planTabs.getByRole("button", { name: "就绪检查" }).click();
    await expect(page).toHaveURL(`${state.url}/plan?view=readiness`);
    await expect(readiness.getByText("保存就绪 · 等待游戏进入冲刺赛或正赛")).toBeVisible({ timeout: 10_000 });
    await expect(readiness.getByRole("alert")).toHaveCount(0);
    await readiness.getByRole("button", { name: "保存就绪方案" }).click();
    await expect(readiness.getByText("就绪方案已保存为修订 2；PitWall 不向游戏发送任何指令。")).toBeVisible({ timeout: 10_000 });
    await expect(readiness.getByText(/已保存就绪方案 · 修订 2/)).toBeVisible();
    const planFileV2 = join(planDirectory, "v0002.json");
    expect(existsSync(planFileV2)).toBe(true);
    const planV2 = JSON.parse(readFileSync(planFileV2, "utf8")) as {
      revision: number;
      strategyVersionNumber: number;
      strategyVersionId: string;
    };
    expect(planV2.revision).toBe(2);
    expect(planV2.strategyVersionNumber).toBe(2);
    expect(planV2.strategyVersionId).not.toBe(planV1.strategyVersionId);
    expect(JSON.parse(readFileSync(planFileV1, "utf8")) as { revision: number }).toMatchObject({ revision: 1 });

    // The repeated session-only frames did not contain a supported alert condition;
    // the offline reminder panel must stay empty instead of fabricating alerts.
    await page.goto(`${state.url}/live`);
    await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
    const reminders = page.getByRole("region", { name: "离线提醒" });
    await expect(reminders.getByRole("heading", { name: "离线提醒（0）" })).toBeVisible();
    await expect(reminders.getByText(/当前没有活跃提醒。提醒只在收到有效游戏数据/)).toBeVisible();

    // The live page's race-plan card consumes the real race-plan API: the ready-plan revisions
    // saved above plus the still-running UDP session frames yield an automatic Waiting version.
    const planPanel = page.getByRole("region", { name: "比赛实时计划" });
    await expect(planPanel).toBeVisible();
    await expect(planPanel.getByRole("heading", { level: 3, name: "等待比赛圈数数据" })).toBeVisible({ timeout: 10_000 });
    await expect(planPanel.getByText("辅助估算，不保证游戏内效果。")).toBeVisible();
    await expect(planPanel.getByText(/依据：就绪方案修订 2 · 基础策略版本 v2 · 引擎 race-plan-v1/)).toBeVisible();
    await expect(planPanel.getByText(/PitWall 只显示本地建议，不向游戏发送任何指令/)).toBeVisible();
    const planHistory = planPanel.getByRole("region", { name: "实时计划历史" });
    await expect(planHistory.getByRole("cell", { name: "当前版本", exact: true })).toBeVisible();
    await expect.poll(() => findJsonFiles(state.dataRoot).filter((path) => path.includes("比赛计划")).length).toBeGreaterThan(0);
    const racePlanFiles = findJsonFiles(state.dataRoot).filter((path) => path.includes("比赛计划"));
    const racePlans = racePlanFiles.map((path) => JSON.parse(readFileSync(path, "utf8")) as {
      versionNumber: number;
      status: string;
      basePreparedPlanRevision: number;
      source: string;
      trigger: string;
      sessionId: string;
    });
    const latestPlan = [...racePlans].sort((left, right) => right.versionNumber - left.versionNumber)[0];
    expect(latestPlan.status).toBe("Waiting");
    expect(latestPlan.basePreparedPlanRevision).toBe(2);
    expect(latestPlan.source).toBe("Auto");
    expect(latestPlan.trigger).toBe("initial");
    expect(latestPlan.sessionId).toBeTruthy();

    await planPanel.getByRole("button", { name: "重新评估" }).click();
    await expect(planPanel.getByText("已重新评估；计划未发生实质变化，未生成新版本。")).toBeVisible({ timeout: 10_000 });
    expect(findJsonFiles(state.dataRoot).filter((path) => path.includes("比赛计划"))).toHaveLength(racePlanFiles.length);
  } finally {
    pumping = false;
    await pump;
  }
});

test("主机在历史页确认删除未完成场次，磁盘目录移除、其他场次保留并写入审计，远端只读", async ({ page, browser }) => {
  type Manifest = {
    id: string;
    status: string;
    trackName: string;
    sessionType: string;
    game: string;
    simulated: boolean;
  };
  const manifests = findManifests(state.dataRoot)
    .filter((path) => path.includes("比赛记录"))
    .map((path) => ({ path, manifest: JSON.parse(readFileSync(path, "utf8")) as Manifest }));
  const stopped = manifests.find((item) => item.manifest.status === "StoppedIncomplete");
  expect(stopped).toBeDefined();
  const others = manifests.filter((item) => item.path !== stopped!.path);
  const detailHeading = `${stopped!.manifest.trackName} · ${stopped!.manifest.sessionType}`;

  const remoteContext = await browser.newContext({ locale: "zh-CN" });
  const remotePage = await remoteContext.newPage();
  try {
    await remotePage.goto(`${state.lanUrl}/data?section=records&view=history`);
    await expect(remotePage.getByRole("heading", { level: 1, name: "历史" })).toBeVisible();
    const remoteList = remotePage.getByRole("region", { name: "场次列表" });
    await remoteList.getByRole("button", { name: new RegExp(stopped!.manifest.trackName) })
      .filter({ hasText: "手动停止 · 未完成" })
      .click();
    const remoteDetail = remotePage.locator('section[aria-labelledby="session-detail-title"]');
    await expect(remoteDetail.getByRole("heading", { name: detailHeading })).toBeVisible();
    await expect(remoteDetail.getByText("仅主机可删除场次记录；当前设备只读。")).toBeVisible();
    await expect(remoteDetail.getByRole("button", { name: "删除本场记录" })).toHaveCount(0);
    await expect(remoteDetail.getByRole("button", { name: "确认删除" })).toHaveCount(0);
  } finally {
    await remoteContext.close();
  }

  await page.goto(`${state.url}/data?section=records&view=history`);
  await expect(page.getByRole("heading", { level: 1, name: "历史" })).toBeVisible();
  const list = page.getByRole("region", { name: "场次列表" });
  await list.getByRole("button", { name: new RegExp(stopped!.manifest.trackName) })
    .filter({ hasText: "手动停止 · 未完成" })
    .click();
  const detail = page.locator('section[aria-labelledby="session-detail-title"]');
  await expect(detail.getByRole("heading", { name: detailHeading })).toBeVisible();
  await detail.getByRole("button", { name: "删除本场记录" }).click();
  const confirmation = detail.getByRole("group", { name: "确认删除场次记录" });
  await expect(confirmation).toContainText("确认删除这场比赛的全部记录？");
  await expect(confirmation).toContainText("不可恢复");
  await expect(confirmation).toContainText("其他场次与设置不受影响");
  await confirmation.getByRole("button", { name: "取消" }).click();
  await expect(confirmation).toHaveCount(0);
  expect(existsSync(stopped!.path)).toBe(true);

  await detail.getByRole("button", { name: "删除本场记录" }).click();
  await detail.getByRole("button", { name: "确认删除" }).click();
  await expect(page.getByText(/已删除比赛记录：/)).toBeVisible();
  const notice = page.getByText(new RegExp(`已删除比赛记录：${stopped!.manifest.trackName}`));
  await expect(notice).toContainText("已提交圈");
  await expect(notice).toContainText(/按剩余场次重建|自动倍率重算失败/);
  await expect.poll(() => existsSync(stopped!.path)).toBe(false);
  for (const other of others) {
    expect(existsSync(other.path)).toBe(true);
  }
  if (others.length === 0) {
    await expect(page.getByRole("heading", { name: "还没有比赛记录" })).toBeVisible();
  }
  await expect(
    list.getByRole("button", { name: new RegExp(stopped!.manifest.trackName) }).filter({ hasText: "手动停止 · 未完成" }),
  ).toHaveCount(0);

  const logPath = join(state.dataRoot, "日志和备份", "logs", "history-deletions.jsonl");
  await expect.poll(() => existsSync(logPath)).toBe(true);
  const entries = readFileSync(logPath, "utf8")
    .trim()
    .split(/\r?\n/)
    .map((line) => JSON.parse(line) as {
      game: string;
      trackName: string;
      sessionId: string;
      status: string;
      simulated: boolean;
      lapsRemoved: number;
    });
  const entry = entries.find((item) => item.sessionId === stopped!.manifest.id);
  expect(entry).toMatchObject({
    game: stopped!.manifest.game,
    trackName: stopped!.manifest.trackName,
    status: "StoppedIncomplete",
    simulated: stopped!.manifest.simulated,
  });
  expect(entry?.lapsRemoved).toBeGreaterThanOrEqual(0);
});

test("比赛开始按设置仅页内进入实时视图、关闭设置只提示，真实结束后显示复盘入口且不强制跳转", async ({ page }) => {
  const labDll = resolve(root, "tools/PitWall.ProtocolLab/bin/Release/net10.0/PitWall.ProtocolLab.dll");
  const dotnet = process.env.DOTNET ?? "dotnet";
  const send = async (...args: string[]) => {
    const result = spawnSync(
      dotnet,
      [labDll, "--host", "127.0.0.1", "--port", String(state.telemetryPort), ...args],
      { cwd: root, encoding: "utf8" },
    );
    expect(result.status, result.stderr).toBe(0);
  };

  // Clean slate: seal any session left active by earlier tests.
  await page.goto(`${state.url}/live`);
  await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
  const stopButton = page.getByRole("button", { name: "停止接收" });
  const startButton = page.getByRole("button", { name: "开始接收" });
  await expect
    .poll(async () => (await stopButton.count()) + (await startButton.count()), { timeout: 10_000 })
    .toBeGreaterThan(0);
  if ((await stopButton.count()) > 0) {
    await stopButton.click();
    const confirm = page.getByRole("alertdialog", { name: "确认停止接收" });
    await expect(confirm).toBeVisible();
    await confirm.getByRole("button", { name: "确认停止并封存场次" }).click();
    await expect(startButton).toBeVisible({ timeout: 10_000 });
  }

  // Scenario A: auto-switch enabled (default) → race start navigates in-page to the live page.
  await page.goto(`${state.url}/data?section=connection`);
  const autoSwitchOn = page.getByRole("checkbox", { name: /自动进入实时视图/ });
  await expect(autoSwitchOn).toBeVisible();
  if (!(await autoSwitchOn.isChecked())) {
    await autoSwitchOn.check();
    await page.getByRole("button", { name: "保存设置" }).click();
    await expect(page.getByText("设置已保存到主机数据目录。")).toBeVisible();
  }
  await page.goto(`${state.url}/live`);
  await page.getByRole("button", { name: "开始接收" }).click();
  await expect(page.getByRole("banner").getByLabel("数据连接状态：监听等待")).toBeVisible();
  await page.goto(`${state.url}/plan?view=readiness`);
  await expect(page.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
  await send("--mode", "session", "--uid", "992001");
  await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible({ timeout: 10_000 });
  expect(page.url()).toBe(`${state.url}/live`);
  const autoNotice = page.getByLabel("自动切换提示");
  await expect(autoNotice).toContainText("比赛开始，已自动切换到实时视图");
  await expect(autoNotice).toContainText("仅页内导航");
  await expect(autoNotice).toContainText("未弹全屏、未抢系统焦点");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(page.getByRole("alertdialog")).toHaveCount(0);

  // Stop the first race session, disable the setting, then start a fresh race session.
  await page.getByRole("button", { name: "停止接收" }).click();
  await page.getByRole("alertdialog", { name: "确认停止接收" }).getByRole("button", { name: "确认停止并封存场次" }).click();
  await expect(page.getByRole("button", { name: "开始接收" })).toBeVisible();
  await page.goto(`${state.url}/data?section=connection`);
  const autoSwitchOff = page.getByRole("checkbox", { name: /自动进入实时视图/ });
  await autoSwitchOff.uncheck();
  await page.getByRole("button", { name: "保存设置" }).click();
  await expect(page.getByText("设置已保存到主机数据目录。")).toBeVisible();

  // Scenario B: auto-switch disabled → page stays put and only an in-page prompt appears.
  await page.goto(`${state.url}/live`);
  await page.getByRole("button", { name: "开始接收" }).click();
  await page.goto(`${state.url}/plan?view=readiness`);
  await expect(page.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
  await send("--mode", "session", "--uid", "993001");
  const startPrompt = page.getByLabel("比赛开始提示");
  await expect(startPrompt).toBeVisible({ timeout: 10_000 });
  await expect(startPrompt).toContainText("比赛已开始（正赛）");
  await expect(startPrompt).toContainText("自动切换实时视图已关闭，当前停留在原页面");
  await expect(page.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
  expect(page.url()).toBe(`${state.url}/plan?view=readiness`);
  await startPrompt.getByRole("link", { name: "进入实时视图" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
  expect(page.url()).toBe(`${state.url}/live`);
  await expect(page.getByLabel("比赛开始提示")).toHaveCount(0);

  // Scenario C: the game's real SEND event ends the race → non-blocking review banner, no navigation.
  await send("--mode", "complete", "--uid", "993001");
  const endBanner = page.getByLabel("比赛结束提示");
  await expect(endBanner).toBeVisible({ timeout: 10_000 });
  await expect(endBanner).toContainText("比赛结束 · 查看复盘");
  await expect(endBanner).toContainText("实时画面保留，不会强制跳转");
  await expect(endBanner.getByRole("link", { name: "查看复盘" })).toHaveAttribute(
    "href",
    "/data?section=records&view=history",
  );
  await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
  expect(page.url()).toBe(`${state.url}/live`);
  await endBanner.getByRole("button", { name: "关闭提示" }).click();
  await expect(page.getByLabel("比赛结束提示")).toHaveCount(0);

  // Restore the original auto-switch preference for the environment.
  await page.goto(`${state.url}/data?section=connection`);
  await page.getByRole("checkbox", { name: /自动进入实时视图/ }).check();
  await page.getByRole("button", { name: "保存设置" }).click();
  await expect(page.getByText("设置已保存到主机数据目录。")).toBeVisible();
});

test("调教可带入当前值、目标与症状生成分析，保存后可记录并删除实际测试", async ({ page }) => {
  await page.goto(`${state.url}/setup`);
  await expect(page.getByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
  const setup = page.getByRole("region", { name: "调教生成与版本" });
  await expect(setup).toBeVisible();
  await setup.getByLabel("赛道").selectOption({ label: "未收录测试赛道" });
  await setup.getByLabel("调教目标").selectOption({ label: "保胎" });
  await setup.getByRole("checkbox", { name: "低速推头", exact: true }).check();
  await setup.getByRole("checkbox", { name: "轮胎过热", exact: true }).check();
  await setSetupCurrentValues(page);

  await setup.getByRole("button", { name: "生成调教建议" }).click();
  const analysis = await setup.getByRole("region", { name: "模型评估与症状诊断" });
  await expect(analysis).toBeVisible();
  await expect(analysis.getByRole("table", { name: "模型工程指标（0–100 指数，非圈速）" })).toBeVisible();
  await expect(analysis.getByRole("heading", { level: 5, name: "低速推头" })).toBeVisible();
  await expect(analysis.getByRole("heading", { level: 5, name: "轮胎过热" })).toBeVisible();
  await expect(analysis.getByText(/不是圈速或游戏物理预测/)).toBeVisible();
  await expect(setup.getByRole("table", { name: "调教建议明细与依据" }).getByRole("row", { name: /^右前胎压/ })).toContainText("未覆盖");
  await expect(setup.getByRole("table", { name: "调教建议明细与依据" }).getByRole("row", { name: /^右前胎压/ })).toBeVisible();

  await setup.getByRole("button", { name: "保存为新版本" }).click();
  await expect(setup.getByText(/已保存 .*版本 1/)).toBeVisible();
  const records = setup.getByRole("region", { name: "实际测试记录" });
  await setup.getByLabel("测试天气").selectOption({ label: "雨地" });
  await setup.getByLabel("圈速（秒）").fill("91.245");
  await setup.getByLabel("备注（可留空）").fill("E2E 湿地练习");
  await setup.getByRole("button", { name: "保存测试记录" }).click();
  await expect(records.getByText(/已记录测试/)).toBeVisible();
  const table = records.getByRole("table", { name: "调教测试记录（显示当时固化的调教版本快照）" });
  await expect(table).toBeVisible();
  await expect(table.getByText("1:31.245")).toBeVisible();
  await expect(table.getByText(/E2E 湿地练习/)).toBeVisible();

  await table.getByRole("button", { name: /删除 .* 的测试记录/ }).click();
  await table.getByRole("button", { name: "确认删除记录" }).click();
  await expect(records.getByText(/测试记录已删除/)).toBeVisible();
  await expect(table.getByText("1:31.245")).toHaveCount(0);
});

function findManifests(directory: string): string[] {
  const results: string[] = [];
  const visit = (current: string) => {
    if (!existsSync(current)) return;
    for (const entry of readdirSync(current, { withFileTypes: true })) {
      const path = join(current, entry.name);
      if (entry.isDirectory()) visit(path);
      else if (entry.name === "manifest.json") results.push(path);
    }
  };
  visit(directory);
  return results;
}

function findFiles(directory: string, fileName: string): string[] {
  const results: string[] = [];
  const visit = (current: string) => {
    if (!existsSync(current)) return;
    for (const entry of readdirSync(current, { withFileTypes: true })) {
      const path = join(current, entry.name);
      if (entry.isDirectory()) visit(path);
      else if (entry.name === fileName) results.push(path);
    }
  };
  visit(directory);
  return results;
}

function findJsonFiles(directory: string): string[] {
  const results: string[] = [];
  const visit = (current: string) => {
    if (!existsSync(current)) return;
    for (const entry of readdirSync(current, { withFileTypes: true })) {
      const path = join(current, entry.name);
      if (entry.isDirectory()) visit(path);
      else if (entry.name.endsWith(".json")) results.push(path);
    }
  };
  visit(directory);
  return results;
}
