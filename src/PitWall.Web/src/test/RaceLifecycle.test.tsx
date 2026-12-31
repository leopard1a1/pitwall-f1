import type { QueryClient } from "@tanstack/react-query";
import { act, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { TelemetryStatusDto } from "../api/contracts";
import { queryKeys } from "../api/queries";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

function raceStatus(
  base: TelemetryStatusDto,
  sessionType: string,
  sessionId: string,
  complete = false,
): TelemetryStatusDto {
  return {
    ...base,
    receiving: true,
    connectionState: "Connected",
    acceptedFrames: 12,
    lastValidAt: "2026-12-29T10:00:00Z",
    session: {
      sessionId,
      hasActiveSession: !complete,
      complete,
      trackName: "巴林国际赛道",
      sessionType,
      raceLength: "25%",
      totalLaps: 20,
      currentLap: 1,
      position: 3,
      lastLapMs: null,
      bestLapMs: null,
      tyreCompound: 17,
      tyreCompoundName: "C4",
      tyreAgeLaps: 1,
      fuelKg: 20,
      trackTemperatureC: 33,
      airTemperatureC: 24,
      weather: 0,
      safetyCarStatus: 0,
    },
  };
}

function pushTelemetry(
  api: FakePitWallApi,
  queryClient: QueryClient,
  status: TelemetryStatusDto,
) {
  api.telemetry = status;
  act(() => {
    queryClient.setQueryData(queryKeys.telemetry, status);
  });
}

async function waitForHostSettingsRequest(api: FakePitWallApi) {
  await waitFor(() =>
    expect(api.requests.some((request) => request.path === "/api/v1/host/settings")).toBe(true),
  );
}

describe("比赛开始与结束的页内联动", () => {
  it("冲刺赛/正赛开始按主机设置仅页内自动切换到实时视图，排位赛不触发且不出现对话框", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.settings = { ...api.settings, autoSwitchToLive: true };
    const { queryClient } = renderApp("/prepare");
    await screen.findByRole("heading", { level: 1, name: "比赛计划" });
    expect((await screen.findAllByText("已停止")).length).toBeGreaterThan(0);
    await waitForHostSettingsRequest(api);

    pushTelemetry(api, queryClient, raceStatus(api.telemetry, "排位", "qualifying-1"));
    expect(await screen.findByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
    expect(screen.queryByLabelText("自动切换提示")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("比赛开始提示")).not.toBeInTheDocument();

    pushTelemetry(api, queryClient, raceStatus(api.telemetry, "正赛", "race-1"));
    expect(await screen.findByText(/比赛开始，已自动切换到实时视图/)).toBeVisible();
    expect(await screen.findByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
    expect(screen.getByLabelText("自动切换提示")).toHaveTextContent("仅页内导航");
    expect(screen.getByLabelText("自动切换提示")).toHaveTextContent("未弹全屏、未抢系统焦点");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();

    // 同一场比赛内的后续遥测更新不会再次跳转或重复提示。
    pushTelemetry(api, queryClient, {
      ...raceStatus(api.telemetry, "正赛", "race-1"),
      session: {
        ...raceStatus(api.telemetry, "正赛", "race-1").session!,
        currentLap: 4,
      },
    });
    expect(screen.getAllByLabelText("自动切换提示")).toHaveLength(1);
    expect(screen.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
  });

  it("关闭自动切换后比赛开始只在原页面显示页内提示，可手动进入实时视图", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.settings = { ...api.settings, autoSwitchToLive: false };
    const { queryClient, user } = renderApp("/prepare");
    await screen.findByRole("heading", { level: 1, name: "比赛计划" });
    expect((await screen.findAllByText("已停止")).length).toBeGreaterThan(0);
    await waitForHostSettingsRequest(api);

    pushTelemetry(api, queryClient, raceStatus(api.telemetry, "冲刺赛", "race-2"));
    const prompt = await screen.findByLabelText("比赛开始提示");
    expect(prompt).toBeVisible();
    expect(prompt).toHaveTextContent("比赛已开始（冲刺赛）");
    expect(prompt).toHaveTextContent(/自动切换实时视图已关闭，当前停留在原页面/);
    expect(screen.getByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
    expect(screen.queryByLabelText("自动切换提示")).not.toBeInTheDocument();
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();

    await user.click(within(prompt).getByRole("link", { name: "进入实时视图" }));
    expect(await screen.findByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
    await waitFor(() => expect(screen.queryByLabelText("比赛开始提示")).not.toBeInTheDocument());
  });

  it("比赛正常结束时显示非阻断复盘入口，保留实时画面直至关闭，不强制跳转，新场次结束再次提示", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { queryClient, user } = renderApp("/live");
    await screen.findByRole("heading", { level: 1, name: "实时工程师" });
    expect((await screen.findAllByText("已停止")).length).toBeGreaterThan(0);

    pushTelemetry(api, queryClient, raceStatus(api.telemetry, "正赛", "race-1"));
    await waitFor(() => expect(screen.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible());
    pushTelemetry(api, queryClient, raceStatus(api.telemetry, "正赛", "race-1", true));

    const banner = await screen.findByLabelText("比赛结束提示");
    expect(banner).toHaveTextContent("比赛结束 · 查看复盘");
    expect(banner).toHaveTextContent("巴林国际赛道 · 正赛 已归档；实时画面保留，不会强制跳转。");
    const review = within(banner).getByRole("link", { name: "查看复盘" });
    expect(review).toHaveAttribute("href", "/data?section=records&view=history");
    expect(screen.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
    expect(screen.queryByRole("heading", { level: 1, name: "历史" })).not.toBeInTheDocument();

    await user.click(within(banner).getByRole("button", { name: "关闭提示" }));
    await waitFor(() => expect(screen.queryByLabelText("比赛结束提示")).not.toBeInTheDocument());
    expect(screen.getByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();

    pushTelemetry(api, queryClient, raceStatus(api.telemetry, "冲刺赛", "race-2", true));
    expect(await screen.findByLabelText("比赛结束提示")).toHaveTextContent("巴林国际赛道 · 冲刺赛");
  });
});
