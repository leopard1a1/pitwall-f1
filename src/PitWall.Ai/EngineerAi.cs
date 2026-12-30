using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Ai;

public sealed record AiMessage(string Role, string Content);

public interface IAiChatClient
{
    Task<string> CompleteAsync(
        AiModelConfig config,
        string? apiKey,
        IReadOnlyList<AiMessage> messages,
        CancellationToken cancellationToken);
}

public sealed class AiServiceException(string message, bool transient = false, int? statusCode = null)
    : Exception(message)
{
    public bool Transient { get; } = transient;
    public int? StatusCode { get; } = statusCode;
}

public sealed class OpenAiCompatibleClient : IAiChatClient
{
    private readonly HttpClient _http;

    public OpenAiCompatibleClient(HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new HttpClientHandler(), disposeHandler: false)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    public async Task<string> CompleteAsync(
        AiModelConfig config,
        string? apiKey,
        IReadOnlyList<AiMessage> messages,
        CancellationToken cancellationToken)
    {
        var uri = new Uri(config.BaseUrl!.TrimEnd('/') + "/chat/completions");
        var payload = new
        {
            model = config.Model,
            messages = messages.Select(item => new { role = item.Role, content = item.Content }),
            temperature = 0,
            stream = false,
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(config.TimeoutSeconds));
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                throw new AiServiceException(StatusMessage(status), transient: status is 408 or 429 or >= 500, statusCode: status);
            }

            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            try
            {
                using var document = JsonDocument.Parse(body);
                var content = document.RootElement
                    .GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString();
                if (string.IsNullOrWhiteSpace(content))
                {
                    throw new JsonException("响应内容为空。");
                }

                return content;
            }
            catch (Exception exception) when (exception is JsonException or KeyNotFoundException or IndexOutOfRangeException or InvalidOperationException)
            {
                throw new AiServiceException("AI 服务返回了无法识别的响应。", transient: false);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiServiceException("AI 服务响应超时，已停止等待。", transient: true);
        }
        catch (HttpRequestException exception)
        {
            throw new AiServiceException("无法连接 AI 服务：" + exception.Message, transient: true);
        }
    }

    private static string StatusMessage(int status) => status switch
    {
        401 or 403 => $"AI 服务拒绝了密钥（{status}），请检查密钥与权限。",
        404 => "AI 接口地址或模型不存在（404）。",
        408 or 429 => $"AI 服务暂时不可用或限流（{status}）。",
        >= 500 => $"AI 服务暂时不可用（{status}）。",
        _ => $"AI 服务返回错误（{status}）。",
    };
}

public sealed record AiServiceStatus(
    AiModelMode Mode,
    string? BaseUrl,
    string? Model,
    int TimeoutSeconds,
    long Revision,
    bool HasApiKey,
    string State,
    string? Message);

public sealed class AiConfigConflictException(long currentRevision)
    : Exception("AI 配置已被其他操作修改，请刷新后重试。")
{
    public long CurrentRevision { get; } = currentRevision;
}

public sealed class AiConfigService(AiConfigurationStore store, IAiChatClient client, IDataClock clock)
{
    private readonly object _gate = new();
    private readonly AiConfigurationStore _store = store;
    private readonly IAiChatClient _client = client;
    private readonly IDataClock _clock = clock;

    public AiModelConfig Snapshot
    {
        get
        {
            lock (_gate)
            {
                return _store.Load();
            }
        }
    }

    public AiServiceStatus GetStatus()
    {
        lock (_gate)
        {
            var config = _store.Load();
            if (config.Mode == AiModelMode.Unconnected)
            {
                return ToStatus(config, "Unconfigured", "内置算法继续工作；未连接工程师 AI。");
            }

            try
            {
                _ = _store.ReadSecret();
                return ToStatus(config, "Available", "AI 配置已保存；密钥不回显。");
            }
            catch (AiSecretUnavailableException exception)
            {
                return ToStatus(config, "Unavailable", exception.Message);
            }
        }
    }

    public AiServiceStatus Update(
        long expectedRevision,
        AiModelMode mode,
        string? baseUrl,
        string? model,
        int timeoutSeconds,
        string? newApiKey,
        bool clearApiKey)
    {
        lock (_gate)
        {
            var current = _store.Load();
            if (expectedRevision != current.Revision)
            {
                throw new AiConfigConflictException(current.Revision);
            }

            var next = new AiModelConfig
            {
                Mode = mode,
                BaseUrl = string.IsNullOrWhiteSpace(baseUrl) ? null : baseUrl.Trim(),
                Model = string.IsNullOrWhiteSpace(model) ? null : model.Trim(),
                TimeoutSeconds = timeoutSeconds,
                Revision = current.Revision + 1,
            };
            AiModelConfigValidator.ThrowIfInvalid(next);
            if (!string.IsNullOrWhiteSpace(newApiKey))
            {
                if (newApiKey.Length > 4096)
                {
                    throw new ArgumentOutOfRangeException(nameof(newApiKey), "AI 密钥过长。");
                }

                _store.SaveSecret(newApiKey.Trim());
            }
            else if (clearApiKey)
            {
                _store.ClearSecret();
            }

            _store.Save(next);
            return GetStatus();
        }
    }

    public async Task<bool> TestConnectionAsync(CancellationToken cancellationToken)
    {
        var config = Snapshot;
        if (config.Mode == AiModelMode.Unconnected)
        {
            throw new AiServiceException("未配置工程师 AI，无法测试连接。");
        }

        var key = ReadSecretForCall();
        await _client.CompleteAsync(
            config,
            key,
            [
                new AiMessage("system", "你是连接测试端点，只回复 OK。"),
                new AiMessage("user", "ping"),
            ],
            cancellationToken);
        return true;
    }

    public async Task<string> CompleteAsync(IReadOnlyList<AiMessage> messages, CancellationToken cancellationToken)
    {
        var config = Snapshot;
        if (config.Mode == AiModelMode.Unconnected)
        {
            throw new AiServiceException("未配置工程师 AI。");
        }

        return await _client.CompleteAsync(config, ReadSecretForCall(), messages, cancellationToken);
    }

    private string? ReadSecretForCall()
    {
        try
        {
            return _store.ReadSecret();
        }
        catch (AiSecretUnavailableException)
        {
            throw new AiServiceException("AI 密钥无法使用当前 Windows 用户解密，请重新填写。");
        }
    }

    private AiServiceStatus ToStatus(AiModelConfig config, string state, string message) =>
        new(
            config.Mode,
            config.BaseUrl,
            config.Model,
            config.TimeoutSeconds,
            config.Revision,
            _store.HasSecret,
            state,
            message);
}

public sealed record AiFact(string Id, string Source, DateTimeOffset ObservedAt, string Quality, string Text);

public sealed record AiStandardReply(string Answer, IReadOnlyList<string> EvidenceIds);

public sealed record AiProposalReply(
    string Answer,
    IReadOnlyList<string> EvidenceIds,
    AiProposedAdjustments? Adjustments);

public sealed record AiAnswerResult(
    string Answer,
    IReadOnlyList<string> EvidenceIds,
    string? Model,
    bool UsedFallback,
    string State,
    DateTimeOffset GeneratedAt,
    string? Error);

/// <summary>Typed adjustment proposed by the model. All numbers are bounded assumptions computed by the engine.</summary>
public sealed record AiProposedAdjustments(
    string? Risk,
    string? PreferencePriority,
    decimal? LapDeltaSeconds,
    decimal? PitLaneDeltaSeconds,
    decimal? FuelPerLapKg,
    decimal? DegradationSecondsPerLap,
    decimal? DegradationLow,
    decimal? DegradationHigh,
    int? ExtraLaps,
    int? PitAtLap,
    string? NextCompound);

public sealed record AiProposalAnswerResult(
    string Answer,
    IReadOnlyList<string> EvidenceIds,
    AiProposedAdjustments? Adjustments,
    string? Model,
    bool UsedFallback,
    string State,
    DateTimeOffset GeneratedAt,
    string? Error);

public sealed class EngineerAiService(AiConfigService config, IDataClock clock)
{
    private readonly AiConfigService _config = config;
    private readonly IDataClock _clock = clock;

    public async Task<AiAnswerResult> AskWithFallbackAsync(
        string question,
        string page,
        IReadOnlyList<AiFact> facts,
        CancellationToken cancellationToken)
    {
        var current = _config.GetStatus();
        if (current.State != "Available")
        {
            return Fallback(facts, current.State, current.Message ?? "AI 暂时不可用。");
        }

        var messages = BuildMessages(question, page, facts);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            string content;
            try
            {
                content = await _config.CompleteAsync(messages, cancellationToken);
            }
            catch (AiServiceException exception)
            {
                return Fallback(facts, "Unavailable", exception.Message);
            }

            var validation = Validate(content, facts);
            if (validation.Reply is { } reply)
            {
                return new AiAnswerResult(
                    reply.Answer,
                    reply.EvidenceIds,
                    _config.Snapshot.Model,
                    false,
                    "Available",
                    _clock.UtcNow,
                    null);
            }

            if (attempt == 0)
            {
                messages.Add(new AiMessage(
                    "user",
                    $"上一次输出未通过校验（{validation.Error}）。只返回严格 JSON：{JsonSchemaHint()} 所有 evidenceIds 必须来自给定事实包。"));
            }
        }

        return Fallback(facts, "Unavailable", "AI 输出未通过引用或 Schema 校验，已使用内置事实摘要。");
    }

    /// <summary>
    /// Same evidence and retry rules as a normal answer, plus an optional typed proposal. The model never
    /// calculates result numbers: the server validates the adjustment and runs the built-in engine.
    /// </summary>
    public async Task<AiProposalAnswerResult> AskForProposalAsync(
        string question,
        string page,
        IReadOnlyList<AiFact> facts,
        CancellationToken cancellationToken)
    {
        var current = _config.GetStatus();
        if (current.State != "Available")
        {
            return AsProposalFallback(Fallback(facts, current.State, current.Message ?? "AI 暂时不可用。"));
        }

        var messages = BuildMessages(question, page, facts, allowProposal: true);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            string content;
            try
            {
                content = await _config.CompleteAsync(messages, cancellationToken);
            }
            catch (AiServiceException exception)
            {
                return AsProposalFallback(Fallback(facts, "Unavailable", exception.Message));
            }

            var validation = ValidateProposal(content, facts);
            if (validation.Reply is { } reply)
            {
                return new AiProposalAnswerResult(
                    reply.Answer,
                    reply.EvidenceIds,
                    reply.Adjustments,
                    _config.Snapshot.Model,
                    false,
                    "Available",
                    _clock.UtcNow,
                    null);
            }

            if (attempt == 0)
            {
                messages.Add(new AiMessage(
                    "user",
                    $"上一次输出未通过校验（{validation.Error}）。只返回严格 JSON：{ProposalSchemaHint()} " +
                    "所有 evidenceIds 必须来自给定事实包；proposal 只能使用允许的类型化字段，无法映射时省略 proposal。"));
            }
        }

        return AsProposalFallback(Fallback(facts, "Unavailable", "AI 输出未通过引用、提案或 Schema 校验，已使用内置事实摘要。"));
    }

    private static AiProposalAnswerResult AsProposalFallback(AiAnswerResult fallback) =>
        new(
            fallback.Answer,
            fallback.EvidenceIds,
            null,
            fallback.Model,
            true,
            fallback.State,
            fallback.GeneratedAt,
            fallback.Error);

    private static List<AiMessage> BuildMessages(string question, string page, IReadOnlyList<AiFact> facts) =>
        BuildMessages(question, page, facts, allowProposal: false);

    private static List<AiMessage> BuildMessages(
        string question,
        string page,
        IReadOnlyList<AiFact> facts,
        bool allowProposal) =>
    [
        new AiMessage(
            "system",
            "你是 PitWall 工程师 AI，只能解释给定事实包，不能自行计算或编造数字。" +
            $"只返回严格 JSON：{(allowProposal ? ProposalSchemaHint() : JsonSchemaHint())}。" +
            (allowProposal ? ProposalPrompt() : string.Empty) +
            "evidenceIds 必须是事实包 ID 的非空子集。事实包：" +
            JsonSerializer.Serialize(facts.Select(item => new { id = item.Id, source = item.Source, observedAt = item.ObservedAt, quality = item.Quality, text = item.Text }))),
        new AiMessage("user", $"页面：{page}\n问题：{question}"),
    ];

    private static string JsonSchemaHint() =>
        "{\"answer\":\"非空字符串\",\"evidenceIds\":[\"事实ID\"]}";

    private static string ProposalSchemaHint() =>
        "{\"answer\":\"非空字符串\",\"evidenceIds\":[\"事实ID\"],\"proposal\":{\"risk\":\"Conservative|Balanced|Aggressive\",\"preferencePriority\":\"Tyres|Fuel|Balanced\",\"lapDeltaSeconds\":0,\"pitLaneDeltaSeconds\":0,\"fuelPerLapKg\":0,\"degradationSecondsPerLap\":0,\"degradationLow\":0,\"degradationHigh\":0,\"extraLaps\":0,\"pitAtLap\":0,\"nextCompound\":\"Soft|Medium|Hard|Intermediate|Wet\"}}";

    private static string ProposalPrompt() =>
        "可选 proposal 至少包含一项、只代表待验证的假设调整，不得给出结果数值：" +
        $"risk 只能是 {string.Join('/', StrategyTrialText.RiskOptions)}；" +
        $"preferencePriority 只能是 {string.Join('/', StrategyTrialText.PriorityOptions)}；" +
        $"lapDeltaSeconds 在 ±{StrategyTrialText.MaxAbsLapDeltaSeconds} 秒/圈内；" +
        $"pitLaneDeltaSeconds 在 {StrategyTrialText.MinPitLaneDeltaSeconds}～{StrategyTrialText.MaxPitLaneDeltaSeconds} 秒/次内；" +
        $"fuelPerLapKg 在 {StrategyTrialText.MinFuelPerLapKg}～{StrategyTrialText.MaxFuelPerLapKg} kg/圈内；" +
        $"degradationSecondsPerLap/degradationLow/degradationHigh 必须三者同时给出且 0 ≤ low ≤ seconds ≤ high ≤ {StrategyTrialText.MaxDegradationSeconds} 秒/圈。" +
        $"extraLaps 为 1～{StrategyTrialText.MaxExtraLaps} 的整数（再跑 N 圈）；pitAtLap 为正整数（指定首次进站圈，必须小于基准/延长后的总圈数）；" +
        $"nextCompound 只能为 {string.Join('/', StrategyTrialText.CompoundOptions)}（首停后配方；单独给出时沿用基准主方案首停）。" +
        "动态字段（extraLaps/pitAtLap/nextCompound）只触发内置试算，不会生成可采用提案；只有静态字段可生成待采用提案。" +
        "问题无法映射到这些字段时省略 proposal，并在 answer 中明确说明无法定量试算，不要猜测数字。";

    private static (AiStandardReply? Reply, string? Error) Validate(string content, IReadOnlyList<AiFact> facts)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("answer", out var answerElement) ||
                answerElement.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(answerElement.GetString()) ||
                !root.TryGetProperty("evidenceIds", out var idsElement) ||
                idsElement.ValueKind != JsonValueKind.Array)
            {
                return (null, "缺少非空 answer 或 evidenceIds 数组");
            }

            var ids = idsElement.EnumerateArray()
                .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : null)
                .ToArray();
            if (ids.Length == 0 || ids.Any(string.IsNullOrWhiteSpace))
            {
                return (null, "evidenceIds 必须是事实 ID 的非空数组");
            }

            var allowed = facts.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
            if (ids.Any(id => !allowed.Contains(id!)))
            {
                return (null, "引用包含事实包之外的 ID");
            }

            return (new AiStandardReply(answerElement.GetString()!, ids.Select(id => id!).Distinct().ToArray()), null);
        }
        catch (JsonException)
        {
            return (null, "不是合法 JSON");
        }
    }

    private static (AiProposalReply? Reply, string? Error) ValidateProposal(string content, IReadOnlyList<AiFact> facts)
    {
        var standard = Validate(content, facts);
        if (standard.Reply is null)
        {
            return (null, standard.Error);
        }

        using var document = JsonDocument.Parse(content);
        var root = document.RootElement;
        if (!root.TryGetProperty("proposal", out var proposalElement) ||
            proposalElement.ValueKind == JsonValueKind.Null)
        {
            return (new AiProposalReply(standard.Reply.Answer, standard.Reply.EvidenceIds, null), null);
        }

        if (proposalElement.ValueKind != JsonValueKind.Object)
        {
            return (null, "proposal 必须是对象或省略");
        }

        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "risk",
            "preferencePriority",
            "lapDeltaSeconds",
            "pitLaneDeltaSeconds",
            "fuelPerLapKg",
            "degradationSecondsPerLap",
            "degradationLow",
            "degradationHigh",
            "extraLaps",
            "pitAtLap",
            "nextCompound",
        };
        foreach (var property in proposalElement.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
            {
                return (null, $"proposal 包含不支持的字段 {property.Name}");
            }
        }

        string? risk = null;
        if (proposalElement.TryGetProperty("risk", out var riskElement) && riskElement.ValueKind != JsonValueKind.Null)
        {
            if (riskElement.ValueKind != JsonValueKind.String ||
                riskElement.GetString() is not { } riskValue ||
                !StrategyTrialText.RiskOptions.Contains(riskValue, StringComparer.Ordinal))
            {
                return (null, "proposal.risk 不是已识别的风险选项");
            }

            risk = riskValue;
        }

        string? preferencePriority = null;
        if (proposalElement.TryGetProperty("preferencePriority", out var priorityElement) &&
            priorityElement.ValueKind != JsonValueKind.Null)
        {
            if (priorityElement.ValueKind != JsonValueKind.String ||
                priorityElement.GetString() is not { } priorityValue ||
                !StrategyTrialText.PriorityOptions.Contains(priorityValue, StringComparer.Ordinal))
            {
                return (null, "proposal.preferencePriority 不是已识别的目标选项");
            }

            preferencePriority = priorityValue;
        }

        string? nextCompound = null;
        if (proposalElement.TryGetProperty("nextCompound", out var compoundElement) &&
            compoundElement.ValueKind != JsonValueKind.Null)
        {
            if (compoundElement.ValueKind != JsonValueKind.String ||
                compoundElement.GetString() is not { } compoundValue ||
                !StrategyTrialText.CompoundOptions.Contains(compoundValue, StringComparer.Ordinal))
            {
                return (null, "proposal.nextCompound 不是已识别的轮胎配方");
            }

            nextCompound = compoundValue;
        }

        int? extraLaps = null;
        int? pitAtLap = null;
        foreach (var name in new[] { "extraLaps", "pitAtLap" })
        {
            if (!proposalElement.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var value))
            {
                return (null, $"proposal.{name} 必须是整数");
            }

            if (name == "extraLaps")
            {
                if (value < 1 || value > StrategyTrialText.MaxExtraLaps)
                {
                    return (null, $"proposal.extraLaps 必须在 1～{StrategyTrialText.MaxExtraLaps} 圈以内");
                }

                extraLaps = value;
            }
            else
            {
                if (value < 1)
                {
                    return (null, "proposal.pitAtLap 必须为正整数");
                }

                pitAtLap = value;
            }
        }

        var numbers = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var name in allowed.Where(name =>
                     name is not ("risk" or "preferencePriority" or "nextCompound" or "extraLaps" or "pitAtLap")))
        {
            if (!proposalElement.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (element.ValueKind != JsonValueKind.Number || !element.TryGetDecimal(out var value))
            {
                return (null, $"proposal.{name} 必须是数字");
            }

            numbers[name] = value;
        }

        if (numbers.TryGetValue("lapDeltaSeconds", out var lapDelta) &&
            Math.Abs(lapDelta) > StrategyTrialText.MaxAbsLapDeltaSeconds)
        {
            return (null, "proposal.lapDeltaSeconds 超出允许范围");
        }

        if (numbers.TryGetValue("pitLaneDeltaSeconds", out var pitDelta) &&
            (pitDelta < StrategyTrialText.MinPitLaneDeltaSeconds || pitDelta > StrategyTrialText.MaxPitLaneDeltaSeconds))
        {
            return (null, "proposal.pitLaneDeltaSeconds 超出允许范围");
        }

        if (numbers.TryGetValue("fuelPerLapKg", out var fuel) &&
            (fuel < StrategyTrialText.MinFuelPerLapKg || fuel > StrategyTrialText.MaxFuelPerLapKg))
        {
            return (null, "proposal.fuelPerLapKg 超出允许范围");
        }

        decimal? degradation = null;
        decimal? degradationLow = null;
        decimal? degradationHigh = null;
        var degradationNames = new[] { "degradationSecondsPerLap", "degradationLow", "degradationHigh" };
        var degradationCount = degradationNames.Count(numbers.ContainsKey);
        if (degradationCount is not (0 or 3))
        {
            return (null, "proposal 的损耗倍率三值必须同时给出");
        }

        if (degradationCount == 3)
        {
            degradation = numbers["degradationSecondsPerLap"];
            degradationLow = numbers["degradationLow"];
            degradationHigh = numbers["degradationHigh"];
            if (degradationLow < 0 ||
                degradationHigh > StrategyTrialText.MaxDegradationSeconds ||
                degradationLow > degradation ||
                degradation > degradationHigh)
            {
                return (null, "proposal 的损耗倍率区间无效");
            }
        }

        decimal? Number(string name) => numbers.TryGetValue(name, out var value) ? value : null;

        var adjustments = new AiProposedAdjustments(risk, preferencePriority, Number("lapDeltaSeconds"),
            Number("pitLaneDeltaSeconds"), Number("fuelPerLapKg"),
            degradation, degradationLow, degradationHigh, extraLaps, pitAtLap, nextCompound);
        if (risk is null && preferencePriority is null && nextCompound is null &&
            extraLaps is null && pitAtLap is null && numbers.Count == 0)
        {
            return (null, "proposal 至少需要一项调整");
        }

        return (new AiProposalReply(standard.Reply.Answer, standard.Reply.EvidenceIds, adjustments), null);
    }

    private AiAnswerResult Fallback(IReadOnlyList<AiFact> facts, string state, string error) =>
        new(
            "内置规则摘要（非 AI）：" + (facts.Count == 0
                ? "当前没有可用事实，无法回答该问题。"
                : string.Join("；", facts.Select(item => item.Text))) + "。",
            facts.Select(item => item.Id).ToArray(),
            null,
            true,
            state,
            _clock.UtcNow,
            error);
}
