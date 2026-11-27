using Microsoft.Extensions.Logging;

namespace TeaMate.Core.Privacy;

public sealed class PiiLeakBlockedException : InvalidOperationException
{
    public IReadOnlyList<SensitiveDataCategory> DetectedCategories { get; }

    public PiiLeakBlockedException(IReadOnlyList<SensitiveDataCategory> categories)
        : base($"[152-ФЗ DLP BLOCK] Исходящий запрос во внешнюю LLM заблокирован: обнаружены необезличенные ПДн/реквизиты ({string.Join(", ", categories.Distinct())}).")
    {
        DetectedCategories = categories.Distinct().ToList();
    }
}

/// <summary>
/// Fail-Closed исходящий DLP-барьер на уровне HttpClient (DelegatingHandler).
/// Гарантирует, что НИ ОДИН сырой номер карты (PAN), CVV, 20-значный счёт, паспорт РФ, СНИЛС или телефон
/// физически не сможет покинуть доверенный контур РФ в сторону внешней LLM.
/// </summary>
public sealed class OutboundLlmDlpGuardHandler : DelegatingHandler
{
    private readonly ILogger<OutboundLlmDlpGuardHandler>? _logger;
    private readonly bool _enabled;

    public OutboundLlmDlpGuardHandler(
        bool enabled = true,
        ILogger<OutboundLlmDlpGuardHandler>? logger = null)
    {
        _enabled = enabled;
        _logger = logger;
    }

    public static void EnsureSafeForExternalLlm(string payload, ILogger? logger = null)
    {
        if (string.IsNullOrEmpty(payload))
            return;

        var leaks = SensitiveDataDetector.DetectCriticalLeaks(payload);
        if (leaks.Count > 0)
        {
            var categories = leaks.Select(l => l.Category).Distinct().ToList();
            logger?.LogCritical(
                "[152-ФЗ DLP BLOCK] Предотвращена утечка критичных данных во внешнюю LLM! Категории: {Categories}",
                string.Join(", ", categories));
            throw new PiiLeakBlockedException(categories);
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_enabled && request.Content != null)
        {
            var body = await request.Content.ReadAsStringAsync(cancellationToken);
            EnsureSafeForExternalLlm(body, _logger);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
