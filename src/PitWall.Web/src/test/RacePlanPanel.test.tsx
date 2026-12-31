import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { RacePlanVersionDto } from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

function planVersion(overrides: Partial<RacePlanVersionDto> = {}): RacePlanVersionDto {
  return {
    id: "plan-v2",
    versionNumber: 2,
    parentVersionId: "plan-v1",
    sessionId: "session-1",
    game: "F1_25",
    trackName: "巴林国际赛道",
    basePreparedPlanId: "prepared-1",
    basePreparedPlanRevision: 2,
    baseStrategyVersionId: "strategy-v2",
    baseStrategyId: "strategy-1",
    baseStrategyVersionNumber: 2,
    status: "OnPlan",
    headline: "按计划继续",
    action: "按计划继续，目标进站圈：第 10 圈（本段 中性胎，第 1–10 圈；计划窗口第 9–11 圈）。",
    reason: "策略版本 v2 主方案本段 中性胎 计划第 1–10 圈；当前第 3 圈，实际轮胎年龄 3 圈（本段计划年龄约 3 圈）。",
    plannedPitLap: 10,
    windowStart: 9,
    windowEnd: 11,
    tyreCompound: "中性胎",
    currentLap: 3,
    totalLaps: 20,
    expectedTyreAge: 3,
    actualTyreCompound: 17,
    tyreAgeLaps: 3,
    fuelKg: 20.4,
    weather: 1,
    safetyCarStatus: 0,
    advisories: [],
    blockedChanges: [],
    lockedFields: [],
    trigger: "initial",
    source: "Auto",
    createdAt: "2026-12-29T12:00:00Z",
    disclaimer: "辅助估算，不保证游戏内效果。",
    ...overrides,
  };
}

describe("实时页比赛实时计划", () => {
  it("展示当前计划、依据与读数，并可重新评估、锁定/解除锁定与恢复旧版", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const current = planVersion({
      advisories: ["安全车出动：进站损失通常较低，请评估进站窗口（PitWall 不发出指令）。"],
    });
    const waiting = planVersion({
      id: "plan-v1",
      versionNumber: 1,
      parentVersionId: null,
      status: "Waiting",
      headline: "等待比赛圈数数据",
      action: "等待游戏进入冲刺赛或正赛并提交圈数；在收到圈数前不虚构实时建议。",
      reason: "已连接就绪方案的策略版本 v2；尚未收到当前圈数读数。",
      plannedPitLap: null,
      windowStart: null,
      windowEnd: null,
      currentLap: 0,
      expectedTyreAge: null,
      basePreparedPlanRevision: 1,
      baseStrategyVersionId: "strategy-v1",
      baseStrategyVersionNumber: 1,
    });
    api.racePlan = {
      sessionId: "session-1",
      ready: true,
      notReadyReason: null,
      current,
      history: [current, waiting],
      supportedLocks: ["pitWindow"],
      lastEvaluatedAt: current.createdAt,
      createdNewVersion: false,
      notes: [
        "基于旧/过期条件：就绪方案引用的策略版本 v2 已不是车库最新版本（最新 v3）；当前计划仍基于该版本显示，未自动重算或覆盖。",
      ],
    };
    const { user } = renderApp("/live");
    const panel = await screen.findByRole("region", { name: "比赛实时计划" });

    const planHeading = await within(panel).findByRole("heading", { level: 3, name: "按计划继续" });
    expect(planHeading).toBeVisible();
    expect(within(panel).getByLabelText("当前计划版本 v2")).toHaveTextContent("v2");
    expect(planHeading.parentElement).toHaveTextContent(
      "按计划继续，目标进站圈：第 10 圈（本段 中性胎，第 1–10 圈；计划窗口第 9–11 圈）。",
    );
    expect(within(panel).getByText("3 / 20")).toBeVisible();
    expect(within(panel).getByText("第 9–11 圈")).toBeVisible();
    expect(within(panel).getAllByText("中性胎").length).toBeGreaterThan(0);
    expect(within(panel).getAllByText(/C4.*年龄 3 圈/).length).toBeGreaterThan(0);
    expect(within(panel).getByText("20.4 kg")).toBeVisible();
    expect(within(panel).getByText(/少云 · 无安全车/)).toBeVisible();
    expect(within(panel).getByText(/实际轮胎年龄 3 圈/)).toBeVisible();
    expect(within(panel).getByText(/依据：就绪方案修订 2 · 基础策略版本 v2 · 引擎 race-plan-v1/)).toBeVisible();
    expect(within(panel).getByText(/基于旧\/过期条件：就绪方案引用的策略版本 v2 已不是车库最新版本/)).toBeVisible();
    expect(within(panel).getByRole("list", { name: "实时建议" })).toHaveTextContent(
      /安全车出动：进站损失通常较低/,
    );
    expect(within(panel).getByText("辅助估算，不保证游戏内效果。")).toBeVisible();

    const history = within(panel).getByRole("region", { name: "实时计划历史" });
    expect(within(history).getByRole("row", { name: "计划版本 v1 · plan-v1" })).toBeVisible();
    expect(within(history).getByRole("row", { name: "计划版本 v2 · plan-v2" })).toHaveTextContent("当前版本");
    expect(within(history).getByRole("button", { name: "恢复为当前版本" })).toBeVisible();

    await user.click(within(panel).getByText("与上一版本 v1 的差异（当前 v2）"));
    const diff = within(panel).getByRole("list", { name: "版本差异" });
    expect(diff).toBeVisible();
    expect(within(diff).getByText("状态：等待圈数数据 → 按计划继续")).toBeVisible();
    expect(within(diff).getByText("标题：等待比赛圈数数据 → 按计划继续")).toBeVisible();
    expect(
      within(diff).getByText(
        "动作：等待游戏进入冲刺赛或正赛并提交圈数；在收到圈数前不虚构实时建议。 → 按计划继续，目标进站圈：第 10 圈（本段 中性胎，第 1–10 圈；计划窗口第 9–11 圈）。",
      ),
    ).toBeVisible();
    expect(within(diff).getByText("计划进站圈：— → 第 10 圈")).toBeVisible();
    expect(within(diff).getByText("计划窗口：— → 第 9–11 圈")).toBeVisible();
    expect(
      within(diff).getByText("基础版本：就绪方案修订 1 · 策略版本 v1 → 就绪方案修订 2 · 策略版本 v2"),
    ).toBeVisible();
    expect(within(diff).getByText(/新增建议：安全车出动：进站损失通常较低/)).toBeVisible();
    expect(within(diff).queryByText(/锁定字段/)).not.toBeInTheDocument();
    expect(within(panel).getByText(/仅比较当前版本与其父版本/)).toBeVisible();

    await user.click(within(panel).getByRole("button", { name: "重新评估" }));
    expect(await within(panel).findByText("计划已更新为 v3（手动重新评估）。")).toBeVisible();
    expect(await within(panel).findByRole("heading", { level: 3, name: "重新评估后的计划" })).toBeVisible();
    const evaluateRequest = api.requests.find((request) => request.path === "/api/v1/race-plan/evaluate");
    expect(evaluateRequest?.method).toBe("POST");
    expect(evaluateRequest?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(evaluateRequest?.body).toEqual({});

    await user.click(within(panel).getByRole("button", { name: "锁定进站窗口" }));
    expect(await within(panel).findByText(/进站窗口已锁定；自动重评不会改动锁定字段/)).toBeVisible();
    const lockRequest = api.requests.find((request) => request.path === "/api/v1/race-plan/locks");
    expect(lockRequest?.body).toEqual({ lockedFields: ["pitWindow"] });
    expect(lockRequest?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(within(panel).getByRole("button", { name: "解除锁定" })).toBeVisible();
    expect(within(panel).queryByRole("button", { name: "锁定进站窗口" })).not.toBeInTheDocument();

    await user.click(within(panel).getByRole("button", { name: "解除锁定" }));
    expect(await within(panel).findByText("进站窗口已解除锁定。")).toBeVisible();
    expect(
      api.requests.filter((request) => request.path === "/api/v1/race-plan/locks"),
    ).toHaveLength(2);

    const oldRow = within(history).getByRole("row", { name: "计划版本 v1 · plan-v1" });
    await user.click(within(oldRow).getByRole("button", { name: "恢复为当前版本" }));
    expect(await within(panel).findByText(/已恢复旧版 v1 为当前版本 v6；中间历史保留。/)).toBeVisible();
    expect(await within(panel).findByRole("heading", { level: 3, name: "等待比赛圈数数据" })).toBeVisible();
    const restoreRequest = api.requests.find((request) => request.path === "/api/v1/race-plan/restore");
    expect(restoreRequest?.body).toEqual({ versionId: "plan-v1" });
    expect(restoreRequest?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(api.racePlan.current?.source).toBe("Restore");
    expect(api.racePlan.current?.lockedFields).toEqual([]);
  });

  it("未就绪时显示原因与计划就绪检查入口", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    renderApp("/live");
    const panel = await screen.findByRole("region", { name: "比赛实时计划" });
    expect(await within(panel).findByText("实时计划尚未就绪")).toBeVisible();
    expect(within(panel).getByText("尚未开始接收游戏数据；实时计划等待有效数据。")).toBeVisible();
    expect(within(panel).getByRole("link", { name: "前往计划页检查并保存就绪方案" })).toHaveAttribute(
      "href",
      "/plan?view=readiness",
    );
    expect(within(panel).queryByRole("button", { name: "重新评估" })).not.toBeInTheDocument();
    expect(within(panel).queryByRole("heading", { level: 3 })).not.toBeInTheDocument();
  });

  it("锁定冲突的恢复被拒绝并保留当前计划与原锁定", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const lockedCurrent = planVersion({
      id: "plan-v4",
      versionNumber: 4,
      status: "PitDue",
      headline: "轮胎年龄超出计划：建议提前进站",
      action: "实际轮胎年龄 10 圈，本段计划年龄约 5 圈（超出 5 圈）；建议在第 5–6 圈评估进站。",
      currentLap: 5,
      tyreAgeLaps: 10,
      windowStart: 5,
      windowEnd: 6,
      lockedFields: ["pitWindow"],
      trigger: "lock",
      source: "Manual",
    });
    const unlockedOld = planVersion({
      id: "plan-v2",
      versionNumber: 2,
      parentVersionId: "plan-v1",
      trigger: "manual",
    });
    api.racePlan = {
      sessionId: "session-1",
      ready: true,
      notReadyReason: null,
      current: lockedCurrent,
      history: [lockedCurrent, unlockedOld],
      supportedLocks: ["pitWindow"],
      lastEvaluatedAt: lockedCurrent.createdAt,
      createdNewVersion: false,
      notes: [],
    };
    const { user } = renderApp("/live");
    const panel = await screen.findByRole("region", { name: "比赛实时计划" });
    expect(
      await within(panel).findByRole("heading", { level: 3, name: "轮胎年龄超出计划：建议提前进站" }),
    ).toBeVisible();
    expect(within(panel).getByRole("button", { name: "解除锁定" })).toBeVisible();
    const history = within(panel).getByRole("region", { name: "实时计划历史" });
    const oldRow = within(history).getByRole("row", { name: "计划版本 v2 · plan-v2" });
    await user.click(within(oldRow).getByRole("button", { name: "恢复为当前版本" }));
    const alert = await within(panel).findByRole("alert");
    expect(alert).toHaveTextContent("恢复旧版会改变已锁定的进站窗口；锁未被破坏，恢复未执行。");
    expect(alert).toHaveTextContent("请先明确解除进站窗口锁定，再恢复旧版。");
    expect(api.racePlan.current?.id).toBe("plan-v4");
    expect(api.racePlan.current?.lockedFields).toEqual(["pitWindow"]);
    expect(
      within(panel).getByRole("heading", { level: 3, name: "轮胎年龄超出计划：建议提前进站" }),
    ).toBeVisible();
  });

  it("可任选历史中的两个非相邻版本做只读结构化对比", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const older = planVersion({
      id: "plan-v1",
      versionNumber: 1,
      parentVersionId: null,
      status: "Waiting",
      headline: "等待比赛圈数数据",
      action: "等待游戏进入冲刺赛或正赛并提交圈数；在收到圈数前不虚构实时建议。",
      plannedPitLap: null,
      windowStart: null,
      windowEnd: null,
      currentLap: 0,
      expectedTyreAge: null,
      trigger: "initial",
    });
    const middle = planVersion({
      id: "plan-v2",
      versionNumber: 2,
      parentVersionId: "plan-v1",
      trigger: "lap-complete",
    });
    const current = planVersion({
      id: "plan-v3",
      versionNumber: 3,
      parentVersionId: "plan-v2",
      status: "PitDue",
      headline: "轮胎年龄超出计划：建议提前进站",
      plannedPitLap: 10,
      windowStart: 5,
      windowEnd: 6,
      trigger: "tyre-age",
    });
    api.racePlan = {
      sessionId: "session-1",
      ready: true,
      notReadyReason: null,
      current,
      history: [middle, older, current],
      supportedLocks: ["pitWindow"],
      lastEvaluatedAt: current.createdAt,
      createdNewVersion: false,
      notes: [],
    };
    const { user } = renderApp("/live");
    const panel = await screen.findByRole("region", { name: "比赛实时计划" });
    await within(panel).findByRole("heading", { level: 3, name: "轮胎年龄超出计划：建议提前进站" });

    await user.click(within(panel).getByText("任选两版本对比"));
    const base = within(panel).getByLabelText("对比基准版本");
    const target = within(panel).getByLabelText("对比目标版本");
    expect(base).toHaveValue("plan-v2");
    expect(target).toHaveValue("plan-v3");
    await user.selectOptions(base, "plan-v1");

    const diff = within(panel).getByRole("list", { name: "任选版本差异" });
    expect(within(diff).getByText("状态：等待圈数数据 → 需要决策")).toBeVisible();
    expect(within(diff).getByText("计划进站圈：— → 第 10 圈")).toBeVisible();
    expect(within(diff).getByText("计划窗口：— → 第 5–6 圈")).toBeVisible();
    expect(within(panel).getByText(/任选历史中的两个版本比较；差异只读，不改变当前计划（当前 v3）/)).toBeVisible();
    expect(api.racePlan.current?.id).toBe("plan-v3");
  });
});
