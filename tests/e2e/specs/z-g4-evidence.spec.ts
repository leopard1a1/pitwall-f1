import { expect, test, type Page } from "@playwright/test";
import { mkdirSync } from "node:fs";
import { resolve } from "node:path";
import { readState, root } from "../state";

const state = readState();

async function switchGame(page: Page, game: "F1_25" | "F1_24" | "F1_23") {
  // Earlier serial tests may leave the receiver active. Settings cannot switch games while
  // receiving, so stop and seal the receiver first just as a user would.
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
    if (confirmed) {
      await confirmButton.click();
    }
    await expect(start).toBeVisible({ timeout: 10_000 });
  }
  await page.goto(`${state.url}/data?section=connection`);
  // Switch the global default game through the same host-settings API the UI uses. This evidence
  // test is about the setup page following the current game; the settings form itself is covered
  // by the s1-shell/support-status suites.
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

test("G4 调校取证：21 项滑条、三游戏统一目录与雷达/保存按钮不遮挡", async ({ page }) => {
  test.slow();
  const output = resolve(root, ".playwright", "g4-screenshots");
  mkdirSync(output, { recursive: true });
  await page.setViewportSize({ width: 1440, height: 900 });

  try {
    await page.goto(`${state.url}/setup`);
    const firstRun = page.getByRole("dialog", { name: "使用前须知" });
    if (await firstRun.isVisible().catch(() => false)) {
      await firstRun.getByRole("button", { name: "我已阅读并了解" }).click();
    }
    await expect(page.getByRole("heading", { name: "调教生成与版本" })).toBeVisible();
    await expect(page.getByRole("slider")).toHaveCount(21);
    await expect(page.getByText("档位未核对 · 临时步进")).toBeVisible();
    await expect(page.getByRole("slider", { name: "载油量 当前值", exact: true })).toHaveAttribute("aria-valuetext", "未设置");
    await expect(page.getByRole("slider", { name: "右前胎压 当前值", exact: true })).toHaveAttribute("aria-valuetext", "未设置");
    await page.waitForTimeout(450);
    await page.screenshot({ path: resolve(output, "01-setup-unset-sliders.png"), fullPage: false });

    // 不提供当前值也可以生成；从真实后端返回 7 项工程指标，雷达才会绘制。
    await page.getByRole("button", { name: "生成调教建议" }).click();
    await expect(page.getByRole("table", { name: "调教建议明细与依据" })).toBeVisible();
    const radar = page.locator(".radar-wrap svg");
    await expect(radar).toBeVisible();
    await expect(page.getByRole("img", { name: "推荐调教模型指标雷达图" })).toBeVisible();
    await page.waitForTimeout(450);
    const radarBox = await radar.boundingBox();
    const saveBox = await page.getByRole("button", { name: "保存为新版本" }).boundingBox();
    expect(radarBox).not.toBeNull();
    expect(saveBox).not.toBeNull();
    expect(Math.abs(radarBox!.width - radarBox!.height)).toBeLessThanOrEqual(1);
    expect(radarBox!.y + radarBox!.height).toBeLessThanOrEqual(saveBox!.y + 0.5);
    await page.getByRole("heading", { level: 1, name: "调教工作台" }).scrollIntoViewIfNeeded();
    await page.waitForTimeout(250);
    await page.screenshot({ path: resolve(output, "02-radar-and-save.png"), fullPage: false });
    await page.getByRole("button", { name: "保存为新版本" }).scrollIntoViewIfNeeded();
    await page.waitForTimeout(250);
    await page.screenshot({ path: resolve(output, "03-radar-and-save-button.png"), fullPage: false });

    // F1 24、F1 23 通过全局当前游戏切换后仍使用同一套 21 项目录，滑条数量与名称一致。
    for (const [game, label] of [["F1_24", "F1 24"], ["F1_23", "F1 23"]] as const) {
      await switchGame(page, game);
      await page.goto(`${state.url}/setup`);
      await expect(page.getByText(`F1 系列 · 21 项 · ${label}`)).toBeVisible();
      await expect(page.getByRole("slider")).toHaveCount(21);
      await expect(page.getByRole("slider", { name: "前翼气动设置 当前值", exact: true })).toHaveAttribute("aria-valuetext", "未设置");
      await expect(page.getByText("档位未核对 · 临时步进")).toBeVisible();
      await page.waitForTimeout(300);
      await page.screenshot({ path: resolve(output, `04-setup-${game}.png`), fullPage: false });
    }
  } finally {
    await switchGame(page, "F1_25");
  }
});
