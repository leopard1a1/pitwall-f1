import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { SetupVersionDto } from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";
import { UNIFIED_CATALOG_VERSION, UNIFIED_MODEL_VERSION } from "./setupCatalogFixture";

function setupVersion(
  id: string,
  setupId: string,
  versionNumber: number,
  parentVersionId: string | null,
  createdAt: string,
): SetupVersionDto {
  return {
    id,
    setupId,
    versionNumber,
    parentVersionId,
    game: "F1_25",
    trackName: "巴林国际赛道",
    createdAt,
    orientation: "Race",
    isWet: false,
    samePerformance: "Enabled",
    performanceSnapshotId: null,
    catalogVersion: UNIFIED_CATALOG_VERSION,
    inputFingerprint: "setup-test-fingerprint",
    suggestions: [
      {
        parameter: "FrontWing",
        name: "前翼气动设置",
        value: 25,
        low: 20,
        high: 30,
        confidence: 0.8,
        locked: false,
        wouldHaveBeen: null,
        reason: "前翼气动设置影响前轴下压力。",
        tradeoff: "角度过大会增加阻力。",
        source: `推算 · ${UNIFIED_CATALOG_VERSION} · ${UNIFIED_MODEL_VERSION}`,
      },
    ],
    tradeoffSummary: "整体平衡取舍。",
    confidenceNote: "置信度受依据完整度影响。",
    disclaimer: "辅助估算，不保证游戏内效果。",
    missingBasis: [],
  };
}

describe("车库调教库", () => {
  it("按调教链保护当前版本，复制生成新链 v1 并保留父引用，删除旧版本需页内确认", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.setups = [
      setupVersion("setup-version-1", "setup-a", 1, null, "2026-12-29T10:00:00Z"),
      setupVersion("setup-version-2", "setup-a", 2, "setup-version-1", "2026-12-29T10:05:00Z"),
      setupVersion("setup-version-3", "setup-b", 1, null, "2026-12-29T09:00:00Z"),
    ];
    const { user } = renderApp("/garage");
    const region = await screen.findByRole("region", { name: "调教库" });
    const table = await within(region).findByRole("table", { name: "调教版本历史（旧版本不可修改）" });

    const latestRow = within(table).getByRole("row", { name: "调教版本 v2 · setup-version-2" });
    expect(within(latestRow).getByText("当前版本 · 受保护")).toBeVisible();
    expect(within(latestRow).queryByRole("button", { name: "删除旧版本" })).not.toBeInTheDocument();
    const otherChainRow = within(table).getByRole("row", { name: "调教版本 v1 · setup-version-3" });
    expect(within(otherChainRow).getByText("当前版本 · 受保护")).toBeVisible();
    expect(within(otherChainRow).queryByRole("button", { name: "删除旧版本" })).not.toBeInTheDocument();
    expect(within(table).getAllByText("当前版本 · 受保护")).toHaveLength(2);

    const row = within(table).getByRole("row", { name: "调教版本 v1 · setup-version-1" });
    expect(within(row).getByText("旧版本")).toBeVisible();

    await user.click(within(latestRow).getByRole("button", { name: "复制为新方案" }));
    expect(
      await within(region).findByText(/已复制为新方案 .*· v1（父版本 .*）；原方案 v2 未修改。/),
    ).toBeVisible();
    const copyRequest = api.requests.find((request) => request.path.includes("/setups/") && request.path.includes("/copy?"));
    expect(copyRequest?.method).toBe("POST");
    expect(copyRequest?.path).toContain("/api/v1/setups/setup-version-2/copy?game=F1_25&track=");
    expect(copyRequest?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(copyRequest?.body).toEqual({});
    expect(api.setups).toHaveLength(4);
    expect(api.setups.find((item) => item.id === "setup-version-4-copy")).toMatchObject({
      setupId: "setup-4-copy",
      versionNumber: 1,
      parentVersionId: "setup-version-2",
    });

    await user.click(within(row).getByRole("button", { name: "删除旧版本" }));
    const confirmation = within(row).getByRole("group", { name: "确认删除调教版本 v1" });
    expect(
      within(confirmation).getByText(/确认删除旧版本 v1？删除后不可恢复；当前版本 v2 仍保留。/),
    ).toBeVisible();
    await user.click(within(confirmation).getByRole("button", { name: "取消" }));
    expect(
      within(row).queryByRole("group", { name: "确认删除调教版本 v1" }),
    ).not.toBeInTheDocument();
    expect(api.requests.some((request) => request.method === "DELETE")).toBe(false);

    await user.click(within(row).getByRole("button", { name: "删除旧版本" }));
    await user.click(within(row).getByRole("button", { name: "确认删除" }));
    expect(
      await within(region).findByText("已删除旧版本 v1；当前版本仍保留，删除已写入诊断日志。"),
    ).toBeVisible();
    const deleteRequest = api.requests.find((request) => request.method === "DELETE");
    expect(deleteRequest?.path).toContain("/api/v1/setups/setup-version-1?game=F1_25&track=");
    expect(deleteRequest?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(api.setups.some((item) => item.id === "setup-version-1")).toBe(false);
    expect(api.setups.some((item) => item.id === "setup-version-2")).toBe(true);
    expect(
      within(region).queryByRole("row", { name: "调教版本 v1 · setup-version-1" }),
    ).not.toBeInTheDocument();
  });

  it("远端可复制但不能删除调教版本，界面明确只读", async () => {
    const api = new FakePitWallApi({ isHost: false, confirmed: true });
    api.setups = [
      setupVersion("remote-setup-v1", "remote-setup-chain", 1, null, "2026-12-29T10:00:00Z"),
      setupVersion("remote-setup-v2", "remote-setup-chain", 2, "remote-setup-v1", "2026-12-29T10:05:00Z"),
    ];
    const { user } = renderApp("/garage");
    const region = await screen.findByRole("region", { name: "调教库" });
    await within(region).findByRole("table", { name: "调教版本历史（旧版本不可修改）" });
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
