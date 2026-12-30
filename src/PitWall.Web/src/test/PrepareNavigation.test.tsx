import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

describe("备战独立分页", () => {
  it("使用下拉菜单一次只显示一个备战页面，并可直接打开指定页面", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/prepare");

    const picker = await screen.findByLabelText("备战页面");
    expect(picker).toHaveValue("readiness");
    expect(screen.getByRole("region", { name: "备战就绪检查" })).toBeVisible();
    expect(screen.queryByRole("region", { name: "调教生成与版本" })).not.toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "比赛策略与主/备选" })).not.toBeInTheDocument();

    await user.selectOptions(picker, "setup");
    expect(await screen.findByRole("region", { name: "调教生成与版本" })).toBeVisible();
    expect(screen.queryByRole("region", { name: "备战就绪检查" })).not.toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "比赛策略与主/备选" })).not.toBeInTheDocument();

    await user.selectOptions(picker, "strategy");
    const strategy = await screen.findByRole("region", { name: "比赛策略与主/备选" });
    expect(strategy).toBeVisible();
    expect(within(strategy).getByRole("heading", { name: "比赛策略与主/备选" })).toBeVisible();
    expect(screen.queryByRole("region", { name: "调教生成与版本" })).not.toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "备战就绪检查" })).not.toBeInTheDocument();
  });

  it("直接打开策略页时只渲染策略页面", async () => {
    new FakePitWallApi({ isHost: true, confirmed: true });
    renderApp("/prepare?view=strategy");

    expect(await screen.findByRole("region", { name: "比赛策略与主/备选" })).toBeVisible();
    expect(screen.getByLabelText("备战页面")).toHaveValue("strategy");
    expect(screen.queryByRole("region", { name: "备战就绪检查" })).not.toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "调教生成与版本" })).not.toBeInTheDocument();
  });
});
