import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { SessionHistoryItemDto } from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

const stoppedSession: SessionHistoryItemDto = {
  id: "session-stopped",
  game: "F1_25",
  trackName: "巴林国际赛道",
  sessionType: "正赛",
  raceLength: "25%",
  startedAt: "2026-12-29T13:00:00Z",
  endedAt: "2026-12-29T13:05:00Z",
  status: "StoppedIncomplete",
  simulated: true,
  complete: false,
  committedLapCount: 1,
  eventCount: 1,
  rawSegmentCount: 1,
  weatherCode: 0,
  airTemperatureC: 24,
  trackTemperatureC: 33,
  incompleteReason: "用户停止接收",
};

const endedSession: SessionHistoryItemDto = {
  ...stoppedSession,
  id: "session-ended",
  trackName: "银石",
  startedAt: "2026-12-29T12:00:00Z",
  endedAt: "2026-12-29T12:30:00Z",
  status: "Ended",
  simulated: false,
  complete: true,
  committedLapCount: 0,
  eventCount: 0,
  rawSegmentCount: 0,
  incompleteReason: null,
};

function seed(api: FakePitWallApi, sessions: SessionHistoryItemDto[]) {
  api.historySessions = sessions;
  api.historyDetails = Object.fromEntries(
    sessions.map((session) => [
      session.id,
      { session, laps: [], events: [], rawSegments: [] },
    ]),
  );
}

describe("历史场次删除", () => {
  it("主机删除需页内确认，取消不发请求，确认后调用 DELETE 并刷新列表与提示", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    seed(api, [stoppedSession, endedSession]);
    const { user } = renderApp("/history");
    const heading = await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" });
    const detail = heading.closest("section")!;
    await user.click(within(detail).getByRole("button", { name: "删除本场记录" }));
    const confirmation = within(detail).getByRole("group", { name: "确认删除场次记录" });
    expect(confirmation).toBeVisible();
    expect(
      within(confirmation).getByText(/确认删除这场比赛的全部记录？将永久删除已提交的圈、事件与原始数据段，不可恢复；\s*其他场次与设置不受影响。/),
    ).toBeVisible();
    expect(api.requests.some((request) => request.method === "DELETE")).toBe(false);

    await user.click(within(confirmation).getByRole("button", { name: "取消" }));
    expect(within(detail).queryByRole("group", { name: "确认删除场次记录" })).not.toBeInTheDocument();
    expect(api.requests.some((request) => request.method === "DELETE")).toBe(false);
    expect(api.historySessions).toHaveLength(2);

    await user.click(within(detail).getByRole("button", { name: "删除本场记录" }));
    await user.click(within(detail).getByRole("button", { name: "确认删除" }));
    expect(
      await screen.findByText(
        "已删除比赛记录：巴林国际赛道 · 删除 1 个已提交圈、1 个事件、1 个原始段；已清除 0 个旧自动倍率范围并按剩余场次重建：扫描 0 场、可用 0 场、得到 0 个范围。清理 2 个实时计划版本。",
      ),
    ).toBeVisible();
    const deleteRequest = api.requests.find((request) => request.method === "DELETE");
    expect(deleteRequest?.path).toBe("/api/v1/history/session-stopped");
    expect(deleteRequest?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(deleteRequest?.body).toEqual({ confirmed: true });
    expect(api.historySessions.map((session) => session.id)).toEqual(["session-ended"]);
    expect(await screen.findByRole("heading", { name: "银石 · 正赛" })).toBeVisible();
    expect(screen.queryByRole("button", { name: /巴林国际赛道/ })).not.toBeInTheDocument();
  });

  it("正在记录的场次不提供删除入口并说明需先停止接收等待封存", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const active: SessionHistoryItemDto = {
      ...stoppedSession,
      id: "session-active",
      status: "Active",
      endedAt: null,
      complete: false,
      incompleteReason: null,
    };
    seed(api, [active]);
    renderApp("/history");
    const heading = await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" });
    const detail = heading.closest("section")!;
    expect(
      await within(detail).findByText("该场次正在记录中，不能删除；请先停止接收并等待场次封存。"),
    ).toBeVisible();
    expect(within(detail).queryByRole("button", { name: "删除本场记录" })).not.toBeInTheDocument();
    expect(within(detail).queryByRole("group", { name: "确认删除场次记录" })).not.toBeInTheDocument();
  });

  it("远端只读不显示删除入口且不发 DELETE", async () => {
    const api = new FakePitWallApi({ isHost: false, confirmed: true });
    seed(api, [stoppedSession]);
    renderApp("/history");
    const heading = await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" });
    const detail = heading.closest("section")!;
    expect(await within(detail).findByText("仅主机可删除场次记录；当前设备只读。")).toBeVisible();
    expect(within(detail).queryByRole("button", { name: "删除本场记录" })).not.toBeInTheDocument();
    expect(within(detail).queryByRole("button", { name: "确认删除" })).not.toBeInTheDocument();
    expect(api.requests.some((request) => request.method === "DELETE")).toBe(false);
  });
});
