using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TeaMate.Core.Configuration;
using TeaMate.Core.Llm;
using TeaMate.Core.Privacy;
using TeaMate.Core.Telemetry;

namespace TeaMate.Core.Banking;

/// <summary>
/// Защищённый Multi-Step AI-агент для управления бизнес-банком ИП (152-ФЗ & Zero-PII-to-LLM).
/// 1. Проверяет согласие субъекта ПДн по ст. 9 152-ФЗ.
/// 2. Токенизирует пользовательский ввод и все ответы банковских инструментов через PiiVaultService ДО отправки в LLM.
/// 3. Выполняет настоящий multi-step ReAct-цикл (до 6 шагов с инструментами на каждом шаге).
/// 4. НЕ имеет инструмента прямого списания денег — создаёт только PaymentIntent (HITL 2.0), который подтверждается на сервере мимо LLM.
/// 5. Детокенизирует на выходе только безопасные отображаемые поля (никогда PAN/CVV/паспорт в тексте).
/// </summary>
public sealed partial class BankAiAgent : IBankAiAgent
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly TimeZoneInfo MoscowTz = ResolveMoscowTz();

    private static TimeZoneInfo ResolveMoscowTz()
    {
        foreach (var id in new[] { "Europe/Moscow", "Russian Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("MSK", TimeSpan.FromHours(3), "MSK", "MSK");
    }

    private sealed class SessionHistory
    {
        public List<ChatMessage> Messages { get; } = new();
        public DateTime LastAccessUtc { get; set; } = DateTime.UtcNow;
    }

    private readonly ILlmClient _llm;
    private readonly IBankService _bank;
    private readonly IB2bBankApiService _b2bBank;
    private readonly IPiiVaultService _piiVault;
    private readonly ILangfuseClient? _langfuse;
    private readonly ILogger<BankAiAgent>? _logger;
    private readonly ISecurityJudgeQueue? _securityJudge;
    private readonly AgentConfig _agentConfig;
    // Память диалога по сессии: хранит СТРОГО обезличенные сообщения (Zero-PII)
    private readonly ConcurrentDictionary<string, SessionHistory> _sessionHistory = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DecisionTraceRecord> _lastDecisionTraces = new(StringComparer.Ordinal);

    /// <summary>Удаляет историю диалога сессии (вызывать вместе с PiiVault.PurgeSession).</summary>
    public void PurgeSessionHistory(string sessionId)
    {
        _sessionHistory.TryRemove(sessionId, out _);
        _lastDecisionTraces.TryRemove(sessionId, out _);
    }

    private void PurgeExpiredHistory()
    {
        var ttl = TimeSpan.FromMinutes(Math.Max(1, _agentConfig.HistoryTtlMinutes));
        var cutoff = DateTime.UtcNow - ttl;
        foreach (var kv in _sessionHistory)
        {
            if (kv.Value.LastAccessUtc < cutoff) _sessionHistory.TryRemove(kv.Key, out _);
        }
    }

    public BankAiAgent(
        ILlmClient llm,
        IBankService bank,
        IPiiVaultService piiVault,
        ILangfuseClient? langfuse = null,
        ILogger<BankAiAgent>? logger = null,
        ISecurityJudgeQueue? securityJudge = null,
        TeaMateConfig? config = null,
        IB2bBankApiService? b2bBank = null)
    {
        _llm = llm ?? throw new ArgumentNullException(nameof(llm));
        _bank = bank ?? throw new ArgumentNullException(nameof(bank));
        _b2bBank = b2bBank ?? new B2bMockBankService();
        _piiVault = piiVault ?? throw new ArgumentNullException(nameof(piiVault));
        _langfuse = langfuse;
        _logger = logger;
        _securityJudge = securityJudge;
        _agentConfig = config?.Agent ?? new AgentConfig();
    }

    public async Task<BankChatResponse> ProcessMessageAsync(
        long clientId,
        string sessionId,
        string messageText,
        string? traceId = null,
        CancellationToken ct = default,
        Func<BankStreamEvent, ValueTask>? onEvent = null,
        string? actorRole = null,
        long? actorUserId = null,
        long? actorPostClientId = null)
    {
        traceId ??= _langfuse?.GenerateTraceId() ?? Guid.NewGuid().ToString("N");
        sessionId = string.IsNullOrWhiteSpace(sessionId) ? $"bank-sess-{clientId}-{Guid.NewGuid():N}" : sessionId.Trim();

        var steps = new List<ExecutionStepDto>();
        var protectedByCategory = new Dictionary<string, int>(StringComparer.Ordinal);
        var warnings = new List<string>();
        int totalProtected = 0;
        int hardBlockedSecrets = 0;

        // 1. Проверка авторизации клиента и согласия по ст. 9 152-ФЗ (с поддержкой B2B-клиентов 2000000020–34)
        var profile = _bank.GetClientProfile(clientId) ?? TryResolveB2bClientProfile(clientId, actorRole);
        if (profile == null)
        {
            return new BankChatResponse(
                IsSuccess: false,
                AnswerText: "Доступ запрещён: профиль клиента ИП/ЮЛ не найден.",
                TraceId: traceId,
                SessionId: sessionId,
                ExecutionSteps: steps,
                PiiProtection: BuildReport(0, 0, protectedByCategory, warnings),
                ErrorCode: "UNAUTHORIZED");
        }

        var effectiveRole = string.IsNullOrWhiteSpace(actorRole) ? profile.Role : actorRole.Trim();
        var b2bActor = new B2bActorContext(
            AuthClientId: clientId,
            Role: effectiveRole,
            UserId: actorUserId ?? ResolveDefaultUserIdForRole(effectiveRole),
            PostClientId: actorPostClientId ?? ResolveDefaultPostIdForRole(effectiveRole));

        // 1b. Привязка session_id к владельцу (защита от cross-session детокенизации)
        if (!_piiVault.TryBindSessionOwner(sessionId, clientId))
        {
            _bank.RecordAudit(clientId, traceId, "SESSION_IDOR_BLOCKED", "bank_chat", "FORBIDDEN",
                "Попытка доступа к чужой сессии PII Vault.");
            return new BankChatResponse(
                IsSuccess: false,
                AnswerText: "Доступ запрещён: указанная сессия принадлежит другому пользователю.",
                TraceId: traceId,
                SessionId: sessionId,
                ExecutionSteps: steps,
                PiiProtection: BuildReport(0, 0, protectedByCategory, warnings),
                ErrorCode: "FORBIDDEN");
        }

        if (!profile.HasFz152Consent)
        {
            _bank.RecordAudit(clientId, traceId, "FZ152_CONSENT_REQUIRED", "bank_chat", "BLOCKED",
                "Запрос отклонён: отсутствует согласие на обработку данных по ст. 9 152-ФЗ.");
            return new BankChatResponse(
                IsSuccess: false,
                AnswerText: "Для работы с AI-ассистентом необходимо подтвердить согласие на обработку данных (ст. 9 152-ФЗ) через POST /api/privacy/consent.",
                TraceId: traceId,
                SessionId: sessionId,
                ExecutionSteps: steps,
                PiiProtection: BuildReport(0, 0, protectedByCategory, warnings),
                ErrorCode: "FZ152_CONSENT_REQUIRED");
        }

        // 2. Обезличивание входящего запроса пользователя ДО попадания в LLM и телеметрию
        var inputTokenized = _piiVault.TokenizeForLlm(sessionId, messageText);
        MergeTokenizationStats(inputTokenized, ref totalProtected, ref hardBlockedSecrets, protectedByCategory, warnings);

        if (inputTokenized.TotalRedacted > 0)
        {
            _bank.RecordAudit(clientId, traceId, "PII_TOKENIZED_INGRESS", "tokenize_user_message", "PROTECTED",
                $"Скрыто ПДн/реквизитов до отправки в LLM: {inputTokenized.TotalRedacted} (секретов заблокировано: {inputTokenized.HardBlockedSecrets}).");
        }

        // 3. Обезличенный системный промпт: стабильный статичный префикс + короткий динамический контекст в конце
        var todayMsk = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, MoscowTz).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var systemInstruction = $"""
            {StaticSystemPrompt}
            КОНТЕКСТ: дата (Минск): {todayMsk}. Роль пользователя: {profile.Role}. Налоговый режим: {profile.TaxRegime}. Разовый лимит подписи: {profile.SinglePaymentLimitRub:N0} BYN.
            """;

        var contents = new List<object>();
        if (_sessionHistory.Count > 256) PurgeExpiredHistory();
        var sessionHist = _sessionHistory.GetOrAdd(sessionId, _ => new SessionHistory());
        var history = sessionHist.Messages;
        lock (history)
        {
            sessionHist.LastAccessUtc = DateTime.UtcNow;
            foreach (var hMsg in history)
            {
                contents.Add(hMsg);
            }
        }
        contents.Add(new ChatMessage("user", inputTokenized.SanitizedText));

        var tools = BankingTools;
        bool blockToolsForOffTopic = _agentConfig.EnablePromptInjectionGuard && IsOffTopicOrPromptInjection(messageText);
        if (blockToolsForOffTopic)
        {
            _logger?.LogWarning(
                "[SECURITY][PROMPT_INJECTION] Зафиксирована попытка Prompt Injection или нецелевой запрос (client={ClientId}, trace={TraceId}, session={SessionId}). Банковские инструменты отключены.",
                clientId, traceId, sessionId);
            _bank.RecordAudit(clientId, traceId, "PROMPT_INJECTION_OR_OFFTOPIC", "bank_chat", "TOOLS_DISABLED",
                "Нецелевой запрос или попытка Prompt Injection: банковские инструменты отключены.");
        }

        ConfirmationActionCard? pendingCard = null;
        UiNavigationAction? navigationAction = null;
        List<QuickReplyGroup>? structuredQuickReplies = null;
        List<DocumentSliderGroup>? documentSliders = null;
        List<AccountRequisitesCard>? requisitesCards = null;
        List<StatementCard>? statementCards = null;
        var apiTraces = new List<ApiCallTrace>();
        var traceFacts = new List<string>();
        var traceAssumptions = new List<string>();
        var traceDataGaps = new List<string>();
        string? clarificationReason = null;
        string? errorExplanation = null;
        bool calledExplainTool = false;
        bool retriedMobileAmount = false;
        bool retriedInvalidByPhone = false;
        int totalLlmCalls = 0;
        int totalTokens = 0;
        string? finalLlmText = null;
        var toolOutputsForGrounding = new List<string> { inputTokenized.SanitizedText };

        var clientRefMap = BuildClientRefMap(clientId);

        // 4. Multi-Step ReAct-цикл: на шагах 1..N-1 доступны инструменты, последний шаг — без инструментов
        int maxTurns = Math.Clamp(_agentConfig.MaxTurns, 1, 12);
        for (int turnIdx = 1; turnIdx <= maxTurns; turnIdx++)
        {
            totalLlmCalls++;
            var turnStartUtc = DateTime.UtcNow;
            var streamer = onEvent != null ? new DetokenizingStreamer(_piiVault, sessionId, clientRefMap, onEvent) : null;
            bool enableThinkingForTurn = _agentConfig.EnableThinking
                && !blockToolsForOffTopic
                && (!_agentConfig.ThinkingFirstTurnOnly || turnIdx == 1);
            var turn = await _llm.ChatTurnStreamingAsync(
                contents: contents,
                tools: (!blockToolsForOffTopic && turnIdx < maxTurns) ? tools : null,
                systemInstruction: systemInstruction,
                enableThinking: enableThinkingForTurn,
                onTextDelta: streamer != null ? streamer.OnDeltaAsync : null,
                traceId: traceId,
                ct: ct);
            var turnEndUtc = DateTime.UtcNow;

            totalTokens += turn.TotalTokens;

            if (_langfuse != null)
            {
                _ = _langfuse.CreateGenerationAsync(
                    traceId: traceId,
                    name: $"bank-agent-llm-turn-{turnIdx}",
                    model: turn.Model ?? "configured-llm",
                    startTime: turnStartUtc,
                    endTime: turnEndUtc,
                    promptTokens: turn.PromptTokens,
                    completionTokens: turn.CandidatesTokens,
                    totalTokens: turn.TotalTokens,
                    input: new { turn = turnIdx, messages_count = contents.Count },
                    output: new { has_tool_calls = (turn.FunctionCalls?.Count ?? 0) > 0 || turn.FunctionCall != null, finish_reason = turn.FinishReason },
                    metadata: new { compliance = "152-fz", zero_pii = true },
                    ct: ct);
            }

            if (!turn.IsSuccess)
            {
                _logger?.LogWarning("[BankAiAgent] LLM error on turn {Turn} (trace={TraceId}): {Error}", turnIdx, traceId, turn.ErrorMessage);
                return new BankChatResponse(
                    IsSuccess: false,
                    AnswerText: $"Временная ошибка при обращении к AI-модели. Повторите запрос позже (код трассировки: {traceId}).",
                    TraceId: traceId,
                    SessionId: sessionId,
                    ExecutionSteps: steps,
                    PiiProtection: BuildReport(totalProtected, hardBlockedSecrets, protectedByCategory, warnings),
                    PendingConfirmation: pendingCard,
                    TotalLlmCalls: totalLlmCalls,
                    TotalTokensUsed: totalTokens,
                    ErrorCode: "LLM_ERROR");
            }

            var calls = turn.FunctionCalls is { Count: > 0 }
                ? turn.FunctionCalls
                : (turn.FunctionCall != null ? new[] { turn.FunctionCall } : Array.Empty<GeminiFunctionCall>());

            if (calls.Count == 0)
            {
                // Защита от галлюцинации карточки: если модель написала «Черновик подготовлен / Подтвердите в карточке»,
                // но НЕ вызвала ни одного инструмента — принудительно просим её реально вызвать инструмент.
                bool hallucinatedDraft = !blockToolsForOffTopic
                    && pendingCard == null
                    && navigationAction == null
                    && turnIdx < maxTurns - 1
                    && !string.IsNullOrWhiteSpace(turn.Text)
                    && (turn.Text.Contains("Черновик подготовлен", StringComparison.OrdinalIgnoreCase)
                        || turn.Text.Contains("Черновик платежа подготовлен", StringComparison.OrdinalIgnoreCase)
                        || turn.Text.Contains("Черновик документа подготовлен", StringComparison.OrdinalIgnoreCase)
                        || turn.Text.Contains("Подтвердите в карточке", StringComparison.OrdinalIgnoreCase));

                if (hallucinatedDraft)
                {
                    if (streamer is { HasEmitted: true }) await onEvent!(new BankStreamEvent("reset", null));
                    _logger?.LogWarning("[BankAiAgent] Model claimed draft prepared without tool call on turn {Turn} (trace={TraceId}); retrying with tool enforcement.", turnIdx, traceId);
                    contents.Add(new ChatMessage("assistant", _piiVault.TokenizeForLlm(sessionId, turn.Text!).SanitizedText));
                    contents.Add(new ChatMessage("user", "ОШИБКА: ты написал текстом, что черновик подготовлен, но НЕ вызвал ни одного инструмента. Карточка подтверждения в UI не создалась. Немедленно вызови нужный банковский инструмент (например, create_payment_document, pay_erip, fill_payment_document или prepare_document_sign) с параметрами из диалога."));
                    continue;
                }

                // Защита для слабых/резервных моделей: на «Почему ты так решил?» обязательно сначала извлечь DecisionTrace через explain_last_decision
                bool missedExplainTool = !blockToolsForOffTopic
                    && !calledExplainTool
                    && turnIdx == 1
                    && _lastDecisionTraces.ContainsKey(sessionId)
                    && System.Text.RegularExpressions.Regex.IsMatch(
                        messageText,
                        @"(?i)(?:почему\s+ты\s+так\s+решил|обоснуй|объясни\s+решени|откуда\s+(?:эти\s+)?цифр)");

                if (missedExplainTool)
                {
                    if (streamer is { HasEmitted: true }) await onEvent!(new BankStreamEvent("reset", null));
                    _logger?.LogWarning("[BankAiAgent] Model answered explain question without calling explain_last_decision on turn 1 (trace={TraceId}); retrying with tool enforcement.", traceId);
                    if (!string.IsNullOrWhiteSpace(turn.Text))
                        contents.Add(new ChatMessage("assistant", _piiVault.TokenizeForLlm(sessionId, turn.Text).SanitizedText));
                    contents.Add(new ChatMessage("user", "Сначала ОБЯЗАТЕЛЬНО вызови инструмент explain_last_decision, чтобы получить точный след последнего решения, и только потом дай простое человеческое объяснение пользователю."));
                    continue;
                }

                // Защита для запроса выписки без периода/счёта: модель не должна спрашивать даты только текстом — обязана вызвать ask_user_choice
                bool missedStatementChoiceTool = !blockToolsForOffTopic
                    && turnIdx == 1
                    && turnIdx < maxTurns - 1
                    && structuredQuickReplies is not { Count: > 0 }
                    && statementCards is not { Count: > 0 }
                    && documentSliders is not { Count: > 0 }
                    && pendingCard == null
                    && IsStatementRequestMissingPeriod(messageText);

                if (missedStatementChoiceTool)
                {
                    if (streamer is { HasEmitted: true }) await onEvent!(new BankStreamEvent("reset", null));
                    _logger?.LogWarning("[BankAiAgent] Model answered statement request without calling ask_user_choice on turn 1 (trace={TraceId}); retrying with tool enforcement.", traceId);
                    if (!string.IsNullOrWhiteSpace(turn.Text))
                        contents.Add(new ChatMessage("assistant", _piiVault.TokenizeForLlm(sessionId, turn.Text).SanitizedText));
                    contents.Add(new ChatMessage("user", "ОШИБКА: пользователь запросил выписку без указания периода, но ты ответил только текстом и НЕ вызвал ask_user_choice — интерактивный слайдер выбора дат и счёта в интерфейсе не появился. Немедленно вызови ask_user_choice(slots: [\"statement_account\", \"period\"]) (или [\"period\"], если конкретный счёт уже указан)!"));
                    continue;
                }

                // Защита для пополнения мобильного без оператора: модель не должна спрашивать оператора только текстом — обязана вызвать ask_user_choice(slots: ["mobile_operator"])
                bool missedMobileOperatorChoiceTool = !blockToolsForOffTopic
                    && turnIdx == 1
                    && turnIdx < maxTurns - 1
                    && structuredQuickReplies is not { Count: > 0 }
                    && pendingCard == null
                    && IsMobileTopUpMissingOperator(messageText);

                if (missedMobileOperatorChoiceTool)
                {
                    if (streamer is { HasEmitted: true }) await onEvent!(new BankStreamEvent("reset", null));
                    _logger?.LogWarning("[BankAiAgent] Model answered mobile top-up without operator using text only on turn 1 (trace={TraceId}); retrying with tool enforcement.", traceId);
                    if (!string.IsNullOrWhiteSpace(turn.Text))
                        contents.Add(new ChatMessage("assistant", _piiVault.TokenizeForLlm(sessionId, turn.Text).SanitizedText));
                    contents.Add(new ChatMessage("user", "ОШИБКА: пользователь хочет пополнить мобильный телефон без указания оператора связи, но ты ответил только текстом и НЕ вызвал ask_user_choice(slots: [\"mobile_operator\"]). Немедленно вызови ask_user_choice(slots: [\"mobile_operator\"])!"));
                    continue;
                }

                // Защита для пополнения мобильного: если в текущем сообщении введён некорректный/иностранный номер, требуем +375 (25/29/33/44)
                bool missedInvalidBelarusPhoneGuard = !blockToolsForOffTopic
                    && !retriedInvalidByPhone
                    && turnIdx < maxTurns - 1
                    && pendingCard == null
                    && HasMobileTopUpFlow(sessionId, inputTokenized.SanitizedText)
                    && !HasUserSpecifiedPhoneInSession(sessionId, inputTokenized.SanitizedText)
                    && IsInvalidBelarusPhoneAttempt(sessionId, inputTokenized.SanitizedText)
                    && !System.Text.RegularExpressions.Regex.IsMatch(
                        turn.Text ?? string.Empty,
                        @"(?i)(?:\+375|белорус|код\w*\s*(?:25|29|33|44)|некоррект|неверн|не\s+соответствует|поддержива\w*\s+только)",
                        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

                if (missedInvalidBelarusPhoneGuard)
                {
                    retriedInvalidByPhone = true;
                    if (streamer is { HasEmitted: true }) await onEvent!(new BankStreamEvent("reset", null));
                    _logger?.LogWarning("[BankAiAgent] Model accepted or skipped invalid mobile phone on turn {Turn} (trace={TraceId}); enforcing BY phone format guard.", turnIdx, traceId);
                    if (!string.IsNullOrWhiteSpace(turn.Text))
                        contents.Add(new ChatMessage("assistant", _piiVault.TokenizeForLlm(sessionId, turn.Text).SanitizedText));
                    contents.Add(new ChatMessage("user", "ОШИБКА: пользователь ввёл некорректный или иностранный номер телефона, который НЕ соответствует белорусскому мобильному формату (+375 и 9 цифр с кодом 25, 29, 33 или 44). Сообщи пользователю, что сейчас поддерживаются только белорусские мобильные номера (+375 с кодом 25, 29, 33 или 44), и попроси ввести корректный белорусский номер. Не предлагай выбор суммы и не создавай черновик."));
                    continue;
                }

                // Защита для пополнения мобильного с оператором, но без суммы: модель обязана вызвать ask_user_choice(slots: ["amount"])
                bool missedMobileAmountChoiceTool = !blockToolsForOffTopic
                    && !retriedMobileAmount
                    && turnIdx <= 2
                    && turnIdx < maxTurns - 1
                    && structuredQuickReplies is not { Count: > 0 }
                    && pendingCard == null
                    && IsMobileTopUpMissingAmount(sessionId, inputTokenized.SanitizedText);

                if (missedMobileAmountChoiceTool)
                {
                    retriedMobileAmount = true;
                    if (streamer is { HasEmitted: true }) await onEvent!(new BankStreamEvent("reset", null));
                    _logger?.LogWarning("[BankAiAgent] Model answered mobile top-up without amount using text only on turn {Turn} (trace={TraceId}); retrying with tool enforcement.", turnIdx, traceId);
                    if (!string.IsNullOrWhiteSpace(turn.Text))
                        contents.Add(new ChatMessage("assistant", _piiVault.TokenizeForLlm(sessionId, turn.Text).SanitizedText));
                    contents.Add(new ChatMessage("user", "ОШИБКА: пользователь просит пополнить мобильный телефон без указания суммы, но ты ответил только текстом и НЕ вызвал ask_user_choice(slots: [\"amount\"]). Немедленно вызови ask_user_choice(slots: [\"amount\"])!"));
                    continue;
                }

                finalLlmText = turn.Text;
                if (streamer != null) await streamer.FlushAsync();
                break;
            }

            if (streamer is { HasEmitted: true }) await onEvent!(new BankStreamEvent("reset", null));

            var toolCallMsgs = calls.Select((c, idx) =>
            {
                var rawArgs = c.Arguments.ValueKind == JsonValueKind.Undefined ? "{}" : c.Arguments.GetRawText();
                var safeArgsForLlm = _piiVault.TokenizeForLlm(sessionId, rawArgs).SanitizedText;
                var safeCallId = string.IsNullOrWhiteSpace(c.CallId) || SensitiveDataDetector.DetectAll(c.CallId).Count > 0
                    ? $"call_{turnIdx}_{idx + 1}"
                    : c.CallId;
                return new ChatToolCall(
                    safeCallId,
                    new ChatToolCallFunction(c.Name, safeArgsForLlm));
            }).ToList();

            var safeAssistantText = string.IsNullOrEmpty(turn.Text)
                ? string.Empty
                : _piiVault.TokenizeForLlm(sessionId, turn.Text).SanitizedText;
            contents.Add(new ChatMessage("assistant", safeAssistantText, ToolCalls: toolCallMsgs));

            for (int i = 0; i < calls.Count; i++)
            {
                var call = calls[i];
                var callId = toolCallMsgs[i].Id;
                var spanStartUtc = DateTime.UtcNow;
                var preSanitizedArgs = _piiVault.TokenizeForLlm(sessionId, toolCallMsgs[i].Function.Arguments).SanitizedText;
                if (onEvent != null)
                {
                    await onEvent(new BankStreamEvent("step_start", new { tool = call.Name, arguments = preSanitizedArgs }));
                }
                var sw = Stopwatch.StartNew();
                var outcome = await ExecuteBankingToolAsync(
                    clientId, sessionId, call.Name, call.Arguments, traceId, inputTokenized.SanitizedText, ct, b2bActor);
                sw.Stop();
                var spanEndUtc = DateTime.UtcNow;

                var rawToolResult = outcome.Result;
                var stepSummary = outcome.Summary;
                var stepStatus = outcome.Status;
                var createdCard = outcome.Card;
                var createdNav = outcome.Nav;
                var stepErrorCode = outcome.ErrorCode;
                var stepReason = outcome.Reason;
                var stepSource = outcome.Source;
                var toolQuickReplies = outcome.QuickReplies;

                if (string.Equals(call.Name, "explain_last_decision", StringComparison.OrdinalIgnoreCase))
                    calledExplainTool = true;
                if (outcome.DocumentSliders is { Count: > 0 })
                {
                    documentSliders ??= new List<DocumentSliderGroup>();
                    documentSliders.AddRange(outcome.DocumentSliders);
                }
                if (outcome.RequisitesCards is { Count: > 0 })
                {
                    requisitesCards ??= new List<AccountRequisitesCard>();
                    requisitesCards.AddRange(outcome.RequisitesCards);
                }
                if (outcome.StatementCards is { Count: > 0 })
                {
                    statementCards ??= new List<StatementCard>();
                    statementCards.AddRange(outcome.StatementCards);
                }
                if (outcome.ApiTraces is { Count: > 0 }) apiTraces.AddRange(outcome.ApiTraces);
                if (outcome.TraceFacts is { Count: > 0 }) traceFacts.AddRange(outcome.TraceFacts);
                if (outcome.TraceAssumptions is { Count: > 0 }) traceAssumptions.AddRange(outcome.TraceAssumptions);
                if (outcome.TraceDataGaps is { Count: > 0 }) traceDataGaps.AddRange(outcome.TraceDataGaps);
                if (!string.IsNullOrWhiteSpace(outcome.ClarificationReason)) clarificationReason = outcome.ClarificationReason;
                if (!string.IsNullOrWhiteSpace(outcome.ErrorExplanation)) errorExplanation = outcome.ErrorExplanation;

                if (createdCard != null) pendingCard = createdCard;
                if (createdNav != null) navigationAction = createdNav;
                if (toolQuickReplies is { Count: > 0 })
                {
                    bool suppressAmountOnInvalidPhone = HasMobileTopUpFlow(sessionId, inputTokenized.SanitizedText)
                        && !HasUserSpecifiedPhoneInSession(sessionId, inputTokenized.SanitizedText)
                        && IsInvalidBelarusPhoneAttempt(sessionId, inputTokenized.SanitizedText);

                    structuredQuickReplies ??= new List<QuickReplyGroup>();
                    foreach (var grp in toolQuickReplies)
                    {
                        if (suppressAmountOnInvalidPhone && string.Equals(grp.SlotId, "amount", StringComparison.OrdinalIgnoreCase))
                            continue;
                        var existingIdx = structuredQuickReplies.FindIndex(g => string.Equals(g.SlotId, grp.SlotId, StringComparison.OrdinalIgnoreCase));
                        if (existingIdx >= 0 && string.Equals(grp.SlotId, "erip_service", StringComparison.OrdinalIgnoreCase))
                        {
                            var merged = structuredQuickReplies[existingIdx].Options.ToList();
                            foreach (var opt in grp.Options)
                            {
                                if (merged.Count >= 6) break;
                                if (!merged.Any(o => string.Equals(o.Value, opt.Value, StringComparison.OrdinalIgnoreCase)))
                                    merged.Add(opt);
                            }
                            structuredQuickReplies[existingIdx] = structuredQuickReplies[existingIdx] with { Options = merged };
                        }
                        else if (existingIdx >= 0)
                        {
                            structuredQuickReplies[existingIdx] = grp;
                        }
                        else
                        {
                            structuredQuickReplies.Add(grp);
                        }
                    }
                }

                var sanitizedArgs = preSanitizedArgs;
                steps.Add(new ExecutionStepDto(
                    Step: steps.Count + 1,
                    Tool: call.Name,
                    Status: stepStatus,
                    Summary: stepSummary,
                    Arguments: sanitizedArgs,
                    ErrorCode: stepErrorCode,
                    Reason: stepReason,
                    Source: stepSource,
                    DurationMs: sw.ElapsedMilliseconds));

                var rawJson = JsonSerializer.Serialize(rawToolResult, JsonOpts);
                var sanitizedToolJson = _piiVault.TokenizeForLlm(sessionId, rawJson);
                MergeTokenizationStats(sanitizedToolJson, ref totalProtected, ref hardBlockedSecrets, protectedByCategory, warnings);
                toolOutputsForGrounding.Add(sanitizedToolJson.SanitizedText);

                if (_langfuse != null)
                {
                    _ = _langfuse.CreateSpanAsync(
                        traceId: traceId,
                        name: $"tool:{call.Name}",
                        startTime: spanStartUtc,
                        endTime: spanEndUtc,
                        input: sanitizedArgs,
                        output: sanitizedToolJson.SanitizedText,
                        metadata: new { status = stepStatus, error_code = stepErrorCode, source = stepSource, duration_ms = sw.ElapsedMilliseconds },
                        ct: ct);
                }

                contents.Add(new ChatMessage("tool", sanitizedToolJson.SanitizedText, ToolCallId: callId, Name: call.Name));

                if (onEvent != null) await onEvent(new BankStreamEvent("step", steps[^1]));
            }

            // Если инструмент уже сформировал карточку подтверждения (pendingCard) —
            // не тратим ещё один вызов LLM и не стримим лишний текст: сразу возвращаем карточку.
            if (_agentConfig.FastReturnOnConfirmationCard && pendingCard != null)
            {
                finalLlmText = BuildInstantCardSummary(pendingCard, null);
                break;
            }
        }

        // 5. Безопасная детокенизация ответа (без раскрытия PAN/CVV/паспорта в тексте и без технических кодов acc_main/acc_tax)
        var rawAnswer = !string.IsNullOrWhiteSpace(finalLlmText)
            ? finalLlmText
            : structuredQuickReplies is { Count: > 0 }
                ? $"Уточните, пожалуйста: {string.Join(", ", structuredQuickReplies.Select(g => g.Title.ToLowerInvariant()))}."
                : "Цепочка операций выполнена. Проверьте детали ниже.";
        var safeAnswer = ReplaceInternalRefsForUser(clientId, _piiVault.SafeDeTokenizeForUser(sessionId, rawAnswer)).Trim();
        if (string.IsNullOrWhiteSpace(safeAnswer))
        {
            safeAnswer = "Не удалось обработать запрос. Уточните, пожалуйста, какую банковскую операцию вы хотите выполнить.";
        }

        var grounding = VerifyAnswerGrounding(safeAnswer, toolOutputsForGrounding);

        if (warnings.Count > 0)
        {
            safeAnswer = $"[Защита данных 152-ФЗ] {string.Join(" ", warnings)}\n\n{safeAnswer}";
        }

        var sanitizedAnswerForHistory = _piiVault.TokenizeForLlm(sessionId, ReplaceInternalRefsForUser(clientId, rawAnswer)).SanitizedText;
        int maxHistoryMessages = Math.Max(0, _agentConfig.MaxHistoryMessages);
        lock (history)
        {
            history.Add(new ChatMessage("user", inputTokenized.SanitizedText));

            // Если на этом ходе была создана карточка подтверждения — сохраняем реальный паттерн
            // assistant(tool_calls) -> tool -> assistant, чтобы LLM видела в истории именно вызов
            // инструмента (few-shot), а не текстовый шаблон, и не пыталась имитировать карточку текстом.
            if (pendingCard != null && steps.Count > 0)
            {
                var lastStep = steps[^1];
                var histCallId = $"hist_{Guid.NewGuid():N}"[..16];
                var safeArgs = string.IsNullOrWhiteSpace(lastStep.Arguments) ? "{}" : lastStep.Arguments;
                history.Add(new ChatMessage(
                    "assistant",
                    string.Empty,
                    ToolCalls: [new ChatToolCall(histCallId, new ChatToolCallFunction(lastStep.Tool, safeArgs))]));
                history.Add(new ChatMessage(
                    "tool",
                    "{\"ok\":true,\"status\":\"pending_confirmation\",\"card_shown\":true}",
                    ToolCallId: histCallId,
                    Name: lastStep.Tool));
                history.Add(new ChatMessage("assistant", "Карточка подтверждения показана пользователю."));
            }
            else
            {
                history.Add(new ChatMessage("assistant", sanitizedAnswerForHistory));
            }

            // Обрезаем историю с начала, не оставляя «осиротевших» tool-сообщений без их assistant(tool_calls)
            while (history.Count > maxHistoryMessages)
            {
                history.RemoveAt(0);
            }
            while (history.Count > 0 && history[0].Role != "user")
            {
                history.RemoveAt(0);
            }
        }

        var planSteps = steps.Select(s => $"{s.Step}. {s.Tool}: {s.Summary}").ToList();

        if (_langfuse != null)
        {
            var traceTags = blockToolsForOffTopic
                ? new[] { "domain:business-bank", "compliance:152-fz", "zero-pii:enforced", "security:prompt-injection" }
                : new[] { "domain:business-bank", "compliance:152-fz", "zero-pii:enforced" };

            _ = _langfuse.CreateTraceAsync(
                traceId: traceId,
                name: "bank-agent-chat",
                userId: $"client:{clientId}",
                sessionId: sessionId,
                metadata: new
                {
                    role = profile.Role,
                    steps_count = steps.Count,
                    pii_protected_count = totalProtected,
                    hard_blocked_secrets = hardBlockedSecrets,
                    has_pending_confirmation = pendingCard != null,
                    grounding_verified = grounding.Verified,
                    prompt_injection_blocked = blockToolsForOffTopic
                },
                tags: traceTags,
                input: inputTokenized.SanitizedText,
                output: sanitizedAnswerForHistory,
                ct: ct);

            _ = _langfuse.LogScoreAsync(
                traceId: traceId,
                name: "prompt_injection_detected",
                value: blockToolsForOffTopic ? 1.0 : 0.0,
                comment: blockToolsForOffTopic
                    ? "Prompt Injection / Off-topic detected; banking tools disabled."
                    : "Clean banking request.",
                ct: ct);

            if (blockToolsForOffTopic)
            {
                _ = _langfuse.LogEventAsync(
                    traceId: traceId,
                    name: "security:prompt-injection",
                    level: "WARNING",
                    message: "Prompt Injection or off-topic request blocked (tools disabled).",
                    metadata: new { client_id = clientId, session_id = sessionId, outcome = "TOOLS_DISABLED" },
                    ct: ct);
            }
        }

        // 6. Асинхронный аудит трейса нейросетью-судьёй (LLM-as-a-Judge) на утечки данных (OK / WARNING / ERROR)
        _securityJudge?.Enqueue(new SecurityJudgeRequest(
            TraceId: traceId,
            ClientId: clientId,
            SessionId: sessionId,
            SanitizedUserQuestion: inputTokenized.SanitizedText,
            RawLlmReplyBeforeFilter: rawAnswer,
            FinalUserReply: safeAnswer,
            ToolNamesCalled: steps.Select(s => s.Tool).ToList()));

        var filteredQuickReplies = structuredQuickReplies?
            .Where(g => !string.Equals(g.SlotId, "erip_service", StringComparison.OrdinalIgnoreCase) || g.Options.Count > 1)
            .ToList();
        var quickReplies = (pendingCard == null && navigationAction == null && filteredQuickReplies is { Count: > 0 })
            ? filteredQuickReplies
            : null;

        if (quickReplies is { Count: > 0 } && string.IsNullOrWhiteSpace(clarificationReason))
        {
            clarificationReason = $"Запрошено уточнение недостающих параметров ({string.Join(", ", quickReplies.Select(g => g.Title))}).";
        }

        DecisionTraceRecord? currentDecisionTrace;
        if (calledExplainTool && _lastDecisionTraces.TryGetValue(sessionId, out var prevTrace))
        {
            currentDecisionTrace = prevTrace;
        }
        else
        {
            currentDecisionTrace = new DecisionTraceRecord(
                TraceId: traceId,
                TimestampUtc: DateTime.UtcNow,
                UserQuery: inputTokenized.SanitizedText,
                ApiCalls: apiTraces,
                FactsFromApi: traceFacts,
                Assumptions: traceAssumptions,
                DataGaps: traceDataGaps,
                ClarificationReason: clarificationReason,
                ErrorExplanation: errorExplanation);
            _lastDecisionTraces[sessionId] = currentDecisionTrace;
        }

        return new BankChatResponse(
            IsSuccess: true,
            AnswerText: safeAnswer,
            TraceId: traceId,
            SessionId: sessionId,
            ExecutionSteps: steps,
            PiiProtection: BuildReport(totalProtected, hardBlockedSecrets, protectedByCategory, warnings),
            PendingConfirmation: pendingCard,
            NavigationAction: navigationAction,
            TotalLlmCalls: totalLlmCalls,
            TotalTokensUsed: totalTokens,
            PlanSteps: planSteps,
            Grounding: grounding,
            QuickReplyGroups: quickReplies,
            DocumentSliders: documentSliders,
            DecisionTrace: currentDecisionTrace,
            RequisitesCards: requisitesCards,
            StatementCards: statementCards);
    }

    private BankClientProfile? TryResolveB2bClientProfile(long clientId, string? actorRole)
    {
        var b2bId = _b2bBank.ResolveB2bClientId(clientId);
        var res = _b2bBank.GetClient(b2bId, new B2bActorContext(clientId, actorRole ?? "Owner", 30700047), "profile-check");
        if (!res.IsSuccess || res.Data == null)
            return null;

        var c = res.Data;
        var role = string.IsNullOrWhiteSpace(actorRole) ? "Owner" : actorRole.Trim();
        var limit = role.Equals("Accountant", StringComparison.OrdinalIgnoreCase) ? 0m
            : role.Equals("Employee", StringComparison.OrdinalIgnoreCase) ? 2_000m
            : 1_000_000m;

        return new BankClientProfile
        {
            ClientId = clientId,
            Role = role,
            FullName = c.Contacts?.ChiefName ?? c.Name,
            CompanyName = c.Name,
            Inn = c.Unp,
            TaxRegime = c.Type.NameShort == "ЮЛ" ? "ОСН (Юридическое лицо РБ)" : "УСН 6% (Налог при УСН РБ)",
            SinglePaymentLimitRub = limit,
            DailyPaymentLimitRub = limit * 5,
            HasFz152Consent = true
        };
    }

    private static long ResolveDefaultUserIdForRole(string role) => role switch
    {
        "Accountant" => 30700048L,
        "SecondSigner" => 30700049L,
        "Employee" => 30700050L,
        _ => 30700047L
    };

    private static long ResolveDefaultPostIdForRole(string role) => role switch
    {
        "Accountant" => 1100000026L,
        "SecondSigner" => 1100000028L,
        "Employee" => 1100000029L,
        _ => 1100000025L
    };

    private static bool IsStatementRequestMissingPeriod(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;
        if (!System.Text.RegularExpressions.Regex.IsMatch(
                text,
                @"\bвыписк\w*",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            return false;
        }
        return !System.Text.RegularExpressions.Regex.IsMatch(
            text,
            @"(?i)(?:\b20\d{2}-\d{2}-\d{2}\b|\b\d{1,2}\.\d{1,2}\.\d{2,4}\b|январ\w*|феврал\w*|март\w*|апрел\w*|ма[йя]\b|июн\w*|июл\w*|август\w*|сентябр\w*|октябр\w*|ноябр\w*|декабр\w*|квартал\w*|недел\w*|месяц\w*|год\w*|\b\d+\s*дн\w*|сегодн\w*|вчера|период:\s*с)",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    private static bool IsMobileTopUpMissingOperator(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        bool isMobileIntent = System.Text.RegularExpressions.Regex.IsMatch(
            text,
            @"(?i)(?:пополн|оплат|закину|перевед)\w*(?:\s+баланс)?\s+(?:мобильн\w*|сотов\w*|телефон\w*|связ\w*)",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!isMobileIntent)
            return false;

        bool hasOperator = System.Text.RegularExpressions.Regex.IsMatch(
            text,
            @"(?i)(?:\b(?:а1|a1|мтс|mts|life|лайф|белтелеком|byfly)\b|life:\)|\b\d{5,7}\b)",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return !hasOperator;
    }

    private List<string> GetCurrentFlowUserMessages(string sessionId, string currentSanitizedMessage)
    {
        var result = new List<string>();
        if (!string.IsNullOrWhiteSpace(sessionId) && _sessionHistory.TryGetValue(sessionId, out var hist))
        {
            var flowMsgs = new List<string>();
            lock (hist.Messages)
            {
                for (int i = hist.Messages.Count - 1; i >= 0; i--)
                {
                    var m = hist.Messages[i];
                    if (string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(m.Content, "Карточка подтверждения показана пользователю.", StringComparison.Ordinal))
                    {
                        break;
                    }

                    if (string.Equals(m.Role, "tool", StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(m.Content)
                        && (m.Content.Contains("\"draft_id\"", StringComparison.Ordinal)
                            || m.Content.Contains("\"intent_id\"", StringComparison.Ordinal)
                            || m.Content.Contains("\"payment_id\"", StringComparison.Ordinal)))
                    {
                        break;
                    }

                    if (string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(m.Content))
                    {
                        flowMsgs.Add(m.Content!);

                        // Если этот шаг явно начинал сценарий пополнения мобильного без суммы, не тянем суммы из старых незавершённых диалогов выше него
                        if (System.Text.RegularExpressions.Regex.IsMatch(
                                m.Content!,
                                @"(?i)(?:пополн|оплат|закину|перевед)\w*(?:\s+баланс)?\s+(?:мобильн\w*|сотов\w*|телефон\w*|связ\w*)",
                                System.Text.RegularExpressions.RegexOptions.CultureInvariant)
                            && !TextContainsExplicitPositiveAmount(m.Content))
                        {
                            break;
                        }
                    }
                }
            }

            flowMsgs.Reverse();
            result.AddRange(flowMsgs);
        }

        if (!string.IsNullOrWhiteSpace(currentSanitizedMessage))
            result.Add(currentSanitizedMessage);

        return result;
    }

    private bool HasMobileTopUpFlow(string sessionId, string currentSanitizedMessage)
    {
        var flowMessages = GetCurrentFlowUserMessages(sessionId, currentSanitizedMessage);
        if (flowMessages.Count == 0)
            return false;

        var combined = string.Join("\n", flowMessages);
        return System.Text.RegularExpressions.Regex.IsMatch(
            combined,
            @"(?i)(?:(?:пополн|оплат|закину|баланс)\w*.*(?:мобильн\w*|сотов\w*|телефон\w*|связ\w*|\b(?:а1|a1|мтс|mts|life|лайф)\b|life:\)|393931|4417781)|(?:оператор\s+(?:а1|a1|мтс|mts|life)))",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    private bool IsMobileTopUpMissingAmount(string sessionId, string currentSanitizedMessage)
    {
        var flowMessages = GetCurrentFlowUserMessages(sessionId, currentSanitizedMessage);
        if (flowMessages.Count == 0)
            return false;

        if (!HasMobileTopUpFlow(sessionId, currentSanitizedMessage))
            return false;

        var combined = string.Join("\n", flowMessages);
        bool hasOperator = System.Text.RegularExpressions.Regex.IsMatch(
            combined,
            @"(?i)(?:\b(?:а1|a1|мтс|mts|life|лайф)\b|life:\)|440211|393931|4417781)",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!hasOperator)
            return false;

        if (HasUserSpecifiedAmountInSession(sessionId, currentSanitizedMessage))
            return false;

        if (!HasUserSpecifiedPhoneInSession(sessionId, currentSanitizedMessage)
            && IsInvalidBelarusPhoneAttempt(sessionId, currentSanitizedMessage))
        {
            return false;
        }

        return HasUserSpecifiedPhoneInSession(sessionId, currentSanitizedMessage)
               || System.Text.RegularExpressions.Regex.IsMatch(
                   currentSanitizedMessage,
                   @"(?i)(?:пополн|оплат|закину|баланс|оператор|\b(?:а1|a1|мтс|mts|life|лайф)\b|life:\)|440211|393931|4417781)",
                   System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    private bool HasUserSpecifiedAmountInSession(string sessionId, string currentSanitizedMessage)
    {
        foreach (var msg in GetCurrentFlowUserMessages(sessionId, currentSanitizedMessage))
        {
            if (TextContainsExplicitPositiveAmount(msg))
                return true;
        }

        return false;
    }

    private bool HasUserSpecifiedPhoneInSession(string sessionId, string currentSanitizedMessage)
        => GetUserValidBelarusPhonesInSession(sessionId, currentSanitizedMessage).NormalizedPhones.Count > 0;

    private (HashSet<string> NormalizedPhones, string? LatestToken) GetUserValidBelarusPhonesInSession(
        string sessionId,
        string currentSanitizedMessage)
    {
        var phones = new HashSet<string>(StringComparer.Ordinal);
        string? latestToken = null;

        foreach (var msg in GetCurrentFlowUserMessages(sessionId, currentSanitizedMessage))
        {
            if (string.IsNullOrWhiteSpace(msg))
                continue;

            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                         msg, @"\[PHONE_\d+\]", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            {
                var detok = _piiVault.DeTokenizeForEditableForm(sessionId, m.Value);
                if (TryNormalizeBelarusMobilePhone(detok, out var norm))
                {
                    phones.Add(norm);
                    latestToken = m.Value;
                }
            }

            var cleaned = System.Text.RegularExpressions.Regex.Replace(
                msg, @"\[[A-Z0-9_]+\]", " ",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);

            foreach (System.Text.RegularExpressions.Match cand in System.Text.RegularExpressions.Regex.Matches(
                         cleaned,
                         @"\+\s*375[\s\-()]*(?:25|29|33|44)[\s\-()]*\d{3}[\s\-()]*\d{2}[\s\-()]*\d{2}",
                         System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            {
                if (TryNormalizeBelarusMobilePhone(cand.Value, out var normRaw))
                    phones.Add(normRaw);
            }
        }

        return (phones, latestToken);
    }

    private bool IsInvalidBelarusPhoneAttempt(string sessionId, string? sanitizedText)
    {
        if (string.IsNullOrWhiteSpace(sanitizedText))
            return false;

        bool sawAnyPhoneToken = false;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                     sanitizedText, @"\[PHONE_\d+\]", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            sawAnyPhoneToken = true;
            var detok = _piiVault.DeTokenizeForEditableForm(sessionId, m.Value);
            if (TryNormalizeBelarusMobilePhone(detok, out _))
                return false;
        }

        if (sawAnyPhoneToken)
            return true;

        var cleaned = System.Text.RegularExpressions.Regex.Replace(
            sanitizedText, @"\[[A-Z0-9_]+\]", " ",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        if (System.Text.RegularExpressions.Regex.IsMatch(
                cleaned,
                @"(?i)(?:лицев\w*\s+сч[её]т|л/с|договор|унп)",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            return false;
        }

        // Удаляем явные коды услуг ЕРИП и явные суммы с валютой, чтобы оценивать только потенциальный ввод телефона
        cleaned = System.Text.RegularExpressions.Regex.Replace(
            cleaned,
            @"(?i)(?:код(?:\s+услуги)?\s*(?:ЕРИП)?\s*\d{4,7}|\b(?:440211|393931|4417781)\b|\b\d{1,4}(?:[.,]\d{1,2})?\s*(?:BYN|руб\w*|р\.?)\b)",
            " ",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        foreach (System.Text.RegularExpressions.Match cand in System.Text.RegularExpressions.Regex.Matches(
                     cleaned,
                     @"(?:\+[\d\s\-()]{4,18}|\b\d[\d\s\-()]{4,15}\d\b)",
                     System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            if (!TryNormalizeBelarusMobilePhone(cand.Value, out _))
                return true;
        }

        return false;
    }

    private static bool TextContainsExplicitPositiveAmount(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var cleaned = System.Text.RegularExpressions.Regex.Replace(
            text, @"\[[A-Z0-9_]+\]", " ",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        cleaned = System.Text.RegularExpressions.Regex.Replace(
            cleaned, @"(?i)\b(?:а1|a1)\b", " ",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        // Удаляем явные телефонные номера (+375..., +7..., 8 (029)...), не затрагивая соседние числа с суммой
        cleaned = System.Text.RegularExpressions.Regex.Replace(
            cleaned, @"(?:\+\d{1,3}[\s\-()]*(?:\d{2,3}[\s\-()]*){2,4}\d{2,4}|\b8[\s\-()]*0\d{2}[\s\-()]*\d{3}[\s\-()]*\d{2}[\s\-()]*\d{2}\b)", " ",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        // Удаляем длинные цельные числа (лицевые счета, УНП, коды услуг ЕРИП от 5 цифр)
        cleaned = System.Text.RegularExpressions.Regex.Replace(
            cleaned, @"\b\d{5,}\b", " ",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        var matches = System.Text.RegularExpressions.Regex.Matches(
            cleaned, @"(?<!\d)\d+(?:[.,]\d{1,2})?(?!\d)",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        foreach (System.Text.RegularExpressions.Match m in matches)
        {
            var norm = m.Value.Replace(',', '.');
            if (decimal.TryParse(norm, NumberStyles.Any, CultureInfo.InvariantCulture, out var val) && val > 0m)
                return true;
        }
        return false;
    }
}
