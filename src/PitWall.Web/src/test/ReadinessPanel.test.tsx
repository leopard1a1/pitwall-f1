import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { describe, expect, it } from "vitest";
import { ReadinessPanel } from "../pages/ReadinessPanel";
import {
  usePreparationStore,
  type SetupReadinessState,
  type StrategyReadinessState,
} from "../state/preparationStore";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

function setupState(overrides: Partial<SetupReadinessState> = {}): SetupReadinessState {
  return {
    trackName: "巴林国际赛道",
    isWet: false,
    savedCurrent: true,
    savedVersionNumber: 1,
    savedVersionId: "setup-v1",
    setupId: "setup-chain",
    orientation: "Race",
    performanceSnapshotId: null,
    performanceLabel: "同性能开启；不引用车辆性能快照",
    performanceReady: true,
    samePerformance: "Enabled",
    ...overrides,
  };
}

function strategyState(overrides: Partial<StrategyReadinessState> = {}): StrategyReadinessState {
  return {
    trackName: "巴林国际赛道",
    raceKind: "Race",
    raceLength: "Percent25",
    isWet: false,
    samePerformance: "Enabled",
    savedCurrent: true,
    savedVersionNumber: 1,
    savedVersionId: "strategy-v1",
    strategyId: "strategy-chain",
    totalLaps: 20,
    performanceSnapshotId: null,
    performanceLabel: "同性能开启；不引用车辆性能快照",
    performanceReady: true,
    ...overrides,
  };
}

function connectedApi(isHost = true): FakePitWallApi {
  const api = new FakePitWallApi({ isHost, confirmed: true });
  api.telemetry = {
    ...api.telemetry,
    receiving: true,
    connectionState: "Connected",
    acceptedFrames: 12,
    lastValidAt: "2026-12-29T12:00:00Z",
  };
  return api;
}

function renderPanel(isHost = true) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: Number.POSITIVE_INFINITY } },
  });
  const user = userEvent.setup();
  const view = render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter>
        <ReadinessPanel isHost={isHost} csrfToken="test-csrf" />
      </MemoryRouter>
    </QueryClientProvider>,
  );
  return { ...view, user, queryClient };
}

describe("就绪检查", () => {
  it("所有阻断项满足时显示保存就绪与等待比赛，AI/语音仅提示且没有开始比赛按钮", async () => {
    const api = connectedApi(true);
    usePreparationStore.setState({ setup: setupState(), strategy: strategyState() });
    const { user } = renderPanel(true);

    expect(await screen.findByText("保存就绪 · 等待游戏进入冲刺赛或正赛")).toBeVisible();
    expect(screen.getByText("保存就绪")).toBeVisible();
    const panel = screen.getByRole("region", { name: "就绪检查" });
    expect(within(panel).getByText(/已连接并收到有效游戏数据/)).toBeVisible();
    expect(within(panel).getByText("调教已保存 · 版本 1（巴林国际赛道 · 干地）。")).toBeVisible();
    expect(within(panel).getByText("策略已保存 · 版本 1（巴林国际赛道 · 正赛 · 25%）。")).toBeVisible();
    expect(await within(panel).findByText(/未配置工程师 AI；内置算法继续工作；AI 不阻断就绪。/)).toBeVisible();
    expect(within(panel).getByText(/语音能力尚未实现；不影响本地调教、策略与就绪（非必需）。/)).toBeVisible();
    expect(await within(panel).findByText(/已开启：冲刺赛或正赛开始时仅页内跳转实时视图/)).toBeVisible();
    expect(within(panel).getByRole("link", { name: "前往实时" })).toHaveAttribute("href", "/live");
    expect(within(panel).getByRole("link", { name: "前往确认" })).toHaveAttribute("href", "/setup");
    expect(within(panel).getByRole("link", { name: "统一条件" })).toHaveAttribute("href", "/plan?view=strategy");
    expect(within(panel).getByRole("link", { name: "检查性能引用" })).toHaveAttribute("href", "/plan?view=strategy");
    expect(within(panel).getByRole("link", { name: "前往调教" })).toHaveAttribute("href", "/setup");
    expect(within(panel).getByRole("link", { name: "前往策略" })).toHaveAttribute("href", "/plan?view=strategy");
    expect(within(panel).getByRole("link", { name: "配置 AI" })).toHaveAttribute("href", "/data?section=ai&view=model");
    expect(within(panel).getByRole("link", { name: "查看语音设置" })).toHaveAttribute("href", "/data?section=ai&view=voice");
    expect(within(panel).getByRole("link", { name: "打开连接设置" })).toHaveAttribute("href", "/data?section=connection");
    expect(within(panel).getAllByRole("button").map((button) => button.textContent)).toEqual(["保存就绪方案"]);
    expect(within(panel).queryByRole("button", { name: /开始比赛|发送到游戏/ })).not.toBeInTheDocument();
    await user.click(within(panel).getByRole("button", { name: "保存就绪方案" }));
    expect(
      await within(panel).findByText("就绪方案已保存为修订 1；PitWall 不向游戏发送任何指令。"),
    ).toBeVisible();
    const saveRequest = api.requests.find((request) => request.path === "/api/v1/preparation/ready");
    expect(saveRequest?.method).toBe("POST");
    expect(saveRequest?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(saveRequest?.body).toMatchObject({
      game: "F1_25",
      trackName: "巴林国际赛道",
      raceKind: "Race",
      raceLength: "Percent25",
      totalLaps: 20,
      isWet: false,
      samePerformance: "Enabled",
      performanceSnapshotId: null,
      setupVersionId: "setup-v1",
      strategyVersionId: "strategy-v1",
      confirmed: true,
    });
    expect(await within(panel).findByText(/已保存就绪方案 · 修订 1/)).toBeVisible();

    act(() => {
      usePreparationStore.setState({
        setup: setupState(),
        strategy: strategyState({ savedCurrent: false, savedVersionNumber: 1 }),
      });
    });
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "就绪已失效：当前策略已保存且未过期。请补齐后重新确认。",
    );
    expect(await screen.findByText("尚未就绪 · 1 项待补齐")).toBeVisible();
    expect(screen.getByText("已保存版本 1，但当前输入已变化；需重新生成并保存。")).toBeVisible();
    expect(screen.queryByText("保存就绪 · 等待游戏进入冲刺赛或正赛")).not.toBeInTheDocument();

    act(() => {
      usePreparationStore.setState({
        setup: setupState(),
        strategy: strategyState({ savedCurrent: true, savedVersionNumber: 2 }),
      });
    });
    expect(await screen.findByText("保存就绪 · 等待游戏进入冲刺赛或正赛")).toBeVisible();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByText("策略已保存 · 版本 2（巴林国际赛道 · 正赛 · 25%）。")).toBeVisible();
  });

  it("未连接、同性能未确认、条件不一致与未保存策略分别列为待补齐并提供跳转", async () => {
    const api = connectedApi(true);
    api.telemetry = { ...api.telemetry, receiving: false, connectionState: "Stopped", acceptedFrames: 0 };
    usePreparationStore.setState({
      setup: setupState({ trackName: "银石" }),
      strategy: strategyState({ samePerformance: "Unconfirmed", savedCurrent: false, savedVersionNumber: null }),
    });
    renderPanel(true);

    expect(await screen.findByText("尚未就绪 · 4 项待补齐")).toBeVisible();
    const panel = screen.getByRole("region", { name: "就绪检查" });
    expect(await within(panel).findByText("尚未开始接收游戏数据。")).toBeVisible();
    expect(within(panel).getByText(/策略同性能未确认；请明确选择开启（系统不会代选）。/)).toBeVisible();
    expect(
      within(panel).getByText(
        "当前共享赛道：巴林国际赛道；调教：银石 · 干地；策略：巴林国际赛道 · 干地。请统一条件后重新生成并保存。",
      ),
    ).toBeVisible();
    expect(within(panel).getByText("当前策略尚未保存为版本；请先生成并保存。")).toBeVisible();
    expect(within(panel).getByRole("link", { name: "前往实时" })).toHaveAttribute("href", "/live");
    expect(within(panel).getByRole("link", { name: "前往确认" })).toHaveAttribute("href", "/plan?view=strategy");
    expect(within(panel).getByRole("link", { name: "统一条件" })).toHaveAttribute("href", "/setup");
    expect(within(panel).getByRole("link", { name: "前往策略" })).toHaveAttribute("href", "/plan?view=strategy");
    expect(screen.queryByText("保存就绪 · 等待游戏进入冲刺赛或正赛")).not.toBeInTheDocument();
    // A first failure without a prior ready state must not claim readiness was invalidated.
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("车辆性能引用缺失阻断就绪；远端不显示主机设置链接", async () => {
    connectedApi(false);
    usePreparationStore.setState({
      setup: setupState({
        samePerformance: "Disabled",
        performanceReady: false,
        performanceLabel: "同性能关闭但缺少车辆性能快照（需在车库保存并选中）",
      }),
      strategy: strategyState(),
    });
    renderPanel(false);

    expect(await screen.findByText("尚未就绪 · 1 项待补齐")).toBeVisible();
    const panel = screen.getByRole("region", { name: "就绪检查" });
    expect(within(panel).getByText(/调教：同性能关闭但缺少车辆性能快照（需在车库保存并选中）；策略：同性能开启/)).toBeVisible();
    expect(within(panel).getByText(/仅主机可读取自动切换设置；当前设备只读（非必需）。/)).toBeVisible();
    expect(within(panel).queryByRole("link", { name: "配置 AI" })).not.toBeInTheDocument();
    expect(within(panel).queryByRole("link", { name: "查看语音设置" })).not.toBeInTheDocument();
    expect(within(panel).queryByRole("link", { name: "打开连接设置" })).not.toBeInTheDocument();
  });

  it("真实工作台保存调教与策略后就绪，修改输入立即失效，重新保存后恢复", async () => {
    const api = connectedApi(true);
    const { user } = renderApp("/prepare");
    const tabs = () => screen.getByRole("navigation", { name: "计划分区" });
    const readinessTab = () => within(tabs()).getByRole("button", { name: "就绪检查" });
    const strategyTab = () => within(tabs()).getByRole("button", { name: "比赛策略" });

    const panel = await screen.findByRole("region", { name: "就绪检查" });
    expect(await within(panel).findByText(/尚未就绪 · \d+ 项待补齐/)).toBeVisible();
    // 初始停留在计划页时只挂载策略工作台，调教输入尚未从独立调教页载入。
    expect(within(panel).getByText("调教工作台输入尚未加载。")).toBeVisible();
    expect(await within(panel).findByText("当前策略尚未保存为版本；请先生成并保存。")).toBeVisible();

    await user.click(screen.getByRole("link", { name: "调教" }));
    expect(await screen.findByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
    await user.click(screen.getByRole("button", { name: "生成调教建议" }));
    await screen.findByRole("table", { name: "调教建议明细与依据" });
    await user.click(screen.getByRole("button", { name: "保存为新版本" }));
    await within(screen.getByRole("region", { name: "调教生成与版本" })).findByText(/已保存 .*版本 1/);
    await user.click(screen.getByRole("link", { name: "计划" }));
    expect(await screen.findByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
    await user.click(readinessTab());
    const afterSetup = await screen.findByRole("region", { name: "就绪检查" });
    expect(await within(afterSetup).findByText("尚未就绪 · 1 项待补齐")).toBeVisible();
    expect(within(afterSetup).getByText("调教已保存 · 版本 1（巴林国际赛道 · 干地）。")).toBeVisible();

    await user.click(strategyTab());
    await user.click(screen.getByRole("button", { name: "生成主/备选策略" }));
    await screen.findByRole("article", { name: "主方案" });
    await user.click(screen.getByRole("button", { name: "保存为新策略版本" }));
    await within(screen.getByRole("region", { name: "比赛策略与主/备选" })).findByText(/已保存 .*版本 1/);
    await user.click(readinessTab());
    expect(await within(screen.getByRole("region", { name: "就绪检查" })).findByText("保存就绪 · 等待游戏进入冲刺赛或正赛")).toBeVisible();

    await user.click(strategyTab());
    await user.selectOptions(screen.getByLabelText("风险偏好"), "Aggressive");
    await user.click(readinessTab());
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "就绪已失效：当前策略已保存且未过期。请补齐后重新确认。",
    );
    const invalidated = await screen.findByRole("region", { name: "就绪检查" });
    expect(await within(invalidated).findByText("尚未就绪 · 1 项待补齐")).toBeVisible();
    expect(within(invalidated).getByText("已保存版本 1，但当前输入已变化；需重新生成并保存。")).toBeVisible();

    await user.click(strategyTab());
    expect(screen.getByLabelText("风险偏好")).toHaveValue("Aggressive");
    await user.click(screen.getByRole("button", { name: "生成主/备选策略" }));
    await screen.findByRole("article", { name: "主方案" });
    await user.click(screen.getByRole("button", { name: "保存为新策略版本" }));
    await within(screen.getByRole("region", { name: "比赛策略与主/备选" })).findByText(/已保存 .*版本 2/);
    await user.click(readinessTab());
    await waitFor(() => expect(screen.queryByRole("alert")).not.toBeInTheDocument());
    expect(await within(screen.getByRole("region", { name: "就绪检查" })).findByText("保存就绪 · 等待游戏进入冲刺赛或正赛")).toBeVisible();
    expect(api.telemetry.connectionState).toBe("Connected");
  }, 20_000);
});
