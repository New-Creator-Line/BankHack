using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TeaMate.Core.Privacy;

namespace TeaMate.Core.Banking;

public sealed partial class BankAiAgent
{
    [GeneratedRegex(@"(?<=^|[\s(:])-\s*\d+(?:[.,]\d{1,2})?(?=\s*(?:BYN|руб|Br|р\b|$|[.,;!?]))", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex NegativeAmountInTextRegex();

    private bool TryExecuteB2bTool(
        long clientId,
        string sessionId,
        B2bActorContext actor,
        string toolName,
        JsonElement args,
        string traceId,
        string sanitizedUserMessage,
        out ToolOutcome outcome)
    {
        var b2bClientId = _b2bBank.ResolveB2bClientId(clientId);
        var reqId = string.IsNullOrWhiteSpace(traceId) ? Guid.NewGuid().ToString("N") : traceId;

        switch (toolName)
        {
            case "get_client_documents":
            {
                var statusFilter = GetStringArg(args, "status_filter")?.Trim().ToLowerInvariant() ?? "all";
                var counterparty = GetStringArg(args, "counterparty");
                if (!string.IsNullOrWhiteSpace(counterparty))
                    counterparty = _piiVault.DeTokenizeForEditableForm(sessionId, counterparty);
                var dateFrom = GetStringArg(args, "date_from");
                var dateTo = GetStringArg(args, "date_to");
                var limit = GetIntArg(args, "limit", 50);

                // Защита от подстановки названия самой организации-владельца (плательщика) в фильтр получателя
                if (!string.IsNullOrWhiteSpace(counterparty))
                {
                    var selfClient = _b2bBank.GetClient(b2bClientId, actor, reqId).Data;
                    if (selfClient != null && IsSelfOrganizationQuery(counterparty, selfClient.Name))
                    {
                        counterparty = null;
                    }
                }

                var simErr = _b2bBank.CheckSimulatedError($"/api/v1/clients/{b2bClientId}/documents");
                var allRes = _b2bBank.GetDocuments(
                    b2bClientId, actor, reqId,
                    docType: "PAYDOCBY",
                    dateFrom: dateFrom,
                    dateTo: dateTo,
                    counterparty: counterparty,
                    limit: Math.Clamp(limit, 1, 100),
                    simulatedError: simErr);

                if (!allRes.IsSuccess || allRes.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(
                        $"/api/v1/clients/{b2bClientId}/documents", "GET", allRes.HttpStatus,
                        allRes.ErrorCode ?? "B2B_API_ERROR", allRes.ErrorMessage ?? "Ошибка сервиса документов.",
                        "Не удалось получить список платёжных документов из АБС. Можно повторить запрос позже или проверить балансы счетов.");
                    return true;
                }

                var allDocs = allRes.Data;
                var sliderItems = _b2bBank.BuildSliderItems(allDocs, actor.Role);
                var filteredDocs = FilterByStatusKey(allDocs, statusFilter).ToList();
                var filteredCount = FilterSliderItems(sliderItems, statusFilter).Count();

                var sliderTitle = statusFilter switch
                {
                    "pending_sign" => $"Документы на подпись ({filteredCount})",
                    "draft" => $"Черновики документов ({filteredCount})",
                    "in_progress" => $"Документы в обработке ({filteredCount})",
                    "executed" => $"Исполненные документы ({filteredCount})",
                    "rejected" => $"Отклонённые документы ({filteredCount})",
                    "favorites" => $"Избранные документы ({filteredCount})",
                    _ => $"Платёжные документы ({filteredCount})"
                };

                var sliderGroup = sliderItems.Count > 0
                    ? new List<DocumentSliderGroup>
                    {
                        new(
                            GroupId: $"docs_{statusFilter}",
                            Title: sliderTitle,
                            ActiveFilter: statusFilter,
                            TotalCount: filteredCount,
                            Documents: sliderItems)
                    }
                    : null;

                var docsPayload = filteredDocs.Select(d => new
                {
                    document_id = d.Id,
                    doc_type = d.DocType,
                    doc_number = d.GetAttr("COMMON_COLUMNS_DOC_NUMBER"),
                    doc_date = d.GetAttr("COMMON_COLUMNS_DOC_DATE"),
                    status_id = d.Status.Id,
                    status_name = d.Status.Name,
                    business_description = d.Status.BusinessDescription,
                    amount_byn = d.GetAmount(),
                    counterparty = d.GetAttr("COMMON_COLUMNS_CONTRAGENT"),
                    counterparty_unp = d.GetAttr("COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER"),
                    purpose = d.GetAttr("PAYMENT_PURPOSE"),
                    is_favorite = d.IsFavorite
                }).ToList();

                var keyNums = filteredDocs.Select(d => $"{d.Id}: {d.GetAmount():N2} BYN").Take(6).ToList();
                var recIds = filteredDocs.Select(d => d.Id.ToString(CultureInfo.InvariantCulture)).ToList();
                var apiTrace = new ApiCallTrace($"/api/v1/clients/{b2bClientId}/documents", "GET", 200, keyNums, recIds);
                var facts = new List<string>
                {
                    $"Источник GET /api/v1/clients/{b2bClientId}/documents: найдено документов по фильтру «{statusFilter}» — {filteredDocs.Count} (всего загружено {allDocs.Count})."
                };
                var gaps = new List<string>();
                if (filteredDocs.Count == 0)
                {
                    gaps.Add("По заданным условиям поиска платёжные документы в АБС не найдены.");
                }

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        source_endpoint = $"/api/v1/clients/{b2bClientId}/documents",
                        status_filter = statusFilter,
                        count = filteredDocs.Count,
                        total_amount_byn = filteredDocs.Sum(d => d.GetAmount()),
                        documents = docsPayload,
                        slider_rendered = sliderGroup != null,
                        hint = filteredDocs.Count == 0
                            ? "Документы не найдены. Предложите изменить период, контрагента или создать новый черновик."
                            : "Слайдбар карточек документов отрисован в UI. Дай краткую сводку (1–2 предложения) со ссылкой на источник API, не перечисляй все поля простынёй."
                    },
                    Summary: $"Документов PAYDOCBY ({statusFilter}): {filteredDocs.Count}",
                    Status: filteredDocs.Count == 0 ? "empty" : "ok",
                    Card: null,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: $"GET /api/v1/clients/{b2bClientId}/documents",
                    DocumentSliders: sliderGroup,
                    ApiTraces: [apiTrace],
                    TraceFacts: facts,
                    TraceDataGaps: gaps);
                return true;
            }

            case "get_document_details":
            {
                var docId = GetLongArg(args, "document_id");
                if (docId <= 0)
                {
                    outcome = new ToolOutcome(
                        new { ok = false, error_code = "INVALID_DOCUMENT_ID", message = "Укажите числовой ID документа." },
                        "Не указан ID документа", "error", null, null, "INVALID_DOCUMENT_ID", null, "B2bMockBankService",
                        ClarificationReason: "Не передан идентификатор документа PAYDOCBY.");
                    return true;
                }

                var path = $"/api/v1/clients/{b2bClientId}/documents/{docId}";
                var simErr = _b2bBank.CheckSimulatedError(path);
                var res = _b2bBank.GetDocumentById(b2bClientId, docId, actor, reqId, simErr);
                if (!res.IsSuccess || res.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(path, "GET", res.HttpStatus, res.ErrorCode ?? "NOT_FOUND",
                        res.ErrorMessage ?? "Документ не найден.",
                        "Проверьте номер/ID документа или откройте список всех документов.");
                    return true;
                }

                var d = res.Data;
                var amount = d.GetAmount();
                var apiTrace = new ApiCallTrace(path, "GET", 200, [$"{amount:N2} BYN"], [d.Id.ToString(CultureInfo.InvariantCulture)]);
                var fact = $"Источник {path}: документ № {d.GetAttr("COMMON_COLUMNS_DOC_NUMBER")} от {d.GetAttr("COMMON_COLUMNS_DOC_DATE")}, статус «{d.Status.Name}» ({d.Status.Id}), сумма {amount:N2} BYN, получатель {d.GetAttr("COMMON_COLUMNS_CONTRAGENT")}.";

                outcome = new ToolOutcome(
                    Result: new { ok = true, source_endpoint = path, document = d },
                    Summary: $"Реквизиты документа {d.Id}",
                    Status: "ok",
                    Card: null,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: $"GET {path}",
                    ApiTraces: [apiTrace],
                    TraceFacts: [fact]);
                return true;
            }

            case "get_b2b_accounts_balances":
            {
                var clientPath = $"/api/v1/clients/{b2bClientId}";
                var simErr = _b2bBank.CheckSimulatedError(clientPath);
                var clientRes = _b2bBank.GetClient(b2bClientId, actor, reqId, simErr);
                if (!clientRes.IsSuccess || clientRes.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(clientPath, "GET", clientRes.HttpStatus, clientRes.ErrorCode ?? "API_ERROR",
                        clientRes.ErrorMessage ?? "Ошибка получения профиля клиента.",
                        "Сервис профилей временно недоступен. Повторите запрос позже.");
                    return true;
                }

                var accRes = _b2bBank.GetClientAccountsWithBalances(b2bClientId, actor, reqId, simErr);
                if (!accRes.IsSuccess || accRes.Data == null)
                {
                    outcome = BuildB2bErrorOutcome($"/api/v1/accounts/*/balance", "GET", accRes.HttpStatus, accRes.ErrorCode ?? "API_ERROR",
                        accRes.ErrorMessage ?? "Ошибка получения балансов счетов.",
                        "Сервис балансов временно недоступен. Повторите запрос позже.");
                    return true;
                }

                var accounts = accRes.Data;
                var total = accounts.Sum(a => a.BalanceAmount);
                var traces = new List<ApiCallTrace>
                {
                    new(clientPath, "GET", 200, [$"accounts={accounts.Count}"], [b2bClientId.ToString(CultureInfo.InvariantCulture)])
                };
                foreach (var a in accounts)
                {
                    traces.Add(new ApiCallTrace($"/api/v1/accounts/{SensitiveDataDetector.MaskAccount20(a.AccountNumber)}/balance", "GET", 200, [$"{a.Balance} {a.Currency.AlphaCode}"], []));
                }

                var facts = accounts.Count == 0
                    ? new List<string> { $"Источник {clientPath}: у клиента {clientRes.Data.Name} нет открытых расчётных счетов (accounts: [])." }
                    : new List<string> { $"Источник GET /api/v1/accounts/*/balance: {accounts.Count} сч., общий баланс {total:N2} BYN." };

                var gaps = accounts.Count == 0
                    ? new List<string> { "В АБС у клиента отсутствуют открытые расчётные счета." }
                    : new List<string>();

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        source_endpoint = clientPath,
                        client_id = clientRes.Data.Id,
                        client_name = clientRes.Data.Name,
                        legal_type = clientRes.Data.Type.NameShort,
                        unp = clientRes.Data.Unp,
                        accounts_count = accounts.Count,
                        total_balance_byn = total,
                        accounts = accounts.Select(a => new
                        {
                            account_number = a.AccountNumber,
                            masked_iban = SensitiveDataDetector.MaskAccount20(a.AccountNumber),
                            title = a.Title,
                            currency = a.Currency.AlphaCode,
                            balance = a.Balance
                        }).ToList(),
                        message = accounts.Count == 0
                            ? "У клиента отсутствуют открытые расчётные счета в АБС."
                            : $"Найдено счетов: {accounts.Count}, общий баланс: {total:N2} BYN."
                    },
                    Summary: accounts.Count == 0 ? "У клиента нет открытых счетов" : $"Балансы счетов ({accounts.Count}): {total:N2} BYN",
                    Status: accounts.Count == 0 ? "empty" : "ok",
                    Card: null,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: $"GET {clientPath} + /balance",
                    ApiTraces: traces,
                    TraceFacts: facts,
                    TraceDataGaps: gaps);
                return true;
            }

            case "search_b2b_counterparties":
            {
                var query = GetStringArg(args, "query");
                var unp = GetStringArg(args, "unp");
                if (!string.IsNullOrWhiteSpace(query))
                {
                    query = _piiVault.DeTokenizeForEditableForm(sessionId, query);
                    query = Regex.Replace(query, @"^(?:унп|unp|инн|inn)\s*[:№#=\-]?\s*", "", RegexOptions.IgnoreCase).Trim();
                }
                if (!string.IsNullOrWhiteSpace(unp))
                {
                    unp = _piiVault.DeTokenizeForEditableForm(sessionId, unp);
                    var unpDigits = SensitiveDataDetector.ExtractDigits(unp);
                    if (unpDigits.Length is 9 or 10 or 12) unp = unpDigits;
                }
                if (string.IsNullOrWhiteSpace(unp) && !string.IsNullOrWhiteSpace(query) && query.All(char.IsDigit) && query.Length == 9)
                {
                    unp = query;
                    query = null;
                }
                var path = $"/api/v1/clients/{b2bClientId}/counterparties";
                var simErr = _b2bBank.CheckSimulatedError(path);
                var res = _b2bBank.GetCounterparties(b2bClientId, actor, reqId, unp: unp, name: query, simulatedError: simErr);
                if (!res.IsSuccess || res.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(path, "GET", res.HttpStatus, res.ErrorCode ?? "API_ERROR",
                        res.ErrorMessage ?? "Ошибка поиска контрагентов.",
                        "Справочник контрагентов временно недоступен. Можно ввести УНП и IBAN вручную.");
                    return true;
                }

                var list = res.Data;
                var trace = new ApiCallTrace(path, "GET", 200, [$"count={list.Count}"], list.Select(c => c.CounterpartyId).ToList());
                var facts = new List<string> { $"Источник {path}: найдено контрагентов — {list.Count}." };
                var gaps = list.Count == 0 ? new List<string> { "Подходящий контрагент не найден в справочнике клиента." } : new List<string>();

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        source_endpoint = path,
                        count = list.Count,
                        counterparties = list,
                        hint = list.Count == 0 ? "Контрагент не найден. Уточните название/УНП или покажите список доступных контрагентов." : null
                    },
                    Summary: $"Контрагентов найдено: {list.Count}",
                    Status: list.Count == 0 ? "empty" : "ok",
                    Card: null,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: $"GET {path}",
                    ApiTraces: [trace],
                    TraceFacts: facts,
                    TraceDataGaps: gaps);
                return true;
            }

            case "create_payment_document":
            {
                var cpQuery = GetStringArg(args, "counterparty_name_or_unp")?.Trim();
                if (!string.IsNullOrWhiteSpace(cpQuery))
                {
                    cpQuery = _piiVault.DeTokenizeForEditableForm(sessionId, cpQuery);
                    cpQuery = Regex.Replace(cpQuery, @"^(?:унп|unp|инн|inn)\s*[:№#=\-]?\s*", "", RegexOptions.IgnoreCase).Trim();
                }
                var amount = GetDecimalArg(args, "amount");
                var purpose = GetStringArg(args, "purpose")?.Trim();
                var sourceIbanArg = GetStringArg(args, "source_account_iban")?.Trim();
                if (!string.IsNullOrWhiteSpace(sourceIbanArg))
                    sourceIbanArg = _piiVault.DeTokenizeForEditableForm(sessionId, sourceIbanArg);
                var urgency = GetStringArg(args, "payment_urgency")?.Trim();

                if (amount <= 0 || NegativeAmountInTextRegex().IsMatch(sanitizedUserMessage))
                {
                    outcome = new ToolOutcome(
                        new
                        {
                            ok = false,
                            error_code = "INVALID_AMOUNT",
                            message = "Сумма платёжного поручения PAYDOCBY должна быть строго больше 0 BYN. Отрицательные и нулевые суммы отклонены — укажите положительную сумму."
                        },
                        "Отклонена некорректная сумма (<= 0)", "validation_error", null, null, "INVALID_AMOUNT",
                        "Сумма платежа должна быть строго больше 0.", "PAYDOCBY.Validation",
                        ClarificationReason: "Для заполнения обязательного атрибута COMMON_COLUMNS_AMOUNT документа PAYDOCBY требуется положительная сумма > 0 BYN.");
                    return true;
                }

                if (string.IsNullOrWhiteSpace(cpQuery) || string.IsNullOrWhiteSpace(purpose))
                {
                    var missing = new List<string>();
                    if (string.IsNullOrWhiteSpace(cpQuery)) missing.Add("получатель (название или УНП)");
                    if (string.IsNullOrWhiteSpace(purpose)) missing.Add("назначение платежа");
                    outcome = new ToolOutcome(
                        new
                        {
                            ok = false,
                            error_code = "MISSING_REQUIRED_FIELDS",
                            missing_fields = missing,
                            message = $"Для создания платёжного поручения PAYDOCBY уточните: {string.Join(", ", missing)}."
                        },
                        "Требуются обязательные поля PAYDOCBY", "clarification_required", null, null, "MISSING_REQUIRED_FIELDS",
                        "Отсутствуют обязательные реквизиты получателя или назначения платежа.", "PAYDOCBY.Validation",
                        ClarificationReason: $"Не заполнены обязательные атрибуты PAYDOCBY: {string.Join(", ", missing)}.");
                    return true;
                }

                // 1. Поиск контрагента в справочнике
                var cpPath = $"/api/v1/clients/{b2bClientId}/counterparties";
                var simErr = _b2bBank.CheckSimulatedError(cpPath);
                var cpRes = _b2bBank.GetCounterparties(b2bClientId, actor, reqId,
                    unp: cpQuery.All(char.IsDigit) && cpQuery.Length == 9 ? cpQuery : null,
                    name: cpQuery.All(char.IsDigit) ? null : cpQuery,
                    simulatedError: simErr);

                if (!cpRes.IsSuccess || cpRes.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(cpPath, "GET", cpRes.HttpStatus, cpRes.ErrorCode ?? "API_ERROR",
                        cpRes.ErrorMessage ?? "Ошибка поиска контрагента.",
                        "Справочник контрагентов недоступен. Повторите попытку позже.");
                    return true;
                }

                if (cpRes.Data.Count == 0)
                {
                    var allCps = _b2bBank.GetCounterparties(b2bClientId, actor, reqId).Data ?? [];
                    outcome = new ToolOutcome(
                        new
                        {
                            ok = false,
                            error_code = "COUNTERPARTY_NOT_FOUND",
                            message = $"Контрагент «{cpQuery}» не найден в вашем справочнике.",
                            available_counterparties = allCps.Select(c => new { c.Name, c.Unp }).ToList()
                        },
                        "Контрагент не найден", "empty", null, null, "COUNTERPARTY_NOT_FOUND",
                        "Контрагент отсутствует в справочнике.", $"GET {cpPath}",
                        ApiTraces: [new ApiCallTrace(cpPath, "GET", 200, ["count=0"], [])],
                        TraceDataGaps: [$"Контрагент «{cpQuery}» не найден в справочнике клиента {b2bClientId}."],
                        ClarificationReason: "Не найден получатель в справочнике контрагентов.");
                    return true;
                }

                var cp = cpRes.Data[0];

                // 2. Получение счетов и выбор счёта списания
                var accRes = _b2bBank.GetClientAccountsWithBalances(b2bClientId, actor, reqId, simErr);
                if (!accRes.IsSuccess || accRes.Data == null)
                {
                    outcome = BuildB2bErrorOutcome($"/api/v1/clients/{b2bClientId}", "GET", accRes.HttpStatus, accRes.ErrorCode ?? "API_ERROR",
                        accRes.ErrorMessage ?? "Ошибка получения счетов.",
                        "Сервис счетов временно недоступен.");
                    return true;
                }

                if (accRes.Data.Count == 0)
                {
                    outcome = new ToolOutcome(
                        new { ok = false, error_code = "NO_ACCOUNTS", message = "У клиента нет открытых расчётных счетов для списания." },
                        "Нет открытых счетов", "error", null, null, "NO_ACCOUNTS", null, $"GET /api/v1/clients/{b2bClientId}",
                        TraceDataGaps: ["В АБС отсутствуют открытые расчётные счета клиента."]);
                    return true;
                }

                var sourceAcc = (!string.IsNullOrWhiteSpace(sourceIbanArg)
                    ? accRes.Data.FirstOrDefault(a => string.Equals(a.AccountNumber, sourceIbanArg, StringComparison.OrdinalIgnoreCase))
                    : null) ?? accRes.Data[0];

                // 3. POST /documents -> 17000 Черновик
                var docsPath = $"/api/v1/clients/{b2bClientId}/documents";
                var createRes = _b2bBank.CreateDocument(
                    b2bClientId,
                    new CreateB2bDocumentRequest("PAYDOCBY", "MOBILE_CLIENT", actor.UserId),
                    actor,
                    reqId,
                    Guid.NewGuid().ToString("N"),
                    simErr);

                if (!createRes.IsSuccess)
                {
                    outcome = BuildB2bErrorOutcome(docsPath, "POST", createRes.HttpStatus, createRes.ErrorCode ?? "CREATE_FAILED",
                        createRes.ErrorMessage ?? "Не удалось создать черновик документа.",
                        "Не удалось создать черновик в АБС.");
                    return true;
                }

                var newDocId = createRes.Data;
                var clientInfo = _b2bBank.GetClient(b2bClientId, actor, reqId).Data!;

                // 4. PATCH /documents/{newDocId} -> 17010 Готов к подписанию
                var attrs = new List<B2bDocumentAttribute>
                {
                    new() { EnumName = "COMMON_COLUMNS_CUSTOMER_UNP", Value = clientInfo.Unp },
                    new() { EnumName = "COMMON_COLUMNS_CUSTOMER_ACCOUNT", Value = sourceAcc.AccountNumber },
                    new() { EnumName = "COMMON_COLUMNS_AMOUNT", Value = amount.ToString("0.00", CultureInfo.InvariantCulture) },
                    new() { EnumName = "PAYMENT_PURPOSE", Value = purpose },
                    new() { EnumName = "COMMON_COLUMNS_CONTRAGENT", Value = cp.Name },
                    new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER", Value = cp.Unp },
                    new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_ACCOUNT", Value = cp.Account },
                    new() { EnumName = "CONTRAGENT_BANK_NAME", Value = cp.Bank },
                    new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_BIC", Value = cp.Bic },
                    new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_COUNTRY_CODE", Value = "112" }
                };
                if (!string.IsNullOrWhiteSpace(urgency))
                    attrs.Add(new B2bDocumentAttribute { EnumName = "PAYMENT_URGENCY", Value = urgency });

                var patchPath = $"{docsPath}/{newDocId}";
                var patchRes = _b2bBank.PatchDocument(b2bClientId, newDocId, new PatchB2bDocumentRequest(Attributes: attrs), actor, reqId, simErr);
                if (!patchRes.IsSuccess || patchRes.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(patchPath, "PATCH", patchRes.HttpStatus, patchRes.ErrorCode ?? "PATCH_FAILED",
                        patchRes.ErrorMessage ?? "Ошибка заполнения реквизитов черновика.",
                        "Проверьте корректность суммы, УНП и назначения платежа.");
                    return true;
                }

                var doc = patchRes.Data;
                var card = BuildB2bSignCard(b2bClientId, doc, sourceAcc);
                var traces = new List<ApiCallTrace>
                {
                    new(cpPath, "GET", 200, [$"unp={cp.Unp}"], [cp.CounterpartyId]),
                    new($"/api/v1/accounts/{SensitiveDataDetector.MaskAccount20(sourceAcc.AccountNumber)}/balance", "GET", 200, [$"{sourceAcc.Balance} BYN"], []),
                    new(docsPath, "POST", 201, [], [newDocId.ToString(CultureInfo.InvariantCulture)]),
                    new(patchPath, "PATCH", 200, [$"{amount:N2} BYN"], [newDocId.ToString(CultureInfo.InvariantCulture)])
                };
                var facts = new List<string>
                {
                    $"Контрагент «{cp.Name}» (УНП {cp.Unp}) найден через GET {cpPath}.",
                    $"Счёт списания {SensitiveDataDetector.MaskAccount20(sourceAcc.AccountNumber)} (остаток {sourceAcc.Balance} BYN).",
                    $"Создан и заполнен черновик PAYDOCBY № {newDocId} (POST -> PATCH {patchPath}), статус «{doc.Status.Name}» ({doc.Status.Id})."
                };
                if (sourceAcc.BalanceAmount < amount)
                {
                    facts.Add($"Внимание: на счёте {sourceAcc.Balance} BYN, что меньше суммы платежа {amount:N2} BYN (при подписании АБС вернёт ошибку недостаточности средств).");
                }

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        status = "pending_confirmation",
                        hitl_level = "2FA / ЭЦП",
                        draft_id = card.IntentId,
                        document_id = doc.Id,
                        doc_number = doc.GetAttr("COMMON_COLUMNS_DOC_NUMBER"),
                        amount_byn = amount,
                        recipient = cp.Name,
                        recipient_unp = cp.Unp,
                        source_account_masked = SensitiveDataDetector.MaskAccount20(sourceAcc.AccountNumber),
                        source_balance_byn = sourceAcc.Balance,
                        sufficient_funds = sourceAcc.BalanceAmount >= amount,
                        purpose,
                        message = "Черновик платежа подготовлен. Подтвердите отправку."
                    },
                    Summary: $"Подготовлен черновик PAYDOCBY № {doc.Id} на {amount:N2} BYN ({cp.Name})",
                    Status: "pending_confirmation",
                    Card: card,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: $"POST {docsPath} -> PATCH {patchPath}",
                    ApiTraces: traces,
                    TraceFacts: facts);
                return true;
            }

            case "fill_payment_document":
            {
                var docId = GetLongArg(args, "document_id");
                if (docId <= 0)
                {
                    outcome = new ToolOutcome(
                        new { ok = false, error_code = "INVALID_DOCUMENT_ID", message = "Укажите ID черновика документа." },
                        "Не указан ID документа", "error", null, null, "INVALID_DOCUMENT_ID", null, "B2bMockBankService");
                    return true;
                }

                var attrs = new List<B2bDocumentAttribute>();
                var amount = GetDecimalArg(args, "amount");
                var purpose = GetStringArg(args, "purpose")?.Trim();
                var cpQuery = GetStringArg(args, "counterparty_name_or_unp")?.Trim();
                var sourceIban = GetStringArg(args, "source_account_iban")?.Trim();

                if (args.TryGetProperty("amount", out _))
                {
                    if (amount <= 0 || NegativeAmountInTextRegex().IsMatch(sanitizedUserMessage))
                    {
                        outcome = new ToolOutcome(
                            new { ok = false, error_code = "INVALID_AMOUNT", message = "Сумма должна быть строго больше 0 BYN." },
                            "Отклонена некорректная сумма", "validation_error", null, null, "INVALID_AMOUNT", null, "PAYDOCBY.Validation",
                            ClarificationReason: "Сумма платежа не может быть <= 0.");
                        return true;
                    }
                    attrs.Add(new B2bDocumentAttribute { EnumName = "COMMON_COLUMNS_AMOUNT", Value = amount.ToString("0.00", CultureInfo.InvariantCulture) });
                }
                if (!string.IsNullOrWhiteSpace(purpose))
                    attrs.Add(new B2bDocumentAttribute { EnumName = "PAYMENT_PURPOSE", Value = purpose });
                if (!string.IsNullOrWhiteSpace(sourceIban))
                    attrs.Add(new B2bDocumentAttribute { EnumName = "COMMON_COLUMNS_CUSTOMER_ACCOUNT", Value = sourceIban });

                if (!string.IsNullOrWhiteSpace(cpQuery))
                {
                    var cpRes = _b2bBank.GetCounterparties(b2bClientId, actor, reqId,
                        unp: cpQuery.All(char.IsDigit) && cpQuery.Length == 9 ? cpQuery : null,
                        name: cpQuery.All(char.IsDigit) ? null : cpQuery);
                    if (cpRes.IsSuccess && cpRes.Data is { Count: > 0 })
                    {
                        var cp = cpRes.Data[0];
                        attrs.Add(new B2bDocumentAttribute { EnumName = "COMMON_COLUMNS_CONTRAGENT", Value = cp.Name });
                        attrs.Add(new B2bDocumentAttribute { EnumName = "COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER", Value = cp.Unp });
                        attrs.Add(new B2bDocumentAttribute { EnumName = "COMMON_COLUMNS_CONTRAGENT_ACCOUNT", Value = cp.Account });
                        attrs.Add(new B2bDocumentAttribute { EnumName = "CONTRAGENT_BANK_NAME", Value = cp.Bank });
                        attrs.Add(new B2bDocumentAttribute { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_BIC", Value = cp.Bic });
                    }
                }

                var patchPath = $"/api/v1/clients/{b2bClientId}/documents/{docId}";
                var simErr = _b2bBank.CheckSimulatedError(patchPath);
                var patchRes = _b2bBank.PatchDocument(b2bClientId, docId, new PatchB2bDocumentRequest(Attributes: attrs), actor, reqId, simErr);
                if (!patchRes.IsSuccess || patchRes.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(patchPath, "PATCH", patchRes.HttpStatus, patchRes.ErrorCode ?? "PATCH_FAILED",
                        patchRes.ErrorMessage ?? "Не удалось обновить документ.",
                        "Проверьте статус документа и корректность реквизитов.");
                    return true;
                }

                var updated = patchRes.Data;
                var card = updated.Status.Id == 17010 ? BuildB2bSignCard(b2bClientId, updated, null) : null;
                outcome = new ToolOutcome(
                    Result: new { ok = true, source_endpoint = patchPath, document = updated, status_id = updated.Status.Id, status_name = updated.Status.Name },
                    Summary: $"Документ {docId} обновлён ({updated.Status.Name})",
                    Status: card != null ? "pending_confirmation" : "ok",
                    Card: card,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: $"PATCH {patchPath}",
                    ApiTraces: [new ApiCallTrace(patchPath, "PATCH", 200, [$"{updated.GetAmount():N2} BYN"], [docId.ToString(CultureInfo.InvariantCulture)])],
                    TraceFacts: [$"Обновлён документ {docId} через PATCH {patchPath}, новый статус: {updated.Status.Name} ({updated.Status.Id})."]);
                return true;
            }

            case "prepare_document_sign":
            {
                var docId = GetLongArg(args, "document_id");
                var path = $"/api/v1/clients/{b2bClientId}/documents/{docId}";
                var simErr = _b2bBank.CheckSimulatedError(path);
                var docRes = _b2bBank.GetDocumentById(b2bClientId, docId, actor, reqId, simErr);
                if (!docRes.IsSuccess || docRes.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(path, "GET", docRes.HttpStatus, docRes.ErrorCode ?? "NOT_FOUND",
                        docRes.ErrorMessage ?? "Документ не найден.",
                        "Проверьте номер документа.");
                    return true;
                }

                var doc = docRes.Data;
                if (doc.Status.Id is not (17010 or 17015))
                {
                    outcome = new ToolOutcome(
                        new { ok = false, error_code = "INVALID_STATUS", message = $"Документ в статусе «{doc.Status.Name}» нельзя отправить на подпись." },
                        "Неподходящий статус для подписи", "error", null, null, "INVALID_STATUS", null, path);
                    return true;
                }

                var canSign = string.Equals(actor.Role, "Owner", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(actor.Role, "IP_Owner", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(actor.Role, "Director", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(actor.Role, "SecondSigner", StringComparison.OrdinalIgnoreCase);

                if (!canSign)
                {
                    outcome = new ToolOutcome(
                        new
                        {
                            ok = false,
                            error_code = "FORBIDDEN",
                            message = $"Роль «{actor.Role}» не имеет права подписи платёжных документов (RBAC). Требуется подпись руководителя или владельца ИП."
                        },
                        "Подписание запрещено по роли", "blocked", null, null, "FORBIDDEN", "Отсутствует право подписи для роли.", "RBAC.RoleMatrix",
                        TraceFacts: [$"Проверка полномочий: роль {actor.Role} не имеет права sign на документ {docId}."]);
                    return true;
                }

                var accs = _b2bBank.GetClientAccountsWithBalances(b2bClientId, actor, reqId).Data ?? [];
                var srcIban = doc.GetAttr("COMMON_COLUMNS_CUSTOMER_ACCOUNT") ?? string.Empty;
                var acc = accs.FirstOrDefault(a => string.Equals(a.AccountNumber, srcIban, StringComparison.OrdinalIgnoreCase));
                var card = BuildB2bSignCard(b2bClientId, doc, acc);

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        status = "pending_confirmation",
                        document_id = doc.Id,
                        amount_byn = doc.GetAmount(),
                        recipient = doc.GetAttr("COMMON_COLUMNS_CONTRAGENT"),
                        purpose = doc.GetAttr("PAYMENT_PURPOSE"),
                        sufficient_funds = acc == null || acc.BalanceAmount >= doc.GetAmount(),
                        message = "Черновик платежа подготовлен. Подтвердите отправку."
                    },
                    Summary: $"Подготовлено подписание документа № {doc.Id}",
                    Status: "pending_confirmation",
                    Card: card,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: $"GET {path}",
                    ApiTraces: [new ApiCallTrace(path, "GET", 200, [$"{doc.GetAmount():N2} BYN"], [doc.Id.ToString(CultureInfo.InvariantCulture)])],
                    TraceFacts: [$"Документ {doc.Id} на {doc.GetAmount():N2} BYN подготовлен к подтверждению (HITL)."]);
                return true;
            }

            case "reject_or_recall_document":
            {
                var docId = GetLongArg(args, "document_id");
                var reason = GetStringArg(args, "reason")?.Trim();
                if (string.IsNullOrWhiteSpace(reason)) reason = "Отклонено по запросу пользователя";

                var path = $"/api/v1/clients/{b2bClientId}/documents/{docId}";
                var docRes = _b2bBank.GetDocumentById(b2bClientId, docId, actor, reqId);
                if (!docRes.IsSuccess || docRes.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(path, "GET", docRes.HttpStatus, docRes.ErrorCode ?? "NOT_FOUND",
                        docRes.ErrorMessage ?? "Документ не найден.",
                        "Проверьте номер документа.");
                    return true;
                }

                var doc = docRes.Data;
                var card = new ConfirmationActionCard(
                    IntentId: Guid.NewGuid(),
                    ActionType: "b2b_document_reject",
                    Title: doc.Status.Id == 17020 ? $"Отзыв документа № {doc.GetAttr("COMMON_COLUMNS_DOC_NUMBER")}" : $"Отклонение документа № {doc.GetAttr("COMMON_COLUMNS_DOC_NUMBER")}",
                    FromAccount: SensitiveDataDetector.MaskAccount20(doc.GetAttr("COMMON_COLUMNS_CUSTOMER_ACCOUNT") ?? string.Empty),
                    Recipient: doc.GetAttr("COMMON_COLUMNS_CONTRAGENT") ?? "Контрагент",
                    AmountRub: doc.GetAmount(),
                    CommissionRub: 0m,
                    TotalDebitRub: doc.GetAmount(),
                    Purpose: reason,
                    Risk115Fz: "green",
                    ExpiresAtUtc: DateTime.UtcNow.AddMinutes(10),
                    ConfirmEndpoint: $"/api/v1/clients/{b2bClientId}/documents/{doc.Id}/reject",
                    Channel: "Confirm",
                    Currency: "BYN",
                    DocumentId: doc.Id);

                outcome = new ToolOutcome(
                    Result: new { ok = true, status = "pending_confirmation", document_id = doc.Id, reason, message = "Подтвердите отклонение/отзыв документа." },
                    Summary: $"Подготовка отзыва/отклонения документа {doc.Id}",
                    Status: "pending_confirmation",
                    Card: card,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: $"GET {path}",
                    ApiTraces: [new ApiCallTrace(path, "GET", 200, [$"{doc.GetAmount():N2} BYN"], [doc.Id.ToString(CultureInfo.InvariantCulture)])]);
                return true;
            }

            case "toggle_document_favorite":
            {
                var docId = GetLongArg(args, "document_id");
                var isFav = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("is_favorite", out var fp) && fp.ValueKind == JsonValueKind.True;
                var path = $"/api/v1/clients/{b2bClientId}/documents/{docId}";
                var res = _b2bBank.PatchDocument(b2bClientId, docId, new PatchB2bDocumentRequest(IsFavorite: isFav), actor, reqId);
                if (!res.IsSuccess || res.Data == null)
                {
                    outcome = BuildB2bErrorOutcome(path, "PATCH", res.HttpStatus, res.ErrorCode ?? "PATCH_FAILED",
                        res.ErrorMessage ?? "Не удалось изменить статус избранного.",
                        "Проверьте номер документа.");
                    return true;
                }

                outcome = new ToolOutcome(
                    new { ok = true, document_id = docId, is_favorite = res.Data.IsFavorite, source_endpoint = path },
                    $"Избранное для документа {docId}: {(res.Data.IsFavorite ? "включено" : "снято")}",
                    "ok", null, null, null, null, $"PATCH {path}",
                    ApiTraces: [new ApiCallTrace(path, "PATCH", 200, [], [docId.ToString(CultureInfo.InvariantCulture)])]);
                return true;
            }

            case "forecast_cashflow":
            {
                var horizon = GetIntArg(args, "horizon_days", 30);
                var simErr = _b2bBank.CheckSimulatedError($"/api/v1/clients/{b2bClientId}/documents")
                    ?? _b2bBank.CheckSimulatedError($"/api/v1/clients/{b2bClientId}");

                var forecastRes = _b2bBank.ComputeForecast(b2bClientId, actor, reqId, Math.Clamp(horizon, 1, 365), simErr);
                if (!forecastRes.IsSuccess || forecastRes.Data == null)
                {
                    outcome = BuildB2bErrorOutcome($"/api/v1/clients/{b2bClientId}/documents", "GET", forecastRes.HttpStatus,
                        forecastRes.ErrorCode ?? "FORECAST_ERROR", forecastRes.ErrorMessage ?? "Ошибка расчёта прогноза.",
                        "Не удалось загрузить остатки или документы из АБС для расчёта прогноза.");
                    return true;
                }

                var f = forecastRes.Data;
                var traces = new List<ApiCallTrace>
                {
                    new($"/api/v1/clients/{b2bClientId}", "GET", 200, [$"accounts={f.AccountsCount}"], [b2bClientId.ToString(CultureInfo.InvariantCulture)]),
                    new($"/api/v1/accounts/*/balance", "GET", 200, [$"{f.TotalBalanceByn:N2} BYN"], []),
                    new($"/api/v1/clients/{b2bClientId}/documents", "GET", 200,
                        [$"pending={f.PendingDocumentsSumByn:N2} BYN", $"historical={f.AvgHistoricalOutflowByn:N2} BYN", $"after_pending={f.BalanceAfterPendingByn:N2} BYN"],
                        [])
                };

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        total_balance_byn = f.TotalBalanceByn,
                        pending_documents_count = f.PendingDocumentsCount,
                        pending_documents_sum_byn = f.PendingDocumentsSumByn,
                        balance_after_pending_byn = f.BalanceAfterPendingByn,
                        avg_historical_outflow_byn = f.AvgHistoricalOutflowByn,
                        projected_remainder_byn = f.ProjectedRemainderByn,
                        deficit_byn = f.DeficitByn,
                        is_sufficient = f.IsSufficient,
                        facts = f.Facts,
                        assumptions = f.Assumptions,
                        data_gaps = f.DataGaps,
                        instruction = "В ответе явно раздели три блока: 1) Факты (из API с точными цифрами), 2) Допущения, 3) Пробелы в данных."
                    },
                    Summary: $"Прогноз на {f.HorizonDays} дн.: баланс {f.TotalBalanceByn:N2} BYN, к оплате {f.PendingDocumentsSumByn:N2} BYN ({(f.IsSufficient ? "достаточно" : "дефицит")})",
                    Status: "ok",
                    Card: null,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: "GET /balance + GET /documents",
                    ApiTraces: traces,
                    TraceFacts: f.Facts,
                    TraceAssumptions: f.Assumptions,
                    TraceDataGaps: f.DataGaps);
                return true;
            }

            case "explain_last_decision":
            {
                if (!_lastDecisionTraces.TryGetValue(sessionId, out var prevTrace))
                {
                    outcome = new ToolOutcome(
                        new
                        {
                            ok = true,
                            has_previous_trace = false,
                            message = "В текущей сессии ещё не было предыдущих операций или ответов для объяснения."
                        },
                        "Нет сохранённого следа предыдущего решения", "empty", null, null, null, null, "DecisionTrace");
                    return true;
                }

                outcome = new ToolOutcome(
                    Result: new
                    {
                        ok = true,
                        has_previous_trace = true,
                        trace = prevTrace,
                        instruction = "Опирайся строго на этот след решений: перечисли вызванные эндпоинты, полученные цифры из API, применённые правила/допущения и выявленные пробелы в данных без расхождения с прошлым ответом."
                    },
                    Summary: $"Извлечён след решения {prevTrace.TraceId}",
                    Status: "ok",
                    Card: null,
                    Nav: null,
                    ErrorCode: null,
                    Reason: null,
                    Source: "DecisionTraceRecord");
                return true;
            }
        }

        outcome = default!;
        return false;
    }

    private static ConfirmationActionCard BuildB2bSignCard(long b2bClientId, B2bDocument doc, B2bAccountBalance? acc)
    {
        var amount = doc.GetAmount();
        var srcIban = doc.GetAttr("COMMON_COLUMNS_CUSTOMER_ACCOUNT") ?? string.Empty;
        var cpName = doc.GetAttr("COMMON_COLUMNS_CONTRAGENT") ?? "Контрагент";
        var docNum = doc.GetAttr("COMMON_COLUMNS_DOC_NUMBER") ?? doc.Id.ToString(CultureInfo.InvariantCulture);
        var fromLabel = acc != null
            ? $"{acc.Title} ({SensitiveDataDetector.MaskAccount20(srcIban)})"
            : SensitiveDataDetector.MaskAccount20(srcIban);

        return new ConfirmationActionCard(
            IntentId: Guid.NewGuid(),
            ActionType: "b2b_document_sign",
            Title: $"Платёжное поручение № {docNum}",
            FromAccount: fromLabel,
            Recipient: cpName,
            AmountRub: amount,
            CommissionRub: 0m,
            TotalDebitRub: amount,
            Purpose: doc.GetAttr("PAYMENT_PURPOSE") ?? "Оплата по договору",
            Risk115Fz: acc != null && acc.BalanceAmount < amount ? "yellow" : "green",
            ExpiresAtUtc: DateTime.UtcNow.AddMinutes(15),
            ConfirmEndpoint: $"/api/v1/clients/{b2bClientId}/documents/{doc.Id}/sign",
            BankName: doc.GetAttr("CONTRAGENT_BANK_NAME"),
            Channel: "OTP_SMS / ЭЦП",
            RiskComment: acc != null && acc.BalanceAmount < amount
                ? $"Недостаточно средств на счёте ({acc.Balance} BYN < {amount:N2} BYN)"
                : null,
            Currency: "BYN",
            DocumentId: doc.Id);
    }

    private static ToolOutcome BuildB2bErrorOutcome(
        string endpoint,
        string method,
        int httpStatus,
        string errorCode,
        string message,
        string alternative)
    {
        var trace = new ApiCallTrace(endpoint, method, httpStatus, [$"http={httpStatus}"], []);
        var explanation = $"Вызов {method} {endpoint} завершился ошибкой HTTP {httpStatus} ({errorCode}): {message} Предложена альтернатива: {alternative}";
        return new ToolOutcome(
            Result: new
            {
                ok = false,
                http_status = httpStatus,
                error_code = errorCode,
                source_endpoint = endpoint,
                message,
                alternative
            },
            Summary: $"Ошибка API HTTP {httpStatus} ({endpoint})",
            Status: "error",
            Card: null,
            Nav: null,
            ErrorCode: errorCode,
            Reason: message,
            Source: $"{method} {endpoint}",
            ApiTraces: [trace],
            TraceDataGaps: [$"Сервис {endpoint} вернул HTTP {httpStatus}, данные не получены."],
            ErrorExplanation: explanation);
    }

    private static IEnumerable<B2bDocument> FilterByStatusKey(IEnumerable<B2bDocument> docs, string statusFilter) =>
        statusFilter switch
        {
            "pending_sign" => docs.Where(d => d.Status.Id is 17010 or 17015),
            "draft" => docs.Where(d => d.Status.Id == 17000),
            "in_progress" => docs.Where(d => d.Status.Id == 17020),
            "executed" => docs.Where(d => d.Status.Id == 17041),
            "rejected" => docs.Where(d => d.Status.Id == 17050),
            "favorites" => docs.Where(d => d.IsFavorite),
            _ => docs
        };

    private static IEnumerable<DocumentSliderItem> FilterSliderItems(IEnumerable<DocumentSliderItem> items, string statusFilter) =>
        statusFilter switch
        {
            "favorites" => items.Where(i => i.IsFavorite),
            "all" or "" => items,
            _ => items.Where(i => string.Equals(i.FilterBucket, statusFilter, StringComparison.OrdinalIgnoreCase))
        };

    private static bool IsSelfOrganizationQuery(string counterpartyQuery, string clientName)
    {
        var q = counterpartyQuery.Trim();
        var c = clientName.Trim();
        if (c.Contains(q, StringComparison.OrdinalIgnoreCase) || q.Contains(c, StringComparison.OrdinalIgnoreCase))
            return true;

        var cTokens = c.Split([' ', '"', '«', '»', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 4 && !t.Equals("ООО", StringComparison.OrdinalIgnoreCase) && !t.Equals("ОАО", StringComparison.OrdinalIgnoreCase) && !t.Equals("РУП", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        return cTokens.Any(t => q.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    private static long GetLongArg(JsonElement args, string name)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var p))
            return 0;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out var val))
            return val;
        if (p.ValueKind == JsonValueKind.String && long.TryParse(p.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        return 0;
    }
}
