import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

describe("计划页分区与调教页", () => {
  it("计划页通过分区按钮一次只显示比赛策略或就绪检查，并保留另一分区隐藏挂载", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/prepare");

    expect(await screen.findByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
    const tabs = screen.getByRole("navigation", { name: "计划分区" });
    const readinessTab = within(tabs).getByRole("button", { name: "就绪检查" });
    const strategyTab = within(tabs).getByRole("button", { name: "比赛策略" });
    expect(readinessTab).toHaveAttribute("aria-current", "page");
    expect(strategyTab).not.toHaveAttribute("aria-current");

    expect(screen.getByRole("region", { name: "就绪检查" })).toBeVisible();
    expect(screen.getByRole("region", { name: "比赛策略与主/备选", hidden: true })).not.toBeVisible();
    expect(screen.queryByRole("region", { name: "调教生成与版本" })).not.toBeInTheDocument();
    expect(screen.queryByLabelText("备战页面")).not.toBeInTheDocument();

    await user.click(strategyTab);
    const strategy = await screen.findByRole("region", { name: "比赛策略与主/备选" });
    expect(strategy).toBeVisible();
    expect(within(strategy).getByRole("heading", { name: "比赛策略与主/备选" })).toBeVisible();
    expect(strategyTab).toHaveAttribute("aria-current", "page");
    expect(readinessTab).not.toHaveAttribute("aria-current");
    expect(screen.getByRole("region", { name: "就绪检查", hidden: true })).not.toBeVisible();
    expect(screen.queryByRole("region", { name: "调教生成与版本" })).not.toBeInTheDocument();
  });

  it("直接打开策略分区时只显示策略页面，就绪检查保持隐藏", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    renderApp("/prepare?view=strategy");

    expect(await screen.findByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
    expect(await screen.findByRole("region", { name: "比赛策略与主/备选" })).toBeVisible();
    const tabs = screen.getByRole("navigation", { name: "计划分区" });
    expect(within(tabs).getByRole("button", { name: "比赛策略" })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(within(tabs).getByRole("button", { name: "就绪检查" })).not.toHaveAttribute("aria-current");
    expect(screen.getByRole("region", { name: "就绪检查", hidden: true })).not.toBeVisible();
    expect(screen.queryByRole("region", { name: "调教生成与版本" })).not.toBeInTheDocument();
  });

  it("旧备战调教地址进入独立调教页，不再渲染计划分区", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    renderApp("/prepare?view=setup");

    expect(await screen.findByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
    expect(await screen.findByRole("region", { name: "调教生成与版本" })).toBeVisible();
    expect(screen.queryByRole("navigation", { name: "计划分区" })).not.toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "就绪检查" })).not.toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "比赛策略与主/备选" })).not.toBeInTheDocument();
  });
});
