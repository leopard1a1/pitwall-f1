import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";

const canary = "sk-pitwall-frontend-secret-canary-4417";

describe("工程师 AI 设置与对话", () => {
  it("主机保存外部 AI 配置只写不回显密钥，并显示连接测试结果与外部披露", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    const { user } = renderApp("/data?section=ai&view=model");

    const mode = await screen.findByLabelText(/服务类型/);
    await user.selectOptions(mode, "External");
    expect(screen.getByRole("note")).toHaveTextContent("最小事实包会发送给该服务");
    expect(screen.getByRole("button", { name: "测试连接" })).toBeDisabled();

    await user.type(screen.getByLabelText(/兼容接口基础地址/), "http://127.0.0.1:11434/v1");
    await user.type(screen.getByLabelText(/模型名/), "qwen-test");
    const keyInput = screen.getByLabelText(/API 密钥（只写不回显）/);
    await user.type(keyInput, canary);
    await user.click(screen.getByRole("button", { name: "保存 AI 配置" }));

    expect(await screen.findByText("AI 配置已保存；密钥不回显。")).toBeVisible();
    const put = api.requests.find(
      (request) => request.method === "PUT" && request.path === "/api/v1/host/ai/config",
    );
    expect(put?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(put?.body).toMatchObject({
      revision: 0,
      mode: "External",
      baseUrl: "http://127.0.0.1:11434/v1",
      model: "qwen-test",
      timeoutSeconds: 30,
      apiKey: canary,
      clearApiKey: false,
    });

    await waitFor(() => expect(keyInput).toHaveValue(""));
    expect(keyInput).toHaveAttribute("placeholder", "已保存密钥；留空表示不修改");
    expect(api.aiStatus.hasApiKey).toBe(true);
    expect(api.aiStatus.revision).toBe(1);
    expect(document.body.textContent ?? "").not.toContain(canary);
    expect(await screen.findByText(/配置修订 1/)).toBeVisible();

    await waitFor(() => expect(screen.getByRole("button", { name: "测试连接" })).toBeEnabled());
    await user.click(screen.getByRole("button", { name: "测试连接" }));
    expect(await screen.findByText(/连接测试：连接成功/)).toBeVisible();
    const test = api.requests.find(
      (request) => request.method === "POST" && request.path === "/api/v1/host/ai/test",
    );
    expect(test?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
  });

  it("AI 可用时工程师面板展示输入并发送问题，回答标注 AI 依据；回退时明确内置摘要", async () => {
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
    api.aiChatResponse = {
      answer: "当前连接正常，正在等待数据。",
      evidenceIds: ["telemetry.connection", "app.rule"],
      model: "qwen-test",
      usedFallback: false,
      state: "Available",
      generatedAt: "2026-12-29T10:00:00Z",
      error: null,
    };
    const { user } = renderApp("/");

    const question = await screen.findByLabelText("向工程师提问");
    expect(screen.getByText(/本地模型 · qwen-test/)).toBeVisible();
    await user.type(question, "现在能回答吗？");
    await user.click(screen.getByRole("button", { name: "发送" }));

    expect(await screen.findByText("当前连接正常，正在等待数据。")).toBeVisible();
    expect(screen.getByText("AI 生成，仅供参考")).toBeVisible();
    expect(screen.getByText("依据：telemetry.connection、app.rule")).toBeVisible();
    const sent = api.requests.find(
      (request) => request.method === "POST" && request.path === "/api/v1/ai/chat",
    );
    expect(sent?.headers.get("X-PitWall-CSRF")).toBe("test-csrf");
    expect(sent?.body).toMatchObject({ question: "现在能回答吗？", page: "总览" });
    expect((sent?.body as { conversationId?: string }).conversationId).toBeTruthy();
    expect(await screen.findByText("你")).toBeVisible();

    api.aiChatResponse = {
      answer: "内置规则摘要（非 AI）：当前连接尚未开始接收。",
      evidenceIds: ["telemetry.connection"],
      model: null,
      usedFallback: true,
      state: "Unavailable",
      generatedAt: "2026-12-29T10:01:00Z",
      error: "模型请求超时。",
    };
    await user.type(question, "为什么这样安排？");
    await user.click(screen.getByRole("button", { name: "发送" }));
    expect(await screen.findByText("内置规则摘要（非 AI）：当前连接尚未开始接收。")).toBeVisible();
    expect(screen.getByText("内置规则摘要（非 AI）")).toBeVisible();
    expect(screen.getByText("模型请求超时。")).toBeVisible();
    expect(screen.getByText("依据：telemetry.connection")).toBeVisible();
  });

  it("AI 暂时不可用时给出说明且不显示聊天输入", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    api.aiStatus = {
      mode: "External",
      baseUrl: "https://example.invalid/v1",
      model: "remote-test",
      timeoutSeconds: 30,
      revision: 2,
      hasApiKey: true,
      state: "Unavailable",
      message: "AI 密钥文件无法读取或解密，请重新填写。",
    };
    renderApp("/");

    expect(await screen.findByText(/AI 密钥文件无法读取或解密/)).toBeVisible();
    expect(screen.getByText("暂时降级为内置规则摘要")).toBeVisible();
    expect(screen.queryByLabelText("向工程师提问")).not.toBeInTheDocument();
    expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
  });
});
