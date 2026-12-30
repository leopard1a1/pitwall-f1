import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

describe("首次使用确认门", () => {
  it("主机未确认时只显示四条重点和完整声明入口，确认后进入驾驶台并携带 CSRF", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: false });
    const { user } = renderApp("/");

    const dialog = await screen.findByRole("dialog", { name: "使用前须知" });
    await within(dialog).findByText(/DeepSeek Harness 辅助生成/);
    expect(within(dialog).getAllByRole("listitem")).toHaveLength(4);
    expect(within(dialog).getByText(/DeepSeek Harness 辅助生成/)).toBeVisible();
    expect(within(dialog).getByText(/不操作、不注入、不修改游戏/)).toBeVisible();
    expect(within(dialog).getByText(/均不保证结果/)).toBeVisible();
    expect(within(dialog).getByText("查看完整免责声明")).toBeInTheDocument();
    expect(within(dialog).getByText(/7\. 数据与责任/)).toBeInTheDocument();
    expect(screen.queryByRole("navigation", { name: "主导航" })).not.toBeInTheDocument();

    await user.click(within(dialog).getByRole("button", { name: "我已阅读并了解" }));

    expect(await screen.findByRole("heading", { level: 1, name: "驾驶台" })).toBeVisible();
    const confirm = api.requests.find((request) => request.path.endsWith("/disclaimer/confirm"));
    expect(confirm?.method).toBe("POST");
    expect(confirm?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(confirm?.body).toEqual({ version: "1.0", hash: "a".repeat(64) });
    expect(screen.getByRole("navigation", { name: "主导航" })).toBeInTheDocument();
  });

  it("确认失败显示统一错误信息且不进入主界面", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: false });
    api.forceConfirmError = {
      status: 409,
      body: {
        code: "DISCLAIMER_CHANGED",
        message: "免责声明已更新。",
        nextAction: "请重新阅读。",
        correlationId: "pw-test",
      },
    };
    const { user } = renderApp("/");

    await user.click(await screen.findByRole("button", { name: "我已阅读并了解" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(/免责声明已更新。\s*请重新阅读。/);
    expect(screen.getByRole("dialog", { name: "使用前须知" })).toBeInTheDocument();
    await waitFor(() => {
      expect(screen.queryByRole("navigation", { name: "主导航" })).not.toBeInTheDocument();
    });
  });

  it("主机在确认前可以从须知门退出本机程序", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: false });
    const { user } = renderApp("/");

    await user.click(await screen.findByRole("button", { name: "退出 PitWall" }));

    expect(await screen.findByRole("heading", { name: "PitWall 已退出" })).toBeVisible();
    const exit = api.requests.find((request) => request.path.endsWith("/system/exit"));
    expect(exit?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
  });

  it("局域网设备只看到等待主机确认和只读完整声明，没有确认或退出按钮", async () => {
    new FakePitWallApi({ isHost: false, confirmed: false });
    renderApp("/");

    expect(await screen.findByRole("heading", { name: "请在主机上完成确认" })).toBeVisible();
    expect(screen.getByText("等待主机确认使用前须知")).toBeVisible();
    expect(await screen.findByRole("article", { name: "完整免责声明" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "我已阅读并了解" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "退出 PitWall" })).not.toBeInTheDocument();
    expect(screen.queryByRole("navigation", { name: "主导航" })).not.toBeInTheDocument();
  });
});
