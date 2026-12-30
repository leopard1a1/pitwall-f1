import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { StrategyVersionDto } from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

function strategyVersion(
  id: string,
  strategyId: string,
  versionNumber: number,
  parentVersionId: string | null,
  createdAt: string,
): StrategyVersionDto {
  const plan = (role: string, offset: number) => ({
    role,
    stopCount: 1,
    stints: [{ startLap: 1, endLap: 20, compound: "Medium" as const }],
    expectedTimeSeconds: 1822 + offset,
    lowTimeSeconds: 1816 + offset,
    highTimeSeconds: 1830 + offset,
    confidence: 0.5,
    startingTyre: "Medium",
    pitWindows: "第 9–11 圈",
    tyreTarget: "中性胎 L10-20",
    fuelTarget: "约 1.80 kg/圈",
    rainPlan: "降雨时准备半雨胎。",
    safetyCarPlan: "安全车期间保养轮胎与燃油。",
    ruleNotes: "干地正赛以至少一次停站作为规则基线。",
    rationale: "按预计总时间排序。",
  });
  return {
    id,
    strategyId,
    versionNumber,
    parentVersionId,
    game: "F1_25",
    raceKind: "Race",
    raceLength: "Percent25",
    totalLaps: 20,
    isWet: false,
    trackName: "巴林国际赛道",
    createdAt,
    samePerformance: "Enabled",
    performanceSnapshotId: null,
    risk: "Balanced",
    degradationReliable: false,
    degradationSecondsPerLap: null,
    degradationSource: "暂无可靠数据",
    degradationReason: "暂无可靠数据：需要至少 3 个可比 stint 与 10 个干净绿旗圈。",
    inputFingerprint: "strategy-test-fingerprint",
    primary: plan("主方案", 0),
    backup: plan("备选方案", 4),
    explanation: "按预计总时间排序。",
    disclaimer: "辅助估算，不保证游戏内效果。",
    missingBasis: [],
  };
}

describe("车库策略库", () => {
  it("按策略链保护当前版本，复制生成新链 v1 并保留父引用，删除旧版本需页内确认", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.strategies = [
      strategyVersion("strategy-version-1", "strategy-a", 1, null, "2026-12-29T10:00:00Z"),
      strategyVersion("strategy-version-2", "strategy-a", 2, "strategy-version-1", "2026-12-29T10:05:00Z"),
      strategyVersion("strategy-version-3", "strategy-b", 1, null, "2026-12-29T09:00:00Z"),
    ];
    const { user } = renderApp("/garage");
    const region = await screen.findByRole("region", { name: "策略库" });
    const table = await within(region).findByRole("table", { name: "策略版本历史（旧版本不可修改）" });

    const latestRow = within(table).getByRole("row", { name: "策略版本 v2 · strategy-version-2" });
    expect(within(latestRow).getByText("当前版本 · 受保护")).toBeVisible();
    expect(within(latestRow).queryByRole("button", { name: "删除旧版本" })).not.toBeInTheDocument();
    const otherChainRow = within(table).getByRole("row", { name: "策略版本 v1 · strategy-version-3" });
    expect(within(table).getAllByText("当前版本 · 受保护")).toHaveLength(2);
    expect(within(otherChainRow).queryByRole("button", { name: "删除旧版本" })).not.toBeInTheDocument();

    const row = within(table).getByRole("row", { name: "策略版本 v1 · strategy-version-1" });
    expect(within(row).getByText("旧版本")).toBeVisible();

    await user.click(within(latestRow).getByRole("button", { name: "复制为新方案" }));
    expect(
      await within(region).findByText(/已复制为新方案 .*· v1（父版本 .*）；原方案 v2 未修改。/),
    ).toBeVisible();
    const copyRequest = api.requests.find((request) => request.path.includes("/copy?"));
    expect(copyRequest?.method).toBe("POST");
    expect(copyRequest?.path).toContain("/api/v1/strategies/strategy-version-2/copy?game=F1_25&track=");
    expect(copyRequest?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(copyRequest?.body).toEqual({});
    expect(api.strategies).toHaveLength(4);
    expect(
      api.strategies.find((item) => item.id === "strategy-version-4-copy"),
    ).toMatchObject({
      strategyId: "strategy-4-copy",
      versionNumber: 1,
      parentVersionId: "strategy-version-2",
    });

    await user.click(within(row).getByRole("button", { name: "删除旧版本" }));
    const confirmation = within(row).getByRole("group", { name: "确认删除策略版本 v1" });
    expect(
      within(confirmation).getByText(/确认删除旧版本 v1？删除后不可恢复；当前版本 v2 仍保留。/),
    ).toBeVisible();
    await user.click(within(confirmation).getByRole("button", { name: "取消" }));
    expect(
      within(row).queryByRole("group", { name: "确认删除策略版本 v1" }),
    ).not.toBeInTheDocument();
    expect(api.requests.some((request) => request.method === "DELETE")).toBe(false);

    await user.click(within(row).getByRole("button", { name: "删除旧版本" }));
    await user.click(
      within(row).getByRole("button", { name: "确认删除" }),
    );
    expect(
      await within(region).findByText("已删除旧版本 v1；当前版本仍保留，删除已写入诊断日志。"),
    ).toBeVisible();
    const deleteRequest = api.requests.find((request) => request.method === "DELETE");
    expect(deleteRequest?.path).toContain("/api/v1/strategies/strategy-version-1?game=F1_25&track=");
    expect(deleteRequest?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(api.strategies.some((item) => item.id === "strategy-version-1")).toBe(false);
    expect(api.strategies.some((item) => item.id === "strategy-version-2")).toBe(true);
    expect(within(region).queryByRole("row", { name: "策略版本 v1 · strategy-version-1" })).not.toBeInTheDocument();
  });

  it("远端可复制但不能删除策略版本，界面明确只读", async () => {
    const api = new FakePitWallApi({ isHost: false, confirmed: true });
    api.strategies = [
      strategyVersion("remote-v1", "remote-chain", 1, null, "2026-12-29T10:00:00Z"),
      strategyVersion("remote-v2", "remote-chain", 2, "remote-v1", "2026-12-29T10:05:00Z"),
    ];
    const { user } = renderApp("/garage");
    const region = await screen.findByRole("region", { name: "策略库" });
    await within(region).findByRole("table", { name: "策略版本历史（旧版本不可修改）" });
    expect(
      within(region).getByText("当前设备只读：可复制为新方案，不能删除旧版本（仅主机）。"),
    ).toBeVisible();
    expect(within(region).queryByRole("button", { name: "删除旧版本" })).not.toBeInTheDocument();
    expect(within(region).queryByRole("button", { name: "确认删除" })).not.toBeInTheDocument();
    expect(within(region).getAllByRole("button", { name: "复制为新方案" })).toHaveLength(2);

    await user.click(within(region).getAllByRole("button", { name: "复制为新方案" })[0]);
    expect(await within(region).findByText(/已复制为新方案 /)).toBeVisible();
    expect(api.requests.some((request) => request.method === "DELETE")).toBe(false);
  });
});
