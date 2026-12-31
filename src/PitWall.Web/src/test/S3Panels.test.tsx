import { fireEvent, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";
import { makeSetupCatalog } from "./setupCatalogFixture";

describe("S3 调教与车库面板", () => {
  it("调教页生成调教、变化后标脏、锁定项保留并保存为版本", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/prepare?view=setup");

    await user.click(await screen.findByRole("button", { name: "生成调教建议" }));
    const table = await screen.findByRole("table", { name: "调教建议明细与依据" });
    expect(within(table).getByText("前翼气动设置")).toBeVisible();
    expect(within(table).getAllByText("25").length).toBeGreaterThan(0);
    expect(screen.getByText("辅助估算，不保证游戏内效果。")).toBeVisible();
    const saveButton = screen.getByRole("button", { name: "保存为新版本" });
    expect(saveButton).toBeEnabled();

    const previewRequests = api.requests.filter((request) => request.path.endsWith("/setups/generate"));
    expect(previewRequests).toHaveLength(1);
    expect(previewRequests[0].headers.get("X-PitWall-CSRF")).toBe("test-csrf");

    // Sliders are always visible but unset; the first operation writes a real value. Once any
    // current value exists, every one of the 21 fields must be completed before generating.
    await screen.findByLabelText("前翼气动设置 当前值");
    for (const definition of makeSetupCatalog("F1_25").parameters) {
      const value = definition.parameter === "FrontWing" ? 1 : definition.minimum;
      const slider = screen.getByLabelText(`${definition.name} 当前值`);
      fireEvent.pointerDown(slider);
      fireEvent.change(slider, { target: { value: String(value) } });
    }
    expect(screen.getByLabelText("前翼气动设置 当前值")).toHaveAttribute("aria-valuetext", "1");
    expect(screen.getByText(/这份预览已过期/)).toBeVisible();
    expect(screen.getByRole("button", { name: "保存为新版本" })).toBeDisabled();
    expect(api.requests.some((request) => request.path === "/api/v1/setups")).toBe(false);

    await user.click(screen.getByRole("button", { name: "锁定 前翼气动设置" }));
    await user.click(screen.getByRole("button", { name: "生成调教建议" }));
    expect(await screen.findByText(/已锁定 · 未采用 25/)).toBeVisible();
    await user.click(screen.getByRole("button", { name: "保存为新版本" }));
    expect(await screen.findByText(/已保存 setup-1/)).toBeVisible();
    const saved = api.requests.find((request) => request.path === "/api/v1/setups");
    expect(saved?.body).toMatchObject({
      samePerformance: "Enabled",
      lockedValues: { FrontWing: 1 },
      setupId: null,
    });
    expect(api.setups).toHaveLength(1);
  });

  it("车库可手动保存性能快照并显示未知项与历史版本", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/garage");

    await user.type(await screen.findByLabelText("车队（含玩家车队）"), "玩家车队");
    await user.type(screen.getByLabelText("空气动力"), "80");
    await user.click(screen.getByRole("button", { name: "保存为新性能快照" }));

    expect(await screen.findByText(/已保存 玩家车队 v1/)).toBeVisible();
    const table = await screen.findByRole("table", { name: "性能快照历史（旧版本不可修改）" });
    expect(within(table).getByText("v1")).toBeVisible();
    expect(within(table).getAllByText("80").length).toBeGreaterThan(0);
    expect(within(table).getAllByText("未知").length).toBeGreaterThan(0);
    expect(within(table).getAllByText("手动").length).toBeGreaterThan(0);
    const save = api.requests.find((request) => request.path === "/api/v1/garage/performance" && request.method === "POST");
    expect(save?.body).toMatchObject({ team: "玩家车队", aerodynamics: 80, chassis: null, overall: null });
  });
});
