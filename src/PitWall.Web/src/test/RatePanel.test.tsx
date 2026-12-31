import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { LearnedDegradationRateDto, TrackRatesDto } from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

function learned(overrides: Partial<LearnedDegradationRateDto> = {}): LearnedDegradationRateDto {
  return {
    schemaVersion: 1,
    scopeKey: "F1_25|巴林国际赛道|正赛|25%|Dry|All",
    game: "F1_25",
    trackName: "巴林国际赛道",
    sessionType: "正赛",
    raceLength: "25%",
    isWet: false,
    compound: null,
    reliable: true,
    secondsPerLap: 0.046,
    low: 0.04,
    high: 0.05,
    sampleStints: 3,
    sampleLaps: 13,
    methodVersion: "stint-ols-v1",
    computedAt: "2026-12-29T12:00:00Z",
    limitations: [
      "倍率是 stint 内圈速对轮胎年龄的线性斜率估计；未控制燃油负载、赛道演化和驾驶风格差异。",
      "仅使用完整、非模拟的正赛类场次。",
    ],
    evidence: [
      { sessionId: "abcdef1234567890", stintIndex: 1, startLap: 1, endLap: 7, cleanLaps: [2, 3, 6], secondsPerLap: 0.05 },
      { sessionId: "abcdef1234567890", stintIndex: 2, startLap: 8, endLap: 14, cleanLaps: [9, 10, 11, 12, 13], secondsPerLap: 0.04 },
      { sessionId: "abcdef1234567890", stintIndex: 3, startLap: 15, endLap: 20, cleanLaps: [16, 17, 18, 19, 20], secondsPerLap: 0.05 },
    ],
    reason: "来自 3 个可比 stint、13 个干净绿旗圈（方法 stint-ols-v1）。",
    ...overrides,
  };
}

function ratesFixture(overrides: Partial<TrackRatesDto> = {}): TrackRatesDto {
  return {
    game: "F1_25",
    trackName: "巴林国际赛道",
    revision: 0,
    updatedAt: null,
    manual: null,
    automatic: [
      learned(),
      learned({
        scopeKey: "F1_25|巴林国际赛道|正赛|25%|Dry|Medium",
        compound: "Medium",
        reliable: false,
        secondsPerLap: null,
        low: 0,
        high: 0,
        sampleStints: 2,
        sampleLaps: 8,
        evidence: [],
        reason: "暂无可靠数据：当前 2 个 stint、8 个干净圈。",
      }),
      learned({
        scopeKey: "F1_25|巴林国际赛道|正赛|50%|Dry|All",
        raceLength: "50%",
        secondsPerLap: 0.06,
        low: 0.055,
        high: 0.065,
        sampleStints: 4,
        sampleLaps: 20,
      }),
    ],
    diagnostics: [],
    ...overrides,
  };
}

describe("计划页赛道损耗倍率", () => {
  it("主机展示手动优先与自动证据，并清除/保存锁定手动倍率", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.rates = ratesFixture({
      revision: 1,
      updatedAt: "2026-12-29T12:00:00Z",
      manual: {
        secondsPerLap: 0.05,
        low: 0.04,
        high: 0.06,
        locked: true,
        updatedAt: "2026-12-29T12:00:00Z",
      },
    });
    const { user } = renderApp("/prepare?view=strategy");

    expect(await screen.findByText("当前生效：手动倍率 · 已锁定")).toBeVisible();
    expect(screen.getByText(/手动值 0\.050（0\.040–0\.060）秒\/圈，修订 1/)).toBeVisible();
    expect(screen.getByText("自动学习（25% · 干地）")).toBeVisible();
    expect(screen.getByText(/来自 3 个可比 stint、13 个干净绿旗圈/)).toBeVisible();
    const evidence = screen.getByRole("list", { name: "自动倍率证据" });
    expect(evidence).toHaveTextContent("场次 abcdef12… · stint 1（L1–7）· 干净圈 2, 3, 6 · 0.050 秒/圈");
    expect(screen.getByText(/Medium：暂无可靠数据（2 stint \/ 8 圈）/)).toBeVisible();
    expect(screen.getByText(/还有 1 个其他赛程\/干湿范围/)).toBeVisible();

    const central = screen.getByLabelText("赛道手动倍率中心值（秒/圈）");
    const low = screen.getByLabelText("赛道手动倍率下限");
    const high = screen.getByLabelText("赛道手动倍率上限");
    const locked = screen.getByLabelText("锁定赛道手动倍率");
    await waitFor(() => expect(central).toHaveValue("0.050"));
    expect(low).toHaveValue("0.040");
    expect(high).toHaveValue("0.060");
    expect(locked).toBeChecked();

    await user.click(screen.getByRole("button", { name: "清除赛道手动倍率" }));
    expect(await screen.findByText(/已清除赛道手动倍率/)).toBeVisible();
    expect(await screen.findByText("当前生效：自动学习")).toBeVisible();
    expect(screen.getByText(/自动值 0\.046（0\.040–0\.050）秒\/圈/)).toBeVisible();
    const clear = api.requests.find((request) => request.path === "/api/v1/host/rates/manual/clear");
    expect(clear?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(clear?.body).toMatchObject({ game: "F1_25", trackName: "巴林国际赛道", revision: 1 });
    await waitFor(() => expect(central).toHaveValue(""));

    await user.type(central, "0.08");
    await user.type(low, "0.06");
    await user.type(high, "0.10");
    expect(locked).toBeChecked();
    await user.click(screen.getByRole("button", { name: "保存赛道手动倍率" }));
    expect(await screen.findByText(/赛道手动倍率已保存（已锁定）/)).toBeVisible();
    expect(await screen.findByText("当前生效：手动倍率 · 已锁定")).toBeVisible();
    const save = api.requests.find((request) => request.path === "/api/v1/host/rates/manual" && request.method === "PUT");
    expect(save?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(save?.body).toMatchObject({
      game: "F1_25",
      trackName: "巴林国际赛道",
      revision: 2,
      secondsPerLap: 0.08,
      low: 0.06,
      high: 0.1,
      locked: true,
    });
    await waitFor(() => expect(central).toHaveValue("0.080"));
    expect(screen.getByText(/手动值 0\.080（0\.060–0\.100）秒\/圈，修订 3/)).toBeVisible();
  });

  it("手动倍率越界阻止保存，赛程与干湿切换决定自动范围是否适用", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.rates = ratesFixture();
    const { user } = renderApp("/prepare?view=strategy");

    expect(await screen.findByText("当前生效：自动学习")).toBeVisible();
    expect(screen.getByText("当前范围：25% · 干地（赛道 巴林国际赛道）")).toBeVisible();
    expect(screen.getByText(/自动值 0\.046（0\.040–0\.050）秒\/圈/)).toBeVisible();
    const save = screen.getByRole("button", { name: "保存赛道手动倍率" });
    expect(save).toBeDisabled();
    const central = screen.getByLabelText("赛道手动倍率中心值（秒/圈）");
    const low = screen.getByLabelText("赛道手动倍率下限");
    const high = screen.getByLabelText("赛道手动倍率上限");
    await user.type(central, "0.9");
    await user.type(low, "0.8");
    await user.type(high, "1");
    expect(screen.getByText("手动倍率必须为 0～0.5 秒/圈，且下限 ≤ 中心值 ≤ 上限。")).toBeVisible();
    expect(save).toBeDisabled();

    await user.selectOptions(screen.getByLabelText("赛程"), "Percent50");
    expect(await screen.findByText("当前范围：50% · 干地（赛道 巴林国际赛道）")).toBeVisible();
    expect(screen.getByText(/自动值 0\.060（0\.055–0\.065）秒\/圈/)).toBeVisible();
    expect(screen.getByText(/来自 3 个可比 stint、13 个干净绿旗圈/)).toBeVisible();
    await user.click(
      within(screen.getByRole("region", { name: "比赛策略与主/备选" })).getByLabelText("湿地条件"),
    );
    expect(await screen.findByText("当前范围：50% · 湿地（赛道 巴林国际赛道）")).toBeVisible();
    expect(screen.getByText("当前生效：暂无可靠数据")).toBeVisible();
    expect(screen.getByText(/还没有匹配当前赛程与干湿的自动学习结果/)).toBeVisible();
  });

  it("重新学习调用主机接口并刷新自动范围与结果摘要", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.rates = ratesFixture({ automatic: [] });
    api.recomputeResult = {
      game: "F1_25",
      trackName: "巴林国际赛道",
      sessionsScanned: 4,
      sessionsEligible: 2,
      learned: [learned()],
      diagnostics: ["场次 x 未完成，不参与倍率学习。"],
    };
    const { user } = renderApp("/prepare?view=strategy");

    expect(await screen.findByText("当前生效：暂无可靠数据")).toBeVisible();
    await user.click(screen.getByRole("button", { name: "重新学习倍率" }));
    expect(await screen.findByText("重新学习完成：扫描 4 场，可用 2 场，得到 1 个范围。")).toBeVisible();
    const recompute = api.requests.find((request) => request.path === "/api/v1/host/rates/recompute");
    expect(recompute?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(recompute?.body).toMatchObject({ game: "F1_25", trackName: "巴林国际赛道" });
    expect(await screen.findByText("当前生效：自动学习")).toBeVisible();
    expect(await screen.findByText(/自动值 0\.046（0\.040–0\.050）秒\/圈/)).toBeVisible();
    expect(screen.getByRole("list", { name: "自动倍率证据" })).toBeVisible();
  });

  it("远端可以只读查看倍率状态，但不提供保存、清除或重新学习", async () => {
    const api = new FakePitWallApi({ isHost: false, confirmed: true });
    api.rates = ratesFixture({
      revision: 1,
      manual: {
        secondsPerLap: 0.05,
        low: 0.04,
        high: 0.06,
        locked: true,
        updatedAt: "2026-12-29T12:00:00Z",
      },
    });
    renderApp("/prepare?view=strategy");

    expect(await screen.findByText("当前生效：手动倍率 · 已锁定")).toBeVisible();
    expect(screen.getByText(/赛道手动倍率保存、清除与重新学习仅主机可用；当前设备只读/)).toBeVisible();
    expect(screen.queryByRole("button", { name: "保存赛道手动倍率" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "清除赛道手动倍率" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "重新学习倍率" })).not.toBeInTheDocument();
    expect(screen.queryByLabelText("赛道手动倍率中心值（秒/圈）")).not.toBeInTheDocument();
  });
});
