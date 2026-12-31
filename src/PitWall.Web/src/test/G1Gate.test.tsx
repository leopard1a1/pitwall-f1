import { act, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { TelemetryStatusDto } from "../api/contracts";
import { useUiStore } from "../state/uiStore";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

const sevenPages = [
  { label: "总览", h1: "总览" },
  { label: "调教", h1: "调教工作台" },
  { label: "赛道", h1: "赛道情报" },
  { label: "计划", h1: "比赛计划" },
  { label: "实时", h1: "实时工程师" },
  { label: "数据", h1: "数据与设置" },
  { label: "声明与帮助", h1: "声明与帮助" },
] as const;

function availableAiApi(): FakePitWallApi {
  const api = new FakePitWallApi({ isHost: true, confirmed: true });
  api.aiStatus = {
    mode: "Local",
    baseUrl: "http://127.0.0.1:11434/v1",
    model: "qwen-test",
    timeoutSeconds: 30,
    revision: 1,
    hasApiKey: false,
    state: "Available",
    message: null,
  };
  return api;
}

describe("G1 七页外壳与全局入口", () => {
  it("七个一级导航全部存在，/ 激活总览，并可依次切换七页", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/");

    expect(await screen.findByRole("heading", { level: 1, name: "总览" })).toBeVisible();
    const nav = screen.getByRole("navigation", { name: "主导航" });
    const navLinks = within(nav).getAllByRole("link");
    expect(navLinks).toHaveLength(7);
    expect(navLinks.map((link) => link.getAttribute("aria-label"))).toEqual(
      sevenPages.map((page) => page.label),
    );
    expect(within(nav).getByRole("link", { name: "总览" })).toHaveAttribute("aria-current", "page");

    for (const page of sevenPages.slice(1)) {
      await user.click(within(nav).getByRole("link", { name: page.label }));
      expect(await screen.findByRole("heading", { level: 1, name: page.h1 })).toBeVisible();
      expect(within(nav).getByRole("link", { name: page.label })).toHaveAttribute(
        "aria-current",
        "page",
      );
    }

    await user.click(within(nav).getByRole("link", { name: "总览" }));
    expect(await screen.findByRole("heading", { level: 1, name: "总览" })).toBeVisible();
    expect(within(nav).getByRole("link", { name: "总览" })).toHaveAttribute("aria-current", "page");
  });
});

const redirectCases = [
  { route: "/prepare?view=setup", h1: "调教工作台", region: "调教生成与版本" },
  { route: "/prepare", h1: "比赛计划", region: "就绪检查", planTab: "就绪检查" },
  {
    route: "/prepare?view=strategy",
    h1: "比赛计划",
    region: "比赛策略与主/备选",
    planTab: "比赛策略",
  },
  { route: "/settings?section=connection", h1: "数据与设置", dataTab: "游戏与连接", h2: "游戏与连接" },
  { route: "/settings", h1: "数据与设置", dataTab: "游戏与连接", h2: "游戏与连接" },
  {
    route: "/settings?section=ai",
    h1: "数据与设置",
    dataTab: "AI 与语音",
    subNav: { name: "AI 与语音分区", label: "AI 模型" },
    h2: "AI 模型",
  },
  {
    route: "/settings?section=voice",
    h1: "数据与设置",
    dataTab: "AI 与语音",
    subNav: { name: "AI 与语音分区", label: "语音与按键" },
    h2: "语音与按键",
  },
  {
    route: "/settings?section=data",
    h1: "数据与设置",
    dataTab: "项目与备份",
    h2: "数据与备份",
  },
  { route: "/settings?section=about", h1: "声明与帮助" },
  {
    route: "/history",
    h1: "历史",
    dataTab: "记录与车库",
    subNav: { name: "记录与车库分区", label: "历史与复盘" },
  },
  {
    route: "/garage",
    h1: "车库",
    dataTab: "记录与车库",
    subNav: { name: "记录与车库分区", label: "车库" },
  },
  {
    route: "/profile",
    h1: "我的驾驶",
    dataTab: "记录与车库",
    subNav: { name: "记录与车库分区", label: "驾驶画像" },
  },
  {
    route: "/records",
    h1: "对话与提案记录",
    dataTab: "记录与车库",
    subNav: { name: "记录与车库分区", label: "AI 对话与提案" },
  },
] as const;

describe("G1 旧地址重定向", () => {
  it.each(redirectCases)("$route 重定向到对应新页面", async (item) => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    renderApp(item.route);

    expect(await screen.findByRole("heading", { level: 1, name: item.h1 })).toBeVisible();
    if ("region" in item && item.region) {
      expect(await screen.findByRole("region", { name: item.region })).toBeVisible();
    }
    if ("planTab" in item && item.planTab) {
      const tabs = await screen.findByRole("navigation", { name: "计划分区" });
      expect(within(tabs).getByRole("button", { name: item.planTab })).toHaveAttribute(
        "aria-current",
        "page",
      );
    }
    if ("dataTab" in item && item.dataTab) {
      const nav = await screen.findByRole("navigation", { name: "数据分区" });
      expect(within(nav).getByRole("link", { name: item.dataTab })).toHaveAttribute(
        "aria-current",
        "page",
      );
    }
    if ("subNav" in item && item.subNav) {
      const nav = await screen.findByRole("navigation", { name: item.subNav.name });
      expect(within(nav).getByRole("link", { name: item.subNav.label })).toHaveAttribute(
        "aria-current",
        "page",
      );
    }
    if ("h2" in item && item.h2) {
      expect(await screen.findByRole("heading", { name: item.h2 })).toBeVisible();
    }
  });
});

const telemetryStates: Array<{ name: string; status: Partial<TelemetryStatusDto> }> = [
  { name: "已停止", status: { receiving: false, connectionState: "Stopped" } },
  { name: "监听等待", status: { receiving: true, connectionState: "Waiting" } },
  { name: "接收中", status: { receiving: true, connectionState: "Connected" } },
  { name: "数据中断", status: { receiving: true, connectionState: "Interrupted" } },
  {
    name: "该游戏未启用实时遥测",
    status: { receiving: true, connectionState: "Connected", game: "F1_24" },
  },
];

describe("G1 连接五态", () => {
  it.each(telemetryStates)("顶栏与实时页统一显示“$name”", async ({ name, status }) => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.telemetry = { ...api.telemetry, ...status };
    const { user } = renderApp("/");

    expect(await screen.findByRole("heading", { level: 1, name: "总览" })).toBeVisible();
    expect((await screen.findAllByLabelText(`数据连接状态：${name}`)).length).toBeGreaterThan(0);

    const nav = screen.getByRole("navigation", { name: "主导航" });
    await user.click(within(nav).getByRole("link", { name: "实时" }));
    expect(await screen.findByRole("heading", { level: 1, name: "实时工程师" })).toBeVisible();
    expect(await screen.findByRole("heading", { level: 2, name })).toBeVisible();
  });
});

describe("G1 全局 AI 工程师入口", () => {
  it("顶栏入口可打开与关闭，打开后焦点进入面板，Esc 关闭并把焦点还给入口", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/");
    expect(await screen.findByRole("heading", { level: 1, name: "总览" })).toBeVisible();
    expect(screen.getByRole("complementary", { name: "工程师面板" })).toBeVisible();

    await user.click(screen.getByRole("button", { name: "关闭 AI 工程师" }));
    expect(useUiStore.getState().engineerCollapsed).toBe(true);
    expect(screen.queryByRole("complementary", { name: "工程师面板" })).not.toBeInTheDocument();

    const openButton = screen.getByRole("button", { name: "打开 AI 工程师" });
    expect(openButton).toHaveAttribute("aria-expanded", "false");
    await user.click(openButton);
    const panel = await screen.findByRole("complementary", { name: "工程师面板" });
    await waitFor(() => expect(panel).toHaveFocus());
    const closeButton = screen.getByRole("button", { name: "关闭 AI 工程师" });
    expect(closeButton).toHaveAttribute("aria-expanded", "true");

    await user.click(closeButton);
    expect(useUiStore.getState().engineerCollapsed).toBe(true);
    expect(screen.queryByRole("complementary", { name: "工程师面板" })).not.toBeInTheDocument();

    const reopenButton = screen.getByRole("button", { name: "打开 AI 工程师" });
    await user.click(reopenButton);
    const reopened = await screen.findByRole("complementary", { name: "工程师面板" });
    await waitFor(() => expect(reopened).toHaveFocus());
    await user.keyboard("{Escape}");
    await waitFor(() => expect(useUiStore.getState().engineerCollapsed).toBe(true));
    expect(screen.queryByRole("complementary", { name: "工程师面板" })).not.toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole("button", { name: "打开 AI 工程师" })).toHaveFocus());
  });

  it("打开后切换七页保持打开且面板内容与草稿不重建；关闭后切页不自动打开", async () => {
    const api = availableAiApi();
    api.aiChatResponse = {
      answer: "跨页保留的回答",
      evidenceIds: ["telemetry.connection"],
      model: "qwen-test",
      usedFallback: false,
      state: "Available",
      generatedAt: "2026-12-29T12:00:00Z",
      error: null,
    };
    const { user } = renderApp("/");

    const question = await screen.findByLabelText("向工程师提问");
    await user.type(question, "第一问");
    await user.click(screen.getByRole("button", { name: "发送" }));
    expect(await screen.findByText("跨页保留的回答")).toBeVisible();
    await user.type(question, "跨页草稿");

    const panel = screen.getByRole("complementary", { name: "工程师面板" });
    const nav = screen.getByRole("navigation", { name: "主导航" });
    for (const page of sevenPages) {
      await user.click(within(nav).getByRole("link", { name: page.label }));
      expect(await screen.findByRole("heading", { level: 1, name: page.h1 })).toBeVisible();
      expect(screen.getByRole("complementary", { name: "工程师面板" })).toBe(panel);
      expect(screen.getByLabelText("向工程师提问")).toBe(question);
      expect(question).toHaveValue("跨页草稿");
      expect(screen.getByText("跨页保留的回答")).toBeVisible();
    }

    await user.click(screen.getByRole("button", { name: "关闭 AI 工程师" }));
    expect(useUiStore.getState().engineerCollapsed).toBe(true);
    for (const page of sevenPages.slice(1, 5)) {
      await user.click(within(nav).getByRole("link", { name: page.label }));
      expect(await screen.findByRole("heading", { level: 1, name: page.h1 })).toBeVisible();
      expect(useUiStore.getState().engineerCollapsed).toBe(true);
      expect(screen.queryByRole("complementary", { name: "工程师面板" })).not.toBeInTheDocument();
      expect(screen.getByRole("button", { name: "打开 AI 工程师" })).toHaveAttribute(
        "aria-expanded",
        "false",
      );
    }
  });

  it("未配置 AI 时顶栏入口仍可打开面板，但不提供聊天输入", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/");

    const panel = await screen.findByRole("complementary", { name: "工程师面板" });
    expect(within(panel).getByText("未连接 AI")).toBeVisible();
    expect(within(panel).getByText("内置算法继续工作")).toBeVisible();
    expect(within(panel).queryByRole("textbox")).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "关闭 AI 工程师" }));
    expect(useUiStore.getState().engineerCollapsed).toBe(true);
    await user.click(screen.getByRole("button", { name: "打开 AI 工程师" }));
    const reopened = await screen.findByRole("complementary", { name: "工程师面板" });
    expect(reopened).toBeVisible();
    expect(within(reopened).queryByRole("textbox")).not.toBeInTheDocument();

    const nav = screen.getByRole("navigation", { name: "主导航" });
    await user.click(within(nav).getByRole("link", { name: "调教" }));
    expect(await screen.findByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
    expect(screen.getByRole("complementary", { name: "工程师面板" })).toBe(reopened);
    expect(within(reopened).queryByRole("textbox")).not.toBeInTheDocument();
  });

  it("切换页面不中断进行中的回答，返回后仍追加到同一面板", async () => {
    const api = availableAiApi();
    let release!: () => void;
    api.aiChatGate = new Promise<void>((resolve) => {
      release = resolve;
    });
    api.aiChatResponse = {
      answer: "跨页进行中的回答",
      evidenceIds: ["telemetry.connection"],
      model: "qwen-test",
      usedFallback: false,
      state: "Available",
      generatedAt: "2026-12-29T12:00:00Z",
      error: null,
    };
    const { user } = renderApp("/");
    const question = await screen.findByLabelText("向工程师提问");
    await user.type(question, "请保持这个回答继续生成");
    await user.click(screen.getByRole("button", { name: "发送" }));
    expect(await screen.findByRole("button", { name: "正在思考…" })).toBeDisabled();

    const panel = screen.getByRole("complementary", { name: "工程师面板" });
    const nav = screen.getByRole("navigation", { name: "主导航" });
    await user.click(within(nav).getByRole("link", { name: "计划" }));
    expect(await screen.findByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
    expect(screen.getByRole("complementary", { name: "工程师面板" })).toBe(panel);
    expect(within(panel).getByText("请保持这个回答继续生成")).toBeVisible();
    expect(within(panel).getByRole("button", { name: "正在思考…" })).toBeDisabled();

    act(() => release());
    expect(await within(panel).findByText("跨页进行中的回答")).toBeVisible();
    expect(within(panel).getByRole("button", { name: "发送" })).toBeDisabled();
  });

  it("多页提问携带当前页面名称", async () => {
    const api = availableAiApi();
    const { user } = renderApp("/");
    const nav = await screen.findByRole("navigation", { name: "主导航" });
    const checks = [
      { label: "总览", h1: "总览", page: "总览" },
      { label: "调教", h1: "调教工作台", page: "调教" },
      { label: "计划", h1: "比赛计划", page: "计划" },
      { label: "实时", h1: "实时工程师", page: "实时" },
    ] as const;

    for (const item of checks) {
      if (item.label !== "总览") {
        await user.click(within(nav).getByRole("link", { name: item.label }));
        expect(await screen.findByRole("heading", { level: 1, name: item.h1 })).toBeVisible();
      }
      const answer = `回答-${item.page}`;
      api.aiChatResponse = {
        answer,
        evidenceIds: ["telemetry.connection"],
        model: "qwen-test",
        usedFallback: false,
        state: "Available",
        generatedAt: "2026-12-29T12:00:00Z",
        error: null,
      };
      const question = await screen.findByLabelText("向工程师提问");
      await user.type(question, `问题-${item.page}`);
      await user.click(screen.getByRole("button", { name: "发送" }));
      expect(await screen.findByText(answer)).toBeVisible();
      const sent = api.requests.filter((request) => request.path === "/api/v1/ai/chat").at(-1);
      expect(sent?.body).toMatchObject({ question: `问题-${item.page}`, page: item.page });
    }
  });
});

describe("G1 远端数据页与声明页", () => {
  it("远端数据页只显示记录与车库，不显示主机分区", async () => {
    new FakePitWallApi({ isHost: false, confirmed: true });
    renderApp("/data");

    const sectionNav = await screen.findByRole("navigation", { name: "数据分区" });
    expect(within(sectionNav).getAllByRole("link")).toHaveLength(1);
    expect(within(sectionNav).getByRole("link", { name: "记录与车库" })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(within(sectionNav).queryByRole("link", { name: "游戏与连接" })).not.toBeInTheDocument();
    expect(within(sectionNav).queryByRole("link", { name: "AI 与语音" })).not.toBeInTheDocument();
    expect(within(sectionNav).queryByRole("link", { name: "项目与备份" })).not.toBeInTheDocument();
    expect(screen.queryByLabelText("默认游戏")).not.toBeInTheDocument();

    const recordsNav = await screen.findByRole("navigation", { name: "记录与车库分区" });
    expect(within(recordsNav).getByRole("link", { name: "历史与复盘" })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(within(recordsNav).getByRole("link", { name: "测试与校准（前往调教页）" })).toHaveAttribute(
      "href",
      "/setup#setup-tests",
    );
    expect(await screen.findByRole("heading", { level: 1, name: "历史" })).toBeVisible();
  });

  it("远端即使请求主机分区也只回落到记录与车库", async () => {
    new FakePitWallApi({ isHost: false, confirmed: true });
    renderApp("/data?section=connection");

    const sectionNav = await screen.findByRole("navigation", { name: "数据分区" });
    expect(within(sectionNav).getAllByRole("link")).toHaveLength(1);
    expect(within(sectionNav).getByRole("link", { name: "记录与车库" })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(await screen.findByRole("heading", { level: 1, name: "历史" })).toBeVisible();
    expect(screen.queryByRole("heading", { name: "游戏与连接" })).not.toBeInTheDocument();
    expect(screen.queryByLabelText("默认游戏")).not.toBeInTheDocument();
  });

  it("/help 显示声明与帮助 h1 与当前完整免责声明", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    renderApp("/help");

    expect(await screen.findByRole("heading", { level: 1, name: "声明与帮助" })).toBeVisible();
    expect(await screen.findByRole("heading", { level: 2, name: "完整免责声明" })).toBeVisible();
    const disclaimer = await screen.findByRole("article", { name: "完整免责声明" });
    expect(
      within(disclaimer).getByRole("heading", { level: 3, name: "PitWall 使用与免责声明" }),
    ).toBeVisible();
    expect(within(disclaimer).getByText(/7\. 数据与责任/)).toBeVisible();
    expect(
      within(disclaimer).getByText(/首次点击“我已阅读并了解”或继续使用 PitWall/),
    ).toBeVisible();
    expect(screen.getByRole("heading", { name: "主机设置入口" })).toBeVisible();
  });
});
