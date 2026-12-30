import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

describe("我的驾驶画像与偏好", () => {
  it("样本不足与数据不支持时明确显示，不给出编造结论", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    renderApp("/profile");

    expect(await screen.findByRole("heading", { name: "驾驶画像 · 总体样本不足" })).toBeVisible();
    const consistency = screen.getByRole("article", { name: "圈速稳定性" });
    expect(within(consistency).getAllByText("样本不足").length).toBeGreaterThan(0);
    expect(within(consistency).getByText(/至少需要 10 个有效圈/)).toBeVisible();
    const aggression = screen.getByRole("article", { name: "激进 / 保守" });
    expect(within(aggression).getByText("数据不支持")).toBeVisible();
    expect(within(aggression).getByText(/不以圈速猜测/)).toBeVisible();
  });

  it("展示结论依据样本与局限，偏好独立保存，主机清空需页内确认且保留偏好", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.profile = {
      ...api.profile,
      validLapCount: 12,
      sessionCount: 2,
      overallConfidence: 0.72,
      overallBand: "中等",
      dimensions: [
        {
          dimension: "LapTimeConsistency",
          name: "圈速稳定性",
          status: "Available",
          value: 0.86,
          band: "稳定",
          sampleLaps: 12,
          sampleSessions: 2,
          confidence: 0.7,
          basis: ["session-1:4", "session-1:9"],
          limitations: ["圈速受赛道、燃油与交通影响。"],
        },
      ],
    };
    const { user } = renderApp("/profile");

    const consistency = await screen.findByRole("article", { name: "圈速稳定性" });
    expect(within(consistency).getByText("86%")).toBeVisible();
    expect(within(consistency).getByText("稳定")).toBeVisible();
    expect(within(consistency).getByText(/session-1:4/)).toBeVisible();
    expect(within(consistency).getByText(/圈速受赛道/)).toBeVisible();
    expect(screen.getAllByText(/有效圈 12/).length).toBeGreaterThan(0);

    await user.selectOptions(screen.getByLabelText("驾驶取向"), "Aggressive");
    await user.selectOptions(screen.getByLabelText("首要目标"), "Tyres");
    await user.click(screen.getByRole("button", { name: "保存偏好" }));
    expect(await screen.findByText("偏好已保存 · 修订 1")).toBeVisible();
    const preferenceSave = api.requests.find((request) => request.method === "PUT" && request.path === "/api/v1/profile/preferences");
    expect(preferenceSave?.body).toMatchObject({ revision: 0, riskAppetite: "Aggressive", priority: "Tyres" });

    await user.click(screen.getByRole("button", { name: "清空驾驶画像" }));
    const dialog = await screen.findByRole("alertdialog", { name: "确认清空驾驶画像" });
    await user.click(within(dialog).getByRole("button", { name: "取消" }));
    expect(api.requests.some((request) => request.path === "/api/v1/profile/clear")).toBe(false);

    await user.click(screen.getByRole("button", { name: "清空驾驶画像" }));
    await user.click(screen.getByRole("button", { name: "确认清空画像" }));
    expect(await screen.findByText("画像已清空，历史与偏好保留")).toBeVisible();
    expect(await screen.findByRole("heading", { name: "驾驶画像 · 总体样本不足" })).toBeVisible();
    expect(api.preference.riskAppetite).toBe("Aggressive");
    expect(api.profile.clearedAt).not.toBeNull();
  });

  it("局域网设备可以修改偏好和查看画像，但看不到清空入口", async () => {
    new FakePitWallApi({ isHost: false, confirmed: true });
    renderApp("/profile");

    expect(await screen.findByText("清空画像只允许在主机确认后执行。")).toBeVisible();
    expect(screen.queryByRole("button", { name: "清空驾驶画像" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "保存偏好" })).toBeVisible();
  });
});
