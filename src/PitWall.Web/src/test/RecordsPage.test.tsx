import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type {
  AiConversationRecordDto,
  StrategyPlanDto,
  StrategyProposalDto,
  StrategyTrialAdjustmentsDto,
  StrategyTrialResultDto,
} from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

const now = "2026-12-29T12:00:00Z";

const adjustments: StrategyTrialAdjustmentsDto = {
  risk: null,
  lapDeltaSeconds: 0.5,
  pitLaneDeltaSeconds: null,
  fuelPerLapKg: null,
  degradationSecondsPerLap: null,
  degradationLow: null,
  degradationHigh: null,
  preferencePriority: null,
};

function plan(role: string, expectedTimeSeconds: number): StrategyPlanDto {
  return {
    role,
    stopCount: 1,
    stints: [
      { startLap: 1, endLap: 10, compound: "Medium" },
      { startLap: 11, endLap: 20, compound: "Hard" },
    ],
    expectedTimeSeconds,
    lowTimeSeconds: expectedTimeSeconds - 3,
    highTimeSeconds: expectedTimeSeconds + 3,
    confidence: 0.6,
    startingTyre: "中性胎",
    pitWindows: "第 9–11 圈",
    tyreTarget: "中性胎 L1-10 → 硬胎 L11-20",
    fuelTarget: "未知",
    rainPlan: "若开始降雨：准备半雨胎。",
    safetyCarPlan: "若安全车出动：检查当前 stint 目标。",
    ruleNotes: "干地正赛以至少一次停站作为规则基线。",
    rationale: "测试依据。",
  };
}

function trial(): StrategyTrialResultDto {
  return {
    baseVersionId: "base-0001",
    strategyId: "strategy-0001",
    baseVersionNumber: 1,
    game: "F1_25",
    trackName: "巴林国际赛道",
    adjustments,
    appliedChanges: ["基准圈速：90.00 → 90.50 秒/圈"],
    basePrimary: plan("主方案", 1000),
    baseBackup: plan("备选方案", 1005),
    trialPrimary: plan("主方案", 1010),
    trialBackup: plan("备选方案", 1015),
    primaryDeltaSeconds: 10,
    backupDeltaSeconds: 10,
    lowDeltaSeconds: 10,
    highDeltaSeconds: 10,
    stopsChanged: false,
    startingTyreChanged: false,
    degradationReliable: false,
    degradationSource: "暂无可靠数据",
    locksApplied: [],
    limitations: ["当前试算只支持静态重规划参数。"],
    notice: "试算未保存；当前方案未变。",
    disclaimer: "辅助估算，不保证游戏内效果。",
    generatedAt: now,
  };
}

function proposal(): StrategyProposalDto {
  return {
    id: "props-aaa00001",
    strategyId: "strategy-0001",
    baseVersionId: "base-0001",
    baseVersionNumber: 1,
    game: "F1_25",
    trackName: "巴林国际赛道",
    createdAt: now,
    expiresAt: "2026-12-29T12:30:00Z",
    status: "Adopted",
    adjustments,
    answer: "可以把基准圈速提高 0.5 秒/圈。",
    evidenceIds: ["strategy.base", "strategy.trial.scope"],
    model: "qwen-test",
    trial: trial(),
    limitations: ["当前试算只支持静态重规划参数。"],
    adoptedVersionId: "adopted-2",
    adoptedVersionNumber: 2,
    decidedAt: now,
    reason: "用户确认采用，已生成新策略版本。",
  };
}

function recordA(): AiConversationRecordDto {
  return {
    schemaVersion: 1,
    id: "conv-aaaa0001",
    startedAt: now,
    updatedAt: "2026-12-29T12:01:00Z",
    title: "最近一次对话",
    turns: [
      {
        sequence: 1,
        at: now,
        question: "最近一次对话的问题",
        page: "备战",
        answer: "AI 回答内容",
        evidenceIds: ["strategy.base", "strategy.trial.scope"],
        model: "qwen-test",
        usedFallback: false,
        state: "Available",
        error: null,
        proposalId: "props-aaa00001",
        proposalStatus: "Adopted",
        trial: trial(),
      },
    ],
    decisions: [
      {
        sequence: 1,
        at: now,
        proposalId: "props-aaa00001",
        decision: "Adopted",
        adoptedVersionId: "adopted-2",
        adoptedVersionNumber: 2,
        reason: "用户确认采用，已生成新策略版本。",
      },
    ],
  };
}

function recordB(): AiConversationRecordDto {
  return {
    schemaVersion: 1,
    id: "conv-bbbb0002",
    startedAt: "2026-12-29T11:00:00Z",
    updatedAt: "2026-12-29T11:01:00Z",
    title: "更早的对话",
    turns: [
      {
        sequence: 1,
        at: "2026-12-29T11:00:00Z",
        question: "更早的问题",
        page: "驾驶台",
        answer: "内置规则摘要（非 AI）：当前连接尚未开始接收。",
        evidenceIds: ["telemetry.connection"],
        model: null,
        usedFallback: true,
        state: "Unavailable",
        error: "模型超时。",
        proposalId: null,
        proposalStatus: null,
        trial: null,
      },
    ],
    decisions: [],
  };
}

function seed(api: FakePitWallApi) {
  api.aiConversationsList = [
    {
      id: "conv-aaaa0001",
      startedAt: now,
      updatedAt: "2026-12-29T12:01:00Z",
      title: "最近一次对话",
      turnCount: 1,
      decisionCount: 1,
    },
    {
      id: "conv-bbbb0002",
      startedAt: "2026-12-29T11:00:00Z",
      updatedAt: "2026-12-29T11:01:00Z",
      title: "更早的对话",
      turnCount: 1,
      decisionCount: 0,
    },
  ];
  api.aiConversationDetails = {
    "conv-aaaa0001": recordA(),
    "conv-bbbb0002": recordB(),
  };
  api.aiProposalsList = [proposal()];
}

describe("对话与提案记录页面", () => {
  it("主机浏览对话列表、轮次/证据/试算/决策与提案列表，并可切换对话", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    seed(api);
    const { user } = renderApp("/records");

    expect(await screen.findByRole("heading", { level: 1, name: "对话与提案记录" })).toBeVisible();
    const list = screen.getByRole("region", { name: "对话记录列表" });
    expect(await within(list).findByRole("button", { name: /最近一次对话/ })).toHaveAttribute("aria-current", "true");
    expect(within(list).getByText(/1 轮 · 1 条决策/)).toBeVisible();

    const detail = await screen.findByRole("region", { name: "对话详情" });
    expect(within(detail).getByRole("heading", { name: "最近一次对话" })).toBeVisible();
    expect(within(detail).getByText("最近一次对话的问题")).toBeVisible();
    expect(within(detail).getByText("AI 回答内容")).toBeVisible();
    expect(within(detail).getByText("AI 生成，仅供参考")).toBeVisible();
    expect(within(detail).getByText(/依据：strategy\.base、strategy\.trial\.scope/)).toBeVisible();
    expect(within(detail).getByText(/模型：qwen-test · 状态 Available/)).toBeVisible();
    expect(within(detail).getByText(/提案：props-aa… · 已采用/)).toBeVisible();
    expect(within(detail).getByText("试算（当前方案未变）")).toBeVisible();
    expect(within(detail).getByText("基准圈速：90.00 → 90.50 秒/圈")).toBeVisible();
    expect(within(detail).getByText(/主方案 1000\.00 → 1010\.00 秒（\+10\.00 秒）· 基准 v1/)).toBeVisible();
    expect(within(detail).getByText(/试算未保存；当前方案未变。/)).toBeVisible();
    expect(within(detail).getByText("已采用为策略版本 2")).toBeVisible();
    expect(within(detail).getByText("用户确认采用，已生成新策略版本。")).toBeVisible();

    const proposals = screen.getByRole("region", { name: "AI 提案列表" });
    expect(await within(proposals).findByRole("heading", { name: "AI 提案（1）" })).toBeVisible();
    const card = await within(proposals).findByRole("article", { name: "提案 props-aa" });
    expect(within(card).getByText("已采用")).toBeVisible();
    expect(within(card).getByText("可以把基准圈速提高 0.5 秒/圈。")).toBeVisible();
    expect(within(card).getByText("基准圈速 +0.50 秒 / 圈")).toBeVisible();
    expect(within(card).getByText(/试算主方案变化 \+10\.00 秒 · 试算未保存；当前方案未变。/)).toBeVisible();
    expect(within(card).getByText("已采用为策略版本 2")).toBeVisible();
    expect(within(card).getByText("用户确认采用，已生成新策略版本。")).toBeVisible();
    expect(within(card).getByText(/依据：strategy\.base、strategy\.trial\.scope · 模型 qwen-test/)).toBeVisible();

    await user.click(within(list).getByRole("button", { name: /更早的对话/ }));
    const detailB = await screen.findByRole("region", { name: "对话详情" });
    expect(await within(detailB).findByRole("heading", { name: "更早的对话" })).toBeVisible();
    expect(within(detailB).getByText("更早的问题")).toBeVisible();
    expect(within(detailB).getByText("内置规则摘要（非 AI）")).toBeVisible();
    expect(within(detailB).getByText(/依据：telemetry\.connection/)).toBeVisible();
    expect(within(detailB).getByText(/模型：无（回退\/内置） · 状态 Unavailable/)).toBeVisible();
    expect(within(detailB).getByText("错误：模型超时。")).toBeVisible();
    expect(within(detailB).getByText("该会话尚未记录采用或忽略决策。")).toBeVisible();
    expect(within(list).getByRole("button", { name: /更早的对话/ })).toHaveAttribute("aria-current", "true");

    const before = api.requests.length;
    await user.click(screen.getByRole("button", { name: "刷新记录" }));
    expect(api.requests.length).toBeGreaterThan(before);
  });

  it("空记录与损坏诊断明确显示，不伪造对话或提案", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.aiRecordDiagnostics = ["对话损坏"];
    renderApp("/records");

    expect(await screen.findByText("还没有保存的对话记录。")).toBeVisible();
    expect(screen.getByText("还没有 AI 提案记录。")).toBeVisible();
    expect(screen.getByText(/有 1 个记录损坏，已隔离并保留原文件；其余记录仍可读取。/)).toBeVisible();
    expect(screen.getByText("选择一个对话查看轮次、证据、试算与决策详情。")).toBeVisible();
    expect(screen.queryByRole("region", { name: "对话详情" })).not.toBeInTheDocument();
  });

  it("远端访问记录页只显示仅主机说明，不发主机记录请求", async () => {
    const api = new FakePitWallApi({ isHost: false, confirmed: true });
    seed(api);
    renderApp("/records");

    expect(await screen.findByRole("heading", { level: 1, name: "对话与提案记录" })).toBeVisible();
    expect(screen.getByText(/对话与提案记录仅主机可查看；当前设备只读，无法读取主机记录。/)).toBeVisible();
    expect(screen.queryByRole("button", { name: "刷新记录" })).not.toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "对话详情" })).not.toBeInTheDocument();
    expect(api.requests.filter((request) => request.path.startsWith("/api/v1/host/ai/"))).toHaveLength(0);
  });

  it("主机入口链接指向记录页", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.aiStatus = {
      mode: "Local",
      baseUrl: "http://127.0.0.1:9/v1",
      model: "qwen-test",
      timeoutSeconds: 30,
      revision: 1,
      hasApiKey: false,
      state: "Available",
      message: null,
    };
    const { user } = renderApp("/");
    const engineerPanel = await screen.findByRole("complementary", { name: "工程师面板" });
    expect(await within(engineerPanel).findByRole("link", { name: "记录" })).toHaveAttribute(
      "href",
      "/data?section=records&view=ai-records",
    );

    await user.click(screen.getByRole("link", { name: "数据" }));
    const dataNav = await screen.findByRole("navigation", { name: "数据分区" });
    await user.click(within(dataNav).getByRole("link", { name: "AI 与语音" }));
    expect(await screen.findByRole("link", { name: "查看本机对话与提案记录" })).toHaveAttribute(
      "href",
      "/data?section=records&view=ai-records",
    );
  });
});
