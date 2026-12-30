import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { BootstrapResponse, RacePlanStateDto } from "../api/contracts";
import { queryKeys } from "../api/queries";
import { LiveTelemetryBridge } from "../telemetry/LiveTelemetryBridge";

const signalr = vi.hoisted(() => {
  const handlers = new Map<string, (...args: unknown[]) => void>();
  const connection = {
    on: vi.fn((name: string, handler: (...args: unknown[]) => void) => {
      handlers.set(name, handler);
    }),
    start: vi.fn(() => Promise.resolve()),
    stop: vi.fn(() => Promise.resolve()),
  };
  const builder: Record<string, unknown> = {};
  builder.withUrl = vi.fn(() => builder);
  builder.withAutomaticReconnect = vi.fn(() => builder);
  builder.configureLogging = vi.fn(() => builder);
  builder.build = vi.fn(() => connection);
  return { handlers, connection, builder };
});

vi.mock("@microsoft/signalr", () => ({
  HubConnectionBuilder: vi.fn(() => signalr.builder),
  LogLevel: { None: 0 },
}));

const bootstrap: BootstrapResponse = {
  isHost: true,
  csrfToken: "test-csrf",
  confirmation: { required: false, confirmed: true, version: "1.0", acceptedAt: null },
  productName: "PitWall",
  subtitle: "test",
  appVersion: "1.0.1",
  hasProductionBrandAssets: false,
  telemetryGames: [
    {
      game: "F1_25",
      displayName: "F1 25",
      supportKind: "LiveTelemetry",
      liveTelemetryEnabled: true,
      optionLabel: "F1 25 · 实时遥测",
      hint: "既有 1.0.0 入口",
      codecVersion: "f1-25-udp/1",
      protocolSource: "test",
      syntheticFrameVerified: true,
      realCaptureSigned: false,
    },
  ],
};

const plan: RacePlanStateDto = {
  sessionId: "session-1",
  ready: false,
  notReadyReason: "等待数据",
  current: null,
  history: [],
  supportedLocks: ["pitWindow"],
  lastEvaluatedAt: null,
  createdNewVersion: false,
  notes: [],
};

describe("SignalR 实时计划推送桥接", () => {
  it("订阅 racePlan 并把推送状态写入查询缓存", async () => {
    const queryClient = new QueryClient();
    render(
      <QueryClientProvider client={queryClient}>
        <LiveTelemetryBridge bootstrap={bootstrap} connectInTests />
      </QueryClientProvider>,
    );

    await waitFor(() => expect(signalr.handlers.has("racePlan")).toBe(true));
    expect(signalr.connection.on).toHaveBeenCalledWith("racePlan", expect.any(Function));
    expect(signalr.connection.start).toHaveBeenCalled();
    signalr.handlers.get("racePlan")!(plan);
    expect(queryClient.getQueryData(queryKeys.racePlan)).toEqual(plan);
  });
});
