import { expect, test, type Page } from "@playwright/test";
import { mkdirSync } from "node:fs";
import { resolve } from "node:path";
import { readState, root } from "../state";

const state = readState();

async function switchGame(page: Page, game: "F1_25" | "F1_24" | "F1_23") {
  await page.goto(`${state.url}/live`);
  await expect(page.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
  const stop = page.getByRole("button", { name: "停止接收" });
  const start = page.getByRole("button", { name: "开始接收" });
  await expect.poll(
    async () => (await stop.isVisible().catch(() => false)) || (await start.isVisible().catch(() => false)),
    { timeout: 10_000 },
  ).toBe(true);
  if (await stop.isVisible()) {
    await stop.click();
    const confirmButton = page.getByRole("alertdialog", { name: "确认停止接收" })
      .getByRole("button", { name: "确认停止并封存场次" });
    const confirmed = await confirmButton
      .waitFor({ state: "visible", timeout: 2_000 })
      .then(() => true)
      .catch(() => false);
    if (confirmed) await confirmButton.click();
    await expect(start).toBeVisible({ timeout: 10_000 });
  }

  await page.goto(`${state.url}/data?section=connection`);
  const saved = await page.evaluate(async (nextGame) => {
    const bootstrap = await fetch("/api/v1/bootstrap", { credentials: "same-origin" }).then((response) => response.json());
    const settings = await fetch("/api/v1/host/settings", { credentials: "same-origin" }).then((response) => response.json());
    const response = await fetch("/api/v1/host/settings", {
      method: "PUT",
      credentials: "same-origin",
      headers: {
        "Content-Type": "application/json",
        "X-PitWall-CSRF": bootstrap.csrfToken,
        Origin: location.origin,
      },
      body: JSON.stringify({ ...settings, defaultGame: nextGame, revision: settings.revision }),
    });
    const body = await response.json();
    return { ok: response.ok, status: response.status, body };
  }, game);
  expect(saved.ok, JSON.stringify(saved)).toBe(true);
  expect(saved.body.defaultGame).toBe(game);
}

test("G3 赛道取证：26 条目录、搜索、共享选择、事实/模型/缺失、基准禁用与游戏隔离", async ({ page }) => {
  test.slow();
  const output = resolve(root, ".playwright", "g3-screenshots");
  mkdirSync(output, { recursive: true });
  await page.setViewportSize({ width: 1440, height: 900 });

  try {
    await page.goto(state.url);
    const firstRun = page.getByRole("dialog", { name: "使用前须知" });
    if (await firstRun.isVisible().catch(() => false)) {
      await firstRun.getByRole("button", { name: "我已阅读并了解" }).click();
      await expect(firstRun).toBeHidden({ timeout: 10_000 });
    }
    await switchGame(page, "F1_23");
    await page.goto(`${state.url}/tracks`);
    await expect(page.getByText("F1 23 · 26 条")).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText("26 条可选")).toBeVisible();
    const select = page.locator("#tracks-page-track");
    await expect(select).toHaveValue("巴林国际赛道");
    await expect(select.locator("option:not([disabled])")).toHaveCount(26);
    await expect(page.getByText("模型值 · 非官方")).toBeVisible();
    await expect(page.getByText("长度 5412 m")).toBeVisible();
    await expect(page.getByText("弯道 15 个")).toBeVisible();
    await expect(page.getByText("标准圈数 57 圈")).toBeVisible();
    await expect(page.getByText("来源：公开资料 · 未做游戏内逐项核对")).toBeVisible();
    await expect(page.getByText("未提供").first()).toBeVisible();
    await expect(page.getByRole("button", { name: "载入干地基准" })).toBeDisabled();
    await expect(page.getByRole("button", { name: "载入湿地基准" })).toBeDisabled();
    await expect(page.getByText(/暂无经核对的干地基准/).first()).toBeVisible();
    await expect(page.getByText(/当前可用：干地 0 条 · 湿地 0 条/)).toBeVisible();
    await page.waitForTimeout(300);
    await page.screenshot({ path: resolve(output, "01-track-directory.png"), fullPage: false });
    await page.getByRole("heading", { name: "赛道需求与特性" }).scrollIntoViewIfNeeded();
    await page.waitForTimeout(250);
    await page.screenshot({ path: resolve(output, "02-track-facts-and-characteristics.png"), fullPage: false });
    await page.getByRole("table", { name: "F1 23 的 26 条主赛道" }).scrollIntoViewIfNeeded();
    await page.waitForTimeout(250);
    await page.screenshot({ path: resolve(output, "03-f1-23-26-tracks.png"), fullPage: false });

    const search = page.getByLabel("搜索赛道");
    await search.fill("Shanghai");
    await select.selectOption("上海国际赛车场");
    await expect(page.locator(".track-title-card").getByText("附加", { exact: true })).toBeVisible();
    await expect(page.getByLabel("当前比赛上下文")).toContainText("上海国际赛车场");
    for (const query of ["Silverstone", "英国大奖赛", "银石"]) {
      await search.fill(query);
      await expect(select.locator("option:not([disabled])")).toHaveCount(1);
      await expect(select.locator("option:not([disabled])")).toHaveText("银石赛道");
    }
    await select.selectOption("银石赛道");
    await expect(page.getByLabel("当前比赛上下文")).toContainText("银石赛道");

    const mainNav = page.getByRole("navigation", { name: "主导航" });
    await mainNav.getByRole("link", { name: "调教", exact: true }).click();
    await expect(page.getByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
    await expect(page.locator("#setup-track")).toHaveValue("银石赛道");
    await expect(page.locator("#setup-track option:not([disabled])")).toHaveCount(26);
    await expect(page.getByText("当前赛道：银石赛道")).toBeVisible();
    await page.waitForTimeout(250);
    await page.screenshot({ path: resolve(output, "04-setup-shared-track.png"), fullPage: false });

    await mainNav.getByRole("link", { name: "计划", exact: true }).click();
    await expect(page.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
    await expect(page.locator("#strategy-track")).toHaveValue("银石赛道");

    await page.goto(`${state.url}/data?section=records&view=garage`);
    await expect(page.getByRole("heading", { level: 1, name: "车库" })).toBeVisible();
    await expect(page.locator("#library-track")).toHaveValue("银石赛道");
    await expect(page.locator("#strategy-library-track")).toHaveValue("银石赛道");

    // 切回 F1 25：新目录没有“银石赛道”，旧选择必须清空并保留 6 条既有名称。
    await switchGame(page, "F1_25");
    await page.goto(`${state.url}/tracks`);
    await expect(page.getByText("F1 25 · 实时遥测").first()).toBeVisible({ timeout: 10_000 });
    const legacySelect = page.locator("#tracks-page-track");
    await expect(legacySelect).toHaveValue("", { timeout: 10_000 });
    await expect(legacySelect.locator("option:not([disabled])")).toHaveCount(6);
    await expect(legacySelect.locator("option", { hasText: "吉达滨海赛道" })).toHaveCount(0);
    await expect(legacySelect.locator("option:not([disabled])")).toHaveText([
      "巴林国际赛道",
      "上海国际赛车场",
      "银石",
      "蒙扎",
      "新加坡滨海湾",
      "未收录测试赛道",
    ]);
    const dismissEnd = page.getByRole("button", { name: "关闭提示" });
    if (await dismissEnd.isVisible().catch(() => false)) await dismissEnd.click();
    await page.waitForTimeout(250);
    await page.screenshot({ path: resolve(output, "05-f1-25-legacy-list.png"), fullPage: false });
  } finally {
    await switchGame(page, "F1_25");
  }
});
