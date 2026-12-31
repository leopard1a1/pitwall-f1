import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { SetupTestRecordDto } from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";
import { UNIFIED_CATALOG_VERSION, UNIFIED_MODEL_VERSION } from "./setupCatalogFixture";

const currentValues: Array<[string, number]> = [
  ["前翼气动设置", 25],
  ["尾翼气动设置", 25],
  ["油门差速器调节", 55],
  ["非油门差速器调节", 55],
  ["前轮垂直倾角", -3],
  ["后轮垂直倾角", -1.5],
  ["前轮前束", 0.05],
  ["后轮前束", 0.25],
  ["前悬挂", 40],
  ["后悬挂", 13],
  ["前防倾杆", 6],
  ["后防倾杆", 6],
  ["前轮车身高度", 40],
  ["后轮车身高度", 40],
  ["刹车压力", 100],
  ["前轮刹车分配", 56],
  ["右前胎压", 22.7],
  ["左前胎压", 22.7],
  ["右后胎压", 20.3],
  ["左后胎压", 20.3],
  ["载油量", 20],
];

function testRecord(): SetupTestRecordDto {
  return {
    id: "existing-test",
    recordedAt: "2026-12-29T12:30:00Z",
    setup: {
      game: "F1_25",
      trackName: "巴林国际赛道",
      setupId: "setup-chain-1",
      setupVersionId: "setup-v1",
      versionNumber: 1,
      catalogVersion: UNIFIED_CATALOG_VERSION,
      modelVersion: UNIFIED_MODEL_VERSION,
      isWet: false,
      orientation: "Race",
      objective: "RaceBalance",
      values: { FrontWing: 25 },
    },
    weather: "Dry",
    airTemperatureC: 26,
    trackTemperatureC: 31,
    lapTimeMs: 91_245,
    feedbackBalance: 0,
    feedbackBrakingStability: 1,
    feedbackTraction: -1,
    note: "既有测试",
    includeInCalibration: true,
    simulated: false,
    schemaVersion: 1,
  };
}

describe("调教模型、症状与测试记录", () => {
  it("完整当前值、目标与症状进入请求并展示分析，保存后可录入和删除测试记录", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/prepare?view=setup");

    await user.selectOptions(await screen.findByLabelText("调教目标"), "TyreManagement");
    await user.click(screen.getByLabelText("低速推头"));
    await user.click(screen.getByLabelText("轮胎过热"));
    await screen.findByLabelText("前翼气动设置 当前值");
    for (const [label, value] of currentValues) {
      const slider = screen.getByLabelText(`${label} 当前值`);
      fireEvent.pointerDown(slider);
      fireEvent.change(slider, { target: { value: String(value) } });
    }

    await user.click(screen.getByRole("button", { name: "生成调教建议" }));
    const analysis = await screen.findByRole("region", { name: "模型评估与症状诊断" });
    expect(within(analysis).getByRole("table", { name: "模型工程指标（0–100 指数，非圈速）" })).toBeVisible();
    expect(within(analysis).getByRole("heading", { level: 5, name: "低速推头" })).toBeVisible();
    expect(within(analysis).getByRole("heading", { level: 5, name: "轮胎过热" })).toBeVisible();
    expect(within(analysis).getAllByText(/模型综合权衡后从/).length).toBeGreaterThan(0);
    expect(within(analysis).getByRole("list", { name: "参数敏感度" })).toBeVisible();
    expect(within(analysis).getByText(/不是圈速或游戏物理预测/)).toBeVisible();

    const generate = api.requests.find((request) => request.path.endsWith("/setups/generate"));
    expect(generate?.body).toMatchObject({
      objective: "TyreManagement",
      symptoms: ["LowSpeedUndersteer", "TyreOverheating"],
      currentValues: {
        FrontWing: 25,
        RearWing: 25,
        FrontBrakeDistributionPercent: 56,
        FrontRightTyrePressurePsi: 22.7,
        RearLeftTyrePressurePsi: 20.3,
        FuelLoadKg: 20,
      },
    });

    await user.click(screen.getByRole("button", { name: "保存为新版本" }));
    expect(await screen.findByText(/已保存 setup-/)).toBeVisible();
    await user.selectOptions(await screen.findByLabelText("测试天气"), "Wet");
    await user.type(screen.getByLabelText("圈速（秒）"), "91.245");
    await user.type(screen.getByLabelText("备注（可留空）"), "湿地练习");
    await user.click(screen.getByRole("button", { name: "保存测试记录" }));
    expect(await screen.findByText(/已记录测试/)).toBeVisible();

    const table = await screen.findByRole("table", { name: "调教测试记录（显示当时固化的调教版本快照）" });
    expect(within(table).getByText("1:31.245")).toBeVisible();
    expect(within(table).getByText(/湿地练习/)).toBeVisible();
    expect(within(table).getByText(/参与（需≥3条可比）/)).toBeVisible();

    const createRequest = api.requests.find((request) => request.path === "/api/v1/setup-tests" && request.method === "POST");
    expect(createRequest?.body).toMatchObject({
      setupVersionId: "setup-version-1",
      game: "F1_25",
      trackName: "巴林国际赛道",
      weather: "Wet",
      lapTimeMs: 91_245,
      includeInCalibration: true,
    });

    await user.click(within(table).getByRole("button", { name: "删除 setup-test-1 的测试记录" }));
    await user.click(within(table).getByRole("button", { name: "确认删除记录" }));
    expect(await screen.findByText(/测试记录已删除/)).toBeVisible();
    await waitFor(() => expect(screen.queryByText("1:31.245")).not.toBeInTheDocument());
  }, 20_000);

  it("远端可读取测试记录但不能新增、确认删除或看到测试录入表单", async () => {
    const api = new FakePitWallApi({ isHost: false, confirmed: true });
    api.setupTests = [testRecord()];
    renderApp("/prepare?view=setup");

    expect(await screen.findByText("远端只读：仅主机可新增或删除测试记录。")).toBeVisible();
    const table = await screen.findByRole("table", { name: "调教测试记录（显示当时固化的调教版本快照）" });
    expect(within(table).getByText("1:31.245")).toBeVisible();
    expect(within(table).getByText("既有测试")).toBeVisible();
    expect(screen.queryByRole("button", { name: "保存测试记录" })).not.toBeInTheDocument();
    expect(within(table).queryByRole("button", { name: /删除/ })).not.toBeInTheDocument();
    expect(api.requests.some((request) => request.method === "POST" && request.path === "/api/v1/setup-tests")).toBe(false);
  });
});
