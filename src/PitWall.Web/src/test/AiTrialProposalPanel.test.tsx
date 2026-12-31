import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type {
  AiChatRequest,
  StrategyProposalDto,
  StrategyTrialAdjustmentsDto,
  StrategyTrialResultDto,
  StrategyVersionDto,
} from "../api/contracts";
import { useUiStore } from "../state/uiStore";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

function availableApi(): FakePitWallApi {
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
  return api;
}

const lapAdjustments: StrategyTrialAdjustmentsDto = {
  risk: null,
  lapDeltaSeconds: 0.5,
  pitLaneDeltaSeconds: null,
  fuelPerLapKg: null,
  degradationSecondsPerLap: null,
  degradationLow: null,
  degradationHigh: null,
  preferencePriority: null,
};

function trialFrom(saved: StrategyVersionDto, adjustments: StrategyTrialAdjustmentsDto): StrategyTrialResultDto {
  const delta = 20 * (adjustments.lapDeltaSeconds ?? 0);
  return {
    baseVersionId: saved.id,
    strategyId: saved.strategyId,
    baseVersionNumber: saved.versionNumber,
    game: saved.game,
    trackName: saved.trackName,
    adjustments,
    appliedChanges: ["基准圈速：90.00 → 90.50 秒/圈"],
    basePrimary: saved.primary,
    baseBackup: saved.backup,
    trialPrimary: {
      ...saved.primary,
      expectedTimeSeconds: saved.primary.expectedTimeSeconds + delta,
      lowTimeSeconds: saved.primary.lowTimeSeconds + delta,
      highTimeSeconds: saved.primary.highTimeSeconds + delta,
    },
    trialBackup: {
      ...saved.backup,
      expectedTimeSeconds: saved.backup.expectedTimeSeconds + delta,
      lowTimeSeconds: saved.backup.lowTimeSeconds + delta,
      highTimeSeconds: saved.backup.highTimeSeconds + delta,
    },
    primaryDeltaSeconds: delta,
    backupDeltaSeconds: delta,
    lowDeltaSeconds: delta,
    highDeltaSeconds: delta,
    stopsChanged: false,
    startingTyreChanged: false,
    degradationReliable: saved.degradationReliable,
    degradationSource: saved.degradationSource,
    locksApplied: [],
    limitations: ["当前试算只支持静态重规划参数。"],
    notice: "试算未保存；当前方案未变。",
    disclaimer: saved.disclaimer,
    generatedAt: "2026-12-29T12:00:00Z",
  };
}

function proposalFrom(
  saved: StrategyVersionDto,
  overrides: Partial<StrategyProposalDto> = {},
): StrategyProposalDto {
  const trial = trialFrom(saved, lapAdjustments);
  return {
    id: "proposal-fake-0001",
    strategyId: saved.strategyId,
    baseVersionId: saved.id,
    baseVersionNumber: saved.versionNumber,
    game: saved.game,
    trackName: saved.trackName,
    createdAt: "2026-12-29T12:00:00Z",
    expiresAt: "2026-12-29T12:30:00Z",
    status: "Pending",
    adjustments: lapAdjustments,
    answer: "可以把基准圈速提高 0.50 秒/圈做试算，结果由内置算法计算。",
    evidenceIds: ["strategy.base", "strategy.trial.scope"],
    model: "qwen-test",
    trial,
    limitations: trial.limitations,
    adoptedVersionId: null,
    adoptedVersionNumber: null,
    decidedAt: null,
    reason: null,
    ...overrides,
  };
}

async function saveFirstStrategy(
  user: Awaited<ReturnType<typeof renderApp>>["user"],
): Promise<void> {
  await user.click(await screen.findByRole("button", { name: "生成主/备选策略" }));
  await screen.findByRole("article", { name: "主方案" });
  await user.click(screen.getByRole("button", { name: "保存为新策略版本" }));
  await within(screen.getByRole("region", { name: "比赛策略与主/备选" })).findByText(/已保存 .*版本 1/);
}

describe("工程师面板试算与提案", () => {
  it("保存策略后提问带入试算基准，展示试算对比并采用生成新版本，会话 ID 复用且新对话切换", async () => {
    const api = availableApi();
    const { user } = renderApp("/prepare?view=strategy");
    await saveFirstStrategy(user);
    const saved = api.strategies[0];
    expect(saved).toBeDefined();
    expect(screen.getByText(/工程师面板已将该版本设为试算基准/)).toBeVisible();
    const trialBase = useUiStore.getState().trialBase;
    expect(trialBase).toMatchObject({
      baseVersionId: saved.id,
      strategyId: saved.strategyId,
      versionNumber: 1,
    });

    const trial = trialFrom(saved, lapAdjustments);
    api.aiChatResponse = {
      answer: "可以把基准圈速提高 0.50 秒/圈做试算，结果由内置算法计算。",
      evidenceIds: ["strategy.base", "strategy.trial.scope"],
      model: "qwen-test",
      usedFallback: false,
      state: "Available",
      generatedAt: "2026-12-29T12:00:00Z",
      error: null,
      proposal: proposalFrom(saved),
      trial,
    };

    const question = await screen.findByLabelText("向工程师提问");
    await user.type(question, "把基准圈速提高 0.5 秒会怎样？");
    await user.click(screen.getByRole("button", { name: "发送" }));
    expect(await screen.findByText("AI 生成，仅供参考")).toBeVisible();
    expect(screen.getByText(/试算基准：已保存策略/)).toBeVisible();
    expect(screen.getByRole("group", { name: "试算结果" })).toBeVisible();
    expect(screen.getByText("试算（当前方案未变）")).toBeVisible();
    expect(screen.getByText(/基准圈速：90.00 → 90.50 秒\/圈/)).toBeVisible();
    const proposalCard = screen.getByRole("group", { name: "AI 提案" });
    expect(within(proposalCard).getByText("AI 提案 · 待采用")).toBeVisible();
    expect(within(proposalCard).getByText(/基准圈速 \+0\.50 秒 \/ 圈/)).toBeVisible();

    const firstChat = api.requests.filter((request) => request.path === "/api/v1/ai/chat").at(-1);
    expect(firstChat?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(firstChat?.body).toMatchObject({
      question: "把基准圈速提高 0.5 秒会怎样？",
      page: "计划",
      conversationId: expect.any(String),
      trialContext: {
        baseVersionId: saved.id,
        baseRequest: expect.objectContaining({
          strategyId: saved.strategyId,
          baseLapSeconds: 90,
          totalLaps: 20,
        }),
      },
    });
    const firstConversationId = (firstChat?.body as AiChatRequest).conversationId;

    await user.click(within(proposalCard).getByRole("button", { name: "采用并生成新版本" }));
    expect(await screen.findByText("已采用：生成策略版本 2。")).toBeVisible();
    const adopt = api.requests.find((request) => request.path.endsWith("/adopt"));
    expect(adopt?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(api.strategies).toHaveLength(2);
    expect(api.strategies[1]).toMatchObject({
      versionNumber: 2,
      parentVersionId: saved.id,
      strategyId: saved.strategyId,
    });
    expect(api.strategies[1].primary.expectedTimeSeconds).toBe(saved.primary.expectedTimeSeconds + 10);
    expect(within(proposalCard).queryByRole("button", { name: "采用并生成新版本" })).not.toBeInTheDocument();
    const adoptedBase = useUiStore.getState().trialBase;
    expect(adoptedBase).toMatchObject({
      baseVersionId: api.strategies[1].id,
      strategyId: saved.strategyId,
      versionNumber: 2,
    });
    expect(adoptedBase?.request.baseLapSeconds).toBe(90.5);

    api.aiChatResponse = {
      answer: "内置规则摘要（非 AI）：已采用新版本，当前方案为最新保存版本。",
      evidenceIds: ["strategy.base"],
      model: null,
      usedFallback: true,
      state: "Unavailable",
      generatedAt: "2026-12-29T12:01:00Z",
      error: "测试回退。",
      proposal: null,
      trial: null,
    };
    await user.type(question, "采用后基准是什么？");
    await user.click(screen.getByRole("button", { name: "发送" }));
    expect(await screen.findByText("内置规则摘要（非 AI）：已采用新版本，当前方案为最新保存版本。")).toBeVisible();
    const secondChat = api.requests.filter((request) => request.path === "/api/v1/ai/chat").at(-1);
    const secondBody = secondChat?.body as AiChatRequest;
    expect(secondBody.conversationId).toBe(firstConversationId);
    expect(secondBody.trialContext).toMatchObject({
      baseVersionId: api.strategies[1].id,
      baseRequest: expect.objectContaining({ baseLapSeconds: 90.5, strategyId: saved.strategyId }),
    });

    await user.click(screen.getByRole("button", { name: "新对话" }));
    expect(screen.queryByText("AI 生成，仅供参考")).not.toBeInTheDocument();
    await user.type(question, "新对话里的问题");
    await user.click(screen.getByRole("button", { name: "发送" }));
    await screen.findByText("内置规则摘要（非 AI）：已采用新版本，当前方案为最新保存版本。");
    const thirdChat = api.requests.filter((request) => request.path === "/api/v1/ai/chat").at(-1);
    const thirdBody = thirdChat?.body as AiChatRequest;
    expect(thirdBody.conversationId).toBeTruthy();
    expect(thirdBody.conversationId).not.toBe(firstConversationId);
    expect(thirdBody.trialContext?.baseVersionId).toBe(api.strategies[1].id);
  });

  it("忽略提案只记录决定不生成版本；被拒绝提案显示原因且不提供采用按钮", async () => {
    const api = availableApi();
    const { user } = renderApp("/prepare?view=strategy");
    await saveFirstStrategy(user);
    const saved = api.strategies[0];
    api.aiChatResponse = {
      answer: "可以把基准圈速提高 0.50 秒/圈做试算。",
      evidenceIds: ["strategy.base"],
      model: "qwen-test",
      usedFallback: false,
      state: "Available",
      generatedAt: "2026-12-29T12:00:00Z",
      error: null,
      proposal: proposalFrom(saved),
      trial: trialFrom(saved, lapAdjustments),
    };
    const question = await screen.findByLabelText("向工程师提问");
    await user.type(question, "把基准圈速提高 0.5 秒会怎样？");
    await user.click(screen.getByRole("button", { name: "发送" }));
    const card = await screen.findByRole("group", { name: "AI 提案" });
    await user.click(within(card).getByRole("button", { name: "忽略提案" }));
    expect(await screen.findByText("AI 提案 · 已忽略")).toBeVisible();
    expect(screen.getByText("用户忽略提案；当前方案未变。")).toBeVisible();
    expect(api.strategies).toHaveLength(1);
    expect(api.requests.some((request) => request.path.endsWith("/ignore"))).toBe(true);
    expect(api.requests.some((request) => request.path.endsWith("/adopt"))).toBe(false);
    expect(within(card).queryByRole("button", { name: "采用并生成新版本" })).not.toBeInTheDocument();

    const rejected = proposalFrom(saved, {
      id: "proposal-rejected-0001",
      status: "Rejected",
      trial: null,
      limitations: [],
      reason: "试算未执行：手动损耗倍率已锁定，试算不能覆盖。",
      decidedAt: "2026-12-29T12:02:00Z",
    });
    api.aiChatResponse = {
      answer: "可以把损耗倍率改为 0.08。",
      evidenceIds: ["strategy.base", "strategy.lock"],
      model: "qwen-test",
      usedFallback: false,
      state: "Available",
      generatedAt: "2026-12-29T12:02:00Z",
      error: null,
      proposal: rejected,
      trial: null,
    };
    await user.type(question, "把损耗倍率调高会怎样？");
    await user.click(screen.getByRole("button", { name: "发送" }));
    expect(await screen.findByText("AI 提案 · 已拒绝")).toBeVisible();
    expect(screen.getByText("试算未执行：手动损耗倍率已锁定，试算不能覆盖。")).toBeVisible();
    expect(screen.queryByRole("button", { name: "采用并生成新版本" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "忽略提案" })).not.toBeInTheDocument();
    expect(api.strategies).toHaveLength(1);
  });

  it("试算基准过期错误显示服务端说明且基准保持不变", async () => {
    const api = availableApi();
    const { user } = renderApp("/prepare?view=strategy");
    await saveFirstStrategy(user);
    const saved = api.strategies[0];
    const baseBefore = useUiStore.getState().trialBase;
    api.chatError = {
      status: 409,
      code: "TRIAL_BASE_NOT_LATEST",
      message: "试算基准不是该策略的最新版本，可能已被其他操作更新。",
      nextAction: "请刷新策略历史并基于最新版本重新生成试算。",
    };
    const question = await screen.findByLabelText("向工程师提问");
    await user.type(question, "把基准圈速提高 0.5 秒会怎样？");
    await user.click(screen.getByRole("button", { name: "发送" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("试算基准不是该策略的最新版本");
    expect(screen.getByRole("alert")).toHaveTextContent("请刷新策略历史并基于最新版本重新生成试算。");
    expect(useUiStore.getState().trialBase).toEqual(baseBefore);
    expect(useUiStore.getState().trialBase?.baseVersionId).toBe(saved.id);
  });

  it("参数试算表单不调用 AI，直接调用内置试算接口并展示当前方案未变", async () => {
    const api = availableApi();
    const { user } = renderApp("/prepare?view=strategy");
    await saveFirstStrategy(user);
    const saved = api.strategies[0];
    api.aiTrialResult = trialFrom(saved, lapAdjustments);

    await user.click(screen.getByText("参数试算（内置引擎，不调用 AI）"));
    const run = screen.getByRole("button", { name: "运行内置试算" });
    expect(run).toBeDisabled();
    await user.type(screen.getByLabelText("手动倍率中心值（秒/圈）"), "0.05");
    expect(run).toBeDisabled();
    expect(screen.getByText(/手动倍率必须同时填写中心值、下限和上限/)).toBeVisible();
    await user.clear(screen.getByLabelText("手动倍率中心值（秒/圈）"));
    await user.type(screen.getByLabelText("基准圈速调整（秒/圈）"), "0.5");
    expect(run).toBeEnabled();
    const extraLaps = screen.getByLabelText("再跑 N 圈（1–20）");
    await user.type(extraLaps, "0");
    expect(run).toBeDisabled();
    expect(screen.getByText("再跑圈数必须是 1～20 的整数。")).toBeVisible();
    await user.clear(extraLaps);
    await user.type(extraLaps, "5");
    expect(run).toBeEnabled();
    const pitAtLap = screen.getByLabelText("指定首次进站圈（1–总圈数−1）");
    await user.type(pitAtLap, "25");
    expect(run).toBeDisabled();
    expect(screen.getByText("指定首次进站圈必须是 1～24 的整数。")).toBeVisible();
    await user.clear(pitAtLap);
    await user.type(pitAtLap, "4");
    await user.selectOptions(screen.getByLabelText("首停后配方"), "Hard");
    expect(run).toBeEnabled();
    await user.click(run);

    expect(await screen.findByText("内置试算（未调用 AI）")).toBeVisible();
    expect(screen.getByRole("group", { name: "试算结果" })).toBeVisible();
    expect(screen.getByText("试算（当前方案未变）")).toBeVisible();
    expect(screen.getByText(/基准圈速：90.00 → 90.50 秒\/圈/)).toBeVisible();
    const trialRequest = api.requests.find((request) => request.path === "/api/v1/ai/trials");
    expect(trialRequest?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(trialRequest?.body).toMatchObject({
      baseVersionId: saved.id,
      baseRequest: expect.objectContaining({ strategyId: saved.strategyId, baseLapSeconds: 90 }),
      adjustments: expect.objectContaining({
        lapDeltaSeconds: 0.5,
        risk: null,
        preferencePriority: null,
        pitLaneDeltaSeconds: null,
        extraLaps: 5,
        pitAtLap: 4,
        nextCompound: "Hard",
      }),
    });
    expect(api.requests.filter((request) => request.path === "/api/v1/ai/chat")).toHaveLength(0);
    expect(api.strategies).toHaveLength(1);
    expect(useUiStore.getState().trialBase?.versionNumber).toBe(1);
  });

  it("未配置 AI 时保存策略仍可运行内置试算且不出现聊天输入", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/prepare?view=strategy");
    await saveFirstStrategy(user);
    const saved = api.strategies[0];
    expect(saved).toBeDefined();
    api.aiTrialResult = trialFrom(saved, lapAdjustments);

    expect(screen.getByText("未连接 AI")).toBeVisible();
    expect(screen.queryByLabelText("向工程师提问")).not.toBeInTheDocument();
    await user.click(screen.getByText("参数试算（内置引擎，不调用 AI）"));
    await user.type(screen.getByLabelText("基准圈速调整（秒/圈）"), "0.5");
    await user.click(screen.getByRole("button", { name: "运行内置试算" }));

    expect(await screen.findByText("内置试算（未调用 AI）")).toBeVisible();
    expect(screen.getByText("试算（当前方案未变）")).toBeVisible();
    expect(screen.getByText(/基准圈速：90.00 → 90.50 秒\/圈/)).toBeVisible();
    expect(api.requests.filter((request) => request.path === "/api/v1/ai/chat")).toHaveLength(0);
    expect(api.requests.filter((request) => request.path === "/api/v1/ai/trials")).toHaveLength(1);
    expect(api.strategies).toHaveLength(1);

    const quickGroup = screen.getByRole("group", { name: "动态场景快捷试算" });
    expect(within(quickGroup).getByRole("button", { name: "再跑 5 圈" })).toBeEnabled();
    await user.click(within(quickGroup).getByRole("button", { name: "第 5 圈进站换硬胎" }));
    await waitFor(() =>
      expect(api.requests.filter((request) => request.path === "/api/v1/ai/trials")).toHaveLength(2),
    );
    const quickRequest = api.requests.filter((request) => request.path === "/api/v1/ai/trials")[1];
    expect(quickRequest?.body).toMatchObject({
      adjustments: expect.objectContaining({
        pitAtLap: 5,
        nextCompound: "Hard",
        lapDeltaSeconds: null,
      }),
    });
    expect(api.requests.filter((request) => request.path === "/api/v1/ai/chat")).toHaveLength(0);
    expect(api.strategies).toHaveLength(1);
  });
});
