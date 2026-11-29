using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TeaMate.Core.Configuration;
using TeaMate.Core.Resilience;
using TeaMate.Core.Telemetry;

namespace TeaMate.Core.Llm;

/// <summary>
/// Клиент вызова моделей NVIDIA NIM (ChatModel / FastModel / FallbackModel).
/// Реализует стандартный OpenAI-совместимый протокол с поддержкой reasoning (enable_thinking),
/// function calling, потоковой выдачи (SSE) и интеграции с Langfuse и балансировщиком нагрузки.
/// </summary>
public partial class NvidiaClient : INvidiaClient, IGeminiClient
{
    private readonly HttpClient _httpClient;
    private readonly TeaMateConfig _config;
    private readonly ILlmLoadBalancer _loadBalancer;
    private readonly IRollbackManager _rollbackManager;
    private readonly ILangfuseClient? _langfuse;
    private readonly ILogger<NvidiaClient>? _logger;

    private static readonly JsonSerializerOptions Utf8JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _apiKey;
    private readonly string[] _apiKeys;
    private int _keyIndex = -1;
    private readonly string _model;
    private readonly string _fastModel;
    private readonly string _fallbackModel;
    private readonly string _baseUrl;
    private readonly int _rpmLimit;
    private long _primaryModelCircuitOpenUntilTicks = DateTime.MinValue.Ticks;

    private readonly Queue<DateTime> _callTimestamps = new();
    private readonly object _counterLock = new();
    private int _totalCalls = 0;

    public NvidiaClient(
        HttpClient httpClient,
        TeaMateConfig config,
        ILlmLoadBalancer loadBalancer,
        IRollbackManager rollbackManager,
        ILangfuseClient? langfuse = null,
        ILogger<NvidiaClient>? logger = null)
    {
        _httpClient = httpClient;
        _config = config;
        _loadBalancer = loadBalancer;
        _rollbackManager = rollbackManager;
        _langfuse = langfuse;
        _logger = logger;

        var apiKeyEnvVar = _config.Llm.Proxy.ApiKeyEnvVar;
        if (string.IsNullOrWhiteSpace(apiKeyEnvVar)) apiKeyEnvVar = "NVIDIA_API_KEY";

        _apiKey = Environment.GetEnvironmentVariable(apiKeyEnvVar)
            ?? Environment.GetEnvironmentVariable("NVIDIA_API_KEYS")
            ?? Environment.GetEnvironmentVariable("NVIDIA_API_KEY")
            ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY")
            ?? string.Empty;

        _apiKeys = _apiKey
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        _model = Environment.GetEnvironmentVariable("LLM_MODEL")
            ?? _config.Llm.Models.ChatModel;

        if (string.IsNullOrWhiteSpace(_model))
        {
            _model = "nvidia/nemotron-3-ultra-550b-a55b";
        }

        _fastModel = !string.IsNullOrWhiteSpace(_config.Llm.Models.FastModel)
            ? _config.Llm.Models.FastModel
            : "nvidia/nemotron-3.5-bolt-e4b";

        _fallbackModel = !string.IsNullOrWhiteSpace(_config.Llm.Models.FallbackModel) &&
                         !string.Equals(_config.Llm.Models.FallbackModel, _model, StringComparison.OrdinalIgnoreCase)
            ? _config.Llm.Models.FallbackModel
            : "nvidia/nemotron-3.5-bolt-e4b";

        if (string.Equals(_fallbackModel, _model, StringComparison.OrdinalIgnoreCase))
        {
            _fallbackModel = string.Equals(_model, "nvidia/nemotron-3.5-bolt-e4b", StringComparison.OrdinalIgnoreCase)
                ? "nvidia/nemotron-3-ultra-550b-a55b"
                : "nvidia/nemotron-3.5-bolt-e4b";
        }

        var configBaseUrl = Environment.GetEnvironmentVariable("LLM_BASE_URL")
            ?? _config.Llm.Proxy.BaseUrl;

        _baseUrl = !string.IsNullOrWhiteSpace(configBaseUrl)
            ? configBaseUrl.TrimEnd('/')
            : "https://integrate.api.nvidia.com/v1";

        _rpmLimit = _config.Llm.RateLimits.Rpm > 0 ? _config.Llm.RateLimits.Rpm : 60;
    }

    public Task<GeminiGenerateResponse> GenerateContentAsync(
        string prompt,
        string? systemInstruction = null,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? traceId = null,
        CancellationToken ct = default)
        => GenerateContentCoreAsync(prompt, systemInstruction, temperature, maxOutputTokens, traceId, enableThinking: true, preferredModel: _model, ct: ct);

    public Task<GeminiGenerateResponse> GenerateJsonNoThinkingAsync(
        string prompt,
        string? systemInstruction = null,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? traceId = null,
        CancellationToken ct = default)
        => GenerateContentCoreAsync(prompt, systemInstruction, temperature, maxOutputTokens, traceId, enableThinking: false, preferredModel: _fastModel, ct: ct);

    public Task<GeminiGenerateResponse> GenerateWithModelAsync(
        string prompt,
        string? systemInstruction = null,
        string? modelOverride = null,
        bool enableThinking = false,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? traceId = null,
        CancellationToken ct = default)
        => GenerateContentCoreAsync(
            prompt,
            systemInstruction,
            temperature,
            maxOutputTokens,
            traceId,
            enableThinking: enableThinking,
            preferredModel: !string.IsNullOrWhiteSpace(modelOverride) ? modelOverride : _fastModel,
            ct: ct);

    private async Task<GeminiGenerateResponse> GenerateContentCoreAsync(
        string prompt,
        string? systemInstruction,
        double? temperature,
        int? maxOutputTokens,
        string? traceId,
        bool enableThinking,
        string preferredModel,
        CancellationToken ct)
    {
        var contents = new List<object> { new ChatMessage("user", prompt) };

        var turn = await ChatTurnCoreAsync(
            contents: contents,
            tools: null,
            systemInstruction: systemInstruction,
            temperature: temperature,
            maxOutputTokens: maxOutputTokens,
            traceId: traceId,
            enableThinking: enableThinking,
            preferredModel: preferredModel,
            ct: ct);

        return new GeminiGenerateResponse(
            IsSuccess: turn.IsSuccess,
            Text: turn.Text,
            FinishReason: turn.FinishReason,
            PromptTokens: turn.PromptTokens,
            CandidatesTokens: turn.CandidatesTokens,
            TotalTokens: turn.TotalTokens,
            AttemptsMade: turn.AttemptsMade,
            ErrorMessage: turn.ErrorMessage,
            Model: turn.Model);
    }

    public Task<GeminiTurnResponse> ChatTurnAsync(
        List<object> contents,
        object? tools = null,
        string? systemInstruction = null,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? traceId = null,
        CancellationToken ct = default)
        => ChatTurnCoreAsync(contents, tools, systemInstruction, temperature, maxOutputTokens, traceId, enableThinking: true, preferredModel: _model, ct: ct);

    public Task<GeminiTurnResponse> ChatTurnNoThinkingAsync(
        List<object> contents,
        object? tools = null,
        string? systemInstruction = null,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? traceId = null,
        CancellationToken ct = default)
        => ChatTurnCoreAsync(contents, tools, systemInstruction, temperature, maxOutputTokens, traceId, enableThinking: false, preferredModel: _fastModel, ct: ct);

    public Task<GeminiTurnResponse> ChatTurnStreamingAsync(
        List<object> contents,
        object? tools,
        string? systemInstruction,
        bool enableThinking,
        Func<string?, ValueTask>? onTextDelta,
        string? traceId = null,
        CancellationToken ct = default)
        => ChatTurnCoreAsync(contents, tools, systemInstruction, null, null, traceId, enableThinking, preferredModel: _model, ct: ct, onTextDelta: onTextDelta);

    private async Task<GeminiTurnResponse> ChatTurnCoreAsync(
        List<object> contents,
        object? tools,
        string? systemInstruction,
        double? temperature,
        int? maxOutputTokens,
        string? traceId,
        bool enableThinking,
        string preferredModel,
        CancellationToken ct,
        Func<string?, ValueTask>? onTextDelta = null)
    {
        var temp = temperature ?? _config.Llm.Parameters.Temperature;
        var maxTokens = maxOutputTokens ?? _config.Llm.Parameters.MaxTokens;

        return await _loadBalancer.ScheduleAsync(
            taskName: $"Nvidia:{preferredModel}:ChatTurn",
            work: async token =>
            {
                var lastAttemptedModel = preferredModel;
                var rollbackResult = await _rollbackManager.ExecuteWithRollbackAsync(
                    nodeName: $"Nvidia:{preferredModel}:Turn",
                    action: async (attempt, retryToken) =>
                    {
                        RecordCall();
                        if (attempt > 1 && onTextDelta != null)
                        {
                            await onTextDelta(null);
                        }

                        bool isCircuitOpen = DateTime.UtcNow.Ticks < Volatile.Read(ref _primaryModelCircuitOpenUntilTicks) &&
                                             string.Equals(preferredModel, _model, StringComparison.OrdinalIgnoreCase);

                        var activeModel = (attempt == 1 && !isCircuitOpen) ? preferredModel : _fallbackModel;
                        lastAttemptedModel = activeModel;
                        if (attempt > 1 && !string.Equals(activeModel, preferredModel, StringComparison.OrdinalIgnoreCase))
                        {
                            _logger?.LogInformation("🔀 [NVIDIA Fallback] Попытка {Attempt}: переключение с '{Primary}' на резервную модель '{Fallback}'",
                                attempt, preferredModel, activeModel);
                        }

                        var endpointUrl = $"{_baseUrl}/chat/completions";
                        var requestBody = BuildNvidiaRequestBody(contents, tools, systemInstruction, temp, maxTokens, activeModel, enableThinking);

                        using var request = new HttpRequestMessage(HttpMethod.Post, endpointUrl);
                        request.Content = JsonContent.Create(requestBody, options: Utf8JsonOptions);

                        var activeKey = GetNextApiKey();
                        if (!string.IsNullOrWhiteSpace(activeKey))
                        {
                            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", activeKey);
                        }

                        using var ttftCts = CancellationTokenSource.CreateLinkedTokenSource(retryToken);
                        ttftCts.CancelAfter(TimeSpan.FromSeconds(15));

                        HttpResponseMessage response;
                        try
                        {
                            response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ttftCts.Token);
                            ttftCts.CancelAfter(Timeout.InfiniteTimeSpan);
                        }
                        catch (TeaMate.Core.Privacy.PiiLeakBlockedException)
                        {
                            throw;
                        }
                        catch (Exception ex) when (!retryToken.IsCancellationRequested)
                        {
                            if (string.Equals(activeModel, _model, StringComparison.OrdinalIgnoreCase))
                            {
                                Interlocked.Exchange(ref _primaryModelCircuitOpenUntilTicks, DateTime.UtcNow.AddMinutes(3).Ticks);
                                _logger?.LogWarning("⚡ [CircuitBreaker] Основная модель '{Model}' не ответила вовремя ({Message}). Переключаем трафик на '{Fallback}' на 3 мин.",
                                    _model, ex.Message, _fallbackModel);
                            }
                            throw new NodeTransientException($"Таймаут или обрыв соединения с моделью {activeModel}: {ex.Message}", 503, ex);
                        }

                        using (response)
                        {
                            if (!response.IsSuccessStatusCode)
                            {
                                var errContent = await response.Content.ReadAsStringAsync(retryToken);
                                var statusCode = (int)response.StatusCode;
                                _logger?.LogWarning("⚠️ [NVIDIA API] Ошибка {StatusCode}: {ErrorBody}", statusCode, errContent);

                                if (string.Equals(activeModel, _model, StringComparison.OrdinalIgnoreCase) && statusCode >= 500)
                                {
                                    Interlocked.Exchange(ref _primaryModelCircuitOpenUntilTicks, DateTime.UtcNow.AddMinutes(3).Ticks);
                                }

                                if (statusCode == 429 && response.Headers.RetryAfter?.Delta is { } retryAfter && retryAfter > TimeSpan.Zero)
                                {
                                    var cappedDelay = retryAfter > TimeSpan.FromSeconds(2) ? TimeSpan.FromSeconds(2) : retryAfter;
                                    await Task.Delay(cappedDelay, retryToken);
                                }

                                throw new NodeTransientException(
                                    $"LLM API вернул код {statusCode}: {response.ReasonPhrase}. Детали: {errContent}",
                                    statusCode);
                            }

                            var mediaType = response.Content.Headers.ContentType?.MediaType;
                            if (!string.IsNullOrWhiteSpace(mediaType) &&
                                mediaType.Contains("text/event-stream", StringComparison.OrdinalIgnoreCase))
                            {
                                return (await ParseNvidiaStreamResponseAsync(response, attempt, retryToken, onTextDelta)) with { Model = activeModel };
                            }

                            var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: retryToken);
                            return ParseNvidiaTurnResponse(json, attempt) with { Model = activeModel };
                        }
                    },
                    compensatingRollbackAction: (ex, rollbackToken) =>
                    {
                        _logger?.LogWarning("🔄 [NVIDIA Rollback] Откат состояния после ошибки: {Message}", ex.Message);
                        return Task.CompletedTask;
                    },
                    traceId: traceId,
                    maxRetries: Math.Clamp(_config.Resilience.MaxRetries > 0 ? _config.Resilience.MaxRetries : 2, 1, 3),
                    ct: token);

                if (!rollbackResult.IsSuccess)
                {
                    var lastErr = rollbackResult.ErrorMessage ?? rollbackResult.LastException?.Message ?? "Неизвестная ошибка вызова NVIDIA API";
                    _logger?.LogError("❌ [NVIDIA Failed] Все попытки исчерпаны: {Error}", lastErr);

                    if (_langfuse != null && !string.IsNullOrEmpty(traceId))
                    {
                        _ = _langfuse.LogEventAsync(
                            traceId,
                            "Nvidia:TurnFailed",
                            "ERROR",
                            lastErr,
                            metadata: new { model = lastAttemptedModel, attempts = rollbackResult.AttemptsMade });
                    }

                    return new GeminiTurnResponse(
                        IsSuccess: false,
                        Text: null,
                        FunctionCall: null,
                        FinishReason: "ERROR",
                        PromptTokens: 0,
                        CandidatesTokens: 0,
                        TotalTokens: 0,
                        AttemptsMade: rollbackResult.AttemptsMade,
                        ErrorMessage: lastErr,
                        Model: lastAttemptedModel);
                }

                return rollbackResult.Value!;
            },
            traceId: traceId,
            ct: ct);
    }

    public GeminiCallStats GetStats()
    {
        lock (_counterLock)
        {
            CleanExpiredCalls();
            var activeCount = _callTimestamps.Count;
            var remaining = Math.Max(0, _rpmLimit - activeCount);
            var usagePct = _rpmLimit > 0 ? Math.Round((double)activeCount / _rpmLimit * 100.0, 1) : 0.0;
            DateTime? oldest = activeCount > 0 ? _callTimestamps.Peek() : null;

            int waitMs = 0;
            if (activeCount >= _rpmLimit && oldest.HasValue)
            {
                var expiresAt = oldest.Value.AddSeconds(60);
                var diff = (int)(expiresAt - DateTime.UtcNow).TotalMilliseconds;
                waitMs = Math.Max(0, diff);
            }

            return new GeminiCallStats(
                TotalCalls: _totalCalls,
                CallsInLast60Seconds: activeCount,
                RpmLimit: _rpmLimit,
                RemainingQuotaInCurrentMinute: remaining,
                CurrentUsagePercent: usagePct,
                OldestCallInWindow: oldest,
                EstimatedWaitMsUntilNextSlot: waitMs);
        }
    }

    private string GetNextApiKey()
    {
        if (_apiKeys.Length == 0) return _apiKey;
        if (_apiKeys.Length == 1) return _apiKeys[0];
        var idx = (Interlocked.Increment(ref _keyIndex) & 0x7FFFFFFF) % _apiKeys.Length;
        return _apiKeys[idx];
    }

    private void RecordCall()
    {
        lock (_counterLock)
        {
            _callTimestamps.Enqueue(DateTime.UtcNow);
            _totalCalls++;
            CleanExpiredCalls();
        }
    }

    private void CleanExpiredCalls()
    {
        var cutoff = DateTime.UtcNow.AddSeconds(-60);
        while (_callTimestamps.Count > 0 && _callTimestamps.Peek() < cutoff)
        {
            _callTimestamps.Dequeue();
        }
    }
}
