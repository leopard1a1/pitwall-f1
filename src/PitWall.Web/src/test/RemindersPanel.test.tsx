import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { ReminderDto } from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

function reminder(overrides: Partial<ReminderDto> = {}): ReminderDto {
  return {
    id: "rem-sc-0001",
    dedupeKey: "sc:sess-1",
    type: "SafetyCar",
    severity: "Critical",
    title: "安全车出动",
    detail: "安全车状态由无变为安全车（SC）。",
    basis: "依据为游戏安全车状态读数。",
    suggestedAction: "优先保胎与燃油；是否进站由人工确认。",
    occurredAt: "2026-12-29T12:00:01Z",
    active: true,
    acknowledged: false,
    ...overrides,
  };
}

describe("实时页离线提醒", () => {
  it("展示活跃提醒的等级/详情/依据/建议与已确认状态，并可确认未确认提醒", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.reminders = {
      observedAt: "2026-12-29T12:00:05Z",
      ruleVersion: "reminders-v1",
      reminders: [
        reminder(),
        reminder({
          id: "rem-tyre-0001",
          dedupeKey: "tyre:sess-1:17",
          type: "TyreAge",
          severity: "Warning",
          title: "轮胎年龄超过工程阈值",
          detail: "当前配方 C4（中性胎），轮胎年龄 21 圈，工程阈值 20 圈。",
          basis: "轮胎年龄与配方为游戏读数；未读取实际磨损，阈值为工程初值。",
          suggestedAction: "检查实际轮胎状态与进站窗口；PitWall 不会自动更改策略或操作游戏。",
          acknowledged: true,
        }),
        reminder({
          id: "rem-old-0001",
          type: "FuelRisk",
          severity: "Warning",
          title: "燃油可能不足",
          detail: "剩余燃油 4.0 kg。",
          active: false,
        }),
      ],
    };
    const { user } = renderApp("/live");

    const panel = await screen.findByRole("region", { name: "离线提醒" });
    expect(await within(panel).findByRole("heading", { name: "离线提醒（2）" })).toBeVisible();
    expect(within(panel).getByText("有活跃提醒")).toBeVisible();
    expect(within(panel).getByText("紧急")).toBeVisible();
    expect(within(panel).getAllByText("警告").length).toBeGreaterThan(0);
    expect(within(panel).getByText("安全车出动")).toBeVisible();
    expect(within(panel).getByText("安全车状态由无变为安全车（SC）。")).toBeVisible();
    expect(within(panel).getByText("依据：依据为游戏安全车状态读数。")).toBeVisible();
    expect(within(panel).getByText("建议：优先保胎与燃油；是否进站由人工确认。")).toBeVisible();
    expect(within(panel).getByText("轮胎年龄超过工程阈值")).toBeVisible();
    expect(within(panel).getByText(/未读取实际磨损/)).toBeVisible();
    expect(within(panel).getByText("已确认")).toBeVisible();
    expect(within(panel).getAllByRole("button", { name: "确认提醒" })).toHaveLength(1);
    expect(within(panel).getByText("最近结束的提醒（1）")).toBeVisible();
    await user.click(within(panel).getByText("最近结束的提醒（1）"));
    expect(within(panel).getByText("燃油可能不足")).toBeVisible();
    expect(within(panel).getByText("条件已解除")).toBeVisible();
    expect(within(panel).getByText("OFFLINE RULES · reminders-v1")).toBeVisible();

    await user.click(within(panel).getByRole("button", { name: "确认提醒" }));
    const ack = api.requests.find((request) => request.path === "/api/v1/reminders/rem-sc-0001/ack");
    expect(ack?.method).toBe("POST");
    expect(ack?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(ack?.body).toEqual({});
    expect(await within(panel).findAllByText("已确认")).toHaveLength(2);
    expect(within(panel).queryByRole("button", { name: "确认提醒" })).not.toBeInTheDocument();
    expect(api.reminders.reminders.find((item) => item.id === "rem-sc-0001")?.acknowledged).toBe(true);
  });

  it("没有活跃提醒时明确空态，不编造提醒或确认按钮", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    renderApp("/live");

    const panel = await screen.findByRole("region", { name: "离线提醒" });
    expect(await within(panel).findByRole("heading", { name: "离线提醒（0）" })).toBeVisible();
    expect(within(panel).getByText("没有活跃提醒")).toBeVisible();
    expect(within(panel).getByText(/当前没有活跃提醒。提醒只在收到有效游戏数据、规则成立且冷却结束后出现，不会编造缺失数据。/)).toBeVisible();
    expect(within(panel).queryByRole("button", { name: "确认提醒" })).not.toBeInTheDocument();
    expect(within(panel).queryByText("最近结束的提醒（1）")).not.toBeInTheDocument();
  });
});
