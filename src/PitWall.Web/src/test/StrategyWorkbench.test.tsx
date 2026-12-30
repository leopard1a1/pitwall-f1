import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

describe("S4 策略工作台", () => {
  it("生成主备选与无可靠倍率提示，输入变化标脏并保存版本", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/prepare?view=strategy");

    expect(await screen.findByRole("heading", { name: "比赛策略与主/备选" })).toBeVisible();
    await user.click(screen.getByRole("button", { name: "生成主/备选策略" }));
    expect(await screen.findByRole("article", { name: "主方案" })).toBeVisible();
    expect(screen.getByRole("article", { name: "备选方案" })).toBeVisible();
    expect(screen.getByText("倍率：暂无可靠数据")).toBeVisible();
    expect(screen.getAllByText(/需要至少 3 个可比 stint/).length).toBeGreaterThan(0);
    expect(screen.getByText("辅助估算，不保证游戏内效果。")).toBeVisible();
    expect(screen.getByText(/PitWall 只调整自己的建议/)).toBeVisible();
    expect(within(screen.getByRole("article", { name: "主方案" })).getByText(/干地正赛以至少一次停站/)).toBeVisible();

    await user.selectOptions(screen.getByLabelText("风险偏好"), "Aggressive");
    expect(screen.getByText(/这份策略预览已过期/)).toBeVisible();
    expect(screen.getByRole("button", { name: "保存为新策略版本" })).toBeDisabled();
    await user.click(screen.getByRole("button", { name: "生成主/备选策略" }));
    const saveButton = await screen.findByRole("button", { name: "保存为新策略版本" });
    await waitFor(() => expect(saveButton).toBeEnabled());
    await user.click(saveButton);
    expect(await screen.findByText(/已保存 strategy…/)).toBeVisible();
    expect(api.strategies).toHaveLength(1);
    expect(api.requests.some((request) => request.path === "/api/v1/strategies" && request.method === "POST")).toBe(true);
  });

  it("冲刺赛显示不强制进站，部分手动倍率阻止生成，完整倍率变为可靠来源", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/prepare?view=strategy");
    await screen.findByRole("heading", { name: "比赛策略与主/备选" });

    await user.selectOptions(screen.getByLabelText("赛制"), "Sprint");
    await user.selectOptions(screen.getByLabelText("赛程"), "FiveLaps");
    expect(screen.getByLabelText("总圈数")).toHaveValue(5);
    await user.type(screen.getByLabelText("中心值"), "0.05");
    expect(screen.getByText(/必须同时填写中心值、下限和上限/)).toBeVisible();
    expect(screen.getByRole("button", { name: "生成主/备选策略" })).toBeDisabled();

    await user.type(screen.getByLabelText("下限"), "0.04");
    await user.type(screen.getByLabelText("上限"), "0.06");
    await user.click(screen.getByRole("button", { name: "生成主/备选策略" }));
    expect(await screen.findByText("倍率：手动倍率")).toBeVisible();
    expect(within(screen.getByRole("article", { name: "主方案" })).getByText(/冲刺赛不强制进站/)).toBeVisible();
    expect(screen.queryByText(/暂无可靠数据：需要至少/)).not.toBeInTheDocument();
    const generated = api.requests.find((request) => request.path === "/api/v1/strategies/generate");
    expect(generated?.body).toMatchObject({
      manualRateSeconds: 0.05,
      manualRateLow: 0.04,
      manualRateHigh: 0.06,
      raceKind: "Sprint",
      totalLaps: 5,
    });
  });
});
