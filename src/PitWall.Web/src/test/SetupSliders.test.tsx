import { fireEvent, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { GenerateSetupRequest } from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";
import { makeSetupCatalog } from "./setupCatalogFixture";

function fillAllCurrentValues(overrides: Record<string, number> = {}) {
  for (const definition of makeSetupCatalog("F1_25").parameters) {
    const slider = screen.getByLabelText(`${definition.name} 当前值`);
    fireEvent.pointerDown(slider);
    fireEvent.change(slider, {
      target: { value: String(overrides[definition.parameter] ?? definition.minimum) },
    });
  }
}

describe("F1 系列统一 21 项调教滑条", () => {
  it("始终显示 21 行滑条，未设置不预填样例，首次交互才产生真实值且未填完不可生成", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/setup");

    expect(await screen.findByText("档位未核对 · 临时步进")).toBeVisible();
    await screen.findByLabelText("右前胎压 当前值");
    expect(screen.getAllByRole("slider")).toHaveLength(21);
    expect(screen.getByRole("slider", { name: "前翼气动设置 当前值" })).toHaveAttribute("aria-valuetext", "未设置");
    expect(screen.getByRole("slider", { name: "载油量 当前值" })).toHaveAttribute("aria-valuetext", "未设置");
    expect(screen.getByRole("slider", { name: "右前胎压 当前值" })).toHaveAttribute("aria-valuetext", "未设置");
    expect(screen.getByRole("slider", { name: "左前胎压 当前值" })).toHaveAttribute("aria-valuetext", "未设置");
    expect(screen.getByRole("slider", { name: "右后胎压 当前值" })).toHaveAttribute("aria-valuetext", "未设置");
    expect(screen.getByRole("slider", { name: "左后胎压 当前值" })).toHaveAttribute("aria-valuetext", "未设置");
    expect(screen.queryByText(/^建议 /)).not.toBeInTheDocument();
    expect(screen.queryByText("未覆盖")).not.toBeInTheDocument();
    expect(screen.getByText(/档位未核对/)).toBeVisible();
    expect(screen.getByText(/F1 24／F1 25 保留各自既有名称清单/)).toBeVisible();

    const fuel = screen.getByLabelText("载油量 当前值");
    fireEvent.pointerDown(fuel);
    expect(fuel).toHaveAttribute("aria-valuetext", "58 公斤");
    expect(screen.getByText(/当前值还差 20 项/)).toBeVisible();
    expect(screen.getByRole("button", { name: "生成调教建议" })).toBeDisabled();

    await user.click(screen.getByRole("button", { name: "清空当前值" }));
    expect(screen.getByLabelText("载油量 当前值")).toHaveAttribute("aria-valuetext", "未设置");
    expect(screen.getByRole("button", { name: "生成调教建议" })).toBeEnabled();
    expect(api.requests.some((request) => request.path.endsWith("/setups/generate"))).toBe(false);
  });

  it("逐行可同时锁定多项，锁定值随该行当前值更新且不互相影响", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/setup");
    await screen.findByLabelText("前翼气动设置 当前值");
    fillAllCurrentValues({ RearWing: 10 });

    await user.click(screen.getByRole("button", { name: "锁定 前翼气动设置" }));
    await user.click(screen.getByRole("button", { name: "锁定 尾翼气动设置" }));
    expect(screen.getByRole("button", { name: "解除锁定 前翼气动设置" })).toBeVisible();
    expect(screen.getByRole("button", { name: "解除锁定 尾翼气动设置" })).toBeVisible();

    fireEvent.change(screen.getByLabelText("尾翼气动设置 当前值"), { target: { value: "20" } });
    expect(screen.getByRole("button", { name: "解除锁定 尾翼气动设置" })).toBeVisible();
    await user.click(screen.getByRole("button", { name: "生成调教建议" }));
    await screen.findByRole("table", { name: "调教建议明细与依据" });

    const generateRequests = api.requests.filter((request) => request.path.endsWith("/setups/generate"));
    const body = generateRequests.at(-1)?.body as GenerateSetupRequest;
    expect(body.lockedValues).toEqual({ FrontWing: 0, RearWing: 20 });
    expect(Object.keys(body.currentValues ?? {})).toHaveLength(21);
    expect(body.currentValues).toMatchObject({ FrontWing: 0, RearWing: 20 });
  });

  it("四轮胎压是四个独立输入；有值字段给合法建议，无模型依据的字段明确显示未覆盖", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/setup");
    await screen.findByLabelText("前翼气动设置 当前值");
    fillAllCurrentValues({
      FrontRightTyrePressurePsi: 22.7,
      FrontLeftTyrePressurePsi: 23.1,
      RearRightTyrePressurePsi: 20.3,
      RearLeftTyrePressurePsi: 21.0,
    });

    await user.click(screen.getByRole("button", { name: "生成调教建议" }));
    const table = await screen.findByRole("table", { name: "调教建议明细与依据" });
    const generate = api.requests.filter((request) => request.path.endsWith("/setups/generate")).at(-1);
    expect((generate?.body as GenerateSetupRequest).currentValues).toMatchObject({
      FrontRightTyrePressurePsi: 22.7,
      FrontLeftTyrePressurePsi: 23.1,
      RearRightTyrePressurePsi: 20.3,
      RearLeftTyrePressurePsi: 21.0,
    });

    for (const name of ["右前胎压", "左前胎压", "右后胎压", "左后胎压", "载油量", "前轮垂直倾角", "刹车压力"]) {
      const row = within(table).getByRole("row", { name: new RegExp(`^${name}`) });
      expect(within(row).getByText("未覆盖")).toBeVisible();
    }
    const wingRow = within(table).getByRole("row", { name: /^前翼气动设置/ });
    expect(within(wingRow).queryByText("未覆盖")).not.toBeInTheDocument();
    expect(within(wingRow).getByText("25")).toBeVisible();
  });
});
