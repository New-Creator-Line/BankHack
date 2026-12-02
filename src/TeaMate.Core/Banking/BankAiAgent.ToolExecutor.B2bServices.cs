using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TeaMate.Core.Privacy;

namespace TeaMate.Core.Banking;

public sealed partial class BankAiAgent
{
    private bool TryExecuteB2bExtendedTool(
        long clientId,
        long b2bClientId,
        string sessionId,
        B2bActorContext actor,
        string toolName,
        JsonElement args,
        string reqId,
        out ToolOutcome outcome)
    {
        switch (toolName)
        {
            case "get_incoming_payments":
            {
                var payer = DetokenizeDraftField(sessionId, GetStringArg(args, "payer"));
                var accountIban = DetokenizeDraftField(sessionId, GetStringArg(args, "account_iban"));
                var dateFrom = GetStringArg(args, "date_from");
                var dateTo = GetStringArg(args, "date_to");
                var limit = GetIntArg(args, "limit", 20);

                if (!string.IsNullOrWhiteSpace(payer))
                {
                    var selfClient = _b2bBank.GetClient(b2bClientId, actor, reqId).Data;
                    if (selfClient != null && IsSelfOrganizationQuery(payer, selfClient.Name))
                    {
                        payer = null;
                    }
                }

                var path = $"/api/v1/clients/{b2bClientId}/incoming-payments";
                var simErr = _b2bBank.CheckSimulatedError(path);
                var res = _b2bBank.GetIncomingPayments(
                    b2bClientId, actor, reqId,
                    payer: string.IsNullOrWhiteSpace(payer) ? null : payer,
                    dateFrom: dateFrom,
                    dateTo: dateTo,
                    accountNumber: string.IsNullOrWhiteSpace(accountIban) ? null : accountIban,
                    limit: Math.Clamp(limit, 1, 100),
                    simulatedError: simErr);

                if (!res.IsSuccess || res.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(path, "GET", res.HttpStatus, res.ErrorCode ?? "API_ERROR",
                        res.ErrorMessage ?? "Ошибка загрузки входящих поступлений.",
                        "Сервис входящих зачислений временно недоступен. Повторите запрос позже или проверьте остатки по счетам.");
                    return true;
                }

                var list = res.Data;
                var total = list.Sum(p => p.Amount);
                var keyNums = list.Select(p => $"{p.PayerName}: {p.Amount.ToString("N2", CultureInfo.InvariantCulture)} {p.Currency}").Take(6).ToList();
                var trace = new ApiCallTrace(path, "GET", 200, keyNums, list.Select(p => p.PaymentId).ToList());
                var facts = list.Count == 0
                    ? new List<string> { "По заданным условиям входящих поступлений на расчётные счета не найдено." }
                    : new List<string> { $"Проверен реестр входящих зачислений: найдено {list.Count} поступл. на общую сумму {total.ToString("N2", CultureInfo.InvariantCulture)} BYN." };
                var gaps = list.Count == 0
                    ? new List<string> { "Входящие зачисления за выбранный период или от указанного плательщика отсутствуют." }
                    : new List<string>();

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        source_label = "Реестр входящих поступлений",
                        count = list.Count,
                        total_amount_byn = total,
                        payments = list,
                        hint = list.Count == 0
                            ? "Входящих поступлений не найдено. Предложите уточнить плательщика, изменить период или проверить текущие остатки по счетам."
                            : "Перечислите ключевые поступления (дату, плательщика, сумму в BYN, счёт и назначение) простым языком без технических кодов."
                    },
                    Summary: list.Count == 0 ? "Входящих поступлений не найдено" : $"Входящих поступлений: {list.Count} на {total.ToString("N2", CultureInfo.InvariantCulture)} BYN",
                    Status: list.Count == 0 ? "empty" : "ok",
                    Card: null,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: "Реестр входящих поступлений",
                    ApiTraces: [trace],
                    TraceFacts: facts,
                    TraceDataGaps: gaps);
                return true;
            }

            case "check_counterparty_risk":
            {
                var query = DetokenizeDraftField(sessionId, GetStringArg(args, "query"));
                var unp = DetokenizeDraftField(sessionId, GetStringArg(args, "unp"));

                if (!string.IsNullOrWhiteSpace(query))
                {
                    query = Regex.Replace(query, @"^(?:унп|unp|инн|inn)\s*[:№#=\-]?\s*", "", RegexOptions.IgnoreCase).Trim();
                }
                if (!string.IsNullOrWhiteSpace(unp))
                {
                    var digits = SensitiveDataDetector.ExtractDigits(unp);
                    if (digits.Length is 9 or 10 or 12) unp = digits;
                }
                if (string.IsNullOrWhiteSpace(unp) && !string.IsNullOrWhiteSpace(query) && query.All(char.IsDigit) && query.Length == 9)
                {
                    unp = query;
                    query = null;
                }

                if (string.IsNullOrWhiteSpace(query) && string.IsNullOrWhiteSpace(unp))
                {
                    outcome = new ToolOutcome(
                        new { ok = false, error_code = "MISSING_COUNTERPARTY", message = "Укажите название или 9-значный УНП контрагента для проверки рисков." },
                        "Не указан контрагент для проверки", "clarification_required", null, null, "MISSING_COUNTERPARTY",
                        "Не указано наименование или УНП контрагента.", "Проверка контрагента",
                        ClarificationReason: "Не указан контрагент для проверки на риски.");
                    return true;
                }

                var path = $"/api/v1/clients/{b2bClientId}/counterparty-risk";
                var simErr = _b2bBank.CheckSimulatedError(path);
                var res = _b2bBank.CheckCounterpartyRisk(b2bClientId, actor, reqId, query, unp, simErr);
                if (!res.IsSuccess || res.Data == null)
                {
                    if (res.HttpStatus == 404)
                    {
                        var displayQuery = !string.IsNullOrWhiteSpace(unp) ? unp : query ?? string.Empty;
                        outcome = new ToolOutcome(
                            new
                            {
                                ok = false,
                                error_code = "COUNTERPARTY_RISK_NOT_FOUND",
                                query = displayQuery,
                                message = $"Сведения о контрагенте «{displayQuery}» в реестре проверки рисков не найдены. Проверьте название или 9-значный УНП."
                            },
                            "Контрагент не найден в реестре рисков", "empty", null, null, "COUNTERPARTY_RISK_NOT_FOUND",
                            "Сведения о рисках контрагента не найдены.", "Проверка благонадёжности контрагента",
                            ApiTraces: [new ApiCallTrace(path, "GET", 404, [], [])],
                            TraceDataGaps: [$"В реестре проверки контрагентов отсутствуют сведения по запросу «{displayQuery}»."],
                            ClarificationReason: "Уточните точное название или 9-значный УНП контрагента.");
                        return true;
                    }

                    outcome = BuildB2bErrorOutcome(path, "GET", res.HttpStatus, res.ErrorCode ?? "API_ERROR",
                        res.ErrorMessage ?? "Ошибка сервиса проверки контрагента.",
                        "Сервис проверки контрагентов временно недоступен. Повторите попытку позже.");
                    return true;
                }

                var r = res.Data;
                var facts = new List<string>
                {
                    $"Проверен контрагент «{r.CounterpartyName}» (УНП {r.Unp}): {r.RiskLevelLabel}, индекс надёжности {r.ReliabilityScore}/100, статус в ЕГР «{r.RegistryStatus}».",
                    $"Налоговая задолженность: {r.TaxDebtByn.ToString("N2", CultureInfo.InvariantCulture)} BYN; исполнительных производств: {r.ActiveEnforcementCases}; требования АИС ИДО: {(r.HasAisIdoDemands ? "есть" : "нет")}. Остаток проверок в месяце: {r.RemainingMonthlyChecks}."
                };
                if (r.RiskFactors.Count > 0)
                {
                    facts.Add($"Выявленные факторы риска: {string.Join("; ", r.RiskFactors)}.");
                }

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        source_label = "Проверка благонадёжности контрагента",
                        report = r
                    },
                    Summary: $"Проверка {r.CounterpartyName}: {r.RiskLevelLabel} ({r.ReliabilityScore}/100)",
                    Status: "ok",
                    Card: null,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: "Проверка благонадёжности контрагента",
                    ApiTraces: [new ApiCallTrace(path, "GET", 200, [$"{r.RiskLevelLabel}", $"{r.ReliabilityScore}/100"], [r.Unp])],
                    TraceFacts: facts);
                return true;
            }

            case "get_bank_correspondence":
            {
                var filter = GetStringArg(args, "filter")?.Trim().ToLowerInvariant() ?? "all";
                var topic = DetokenizeDraftField(sessionId, GetStringArg(args, "topic"));
                var limit = GetIntArg(args, "limit", 20);

                var path = $"/api/v1/clients/{b2bClientId}/correspondence";
                var simErr = _b2bBank.CheckSimulatedError(path);
                var res = _b2bBank.GetBankCorrespondence(
                    b2bClientId, actor, reqId,
                    filter: filter,
                    topic: string.IsNullOrWhiteSpace(topic) ? null : topic,
                    limit: Math.Clamp(limit, 1, 100),
                    simulatedError: simErr);

                if (!res.IsSuccess || res.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(path, "GET", res.HttpStatus, res.ErrorCode ?? "API_ERROR",
                        res.ErrorMessage ?? "Ошибка загрузки переписки с банком.",
                        "Сервис переписки с банком временно недоступен. Повторите запрос позже.");
                    return true;
                }

                var list = res.Data;
                var unreadCount = list.Count(m => !m.IsRead);
                var replyCount = list.Count(m => m.RequiresReply);
                var facts = list.Count == 0
                    ? new List<string> { "Писем и уведомлений по заданному фильтру в переписке с банком нет." }
                    : new List<string> { $"Проверена переписка с банком: найдено {list.Count} сообщ. (непрочитанных: {unreadCount}, требуют ответа: {replyCount})." };
                var gaps = list.Count == 0
                    ? new List<string> { "Входящие и исходящие сообщения с банком по указанным условиям отсутствуют." }
                    : new List<string>();

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        source_label = "Переписка и уведомления банка",
                        count = list.Count,
                        unread_count = unreadCount,
                        requires_reply_count = replyCount,
                        messages = list,
                        hint = list.Count == 0
                            ? "Сообщений не найдено. Если клиент хочет написать в банк, уточните тему и текст обращения."
                            : "Кратко перечислите письма (тема, дата, от кого, нужен ли ответ и срок) простым языком. Если есть запрос, требующий ответа, предложите подготовить ответное обращение."
                    },
                    Summary: list.Count == 0 ? "Переписка с банком пуста" : $"Сообщений с банком: {list.Count} (непрочитанных: {unreadCount})",
                    Status: list.Count == 0 ? "empty" : "ok",
                    Card: null,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: "Переписка с банком",
                    ApiTraces: [new ApiCallTrace(path, "GET", 200, [$"messages={list.Count}", $"unread={unreadCount}"], list.Select(m => m.MessageId).ToList())],
                    TraceFacts: facts,
                    TraceDataGaps: gaps);
                return true;
            }

            case "send_bank_correspondence":
            {
                var subject = DetokenizeDraftField(sessionId, GetStringArg(args, "subject"));
                var body = DetokenizeDraftField(sessionId, GetStringArg(args, "body"));
                var category = GetStringArg(args, "category")?.Trim().ToLowerInvariant() ?? "inquiry";
                var replyToId = GetStringArg(args, "reply_to_message_id")?.Trim();

                if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(body))
                {
                    var missing = new List<string>();
                    if (string.IsNullOrWhiteSpace(subject)) missing.Add("тема обращения");
                    if (string.IsNullOrWhiteSpace(body)) missing.Add("текст сообщения");
                    outcome = new ToolOutcome(
                        new
                        {
                            ok = false,
                            error_code = "MISSING_REQUIRED_FIELDS",
                            missing_fields = missing,
                            message = $"Для подготовки обращения в банк уточните: {string.Join(", ", missing)}."
                        },
                        "Не хватает данных для обращения в банк", "clarification_required", null, null, "MISSING_REQUIRED_FIELDS",
                        "Не указана тема или текст обращения в банк.", "Подготовка обращения в банк",
                        ClarificationReason: $"Не указаны обязательные поля обращения: {string.Join(", ", missing)}.");
                    return true;
                }

                var categoryLabel = category switch
                {
                    "compliance" => "Ответ на запрос комплаенс",
                    "request" => "Запрос документов / сведений",
                    "tariff" => "Вопрос по тарифам и подписке",
                    _ => "Обращение в банк"
                };

                var card = new ConfirmationActionCard(
                    IntentId: Guid.NewGuid(),
                    ActionType: "b2b_bank_message",
                    Title: subject,
                    FromAccount: string.Empty,
                    Recipient: "ОАО «Сбер Банк» · Переписка с банком",
                    AmountRub: 0m,
                    CommissionRub: 0m,
                    TotalDebitRub: 0m,
                    Purpose: body,
                    Risk115Fz: "green",
                    ExpiresAtUtc: DateTime.UtcNow.AddMinutes(15),
                    ConfirmEndpoint: $"/api/v1/clients/{b2bClientId}/correspondence",
                    BankName: categoryLabel,
                    Channel: "Confirm",
                    Currency: "BYN",
                    DocumentId: null);

                var facts = new List<string>
                {
                    $"Подготовлен черновик обращения в банк на тему «{subject}» (ожидает вашего подтверждения отправки)."
                };

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        status = "pending_confirmation",
                        hitl_level = "Confirm",
                        draft_id = card.IntentId,
                        subject,
                        body,
                        category,
                        reply_to_message_id = replyToId,
                        message = "Черновик обращения в банк подготовлен. Подтвердите отправку."
                    },
                    Summary: $"Подготовлено обращение в банк: «{subject}»",
                    Status: "pending_confirmation",
                    Card: card,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: "Подготовка обращения в банк",
                    ApiTraces: [new ApiCallTrace($"/api/v1/clients/{b2bClientId}/correspondence", "POST", 200, [], [])],
                    TraceFacts: facts);
                return true;
            }

            case "get_account_restrictions":
            {
                var accountIban = DetokenizeDraftField(sessionId, GetStringArg(args, "account_iban"));
                var includeResolved = args.ValueKind == JsonValueKind.Object
                    && args.TryGetProperty("include_resolved", out var ir)
                    && ir.ValueKind == JsonValueKind.True;

                var path = $"/api/v1/clients/{b2bClientId}/restrictions";
                var simErr = _b2bBank.CheckSimulatedError(path);
                var res = _b2bBank.GetAccountRestrictions(
                    b2bClientId, actor, reqId,
                    accountNumber: string.IsNullOrWhiteSpace(accountIban) ? null : accountIban,
                    includeResolved: includeResolved,
                    simulatedError: simErr);

                if (!res.IsSuccess || res.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(path, "GET", res.HttpStatus, res.ErrorCode ?? "API_ERROR",
                        res.ErrorMessage ?? "Ошибка проверки ограничений по счетам.",
                        "Сервис проверки ограничений временно недоступен. Повторите запрос позже.");
                    return true;
                }

                var accRes = _b2bBank.GetClientAccountsWithBalances(b2bClientId, actor, reqId, simErr);
                var accounts = accRes.IsSuccess && accRes.Data != null ? accRes.Data : [];
                var list = res.Data;
                var activeList = list.Where(r => string.Equals(r.Status, "active", StringComparison.OrdinalIgnoreCase)).ToList();
                var totalBlocked = activeList.Sum(r => r.BlockedAmountByn ?? 0m);
                var hasFullBlock = activeList.Any(r => r.IsFullDebitBlock);

                var traces = new List<ApiCallTrace>
                {
                    new(path, "GET", 200, [$"active={activeList.Count}", $"blocked={totalBlocked.ToString("N2", CultureInfo.InvariantCulture)} BYN"],
                        list.Select(r => r.RestrictionId).ToList())
                };
                if (accRes.IsSuccess && accounts.Count > 0)
                {
                    traces.Add(new ApiCallTrace($"/api/v1/clients/{b2bClientId}", "GET", 200, [$"accounts={accounts.Count}"], []));
                }

                var facts = new List<string>();
                if (accounts.Count == 0 && list.Count == 0)
                {
                    facts.Add("У организации нет открытых расчётных счетов и действующих ограничений.");
                }
                else if (activeList.Count == 0)
                {
                    facts.Add($"По всем расчётным счетам ({accounts.Count} сч.) действующих ограничений, арестов и требований АИС ИДО нет.");
                }
                else
                {
                    facts.Add($"Обнаружено действующих ограничений: {activeList.Count} (заблокировано по требованиям {totalBlocked.ToString("N2", CultureInfo.InvariantCulture)} BYN, полное приостановление: {(hasFullBlock ? "да" : "нет")}).");
                }

                var gaps = list.Count == 0
                    ? new List<string> { "Активные ограничения и приостановления по счетам отсутствуют." }
                    : new List<string>();

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        source_label = "Ограничения по расчётным счетам",
                        accounts_count = accounts.Count,
                        active_restrictions_count = activeList.Count,
                        total_blocked_amount_byn = totalBlocked,
                        has_full_debit_block = hasFullBlock,
                        restrictions = list,
                        accounts = accounts.Select(a => new
                        {
                            account_number = a.AccountNumber,
                            title = a.Title,
                            balance = a.Balance,
                            currency = a.Currency.AlphaCode
                        }).ToList(),
                        hint = activeList.Count == 0
                            ? "Ограничений нет — сообщите об этом спокойно и понятно, укажите проверенные счета."
                            : "Чётко укажите, по какому счёту действует ограничение, кто его выставил (ИМНС, ФСЗН, АИС ИДО), сумму или полное приостановление и что нужно сделать для снятия."
                    },
                    Summary: activeList.Count == 0
                        ? "Действующих ограничений по счетам нет"
                        : $"Ограничений по счетам: {activeList.Count} (заблок. {totalBlocked.ToString("N2", CultureInfo.InvariantCulture)} BYN)",
                    Status: activeList.Count == 0 ? "empty" : "ok",
                    Card: null,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: "Ограничения по счетам",
                    ApiTraces: traces,
                    TraceFacts: facts,
                    TraceDataGaps: gaps);
                return true;
            }
        }

        outcome = default!;
        return false;
    }
}
