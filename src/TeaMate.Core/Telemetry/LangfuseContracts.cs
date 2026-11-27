namespace TeaMate.Core.Telemetry;

public interface ILangfuseClient
{
    string GenerateTraceId();
    string GenerateObservationId() => Guid.NewGuid().ToString("N");

    Task CreateTraceAsync(
        string traceId,
        string name,
        string? userId = null,
        string? sessionId = null,
        object? metadata = null,
        string[]? tags = null,
        CancellationToken ct = default);

    Task CreateTraceAsync(
        string traceId,
        string name,
        string? userId,
        string? sessionId,
        object? metadata,
        string[]? tags,
        object? input,
        object? output = null,
        CancellationToken ct = default) => CreateTraceAsync(traceId, name, userId, sessionId, metadata, tags, ct);

    Task CreateSpanAsync(
        string traceId,
        string name,
        DateTime startTime,
        DateTime endTime,
        object? input = null,
        object? output = null,
        object? metadata = null,
        string? parentObservationId = null,
        string? spanId = null,
        CancellationToken ct = default) => Task.CompletedTask;

    Task CreateGenerationAsync(
        string traceId,
        string name,
        string model,
        DateTime startTime,
        DateTime endTime,
        int promptTokens,
        int completionTokens,
        int totalTokens,
        int cachedTokens = 0,
        object? input = null,
        object? output = null,
        object? metadata = null,
        double? calculatedCost = null,
        string? parentObservationId = null,
        string? generationId = null,
        CancellationToken ct = default) => Task.CompletedTask;

    Task LogEventAsync(
        string traceId,
        string name,
        string level = "DEFAULT",
        string? message = null,
        object? metadata = null,
        CancellationToken ct = default);

    Task LogSecurityAlertAsync(
        string traceId,
        long telegramId,
        string toolOrAction,
        string requiredPermission,
        string reason,
        CancellationToken ct = default);

    Task LogScoreAsync(
        string traceId,
        string name,
        double value,
        string? comment = null,
        string? observationId = null,
        CancellationToken ct = default) => Task.CompletedTask;

    double CalculateCost(int promptTokens, int completionTokens, int cachedTokens = 0) => 0.0;
}

public class LangfuseOptions
{
    public string BaseUrl { get; set; } = "http://localhost:3000";
    public string PublicKey { get; set; } = "pk-lf-fotoprint-local";
    public string SecretKey { get; set; } = "sk-lf-fotoprint-local";
    public bool Enabled { get; set; } = true;
    public double PromptTokenCostPer1k { get; set; } = 0.000075;
    public double CompletionTokenCostPer1k { get; set; } = 0.000300;
    public double CachedTokenCostPer1k { get; set; } = 0.00001875;
}
