import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type {
  SessionEmbeddedSnapshotDto,
  SessionHistoryItemDto,
  StoredLapDto,
  StrategyPlanDto,
} from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";
import { UNIFIED_CATALOG_VERSION, UNIFIED_MODEL_VERSION } from "./setupCatalogFixture";

const stoppedSession: SessionHistoryItemDto = {
  id: "session-stopped",
  game: "F1_25",
  trackName: "巴林国际赛道",
  sessionType: "正赛",
  raceLength: "25%",
  startedAt: "2026-12-29T10:00:00Z",
  endedAt: "2026-12-29T10:05:00Z",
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

function planFixture(role: string, offset: number): StrategyPlanDto {
  return {
    role,
    stopCount: 1,
    stints: [
      { startLap: 1, endLap: 10, compound: "Medium" },
      { startLap: 11, endLap: 20, compound: "Hard" },
    ],
    expectedTimeSeconds: 1815 + offset,
    lowTimeSeconds: 1805 + offset,
    highTimeSeconds: 1830 + offset,
    confidence: 0.5,
    startingTyre: "Medium",
    pitWindows: "第 9–11 圈",
    tyreTarget: "中性胎 L1-10 → 硬胎 L11-20",
    fuelTarget: "约 1.80 kg/圈",
    rainPlan: "降雨时准备半雨胎。",
    safetyCarPlan: "安全车期间保养轮胎与燃油。",
    ruleNotes: "干地正赛以至少一次停站作为规则基线。",
    rationale: "按预计总时间排序。",
  };
}

function snapshotFixture(): SessionEmbeddedSnapshotDto {
  return {
    schemaVersion: 1,
    capturedAt: "2026-12-29T10:05:00Z",
    game: "F1_25",
    trackName: "巴林国际赛道",
    sessionId: "session-stopped",
    readyPlan: {
      id: "prepared-1",
      revision: 2,
      game: "F1_25",
      trackName: "巴林国际赛道",
      raceKind: "Race",
      raceLength: "Percent25",
      totalLaps: 20,
      isWet: false,
      samePerformance: "Disabled",
      performanceSnapshotId: "perf-1",
      performanceSeason: "2026",
      performanceTeam: "测试车队",
      setupVersionId: "setup-version-1",
      setupId: "setup-chain",
      setupVersionNumber: 1,
      strategyVersionId: "strategy-version-1",
      strategyId: "strategy-chain",
      strategyVersionNumber: 1,
      createdAt: "2026-12-29T09:50:00Z",
      checks: ["游戏数据已连接"],
      nonBlocking: ["AI 不阻断就绪"],
    },
    setup: {
      id: "setup-version-1",
      setupId: "setup-chain",
      versionNumber: 1,
      parentVersionId: null,
      game: "F1_25",
      trackName: "巴林国际赛道",
      createdAt: "2026-12-29T09:40:00Z",
      orientation: "Race",
      isWet: false,
      samePerformance: "Disabled",
      performanceSnapshotId: "perf-1",
      catalogVersion: UNIFIED_CATALOG_VERSION,
      inputFingerprint: "setup-fingerprint",
      suggestions: [
        {
          parameter: "FrontWing",
          name: "前翼气动设置",
          value: 25,
          low: 20,
          high: 30,
          confidence: 0.8,
          locked: true,
          wouldHaveBeen: 22,
          reason: "前翼气动设置已锁定，未采用变更。",
          tradeoff: "角度过大会增加阻力。",
          source: `推算 · ${UNIFIED_CATALOG_VERSION} · ${UNIFIED_MODEL_VERSION}`,
        },
      ],
      tradeoffSummary: "整体平衡取舍。",
      confidenceNote: "置信度受依据完整度影响。",
      disclaimer: "辅助估算，不保证游戏内效果。",
      missingBasis: [],
    },
    strategy: {
      id: "strategy-version-1",
      strategyId: "strategy-chain",
      versionNumber: 1,
      parentVersionId: null,
      game: "F1_25",
      raceKind: "Race",
      raceLength: "Percent25",
      totalLaps: 20,
      isWet: false,
      trackName: "巴林国际赛道",
      createdAt: "2026-12-29T09:45:00Z",
      samePerformance: "Disabled",
      performanceSnapshotId: "perf-1",
      risk: "Balanced",
      degradationReliable: false,
      degradationSecondsPerLap: null,
      degradationSource: "暂无可靠数据",
      degradationReason: "样本不足。",
      inputFingerprint: "strategy-fingerprint",
      primary: planFixture("主方案", 0),
      backup: planFixture("备选方案", 4),
      explanation: "按预计总时间排序。",
      disclaimer: "辅助估算，不保证游戏内效果。",
      missingBasis: [],
    },
    performance: {
      id: "perf-1",
      versionNumber: 2,
      game: "F1_25",
      season: "2026",
      team: "测试车队",
      aerodynamics: 80,
      chassis: 70,
      powerUnit: null,
      reliability: 75,
      overall: 72,
      source: "Manual",
      lockedFields: ["Chassis"],
      createdAt: "2026-12-29T09:30:00Z",
      round: 3,
      previousSnapshotId: "perf-0",
      staleReason: null,
    },
    racePlans: [
      {
        id: "plan-v2",
        versionNumber: 2,
        parentVersionId: "plan-v1",
        sessionId: "session-stopped",
        game: "F1_25",
        trackName: "巴林国际赛道",
        basePreparedPlanId: "prepared-1",
        basePreparedPlanRevision: 2,
        baseStrategyVersionId: "strategy-version-1",
        baseStrategyId: "strategy-chain",
        baseStrategyVersionNumber: 1,
        status: "Waiting",
        headline: "等待比赛圈数数据",
        action: "等待游戏进入冲刺赛或正赛并提交圈数；在收到圈数前不虚构实时建议。",
        reason: "已连接就绪方案的策略版本 v1；尚未收到当前圈数读数。",
        plannedPitLap: null,
        windowStart: null,
        windowEnd: null,
        tyreCompound: null,
        currentLap: 0,
        totalLaps: 20,
        expectedTyreAge: null,
        actualTyreCompound: null,
        tyreAgeLaps: null,
        fuelKg: null,
        weather: null,
        safetyCarStatus: null,
        advisories: [],
        blockedChanges: [],
        lockedFields: [],
        trigger: "initial",
        source: "Auto",
        createdAt: "2026-12-29T10:01:00Z",
        disclaimer: "辅助估算，不保证游戏内效果。",
      },
    ],
    notes: [],
  };
}

function lapFixture(lapNumber: number, actualTyreCompound: number, tyresAgeLaps: number): StoredLapDto {
  return {
    lapNumber,
    lapTimeMs: 90_000 + lapNumber * 1_000,
    sector1Ms: null,
    sector2Ms: null,
    valid: true,
    actualTyreCompound,
    tyresAgeLaps,
    fuelRemainingKg: null,
    completedAt: "2026-12-29T10:02:00Z",
    simulated: true,
    source: "GameReading",
  };
}

describe("历史与单场复盘", () => {
  it("没有场次时显示空态，不生成虚构记录", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    renderApp("/history");
    expect(await screen.findByRole("heading", { name: "还没有比赛记录" })).toBeVisible();
  });

  it("列表按时间倒序，未完成场次明确标记，详情展示已提交圈/事件/原始段与局限", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const ended: SessionHistoryItemDto = {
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
    api.historySessions = [stoppedSession, ended];
    api.historyDetails = {
      "session-stopped": {
        session: stoppedSession,
        laps: [
          {
            lapNumber: 1,
            lapTimeMs: 91_234,
            sector1Ms: null,
            sector2Ms: null,
            valid: true,
            actualTyreCompound: 17,
            tyresAgeLaps: 3,
            fuelRemainingKg: null,
            completedAt: "2026-12-29T10:02:00Z",
            simulated: true,
            source: "GameReading",
          },
        ],
        events: [
          { sequence: 1, type: "LapCompleted", occurredAt: "2026-12-29T10:02:00Z", detail: "{\"lap\":1}", simulated: true },
        ],
        rawSegments: [
          { index: 1, fileName: "seg-000001.jsonl.gz", lengthBytes: 2048, frameCount: 10, createdAt: "2026-12-29T10:02:00Z" },
        ],
        snapshots: snapshotFixture(),
      },
      "session-ended": { session: ended, laps: [], events: [], rawSegments: [] },
    };
    const { user } = renderApp("/history");

    await screen.findByRole("button", { name: /银石/ });
    const buttons = screen.getAllByRole("button");
    const sessionButtons = buttons.filter((button) => button.getAttribute("aria-pressed") !== null);
    expect(sessionButtons).toHaveLength(2);
    expect(sessionButtons[0]).toHaveTextContent("银石");
    expect(sessionButtons[0]).toHaveTextContent("正常结束");
    const stoppedButton = sessionButtons.find((button) => button.textContent?.includes("巴林国际赛道"))!;
    expect(stoppedButton).toHaveTextContent("手动停止 · 未完成");
    expect(stoppedButton).toHaveTextContent("测试/模拟");
    await user.click(stoppedButton);
    expect(await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" })).toBeVisible();
    const detail = screen.getByRole("heading", { name: "巴林国际赛道 · 正赛" }).closest("section")!;
    expect(within(detail).getByText(/本场未收到有效完赛信号/)).toBeVisible();
    expect(within(detail).getByText("1:31.234")).toBeVisible();
    expect(within(detail).getByText(/C4 · 3 圈/)).toBeVisible();
    expect(within(detail).getAllByText("未知").length).toBeGreaterThan(0);
    expect(within(detail).getByText("LapCompleted")).toBeVisible();
    expect(within(detail).getByText("seg-000001.jsonl.gz")).toBeVisible();
    await expect(within(detail).getByText(/不伪造/)).toBeVisible();
    expect(within(detail).getByRole("heading", { name: "采集时内嵌副本" })).toBeVisible();
    expect(within(detail).getByText(/内嵌就绪方案 · 修订 2/)).toBeVisible();
    expect(await within(detail).findByRole("heading", { name: /内嵌车辆性能快照 v2/ })).toBeVisible();
    const performanceCopy = within(detail).getByRole("list", { name: "内嵌车辆性能快照" });
    expect(performanceCopy).toHaveTextContent("综合性能：72");
    expect(performanceCopy).toHaveTextContent("空气动力：80");
    expect(performanceCopy).toHaveTextContent("底盘：70");
    expect(performanceCopy).toHaveTextContent("动力单元：未知");
    expect(performanceCopy).toHaveTextContent("耐用性：75");
    expect(within(detail).getByText(/锁定分项：底盘/)).toBeVisible();
    expect(within(detail).getByText(/缺失分项保持未知，不补造数值/)).toBeVisible();
    expect(within(detail).getByRole("heading", { name: /内嵌调教副本 v1/ })).toBeVisible();
    expect(within(detail).getByRole("list", { name: "内嵌调教副本" })).toHaveTextContent("前翼气动设置：25（已锁定）（引擎原本 22）");
    expect(within(detail).getByRole("heading", { name: /内嵌策略副本 v1/ })).toBeVisible();
    expect(within(detail).getByText(/主方案：1 停 · 预计 1815\.0 秒/)).toBeVisible();
    expect(within(detail).getByText(/倍率：暂无可靠数据/)).toBeVisible();
    expect(within(detail).getByRole("list", { name: "内嵌实时计划版本" })).toHaveTextContent(
      "v2 · 等待圈数数据 · 等待比赛圈数数据 · Auto/initial",
    );
    expect(within(detail).getByText(/以上为场次关闭时内嵌的本地副本/)).toBeVisible();
    const execution = within(detail).getByRole("region", { name: "计划与实际执行对照" });
    expect(execution).toBeVisible();
    expect(within(execution).getByRole("list", { name: "计划与实际执行对照" })).toHaveTextContent(
      "计划进站：第 10 圈（窗口第 9–11 圈）",
    );
    expect(within(execution).getByRole("list", { name: "计划与实际执行对照" })).toHaveTextContent(
      "进站次数：计划 1 次，观察 0 次",
    );
    expect(within(execution).getByText(/对照依据：未发现 PlayerPitEntry 事件/)).toBeVisible();
    expect(within(execution).getByText(/场次未完成，执行对照不完整/)).toBeVisible();
  });

  it("没有内嵌副本的旧场次明确说明未捕获且不伪造", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.historySessions = [stoppedSession];
    api.historyDetails = { [stoppedSession.id]: { session: stoppedSession, laps: [], events: [], rawSegments: [] } };
    renderApp("/history");
    const heading = await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" });
    const detail = heading.closest("section")!;
    expect(within(detail).getByRole("heading", { name: "采集时内嵌副本" })).toBeVisible();
    expect(
      within(detail).getByText(/本场未内嵌就绪方案\/调教\/策略副本（旧场次或关闭时未捕获）；不伪造“当时版本”。/),
    ).toBeVisible();
    expect(within(detail).queryByRole("list", { name: "内嵌调教副本" })).not.toBeInTheDocument();
    expect(within(detail).queryByRole("list", { name: "内嵌实时计划版本" })).not.toBeInTheDocument();
  });

  it("有内嵌副本但没有车辆性能快照时明确说明缺失且不补造数值", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const snapshot = snapshotFixture();
    snapshot.performance = null;
    snapshot.notes = ["就绪方案开启同性能，未引用车辆性能快照；未内嵌车辆性能快照。"];
    api.historySessions = [stoppedSession];
    api.historyDetails = {
      "session-stopped": {
        session: stoppedSession,
        laps: [],
        events: [],
        rawSegments: [],
        snapshots: snapshot,
      },
    };
    renderApp("/history");
    const heading = await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" });
    const detail = heading.closest("section")!;
    expect(within(detail).getByRole("list", { name: "内嵌副本提示" })).toHaveTextContent(
      "就绪方案开启同性能，未引用车辆性能快照；未内嵌车辆性能快照。",
    );
    expect(
      within(detail).getByText(
        /本场内嵌副本没有车辆性能快照记录（可能同性能开启、旧格式或引用不可用）；不伪造缺失性能数据。/,
      ),
    ).toBeVisible();
    expect(within(detail).queryByRole("heading", { name: /内嵌车辆性能快照/ })).not.toBeInTheDocument();
    expect(within(detail).queryByRole("list", { name: "内嵌车辆性能快照" })).not.toBeInTheDocument();
  });

  it("没有专用进站事件时计划执行对照只按轮胎跳变推断并说明可能漏检", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const ended: SessionHistoryItemDto = {
      ...stoppedSession,
      id: "session-pit-inferred",
      status: "Ended",
      complete: true,
      incompleteReason: null,
      committedLapCount: 2,
    };
    api.historySessions = [ended];
    api.historyDetails = {
      [ended.id]: {
        session: ended,
        laps: [lapFixture(9, 17, 9), lapFixture(10, 18, 1)],
        events: [],
        rawSegments: [],
        snapshots: snapshotFixture(),
      },
    };
    renderApp("/history");
    const heading = await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" });
    const detail = heading.closest("section")!;
    const execution = within(detail).getByRole("region", { name: "计划与实际执行对照" });
    const comparison = within(execution).getByRole("list", { name: "计划与实际执行对照" });
    expect(comparison).toHaveTextContent("计划进站：第 10 圈（窗口第 9–11 圈）");
    expect(comparison).toHaveTextContent("观察进站：第 9 圈");
    expect(comparison).toHaveTextContent("进站次数：计划 1 次，观察 1 次");
    expect(comparison).toHaveTextContent("窗口对照：第 9–11 圈 命中（目标第 10 圈）");
    expect(within(execution).getByText(/对照依据：未发现 PlayerPitEntry 事件/)).toBeVisible();
    expect(within(execution).getByText(/不是专用进站事件，可能漏检/)).toBeVisible();
    expect(within(execution).queryByText(/场次未完成，执行对照不完整/)).not.toBeInTheDocument();
  });

  it("有真实 PlayerPitEntry 遥测事件时优先按事件圈位对照并保留基准说明", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const ended: SessionHistoryItemDto = {
      ...stoppedSession,
      id: "session-pit-event",
      status: "Ended",
      complete: true,
      incompleteReason: null,
      committedLapCount: 0,
    };
    api.historySessions = [ended];
    api.historyDetails = {
      [ended.id]: {
        session: ended,
        laps: [],
        events: [
          {
            sequence: 1,
            type: "PlayerPitEntry",
            occurredAt: "2026-12-29T10:03:00Z",
            detail: '{"lap":10,"pitStops":1,"from":0,"to":1}',
            simulated: true,
          },
        ],
        rawSegments: [],
        snapshots: snapshotFixture(),
      },
    };
    renderApp("/history");
    const heading = await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" });
    const detail = heading.closest("section")!;
    const execution = within(detail).getByRole("region", { name: "计划与实际执行对照" });
    const comparison = within(execution).getByRole("list", { name: "计划与实际执行对照" });
    expect(comparison).toHaveTextContent("观察进站：第 10 圈");
    expect(comparison).toHaveTextContent("进站次数：计划 1 次，观察 1 次");
    expect(comparison).toHaveTextContent("窗口对照：第 9–11 圈 命中（目标第 10 圈）");
    expect(within(execution).getByText(/对照依据：遥测 PlayerPitEntry 事件/)).toBeVisible();
    expect(within(execution).getByText(/未重放实时计划改版时序/)).toBeVisible();
    expect(within(execution).queryByText(/没有可用于推断进站的圈记录/)).not.toBeInTheDocument();
  });

  it("历史详情展示已保存的 AI 总结、生成标签、模型与依据", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.historySessions = [stoppedSession];
    api.historyDetails = {
      "session-stopped": {
        session: stoppedSession,
        laps: [],
        events: [],
        rawSegments: [],
        reviewSummary: {
          sessionId: "session-stopped",
          generatedAt: "2026-12-29T12:30:00Z",
          usedFallback: false,
          state: "Available",
          model: "fake-model",
          answer: "AI 生成总结：本场未完成，已提交圈与事件保持原样。",
          evidenceIds: ["session:status", "laps:summary"],
          evidence: [
            {
              id: "session:status",
              source: "场次清单",
              observedAt: "2026-12-29T10:05:00Z",
              quality: "不完整",
              text: "状态：StoppedIncomplete；不得视为正常完赛。",
            },
            {
              id: "laps:summary",
              source: "已提交圈",
              observedAt: "2026-12-29T10:05:00Z",
              quality: "缺失",
              text: "没有已提交圈记录；无法报告圈速。",
            },
          ],
          limitations: ["未提供的数据保持未知。"],
          error: null,
        },
      },
    };
    renderApp("/history");
    const heading = await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" });
    const detail = heading.closest("section")!;
    expect(within(detail).getByRole("heading", { name: "赛后总结" })).toBeVisible();
    expect(within(detail).getByText("AI 生成")).toBeVisible();
    expect(within(detail).getByText(/模型：fake-model · 仅供参考/)).toBeVisible();
    expect(
      within(detail).getByText("AI 生成总结：本场未完成，已提交圈与事件保持原样。"),
    ).toBeVisible();
    const evidence = within(detail).getByRole("list", { name: "总结依据" });
    expect(evidence).toHaveTextContent("session:status · 场次清单 · 不完整");
    expect(evidence).toHaveTextContent("laps:summary · 已提交圈 · 缺失");
    expect(within(detail).getByRole("button", { name: "重新生成总结" })).toBeVisible();
  });

  it("未配置 AI 时生成赛后总结显示内置规则摘要并更新当前详情", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.historySessions = [stoppedSession];
    api.historyDetails = {
      "session-stopped": { session: stoppedSession, laps: [], events: [], rawSegments: [] },
    };
    const { user } = renderApp("/history");
    const heading = await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" });
    const detail = heading.closest("section")!;
    expect(within(detail).getByText(/尚未生成赛后总结/)).toBeVisible();
    await user.click(within(detail).getByRole("button", { name: "生成赛后总结" }));
    expect(await within(detail).findByText("内置规则摘要（非 AI）")).toBeVisible();
    expect(within(detail).getByText(/已提交圈与事件记录已读取；未配置工程师 AI/)).toBeVisible();
    expect(within(detail).getByText("降级原因：内置算法继续工作；未连接工程师 AI。")).toBeVisible();
    expect(within(detail).getByRole("list", { name: "总结依据" })).toHaveTextContent(
      "session:status · 场次清单 · 不完整",
    );
    expect(within(detail).getByRole("button", { name: "重新生成总结" })).toBeVisible();
    expect(
      api.requests.some(
        (request) =>
          request.method === "POST" &&
          request.path === "/api/v1/history/session-stopped/ai-summary",
      ),
    ).toBe(true);
  });

  it("筛选条件可以排除场次并给出无匹配提示", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.historySessions = [stoppedSession];
    api.historyDetails = { [stoppedSession.id]: { session: stoppedSession, laps: [], events: [], rawSegments: [] } };
    const { user } = renderApp("/history");
    await screen.findByRole("heading", { name: "巴林国际赛道 · 正赛" });
    await user.selectOptions(screen.getByLabelText("天气"), "wet");
    expect(screen.getByText("当前筛选没有匹配场次。")).toBeVisible();
    await user.selectOptions(screen.getByLabelText("场次类型"), "排位");
    await user.selectOptions(screen.getByLabelText("天气"), "dry");
    expect(screen.getByText("当前筛选没有匹配场次。")).toBeVisible();
  });
});
