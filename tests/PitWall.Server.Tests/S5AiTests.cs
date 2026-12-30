using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using PitWall.Ai;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S5AiTests
{
    [Fact]
    public void Dpapi_store_roundtrips_secret_encrypts_disk_and_config_revision_never_exposes_key()
    {
        using var temp = new TempDirectory();
        var store = new AiConfigurationStore(
            new DataDirectoryLayout(temp.Path),
            new AtomicFileWriter(),
            new DpapiSecretProtector());
        var fake = new QueueAiClient("OK");
        var service = new AiConfigService(store, fake, new FixedClock());
        const string canary = "sk-pitwall-secret-canary-9381";

        var updated = service.Update(0, AiModelMode.External, "http://127.0.0.1:11434/v1", "local-model", 10, canary, false);
        _ = service.Update(1, AiModelMode.External, "http://127.0.0.1:11434/v1", "local-model", 10, null, false);
        Assert.Equal(1, updated.Revision);
        Assert.True(updated.HasApiKey);
        Assert.Equal("Available", updated.State);
        Assert.DoesNotContain(canary, updated.ToString()!, StringComparison.Ordinal);
        var configText = File.ReadAllText(Path.Combine(temp.Path, "设置", "ai.json"));
        var secretBytes = File.ReadAllBytes(Path.Combine(temp.Path, "设置", "ai-secret.dpapi"));
        Assert.DoesNotContain(canary, configText, StringComparison.Ordinal);
        Assert.DoesNotContain(canary, Encoding.UTF8.GetString(secretBytes), StringComparison.Ordinal);
        Assert.Equal(canary, store.ReadSecret());
        Assert.Throws<AiConfigConflictException>(() =>
            service.Update(0, AiModelMode.External, "http://127.0.0.1:11434/v1", "local-model", 10, null, false));
        Assert.Throws<SettingsValidationException>(() =>
            service.Update(2, AiModelMode.External, "ftp://bad.example", "m", 10, null, false));

        var cleared = service.Update(2, AiModelMode.External, "http://127.0.0.1:11434/v1", "local-model", 10, null, true);
        Assert.False(cleared.HasApiKey);
        Assert.Null(store.ReadSecret());
    }

    [Fact]
    public async Task Config_service_tests_connection_with_saved_key_and_unconfigured_has_no_key()
    {
        using var temp = new TempDirectory();
        var store = new AiConfigurationStore(
            new DataDirectoryLayout(temp.Path),
            new AtomicFileWriter(),
            new DpapiSecretProtector());
        var fake = new QueueAiClient("OK");
        var service = new AiConfigService(store, fake, new FixedClock());
        Assert.Equal("Unconfigured", service.GetStatus().State);
        service.Update(0, AiModelMode.Local, "http://127.0.0.1:11434/v1", "qwen", 10, "local-secret", false);

        Assert.True(await service.TestConnectionAsync(CancellationToken.None));
        Assert.Equal("local-secret", fake.LastApiKey);
        Assert.Equal("qwen", fake.LastConfig!.Model);
        Assert.Equal("user", fake.LastMessages![1].Role);
        Assert.Equal("ping", fake.LastMessages[1].Content);
    }

    [Fact]
    public async Task Chat_validates_references_retries_once_then_falls_back_to_builtin_facts_on_failure_or_no_ai()
    {
        using var temp = new TempDirectory();
        var store = new AiConfigurationStore(
            new DataDirectoryLayout(temp.Path),
            new AtomicFileWriter(),
            new DpapiSecretProtector());
        var fake = new QueueAiClient(
            "{\"answer\":\"错误引用\",\"evidenceIds\":[\"unknown\"]}",
            "{\"answer\":\"根据事实回答\",\"evidenceIds\":[\"f1\"]}");
        var config = new AiConfigService(store, fake, new FixedClock());
        config.Update(0, AiModelMode.Local, "http://127.0.0.1:11434/v1", "m", 10, "secret", false);
        var engineer = new EngineerAiService(config, new FixedClock());
        var facts = Facts();

        var valid = await engineer.AskWithFallbackAsync("为什么这样安排？", "驾驶台", facts, CancellationToken.None);
        Assert.False(valid.UsedFallback);
        Assert.Equal("根据事实回答", valid.Answer);
        Assert.Equal(["f1"], valid.EvidenceIds);
        Assert.Equal(2, fake.Calls);

        fake.Add("not-json", "{\"answer\":\"伪造\",\"evidenceIds\":[\"f1\",\"bad\"]}");
        var fallback = await engineer.AskWithFallbackAsync("问题", "驾驶台", facts, CancellationToken.None);
        Assert.True(fallback.UsedFallback);
        Assert.StartsWith("内置规则摘要（非 AI）", fallback.Answer, StringComparison.Ordinal);
        Assert.Contains("事实一", fallback.Answer, StringComparison.Ordinal);
        Assert.Equal(["f1", "f2"], fallback.EvidenceIds);
        Assert.Contains("校验", fallback.Error!, StringComparison.Ordinal);
        Assert.Equal(4, fake.Calls);

        fake.Throw = new AiServiceException("AI 服务暂时不可用（500）。", transient: true);
        var transportFallback = await engineer.AskWithFallbackAsync("问题", "驾驶台", facts, CancellationToken.None);
        Assert.True(transportFallback.UsedFallback);
        Assert.Equal("Unavailable", transportFallback.State);
        Assert.Contains("500", transportFallback.Error!, StringComparison.Ordinal);

        config.Update(1, AiModelMode.Unconnected, null, null, 10, null, false);
        var noAi = await engineer.AskWithFallbackAsync("问题", "驾驶台", facts, CancellationToken.None);
        Assert.True(noAi.UsedFallback);
        Assert.Equal("Unconfigured", noAi.State);
        Assert.Null(noAi.Model);
    }

    [Fact]
    public async Task OpenAi_compatible_client_sends_bearer_request_and_maps_failures_and_timeout()
    {
        var handler = new StubHandler(_ => JsonResponse("{\"choices\":[{\"message\":{\"content\":\"OK\"}}]}"));
        var client = new OpenAiCompatibleClient(handler);
        var config = new AiModelConfig
        {
            Mode = AiModelMode.Local,
            BaseUrl = "http://localhost:11434/v1/",
            Model = "qwen-test",
            TimeoutSeconds = 5,
        };
        var content = await client.CompleteAsync(config, "secret-token", [new AiMessage("user", "hello")], CancellationToken.None);
        Assert.Equal("OK", content);
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("http://localhost:11434/v1/chat/completions", handler.Request.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.Request.Headers.Authorization!.Scheme);
        Assert.Equal("secret-token", handler.Request.Headers.Authorization.Parameter);
        using var requestJson = JsonDocument.Parse(handler.Body!);
        Assert.Equal("qwen-test", requestJson.RootElement.GetProperty("model").GetString());
        Assert.Equal("hello", requestJson.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());

        var unauthorized = new OpenAiCompatibleClient(new StubHandler(_ => JsonResponse("{}", HttpStatusCode.Unauthorized)));
        var error = await Assert.ThrowsAsync<AiServiceException>(() =>
            unauthorized.CompleteAsync(config, "bad", [new AiMessage("user", "x")], CancellationToken.None));
        Assert.Equal(401, error.StatusCode);
        Assert.False(error.Transient);
        Assert.Contains("401", error.Message, StringComparison.Ordinal);

        var serverError = new OpenAiCompatibleClient(new StubHandler(_ => JsonResponse("{}", HttpStatusCode.InternalServerError)));
        var transient = await Assert.ThrowsAsync<AiServiceException>(() =>
            serverError.CompleteAsync(config, null, [new AiMessage("user", "x")], CancellationToken.None));
        Assert.True(transient.Transient);

        var malformed = new OpenAiCompatibleClient(new StubHandler(_ => JsonResponse("{\"unexpected\":true}")));
        await Assert.ThrowsAsync<AiServiceException>(() =>
            malformed.CompleteAsync(config, null, [new AiMessage("user", "x")], CancellationToken.None));

        var timeoutClient = new OpenAiCompatibleClient(new StubHandler(async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return JsonResponse("{}");
        }));
        var timed = await Assert.ThrowsAsync<AiServiceException>(() =>
            timeoutClient.CompleteAsync(config with { TimeoutSeconds = 1 }, null, [new AiMessage("user", "x")], CancellationToken.None));
        Assert.Contains("超时", timed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Public_ai_status_exposes_only_mode_model_state_to_confirmed_remote_and_keeps_config_host_only()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        const string canary = "sk-remote-canary-77213";
        using var configRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/ai/config",
            new UpdateAiConfigRequest(0, "External", "http://127.0.0.1:11434/v1", "remote-test-model", 15, canary, false),
            bootstrap.CsrfToken,
            host.BaseUri.GetLeftPart(UriPartial.Authority));
        var configResponse = await host.Client.SendAsync(configRequest);
        Assert.Equal(HttpStatusCode.OK, configResponse.StatusCode);

        using var remote = host.CreateRemoteClient();
        var publicResponse = await remote.GetAsync("/api/v1/ai/status");
        var publicBody = await publicResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, publicResponse.StatusCode);
        using var json = JsonDocument.Parse(publicBody);
        var properties = json.RootElement.EnumerateObject().Select(property => property.Name).Order().ToArray();
        Assert.Equal(["message", "mode", "model", "state"], properties);
        Assert.Equal("External", json.RootElement.GetProperty("mode").GetString());
        Assert.Equal("remote-test-model", json.RootElement.GetProperty("model").GetString());
        Assert.Equal("Available", json.RootElement.GetProperty("state").GetString());
        Assert.DoesNotContain(canary, publicBody, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", publicBody, StringComparison.Ordinal);
        Assert.DoesNotContain("baseUrl", publicBody, StringComparison.Ordinal);
        Assert.DoesNotContain("hasApiKey", publicBody, StringComparison.Ordinal);

        var remoteBootstrap = await host.GetBootstrapAsync(remote);
        using var remoteConfig = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/ai/config",
            new UpdateAiConfigRequest(1, "Unconnected", null, null, 15, null, true),
            remoteBootstrap.CsrfToken,
            host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority));
        var remoteConfigResponse = await remote.SendAsync(remoteConfig);
        Assert.Equal(HttpStatusCode.Forbidden, remoteConfigResponse.StatusCode);
        using var remoteTest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/host/ai/test",
            new { },
            remoteBootstrap.CsrfToken,
            host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority));
        var remoteTestResponse = await remote.SendAsync(remoteTest);
        Assert.Equal(HttpStatusCode.Forbidden, remoteTestResponse.StatusCode);

        var hostStatus = await host.Client.GetFromJsonAsync<AiStatusDto>("/api/v1/host/ai/status", PitWallJson.Options);
        Assert.Equal(1, hostStatus!.Revision);
        Assert.True(hostStatus.HasApiKey);
        Assert.Equal("http://127.0.0.1:11434/v1", hostStatus.BaseUrl);
    }

    [Fact]
    public async Task Ai_config_rejects_remote_and_chat_falls_back_without_ai()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        using var remote = host.CreateRemoteClient();
        var remoteStatus = await remote.GetAsync("/api/v1/host/ai/status");
        Assert.Equal(HttpStatusCode.Forbidden, remoteStatus.StatusCode);

        var remoteBootstrap = await host.GetBootstrapAsync(remote);
        using var chat = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/ai/chat",
            new AiChatRequest("当前连接怎么样？", "驾驶台"),
            remoteBootstrap.CsrfToken,
            host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority));
        var chatResponse = await remote.SendAsync(chat);
        var answer = await chatResponse.Content.ReadFromJsonAsync<AiChatResponseDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, chatResponse.StatusCode);
        Assert.True(answer!.UsedFallback);
        Assert.Equal("Unconfigured", answer.State);
        Assert.StartsWith("内置规则摘要（非 AI）", answer.Answer, StringComparison.Ordinal);
        Assert.Contains("telemetry.connection", answer.EvidenceIds);
    }

    [Fact]
    public async Task Ai_config_api_saves_encrypted_key_without_echo_and_unreachable_service_degrades()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var status = await host.Client.GetFromJsonAsync<AiStatusDto>("/api/v1/host/ai/status", PitWallJson.Options);
        Assert.Equal("Unconfigured", status!.State);
        Assert.Equal(0, status.Revision);
        Assert.False(status.HasApiKey);
        const string canary = "sk-api-canary-99181";
        using var configRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/ai/config",
            new UpdateAiConfigRequest(0, "External", "http://127.0.0.1:1/v1", "test-model", 2, canary, false),
            bootstrap.CsrfToken,
            origin);
        var configResponse = await host.Client.SendAsync(configRequest);
        var configBody = await configResponse.Content.ReadAsStringAsync();
        var configured = JsonSerializer.Deserialize<AiStatusDto>(configBody, PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, configResponse.StatusCode);
        Assert.True(configured!.HasApiKey);
        Assert.Equal("Available", configured.State);
        Assert.DoesNotContain(canary, configBody, StringComparison.Ordinal);
        var dataText = File.ReadAllText(Path.Combine(host.DataRoot, "设置", "ai.json"));
        Assert.DoesNotContain(canary, dataText, StringComparison.Ordinal);

        using var testRequest = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/host/ai/test",
            new { },
            bootstrap.CsrfToken,
            origin);
        var testResponse = await host.Client.SendAsync(testRequest);
        var test = await testResponse.Content.ReadFromJsonAsync<AiConnectionTestDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, testResponse.StatusCode);
        Assert.False(test!.Success);
        Assert.False(string.IsNullOrWhiteSpace(test.Message));

        using var chat = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/ai/chat",
            new AiChatRequest("为什么这样安排？", "驾驶台"),
            bootstrap.CsrfToken,
            origin);
        var chatResponse = await host.Client.SendAsync(chat);
        var answer = await chatResponse.Content.ReadFromJsonAsync<AiChatResponseDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, chatResponse.StatusCode);
        Assert.True(answer!.UsedFallback);
        Assert.Equal("Unavailable", answer.State);
        Assert.False(string.IsNullOrWhiteSpace(answer.Error));
    }

    private static AiFact[] Facts() =>
    [
        new("f1", "内置测试", DateTimeOffset.UnixEpoch, "测试事实", "事实一"),
        new("f2", "内置测试", DateTimeOffset.UnixEpoch, "测试事实", "事实二"),
    ];

    private static HttpResponseMessage JsonResponse(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class QueueAiClient : IAiChatClient
    {
        private readonly Queue<string> _responses;
        public QueueAiClient(params string[] responses) => _responses = new Queue<string>(responses);
        public int Calls { get; private set; }
        public string? LastApiKey { get; private set; }
        public AiModelConfig? LastConfig { get; private set; }
        public IReadOnlyList<AiMessage>? LastMessages { get; private set; }
        public Exception? Throw { get; set; }

        public void Add(params string[] responses)
        {
            foreach (var response in responses) _responses.Enqueue(response);
        }

        public Task<string> CompleteAsync(AiModelConfig config, string? apiKey, IReadOnlyList<AiMessage> messages, CancellationToken cancellationToken)
        {
            Calls++;
            LastConfig = config;
            LastApiKey = apiKey;
            LastMessages = messages;
            if (Throw is not null) throw Throw;
            return Task.FromResult(_responses.Dequeue());
        }
    }

    private sealed class StubHandler(Func<CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        private readonly Func<CancellationToken, Task<HttpResponseMessage>> _handler = handler;
        public StubHandler(Func<CancellationToken, HttpResponseMessage> handler)
            : this(token => Task.FromResult(handler(token)))
        {
        }

        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return await _handler(cancellationToken);
        }
    }

    private sealed class FixedClock : IDataClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pitwall-ai-tests-" + Guid.NewGuid().ToString("N"));
        public TempDirectory() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
