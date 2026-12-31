import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { FakePitWallApi, makeTelemetrySupport } from "./fakes";
import { renderApp } from "./renderApp";

describe("确认后的外壳与设置", () => {
  it("展示全站外壳、未知上下文、非官方页脚与未连接 AI 的工程师面板", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    renderApp("/");

    expect(await screen.findByRole("heading", { level: 1, name: "总览" })).toBeVisible();
    const nav = screen.getByRole("navigation", { name: "主导航" });
    const navLinks = within(nav).getAllByRole("link");
    expect(navLinks).toHaveLength(7);
    expect(navLinks.map((link) => link.getAttribute("aria-label"))).toEqual([
      "总览",
      "调教",
      "赛道",
      "计划",
      "实时",
      "数据",
      "声明与帮助",
    ]);
    expect(within(nav).getByRole("link", { name: "总览" })).toHaveAttribute("aria-current", "page");
    expect(screen.getByText("非官方粉丝工具 · DeepSeek Harness 辅助生成")).toBeVisible();
    expect(screen.getByRole("link", { name: "免责声明" })).toHaveAttribute("href", "/help");
    expect(screen.getAllByText("已停止").length).toBeGreaterThan(0);
    expect(screen.getByRole("complementary", { name: "工程师面板" })).toBeInTheDocument();
    expect(screen.getByText("未连接 AI")).toBeVisible();
    expect(screen.getByText("内置算法继续工作")).toBeInTheDocument();
    expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
  });

  it("远程关于页进入声明与帮助，只读完整声明且隐藏主机设置分区", async () => {
    new FakePitWallApi({ isHost: false, confirmed: true });
    renderApp("/settings?section=about");

    expect(await screen.findByRole("heading", { level: 1, name: "声明与帮助" })).toBeVisible();
    expect(await screen.findByText("PitWall 使用与免责声明")).toBeVisible();
    expect(screen.getByText(/7\. 数据与责任/)).toBeVisible();
    expect(screen.queryByRole("link", { name: "游戏与连接" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "AI 模型" })).not.toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "主机设置入口" })).not.toBeInTheDocument();
    expect(screen.queryByText(/DEV.*开发占位/)).not.toBeInTheDocument();
  });

  it("主机设置保存采用 revision，成功后更新界面", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/data?section=connection");

    const game = await screen.findByLabelText("默认游戏");
    await user.selectOptions(game, "F1_24");
    const tyreTolerance = screen.getByLabelText("轮胎年龄容差（圈）");
    await user.clear(tyreTolerance);
    await user.type(tyreTolerance, "5");
    await user.click(screen.getByRole("button", { name: "保存设置" }));

    expect(await screen.findByText("设置已保存到主机数据目录。")).toBeVisible();
    const put = api.requests.find((request) => request.method === "PUT");
    expect(put?.body).toMatchObject({ revision: 1, defaultGame: "F1_24", webPort: 8710, telemetryPort: 20777 });
    expect(put?.body).toMatchObject({
      racePlanThresholds: {
        tyreAgeTolerance: 5,
        pitWindowMargin: 1,
        fuelReserveMarginKg: 0.5,
        paceDeviationMinSamples: 3,
        paceDeviationToleranceSeconds: 0.75,
        fuelMinSamples: 2,
        fuelSampleWindow: 5,
        fuelSampleMaxKgPerLap: 10,
      },
    });
    await waitFor(() => expect(screen.getByText("修订号 2")).toBeVisible());
  });

  it("主机可手动修改网页与游戏数据端口，并保存后请求重启本机服务", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/data?section=connection");

    const webPort = await screen.findByLabelText("网页访问端口（TCP）");
    const telemetryPort = screen.getByLabelText("游戏数据端口（UDP）");
    expect(webPort).toHaveValue(8710);
    expect(telemetryPort).toHaveValue(20777);
    await user.clear(webPort);
    await user.type(webPort, "8711");
    await user.clear(telemetryPort);
    await user.type(telemetryPort, "20779");
    await user.click(screen.getByRole("button", { name: "保存设置" }));

    expect(await screen.findByText(/网页端口将在重启本机服务后生效/)).toBeVisible();
    const put = api.requests.find((request) => request.method === "PUT");
    expect(put?.body).toMatchObject({ webPort: 8711, telemetryPort: 20779 });
    expect(api.settings.webPort).toBe(8711);
    expect(api.settings.telemetryPort).toBe(20779);

    await user.click(screen.getByRole("button", { name: "保存并重启本机服务" }));
    expect(await screen.findByText(/本机服务正在重启/)).toBeVisible();
    expect(
      api.requests.some(
        (request) => request.method === "POST" && request.path === "/api/v1/system/restart",
      ),
    ).toBe(true);
  });

  it("本地方案在顶栏、游戏通道、总览和数据设置中同源显示且不伪装成实时连接", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.telemetry = {
      ...api.telemetry,
      receiving: true,
      game: "F1_24",
      connectionState: "Connected",
      lastValidAt: "2026-12-29T10:00:00Z",
    };
    const { user } = renderApp("/");

    expect(await screen.findByRole("heading", { level: 1, name: "总览" })).toBeVisible();
    expect((await screen.findAllByText("F1 24 · 本地方案")).length).toBeGreaterThan(0);
    expect(screen.getAllByText("该游戏未启用实时遥测").length).toBeGreaterThan(0);
    expect(screen.getByText(/游戏通道/)).toBeInTheDocument();
    expect(screen.queryByText("接收中")).not.toBeInTheDocument();
    expect(screen.queryByText("监听等待")).not.toBeInTheDocument();
    expect(screen.getAllByText(/不会作为有效遥测解析/).length).toBeGreaterThan(0);
    expect(api.telemetry.game).toBe("F1_24");

    await user.click(screen.getByRole("link", { name: "数据" }));
    const select = await screen.findByLabelText("默认游戏");
    expect(within(select).getByRole("option", { name: "F1 25 · 实时遥测" })).toBeInTheDocument();
    expect(within(select).getByRole("option", { name: "F1 24 · 本地方案" })).toBeInTheDocument();
    expect(within(select).getByRole("option", { name: "F1 23 · 实时遥测" })).toBeInTheDocument();
  });

  it("测试晋升后的实时遥测标签与连接状态随同一支持列表变化", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.bootstrap.telemetryGames = makeTelemetrySupport(["F1_23"]);
    api.telemetry = {
      ...api.telemetry,
      receiving: true,
      game: "F1_23",
      connectionState: "Connected",
      lastValidAt: "2026-12-29T10:00:00Z",
    };
    renderApp("/");

    expect((await screen.findAllByText("F1 23 · 实时遥测")).length).toBeGreaterThan(0);
    expect(screen.getAllByText("接收中").length).toBeGreaterThan(0);
    expect(screen.queryByText("该游戏未启用实时遥测")).not.toBeInTheDocument();
    expect(api.bootstrap.telemetryGames.find((item) => item.game === "F1_24")?.liveTelemetryEnabled).toBe(false);
  });

  it("主机数据与备份页显示占用明细、打开目录操作与手动备份恢复步骤", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/data?section=backup");

    expect(await screen.findByRole("heading", { name: "数据与备份" })).toBeVisible();
    expect(await screen.findByText("C:\\PitWall\\data")).toBeVisible();
    expect(screen.getByText(/3\.0 MB · 12 个文件/)).toBeVisible();
    const usage = screen.getByRole("list", { name: "数据目录占用明细" });
    expect(usage).toHaveTextContent("比赛记录：2.0 MB · 8 个文件");
    expect(usage).toHaveTextContent("设置：1.0 MB · 4 个文件");
    const guide = screen.getByRole("region", { name: "备份与恢复说明" });
    expect(guide).toHaveTextContent("从托盘菜单退出 PitWall");
    expect(guide).toHaveTextContent("不要删除或覆盖唯一的现有副本");
    expect(guide).toHaveTextContent("另存为保险副本");
    expect(guide).toHaveTextContent("不提供自动备份或一键还原");

    await user.click(screen.getByRole("button", { name: "打开数据目录" }));
    expect(await screen.findByText(/已请求系统文件管理器打开数据目录/)).toBeVisible();
    expect(api.openedDataDirectory).toBe("C:\\PitWall\\data");
    expect(
      api.requests.some(
        (request) =>
          request.method === "POST" && request.path === "/api/v1/host/data-directory/open",
      ),
    ).toBe(true);
  });

  it("主机可从实时页开始和停止接收，状态来自服务端并标明测试源", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/live");

    await user.click(await screen.findByRole("button", { name: "开始接收" }));
    expect(await screen.findByRole("button", { name: "停止接收" })).toBeVisible();
    expect(screen.getAllByText("监听等待").length).toBeGreaterThan(0);
    expect(screen.getByText(/测试源数据/)).toBeVisible();
    const start = api.requests.find((request) => request.path.endsWith("/telemetry/start"));
    expect(start?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");

    await user.click(screen.getByRole("button", { name: "停止接收" }));
    expect(await screen.findByRole("button", { name: "开始接收" })).toBeVisible();
    expect(api.requests.some((request) => request.path.endsWith("/telemetry/stop"))).toBe(true);
  });

  it("进行中场次停止接收必须在页内确认且不会伪装成正常结束", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.telemetry = {
      ...api.telemetry,
      receiving: true,
      connectionState: "Connected",
      acceptedFrames: 12,
      lastValidAt: "2026-12-29T10:00:00Z",
      session: {
        sessionId: "session-1",
        hasActiveSession: true,
        complete: false,
        trackName: "上海国际赛车场",
        sessionType: "正赛",
        raceLength: "50%",
        totalLaps: 20,
        currentLap: 3,
        position: 4,
        lastLapMs: 91_234,
        bestLapMs: 91_234,
        tyreCompound: 17,
        tyreCompoundName: "C4",
        tyreAgeLaps: 4,
        fuelKg: 18.4,
        trackTemperatureC: 33,
        airTemperatureC: 24,
        weather: 3,
        safetyCarStatus: 0,
      },
    };
    const { user } = renderApp("/live");

    await user.click(await screen.findByRole("button", { name: "停止接收" }));
    const confirm = await screen.findByRole("alertdialog", { name: "确认停止接收" });
    expect(confirm).toHaveTextContent("未完成（手动停止）");
    expect(api.requests.some((request) => request.path.endsWith("/telemetry/stop"))).toBe(false);
    await user.click(within(confirm).getByRole("button", { name: "继续接收" }));
    expect(screen.queryByRole("alertdialog", { name: "确认停止接收" })).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "停止接收" }));
    await user.click(await screen.findByRole("button", { name: "确认停止并封存场次" }));
    expect(await screen.findByText("已封存 · 未完成")).toBeVisible();
    expect(api.requests.some((request) => request.path.endsWith("/telemetry/stop"))).toBe(true);
  });
});
