import { expect, test } from "@playwright/test";
import { mkdirSync } from "node:fs";
import { resolve } from "node:path";
import { readState, root } from "../state";

const state = readState();

test("G1 七页、手机与 200% 等效视口截图证据", async ({ page }) => {
  test.slow();
  const output = resolve(root, ".playwright", "g1-screenshots");
  mkdirSync(output, { recursive: true });

  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(state.url);
  const firstRun = page.getByRole("dialog", { name: "使用前须知" });
  if (await firstRun.isVisible().catch(() => false)) {
    await firstRun.getByRole("button", { name: "我已阅读并了解" }).click();
  }
  await expect(page.getByRole("heading", { level: 1, name: "总览" })).toBeVisible();

  const pages = [
    { file: "01-overview", path: "/", heading: "总览" },
    { file: "02-setup", path: "/setup", heading: "调教工作台" },
    { file: "03-tracks", path: "/tracks", heading: "赛道情报" },
    { file: "04-plan", path: "/plan", heading: "比赛计划" },
    { file: "05-live", path: "/live", heading: "实时工程师" },
    { file: "06-data", path: "/data", heading: "数据与设置" },
    { file: "07-help", path: "/help", heading: "声明与帮助" },
  ];

  for (const item of pages) {
    await page.goto(`${state.url}${item.path}`);
    await expect(page.getByRole("heading", { level: 1, name: item.heading })).toBeVisible();
    await page.waitForTimeout(550);
    await page.screenshot({
      path: resolve(output, `desktop-${item.file}.png`),
      fullPage: false,
    });
  }

  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto(state.url);
  await expect(page.getByRole("heading", { level: 1, name: "总览" })).toBeVisible();
  await page.waitForTimeout(550);
  await page.screenshot({ path: resolve(output, "mobile-overview.png"), fullPage: false });
  await page.getByRole("button", { name: "打开 AI 工程师" }).click();
  await expect(page.getByRole("complementary", { name: "工程师面板" })).toBeVisible();
  await page.waitForTimeout(250);
  await page.screenshot({ path: resolve(output, "mobile-chat-open.png"), fullPage: false });
  await page.getByRole("button", { name: "关闭工程师面板" }).click();

  await page.setViewportSize({ width: 720, height: 450 });
  await page.goto(state.url);
  await expect(page.getByRole("heading", { level: 1, name: "总览" })).toBeVisible();
  await page.waitForTimeout(550);
  await page.screenshot({ path: resolve(output, "zoom200-overview.png"), fullPage: false });
});
