using TeaMate.Core.Privacy;

namespace TeaMate.Core.Banking;

/// <summary>Событие потоковой выдачи ответа агента (SSE): step | delta | reset | done.</summary>
public sealed record BankStreamEvent(string Type, object? Data);

public sealed record BankChatResponse(
    bool IsSuccess,
    string AnswerText,
    string TraceId,
    string SessionId,
    List<ExecutionStepDto> ExecutionSteps,
    PiiProtectionReport PiiProtection,
    ConfirmationActionCard? PendingConfirmation = null,
    UiNavigationAction? NavigationAction = null,
    int TotalLlmCalls = 0,
    int TotalTokensUsed = 0,
    string? ErrorCode = null,
    List<string>? PlanSteps = null,
    GroundingReport? Grounding = null,
    List<QuickReplyGroup>? QuickReplyGroups = null,
    List<DocumentSliderGroup>? DocumentSliders = null,
    DecisionTraceRecord? DecisionTrace = null,
    List<AccountRequisitesCard>? RequisitesCards = null,
    List<StatementCard>? StatementCards = null);

public interface IBankAiAgent
{
    Task<BankChatResponse> ProcessMessageAsync(
        long clientId,
        string sessionId,
        string messageText,
        string? traceId = null,
        CancellationToken ct = default,
        Func<BankStreamEvent, ValueTask>? onEvent = null,
        string? actorRole = null,
        long? actorUserId = null,
        long? actorPostClientId = null);
}
