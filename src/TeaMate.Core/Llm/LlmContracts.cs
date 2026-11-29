using System.Text.Json;
using System.Text.Json.Serialization;

namespace TeaMate.Core.Llm;

/// <summary>
/// Единый интерфейс взаимодействия с LLM (NVIDIA NIM / Nemotron).
/// </summary>
public interface ILlmClient
{
    Task<GeminiGenerateResponse> GenerateContentAsync(
        string prompt,
        string? systemInstruction = null,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? traceId = null,
        CancellationToken ct = default);

    Task<GeminiTurnResponse> ChatTurnAsync(
        List<object> contents,
        object? tools = null,
        string? systemInstruction = null,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? traceId = null,
        CancellationToken ct = default);

    Task<GeminiTurnResponse> ChatTurnNoThinkingAsync(
        List<object> contents,
        object? tools = null,
        string? systemInstruction = null,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? traceId = null,
        CancellationToken ct = default)
        => ChatTurnAsync(contents, tools, systemInstruction, temperature, maxOutputTokens, traceId, ct);

    Task<GeminiTurnResponse> ChatTurnStreamingAsync(
        List<object> contents,
        object? tools,
        string? systemInstruction,
        bool enableThinking,
        Func<string?, ValueTask>? onTextDelta,
        string? traceId = null,
        CancellationToken ct = default)
        => ChatTurnAsync(contents, tools, systemInstruction, traceId: traceId, ct: ct);

    Task<GeminiGenerateResponse> GenerateJsonNoThinkingAsync(
        string prompt,
        string? systemInstruction = null,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? traceId = null,
        CancellationToken ct = default)
        => GenerateContentAsync(prompt, systemInstruction, temperature, maxOutputTokens, traceId, ct);

    Task<GeminiGenerateResponse> GenerateWithModelAsync(
        string prompt,
        string? systemInstruction = null,
        string? modelOverride = null,
        bool enableThinking = false,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? traceId = null,
        CancellationToken ct = default)
        => GenerateJsonNoThinkingAsync(prompt, systemInstruction, temperature, maxOutputTokens, traceId, ct);

    GeminiCallStats GetStats();
}

public interface INvidiaClient : ILlmClient { }
public interface IGeminiClient : ILlmClient { }

/// <summary>Типизированное сообщение диалога (OpenAI-формат) — сериализуется напрямую, без JSON round-trip.</summary>
public sealed record ChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("tool_call_id"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ToolCallId = null,
    [property: JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name = null,
    [property: JsonPropertyName("tool_calls"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ChatToolCall>? ToolCalls = null);

public sealed record ChatToolCall(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("function")] ChatToolCallFunction Function)
{
    [JsonPropertyName("type")] public string Type => "function";
}

public sealed record ChatToolCallFunction(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("arguments")] string Arguments);

public record GeminiFunctionCall(string Name, JsonElement Arguments, string? CallId = null);

public record GeminiTurnResponse(
    bool IsSuccess,
    string? Text,
    GeminiFunctionCall? FunctionCall,
    string? FinishReason,
    int PromptTokens,
    int CandidatesTokens,
    int TotalTokens,
    int AttemptsMade,
    string? ErrorMessage,
    IReadOnlyList<GeminiFunctionCall>? FunctionCalls = null,
    string? Model = null);

public record GeminiCallStats(
    int TotalCalls,
    int CallsInLast60Seconds,
    int RpmLimit,
    int RemainingQuotaInCurrentMinute,
    double CurrentUsagePercent,
    DateTime? OldestCallInWindow,
    int EstimatedWaitMsUntilNextSlot);

public record GeminiGenerateResponse(
    bool IsSuccess,
    string? Text,
    string? FinishReason,
    int PromptTokens,
    int CandidatesTokens,
    int TotalTokens,
    int AttemptsMade,
    string? ErrorMessage,
    string? Model = null);
