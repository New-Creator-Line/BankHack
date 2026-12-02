using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TeaMate.Core.Banking;

public sealed partial class BankAiAgent
{
    [GeneratedRegex(@"\[CARD_\d+\]", RegexOptions.Compiled)]
    private static partial Regex CardTokenInTextRegex();

    [GeneratedRegex(@"\[PHONE_\d+\]", RegexOptions.Compiled)]
    private static partial Regex PhoneTokenInTextRegex();

    /// <summary>Результат исполнения банковского инструмента.</summary>
    private sealed record ToolOutcome(
        object Result,
        string Summary,
        string Status,
        ConfirmationActionCard? Card,
        UiNavigationAction? Nav,
        string? ErrorCode,
        string? Reason,
        string Source,
        List<QuickReplyGroup>? QuickReplies = null,
        List<DocumentSliderGroup>? DocumentSliders = null,
        List<ApiCallTrace>? ApiTraces = null,
        List<string>? TraceFacts = null,
        List<string>? TraceAssumptions = null,
        List<string>? TraceDataGaps = null,
        string? ClarificationReason = null,
        string? ErrorExplanation = null,
        List<AccountRequisitesCard>? RequisitesCards = null,
        List<StatementCard>? StatementCards = null);

    private async Task<ToolOutcome> ExecuteBankingToolAsync(
        long clientId,
        string sessionId,
        string toolName,
        JsonElement args,
        string traceId,
        string sanitizedUserMessage = "",
        CancellationToken ct = default,
        B2bActorContext? b2bActor = null)
    {
        if (TryExecuteB2bTool(clientId, sessionId, b2bActor ?? new B2bActorContext(clientId, "Owner", 30700047, 1100000025), toolName, args, traceId, sanitizedUserMessage, out var b2bOutcome))
            return b2bOutcome;

        var fallbackCardToken = CardTokenInTextRegex().Match(sanitizedUserMessage).Value;
        var fallbackPhoneToken = PhoneTokenInTextRegex().Match(sanitizedUserMessage).Value;

        switch (toolName)
        {
            // === 0. Служебные Read-Only резолверы и UI-инструмент выбора слотов ===
            case "ask_user_choice":
                return ExecuteAskUserChoice(clientId, args, sanitizedUserMessage);

            case "resolve_user_products":
                return ExecuteResolveUserProducts(clientId, sessionId, args, sanitizedUserMessage);

            case "resolve_transaction":
                return ExecuteResolveTransaction(clientId, args);

            case "get_accounts":
            {
                var accounts = _bank.GetAccounts(clientId).Select(a => new
                {
                    account_id = a.AccountRef,
                    account_ref = a.AccountRef,
                    title = a.Title,
                    masked_iban = a.MaskedNumber,
                    balance_byn = a.Balance,
                    balance_rub = a.Balance,
                    currency = a.Currency,
                    type = a.AccountType,
                    status = a.Status,
                    is_hidden = a.IsHidden,
                    notification_channel = a.NotificationChannel
                }).ToList();
                return new ToolOutcome(new { accounts }, $"Получено счетов ИП: {accounts.Count}", "ok", null, null, null, null, "MockBankService.Accounts");
            }

            case "get_cards":
                return ExecuteGetCardsWithSha256Check(clientId, sessionId, sanitizedUserMessage);

            case "get_transactions":
            {
                var accRef = GetStringArg(args, "account_ref") ?? GetStringArg(args, "account_id");
                var cardRef = GetStringArg(args, "card_ref") ?? GetStringArg(args, "card_id");
                var category = GetStringArg(args, "category");
                var days = GetIntArg(args, "days", 30);
                var txs = _bank.GetTransactions(clientId, accRef, cardRef, category, days).Select(t => new
                {
                    transaction_id = t.TransactionId,
                    account_id = t.AccountRef,
                    card_id = t.CardRef,
                    direction = t.Direction,
                    amount_byn = t.Amount,
                    currency = t.Currency,
                    category = t.Category,
                    counterparty = t.CounterpartyName,
                    purpose = t.Purpose,
                    date_utc = t.OccurredAtUtc.ToString("yyyy-MM-dd HH:mm")
                }).ToList();
                return new ToolOutcome(new { count = txs.Count, transactions = txs }, $"Загружено транзакций за {days} дн.: {txs.Count}", "ok", null, null, null, null, "MockBankService.Transactions");
            }

            case "get_spending_analytics":
            {
                var days = GetIntArg(args, "days", 30);
                var byCat = _bank.GetSpendingByCategory(clientId, days);
                var total = byCat.Values.Sum();
                return new ToolOutcome(new { period_days = days, total_spent_byn = total, currency = "BYN", categories = byCat },
                    $"Проанализированы расходы за {days} дн. (итого {total:N2} BYN)", "ok", null, null, null, null, "MockBankService.Analytics");
            }

            case "find_counterparty":
            {
                var query = GetStringArg(args, "query") ?? string.Empty;
                var list = _bank.SearchCounterparties(query).Select(cp => new
                {
                    counterparty_ref = cp.CounterpartyRef,
                    name = cp.Name,
                    unp = cp.Inn,
                    bic = cp.Bik,
                    category = cp.Category,
                    risk_level = cp.RiskLevel115Fz,
                    risk_comment = cp.RiskComment
                }).ToList();
                return new ToolOutcome(new { counterparties = list }, $"Найдено контрагентов по запросу «{query}»: {list.Count}", "ok", null, null, null, null, "Compliance.BelarusAML");
            }

            case "calculate_tax_usn":
            {
                var days = GetIntArg(args, "days", 90);
                var calc = _bank.CalculateTaxUsn(clientId, days);
                return new ToolOutcome(calc, $"Рассчитан налог при УСН 6% к уплате: {calc.TotalPayableRub:N2} BYN", "ok", null, null, null, null, "TaxEngine.USN6_BY");
            }

            // === 1. Переводы и базовые операции ===
            case "transfer_own_accounts":
            case "prepare_internal_transfer":
                return ExecuteTransferOwnAccounts(clientId, sessionId, args, traceId, fallbackCardToken);

            case "transfer_p2p":
            case "prepare_card_transfer":
            case "prepare_phone_transfer":
                return ExecuteTransferP2P(clientId, sessionId, args, traceId, fallbackCardToken, fallbackPhoneToken);

            case "transfer_counterparty":
            case "prepare_payment":
                return ExecuteTransferCounterparty(clientId, sessionId, args, traceId);

            case "exchange_currency":
                return ExecuteExchangeCurrency(clientId, args, traceId);

            // === 2. Платежи и ЕРИП ===
            case "search_erip_tree":
                return await ExecuteSearchEripTreeAsync(clientId, args, ct, b2bActor);

            case "pay_erip":
            case "prepare_erip_payment":
                return ExecutePayErip(clientId, sessionId, args, traceId, sanitizedUserMessage, b2bActor);

            case "manage_autopayment":
                return ExecuteManageAutopayment(clientId, args, traceId);

            case "open_operation_screen":
                return ExecuteOpenOperationScreen(sessionId, args, fallbackCardToken, fallbackPhoneToken);

            // === 3. Реквизиты, история и справки ===
            case "get_account_details":
                return ExecuteGetAccountDetails(clientId, args, b2bActor);

            case "order_certificate":
                return ExecuteOrderCertificate(clientId, sessionId, args, b2bActor);

            case "apply_business_product":
                return ExecuteApplyBusinessProduct(clientId, sessionId, args, traceId, b2bActor);

            case "get_transaction_receipt":
                return ExecuteGetTransactionReceipt(clientId, args);

            case "search_transactions":
                return ExecuteSearchTransactions(clientId, args);

            // === 4. Безопасность, лимиты и подписки ===
            case "manage_card_tokens":
                return ExecuteManageCardTokens(clientId, args, traceId);

            case "set_card_limits":
                return ExecuteSetCardLimits(clientId, args, traceId);

            case "manage_card_security":
            case "prepare_card_freeze":
                return ExecuteManageCardSecurity(clientId, args, traceId);

            case "toggle_online_loan_ban":
                return ExecuteToggleOnlineLoanBan(clientId, args, traceId);

            // === 5. Скрытые настройки и решение проблем ===
            case "change_notification_channel":
                return ExecuteChangeNotificationChannel(clientId, args, traceId);

            case "manage_tariff_plan":
                return ExecuteManageTariffPlan(clientId, args, traceId);

            case "set_default_incoming_account":
                return ExecuteSetDefaultIncomingAccount(clientId, args, traceId);

            case "initiate_chargeback":
                return ExecuteInitiateChargeback(clientId, args, traceId);

            case "order_cash_pickup":
                return ExecuteOrderCashPickup(clientId, args, traceId);

            case "toggle_account_visibility":
                return ExecuteToggleAccountVisibility(clientId, args, traceId);

            // === 6. Бизнес и ИП (Беларусь) ===
            case "pay_budget_tax":
                return ExecutePayBudgetTax(clientId, args, traceId);

            case "recall_payment_order":
                return ExecuteRecallPaymentOrder(clientId, args, traceId);

            case "transfer_ie_personal_income":
                return ExecuteTransferIePersonalIncome(clientId, sessionId, args, traceId, fallbackCardToken);

            case "submit_currency_control_docs":
                return ExecuteSubmitCurrencyControlDocs(clientId, args, traceId);

            default:
                return new ToolOutcome(new { ok = false, error = $"Неизвестный инструмент: {toolName}" },
                    $"Неизвестный инструмент {toolName}", "error", null, null, "UNKNOWN_TOOL", $"Инструмент {toolName} не зарегистрирован", "Agent");
        }
    }

    private ToolOutcome ExecuteGetCardsWithSha256Check(long clientId, string sessionId, string sanitizedUserMessage)
    {
        var clientCards = _bank.GetCards(clientId);
        var cards = clientCards.Select(c => new
        {
            card_id = c.CardRef,
            card_ref = c.CardRef,
            account_id = c.AccountRef,
            account_ref = c.AccountRef,
            masked_pan = c.MaskedPan,
            payment_system = c.PaymentSystem,
            holder_label = c.HolderLabel,
            monthly_limit_byn = c.MonthlyLimitRub,
            spent_this_month_byn = c.SpentThisMonthRub,
            status = c.Status,
            is_3ds_enabled = c.Is3dsEnabled,
            limits_byn = c.Limits
        }).ToList();

        var tokenChecks = BuildCardOwnershipChecks(clientCards, sessionId, sanitizedUserMessage);
        return new ToolOutcome(
            new { cards, input_card_ownership_checks = tokenChecks },
            $"Получено корпоративных карт: {cards.Count} (проверка SHA-256)",
            "ok", null, null, null, null, "MockBankService.Cards");
    }

    private List<object> BuildCardOwnershipChecks(IReadOnlyList<BankCard> clientCards, string sessionId, string sanitizedUserMessage)
    {
        var tokenChecks = new List<object>();
        foreach (Match m in CardTokenInTextRegex().Matches(sanitizedUserMessage))
        {
            var tok = m.Value;
            var matched = MatchOwnedCardByTokenOrRef(clientCards, sessionId, tok);
            tokenChecks.Add(new
            {
                card_token = tok,
                is_owned_by_client = matched != null,
                matched_card_ref = matched?.CardRef,
                verification_method = "SHA-256(PAN)",
                note = matched != null
                    ? $"Карта принадлежит клиенту ({matched.MaskedPan})."
                    : "ЧУЖАЯ / СТОРОННЯЯ КАРТА: SHA-256 хеш полного номера НЕ совпадает ни с одной картой клиента ИП (даже если последние 4 цифры похожи). Списание с неё запрещено!"
            });
        }
        return tokenChecks;
    }

    private ToolOutcome ExecuteTransferOwnAccounts(long clientId, string sessionId, JsonElement args, string traceId, string fallbackCardToken)
    {
        var rawFrom = GetStringArg(args, "source_account_id") ?? GetStringArg(args, "from_account_ref") ?? "acc_main";
        var rawTo = GetStringArg(args, "target_account_id") ?? GetStringArg(args, "to_account_ref") ?? "acc_tax";
        var amount = GetDecimalArg(args, "amount") > 0 ? GetDecimalArg(args, "amount") : GetDecimalArg(args, "amount_rub");
        var currency = GetStringArg(args, "currency") ?? "BYN";
        var rawPurpose = GetStringArg(args, "purpose");
        var purpose = !string.IsNullOrWhiteSpace(rawPurpose)
            ? CleanDraftField(sessionId, rawPurpose)
            : "Перевод между собственными счетами ИП";
        if (string.IsNullOrWhiteSpace(purpose)) purpose = "Перевод между собственными счетами ИП";
        var sourceCardToken = GetStringArg(args, "source_card_token");
        if (string.IsNullOrWhiteSpace(sourceCardToken) && rawFrom.StartsWith("[CARD_", StringComparison.OrdinalIgnoreCase))
            sourceCardToken = rawFrom;
        if (string.IsNullOrWhiteSpace(sourceCardToken))
            sourceCardToken = fallbackCardToken;

        if (!string.IsNullOrWhiteSpace(sourceCardToken))
        {
            var clientCards = _bank.GetCards(clientId);
            var ownedCard = MatchOwnedCardByTokenOrRef(clientCards, sessionId, sourceCardToken);
            if (ownedCard == null)
            {
                const string errMsg = "Указанная карта не принадлежит вашему профилю ИП (хеш SHA-256 номера карты не совпадает с вашими картами). Списание средств с чужих карт невозможно.";
                _bank.RecordAudit(clientId, traceId, "FOREIGN_CARD_DEBIT_BLOCKED", "transfer_own_accounts", "BLOCKED", errMsg);
                return new ToolOutcome(
                    new { ok = false, error_code = "FOREIGN_CARD_NOT_OWNED", error = errMsg },
                    "Отклонено: SHA-256 хеш карты не принадлежит клиенту",
                    "blocked", null, null, "FOREIGN_CARD_NOT_OWNED", errMsg, "Compliance.CardOwnershipSha256");
            }
            rawFrom = ownedCard.AccountRef;
        }

        var fromAcc = ResolveAccountRefByPhrase(clientId, rawFrom, "acc_main");
        var toAcc = ResolveAccountRefByPhrase(clientId, rawTo, fromAcc == "acc_main" ? "acc_tax" : "acc_main");

        var prep = _bank.PrepareInternalTransfer(clientId, fromAcc, toAcc, amount, purpose, traceId);
        if (!prep.IsSuccess || prep.Data == null)
        {
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Подготовка перевода отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Compliance.RBAC");
        }

        var intent = prep.Data;
        var card = BuildConfirmationCard(clientId, intent, "Перевод между своими счетами", intent.CounterpartyName ?? toAcc, null, "Confirm");
        return BuildDraftOutcome(intent, card, "Confirm", $"Подготовлен перевод {intent.Amount:N2} {currency} между счетами ИП", "HITL2.TransferOwnAccounts");
    }

    private ToolOutcome ExecuteTransferP2P(long clientId, string sessionId, JsonElement args, string traceId, string fallbackCardToken, string fallbackPhoneToken)
    {
        var fromAcc = ResolveAccountRefByPhrase(clientId, GetStringArg(args, "source_account_id") ?? GetStringArg(args, "from_account_ref"), "acc_main");
        var rawIdentifier = GetStringArg(args, "recipient_identifier")
                            ?? GetStringArg(args, "recipient_card_token")
                            ?? GetStringArg(args, "recipient_phone_token");
        var bankName = GetStringArg(args, "recipient_bank") ?? GetStringArg(args, "bank_name");
        var comment = GetStringArg(args, "comment");
        var amount = GetDecimalArg(args, "amount") > 0 ? GetDecimalArg(args, "amount") : GetDecimalArg(args, "amount_rub");

        if (string.IsNullOrWhiteSpace(rawIdentifier))
            rawIdentifier = !string.IsNullOrWhiteSpace(fallbackCardToken) ? fallbackCardToken : fallbackPhoneToken;

        var detokenized = !string.IsNullOrWhiteSpace(rawIdentifier)
            ? _piiVault.DeTokenizeForEditableForm(sessionId, rawIdentifier)
            : string.Empty;

        bool isPhone = rawIdentifier?.Contains("PHONE", StringComparison.OrdinalIgnoreCase) == true
                       || detokenized.StartsWith('+')
                       || detokenized.StartsWith("375", StringComparison.Ordinal)
                       || detokenized.StartsWith("80", StringComparison.Ordinal)
                       || detokenized.StartsWith("8 (", StringComparison.Ordinal);

        if (isPhone && string.IsNullOrWhiteSpace(bankName))
        {
            const string clarifyBankMsg = "Для перевода по номеру телефона в Беларуси необходимо указать банк получателя (Беларусбанк, Альфа-Банк, Сбер Банк, Приорбанк, МТБанк, Белгазпромбанк). Спросите у пользователя банк получателя.";
            var sliders = BuildSlotGroups(clientId, amount <= 0 ? ["recipient_bank", "account", "amount"] : ["recipient_bank"]);
            return new ToolOutcome(
                new
                {
                    ok = false,
                    error_code = "P2P_RECIPIENT_BANK_REQUIRED",
                    available_banks = new[] { "Беларусбанк", "Альфа-Банк Беларусь", "Сбер Банк", "Приорбанк", "МТБанк", "Белгазпромбанк" },
                    error = clarifyBankMsg
                },
                "Требуется уточнить банк получателя для перевода по номеру",
                "clarification_required",
                null, null,
                "P2P_RECIPIENT_BANK_REQUIRED",
                clarifyBankMsg,
                "P2P.Validation",
                QuickReplies: sliders);
        }

        if (amount <= 0 || string.IsNullOrWhiteSpace(detokenized))
        {
            var screen = isPhone ? "transfer_phone" : "transfer_card";
            var nav = new UiNavigationAction(
                Screen: screen,
                Title: isPhone ? "Перевод по номеру телефона" : "Перевод на карту другого банка",
                Subtitle: "P2P-перевод в BYN (Белкарт, Visa, Mastercard, СМП по номеру телефона).",
                Prefill: new Dictionary<string, string>
                {
                    ["recipient"] = detokenized,
                    ["bank_name"] = bankName ?? string.Empty,
                    ["amount"] = amount > 0 ? amount.ToString(CultureInfo.InvariantCulture) : string.Empty,
                    ["from_account_ref"] = fromAcc
                });
            return new ToolOutcome(new { ok = true, action = "open_screen", screen, deep_link = $"bankapp://p2p/{screen}" },
                $"Открыта форма P2P-перевода ({nav.Title})", "navigate", null, nav, null, null, "UI.Navigation");
        }

        var actionType = isPhone ? "phone_transfer" : "card_transfer";
        var cleanComment = CleanDraftField(sessionId, comment);
        var purpose = string.IsNullOrWhiteSpace(cleanComment)
            ? $"P2P-перевод: {detokenized}" + (string.IsNullOrWhiteSpace(bankName) ? "" : $" ({bankName})")
            : cleanComment;

        var prep = _bank.PrepareCustomTransfer(clientId, actionType, fromAcc, detokenized, bankName, amount, purpose, traceId);
        if (!prep.IsSuccess || prep.Data == null)
        {
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"P2P-перевод отклонён: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Compliance.RBAC_AML");
        }

        var intent = prep.Data;
        var title = isPhone ? $"Перевод по номеру ({bankName ?? "СМП"})" : "Перевод на карту другого банка";
        var card = BuildConfirmationCard(clientId, intent, title, detokenized, bankName, "2FA / Биометрия");
        return BuildDraftOutcome(intent, card, "2FA / Биометрия", $"Подготовлен P2P-перевод {intent.Amount:N2} BYN -> {detokenized}", "HITL2.TransferP2P");
    }

    private ToolOutcome ExecuteTransferCounterparty(long clientId, string sessionId, JsonElement args, string traceId)
    {
        var fromAcc = ResolveAccountRefByPhrase(clientId, GetStringArg(args, "source_account_id") ?? GetStringArg(args, "from_account_ref"), "acc_main");
        var cpRef = GetStringArg(args, "counterparty_ref")
                    ?? GetStringArg(args, "recipient_name")
                    ?? GetStringArg(args, "recipient_iban")
                    ?? GetStringArg(args, "recipient_tax_id")
                    ?? string.Empty;
        var rawIban = _piiVault.DeTokenizeForEditableForm(sessionId, GetStringArg(args, "recipient_iban") ?? string.Empty);
        var rawTaxId = _piiVault.DeTokenizeForEditableForm(sessionId, GetStringArg(args, "recipient_tax_id") ?? string.Empty);
        var bic = GetStringArg(args, "bic");
        var amount = GetDecimalArg(args, "amount") > 0 ? GetDecimalArg(args, "amount") : GetDecimalArg(args, "amount_rub");
        var purpose = CleanDraftField(sessionId, GetStringArg(args, "purpose"));
        if (string.IsNullOrWhiteSpace(purpose)) purpose = "Оплата по договору";

        // Сначала пробуем найти контрагента в справочнике по названию/коду/УНП
        var prep = _bank.PreparePayment(clientId, fromAcc, cpRef, amount, purpose, traceId);
        if (!prep.IsSuccess && prep.ErrorCode == "COUNTERPARTY_NOT_FOUND" && (!string.IsNullOrWhiteSpace(rawIban) || !string.IsNullOrWhiteSpace(rawTaxId)))
        {
            var display = $"{GetStringArg(args, "recipient_name") ?? "Контрагент РБ"} (IBAN {rawIban}, УНП {rawTaxId})";
            prep = _bank.PrepareCustomTransfer(clientId, "transfer_counterparty", fromAcc, display, bic ?? "Банк РБ", amount, purpose, traceId);
        }

        if (!prep.IsSuccess || prep.Data == null)
        {
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Подготовка платежа контрагенту отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Compliance.RBAC_AML");
        }

        var intent = prep.Data;
        var card = BuildConfirmationCard(clientId, intent, $"Платёж контрагенту: {intent.CounterpartyName}", intent.CounterpartyName ?? cpRef, bic, "2FA / Биометрия");
        return BuildDraftOutcome(intent, card, "2FA / Биометрия", $"Подготовлен платёж {intent.Amount:N2} BYN -> {intent.CounterpartyName}", "HITL2.CounterpartyPayment");
    }

    private async Task<ToolOutcome> ExecuteSearchEripTreeAsync(long clientId, JsonElement args, CancellationToken ct, B2bActorContext? b2bActor = null)
    {
        var query = GetStringArg(args, "query")?.Trim() ?? string.Empty;
        if (query.Length < 2)
        {
            return new ToolOutcome(
                new { ok = false, error = "Укажите название услуги ЕРИП для поиска (минимум 2 символа)." },
                "Пустой запрос поиска ЕРИП", "validation_error", null, null, "ERIP_EMPTY_QUERY", null, "Поиск в дереве ЕРИП");
        }

        var queryLower = query.ToLowerInvariant();
        bool isExcludedOfficialQuery = Regex.IsMatch(
            queryLower,
            @"(?<!\p{L})(?:автомобильн\w*|гаи|штраф\w*|техосмотр\w*|белтехосмотр\w*|мвд|паспорт\w*)");
        bool isGenericMobileQuery = !isExcludedOfficialQuery
            && Regex.IsMatch(queryLower, @"(?<!\p{L})(?:мобильн\w*|сотов\w*|связ\w*|телефон\w*)(?!\p{L})")
            && !(queryLower.Contains("а1") || queryLower.Contains("a1") || queryLower.Contains("мтс") || queryLower.Contains("mts")
                 || queryLower.Contains("life") || queryLower.Contains("лайф") || queryLower.Contains("белтелеком") || queryLower.Contains("byfly"));

        if (isGenericMobileQuery)
        {
            var opGroups = BuildSlotGroups(clientId, "mobile_operator");
            return new ToolOutcome(
                new
                {
                    ok = false,
                    error_code = "ERIP_MOBILE_OPERATOR_REQUIRED",
                    message = "Укажите мобильного оператора: А1, МТС или life:).",
                    hint = "Слайдер выбора оператора (А1, МТС, life:)) уже показан пользователю. Не вызывай search_erip_tree повторно — просто спроси, какой оператор у номера."
                },
                "Запрошен выбор мобильного оператора (А1 / МТС / life:))",
                "clarification_required", null, null, "ERIP_MOBILE_OPERATOR_REQUIRED",
                "Не указан мобильный оператор.", "Поиск в дереве ЕРИП",
                QuickReplies: opGroups);
        }

        var res = await EripTreeSearchService.SearchAsync(query, ct);
        if (!res.IsSuccess)
        {
            return new ToolOutcome(
                new { ok = false, query, error = $"Справочник дерева ЕРИП временно недоступен ({res.Error})." },
                $"Дерево ЕРИП недоступно ({query})", "fallback", null, null, "ERIP_TREE_UNAVAILABLE", res.Error, "Поиск в дереве ЕРИП");
        }

        if (res.TooManyResults)
        {
            return new ToolOutcome(
                new
                {
                    ok = true,
                    query,
                    total_found = res.TotalFound,
                    too_many_results = true,
                    hint = "Найдено слишком много услуг. Повтори search_erip_tree с более конкретным запросом (добавь город, район или название отдела/организации) либо уточни у пользователя."
                },
                $"Слишком много услуг ЕРИП ({res.TotalFound}) по запросу «{query}»",
                "clarification_required", null, null, "ERIP_TOO_MANY_RESULTS", null, "Поиск в дереве ЕРИП");
        }

        if (res.Items.Count == 0)
        {
            return new ToolOutcome(
                new
                {
                    ok = true,
                    query,
                    total_found = 0,
                    items = Array.Empty<object>(),
                    hint = "Услуга с такой формулировкой не найдена. Попробуй более короткий запрос (2-3 ключевых слова + город) или уточни у пользователя код услуги ЕРИП."
                },
                $"По запросу «{query}» в дереве ЕРИП ничего не найдено",
                "ok", null, null, null, null, "Поиск в дереве ЕРИП",
                TraceFacts: [$"Выполнен поиск в дереве ЕРИП по запросу «{query}»: подходящие услуги не найдены."]);
        }

        var b2bId = _b2bBank.ResolveB2bClientId(clientId);
        var b2bAccs = _b2bBank.GetClientAccountsWithBalances(
            b2bId,
            b2bActor ?? new B2bActorContext(clientId, "Owner", 30700047),
            "erip-search").Data;
        int accountCount;
        string? singleAccountId;
        if (b2bAccs != null)
        {
            accountCount = b2bAccs.Count;
            singleAccountId = accountCount == 1 ? b2bAccs[0].AccountNumber : null;
        }
        else
        {
            var clientAccounts = _bank.GetAccounts(clientId);
            accountCount = clientAccounts.Count;
            singleAccountId = accountCount == 1 ? clientAccounts[0].AccountRef : null;
        }

        var topItems = res.Items.Take(6).ToList();
        List<QuickReplyGroup>? sliders = null;
        if (topItems.Count >= 1)
        {
            sliders =
            [
                new QuickReplyGroup(
                    SlotId: "erip_service",
                    Title: "Выберите услугу ЕРИП",
                    Options: topItems.Select(item =>
                    {
                        var (chipLabel, chipSublabel) = FormatEripServiceChip(item);
                        return new QuickReplyOption(
                            Label: chipLabel,
                            Value: $"Оплатить услугу ЕРИП № {item.ServiceCode} ({item.Name})",
                            Sublabel: chipSublabel);
                    }).ToList())
            ];
        }

        var hasExpandableAcronym = !res.AcronymExpanded && EripTreeSearchService.IsExpandableAcronym(query);
        string? hint = topItems.Count <= 2 && hasExpandableAcronym
            ? "Запрос содержал аббревиатуру — в ЕРИП головные организации часто записаны полным названием. Дополнительно вызови search_erip_tree по ключевым словам полного официального названия (без аббревиатуры), чтобы показать пользователю все варианты (и головную организацию, и филиалы)."
            : (topItems.Count == 1 && accountCount > 1
                ? "Если клиент хочет оплатить эту услугу и ещё не указал счёт списания — вызови ask_user_choice(slots=[\"account\"]), чтобы показать слайдер счетов."
                : null);

        return new ToolOutcome(
            new
            {
                ok = true,
                query,
                total_found = res.TotalFound,
                single_account_id = singleAccountId,
                hint,
                items = topItems.Select(i => new
                {
                    service_code = i.ServiceCode,
                    name = i.Name,
                    tree_path = i.TreePath,
                    required_identifier = i.RequiredIdentifier
                })
            },
            $"Найдено услуг в дереве ЕРИП: {topItems.Count} (всего совпадений: {res.Items.Count}, запрос «{query}»)",
            "ok", null, null, null, null, "Поиск в дереве ЕРИП",
            QuickReplies: sliders,
            TraceFacts: [$"Выполнен поиск в дереве ЕРИП по запросу «{query}»: показано подходящих услуг — {topItems.Count}."]);
    }

    private static (string Label, string Sublabel) FormatEripServiceChip(EripServiceItem item)
    {
        var sepIdx = item.Name.IndexOf(" / ", StringComparison.Ordinal);
        if (sepIdx > 0)
        {
            var servicePart = item.Name[..sepIdx].Trim();
            var orgPart = item.Name[(sepIdx + 3)..].Trim()
                .Replace("Государственное учреждение образования ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Учреждение образования ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("\"", "")
                .Replace("«", "")
                .Replace("»", "")
                .Trim();

            var label = servicePart.Length > 42 ? servicePart[..42] + "…" : servicePart;
            var shortOrg = orgPart.Length > 34 ? orgPart[..34] + "…" : orgPart;
            return (label, $"{item.ServiceCode} · {shortOrg}");
        }

        var fallbackLabel = item.Name.Length > 48 ? item.Name[..48] + "…" : item.Name;
        return (fallbackLabel, $"Код ЕРИП: {item.ServiceCode}");
    }

    private ToolOutcome ExecutePayErip(
        long clientId,
        string sessionId,
        JsonElement args,
        string traceId,
        string sanitizedUserMessage = "",
        B2bActorContext? b2bActor = null)
    {
        var rawSourceArg = GetStringArg(args, "source_account_id") ?? GetStringArg(args, "from_account_ref");
        var serviceCodeArg = CleanDraftField(sessionId, GetStringArg(args, "service_code"));
        var serviceNameArg = CleanDraftField(sessionId, GetStringArg(args, "service_name"));
        var explicitService = !string.IsNullOrWhiteSpace(serviceCodeArg) && !string.IsNullOrWhiteSpace(serviceNameArg)
            ? (serviceNameArg.Contains(serviceCodeArg, StringComparison.OrdinalIgnoreCase)
                ? serviceNameArg
                : $"{serviceNameArg} (код {serviceCodeArg})")
            : (!string.IsNullOrWhiteSpace(serviceNameArg) ? serviceNameArg : serviceCodeArg);
        var serviceCodeOrName = !string.IsNullOrWhiteSpace(explicitService) ? explicitService : "Оплата ЕРИП";
        var rawPayerAcc = GetStringArg(args, "payer_account_number") ?? GetStringArg(args, "contract_number") ?? string.Empty;
        var payerAcc = CleanDraftField(sessionId, rawPayerAcc);
        var amount = GetDecimalArg(args, "amount") > 0 ? GetDecimalArg(args, "amount") : GetDecimalArg(args, "amount_rub");
        var saveTemplate = GetBoolArg(args, "save_template", false);
        var templateName = GetStringArg(args, "template_name");
        var resolvedB2bId = _b2bBank.ResolveB2bClientId(clientId);
        var resolvedActor = b2bActor ?? new B2bActorContext(clientId, "Owner", 30700047, 1100000025);
        var isLegacyClient = !_b2bBank.GetClient(resolvedB2bId, resolvedActor, traceId).IsSuccess && _bank.GetClientProfile(clientId) != null;

        if (string.IsNullOrWhiteSpace(explicitService) && string.IsNullOrWhiteSpace(rawPayerAcc) && amount == 0)
        {
            const string missingArgsMsg = "Переданы пустые параметры оплаты ЕРИП. Укажите услугу или код ЕРИП, лицевой счёт/номер и сумму в BYN.";
            return new ToolOutcome(
                new { ok = false, error_code = "MISSING_REQUIRED_PARAMETERS", error = missingArgsMsg },
                "Отклонено: пустые параметры оплаты ЕРИП",
                "validation_error",
                null, null,
                "MISSING_REQUIRED_PARAMETERS",
                missingArgsMsg,
                "Проверка реквизитов");
        }

        if (amount < 0 || NegativeAmountInTextRegex().IsMatch(sanitizedUserMessage))
        {
            const string negAmountMsg = "Сумма оплаты ЕРИП должна быть строго больше 0 BYN. Отрицательные суммы не принимаются.";
            return new ToolOutcome(
                new { ok = false, error_code = "INVALID_AMOUNT", error = negAmountMsg },
                "Отклонена некорректная сумма ЕРИП",
                "validation_error",
                null, null,
                "INVALID_AMOUNT",
                negAmountMsg,
                "Проверка реквизитов");
        }

        // Если это пополнение мобильного телефона, но оператор (А1 / МТС / life:)) не указан — просим модель уточнить оператора у пользователя
        var svcLower = serviceCodeOrName.Trim().ToLowerInvariant();
        bool isEducationOrUtility = svcLower.Contains("образов") || svcLower.Contains("обучен") || svcLower.Contains("универ")
                                    || svcLower.Contains("колледж") || svcLower.Contains("общежит") || svcLower.Contains("институт")
                                    || svcLower.Contains("жкх") || svcLower.Contains("коммунал") || svcLower.Contains("энерго")
                                    || svcLower.Contains("водоканал") || svcLower.Contains("фсзн") || svcLower.Contains("налог");
        bool payerLooksLikePhone = rawPayerAcc.Contains("PHONE", StringComparison.OrdinalIgnoreCase)
                                   || payerAcc.StartsWith('+')
                                   || payerAcc.StartsWith("375", StringComparison.Ordinal);
        bool isMobileService = !isEducationOrUtility
                               && !svcLower.Contains("белтелеком")
                               && !svcLower.Contains("byfly")
                               && (
                                   svcLower.Contains("а1") || svcLower.Contains("a1")
                                   || svcLower.Contains("мтс") || svcLower.Contains("mts")
                                   || svcLower.Contains("лайф") || svcLower.Contains("life")
                                   || svcLower.Contains("мобильн")
                                   || svcLower.Contains("телефон")
                                   || svcLower.Contains("связь")
                                   || svcLower.Contains("393931")
                                   || svcLower.Contains("4417781")
                                   || (svcLower.Contains("440211") && (payerLooksLikePhone || (!sanitizedUserMessage.Contains("лицевой", StringComparison.OrdinalIgnoreCase) && !sanitizedUserMessage.Contains("л/с", StringComparison.OrdinalIgnoreCase) && HasMobileTopUpFlow(sessionId, sanitizedUserMessage)))));
        bool hasNumericEripCode = Regex.IsMatch(svcLower, @"\b\d{4,7}\b");

        // Защита от подмены идентификатора: для общежития/вуза/ЖКХ/налогов нельзя подставлять телефон [PHONE_1] из прошлого диалога
        if (payerLooksLikePhone && !isMobileService && isEducationOrUtility)
        {
            var requiredLabel = EripTreeSearchService.ResolveRequiredIdentifier(null, serviceCodeOrName);
            var clarifyIdMsg = $"Для оплаты услуги ЕРИП «{serviceCodeOrName}» требуется {requiredLabel} — номер телефона из предыдущего сообщения не подходит. Уточните у пользователя {requiredLabel}.";
            return new ToolOutcome(
                new
                {
                    ok = false,
                    error_code = "ERIP_PAYER_IDENTIFIER_REQUIRED",
                    required_identifier = requiredLabel,
                    error = clarifyIdMsg
                },
                $"Требуется уточнить идентификатор плательщика ({requiredLabel})",
                "clarification_required",
                null, null,
                "ERIP_PAYER_IDENTIFIER_REQUIRED",
                clarifyIdMsg,
                "Проверка реквизитов");
        }

        bool isPhoneLike = !isEducationOrUtility && (payerLooksLikePhone || isMobileService);
        bool hasExplicitOperator = svcLower.Contains("а1") || svcLower.Contains("a1")
                                   || svcLower.Contains("мтс") || svcLower.Contains("mts")
                                   || svcLower.Contains("лайф") || svcLower.Contains("life")
                                   || svcLower.Contains("белтелеком") || svcLower.Contains("byfly")
                                   || hasNumericEripCode;

        if (isPhoneLike && !hasExplicitOperator)
        {
            const string clarifyMsg = "В дереве ЕРИП для пополнения мобильного телефона необходимо выбрать конкретного оператора связи (А1, МТС или life:)). Уточните у пользователя его мобильного оператора перед созданием платежа.";
            var sliders = BuildSlotGroups(clientId, amount <= 0 ? ["mobile_operator", "account", "amount"] : ["mobile_operator", "account"]);
            return new ToolOutcome(
                new
                {
                    ok = false,
                    error_code = "ERIP_MOBILE_OPERATOR_REQUIRED",
                    available_operators = new[] { "А1", "МТС", "life:)" },
                    error = clarifyMsg
                },
                "Требуется уточнить мобильного оператора (А1 / МТС / life:))",
                "clarification_required",
                null, null,
                "ERIP_MOBILE_OPERATOR_REQUIRED",
                clarifyMsg,
                "Проверка реквизитов",
                QuickReplies: sliders);
        }

        // Сначала отклоняем явно некорректный/небелорусский номер для мобильной связи (до проверки суммы),
        // чтобы не показывать слайдер суммы на невалидный номер и не создавать черновик.
        if (isMobileService
            && IsValidEripPayerIdentifier(payerAcc)
            && !TryNormalizeBelarusMobilePhone(payerAcc, out _))
        {
            const string invalidByPhoneMsg = "Укажите корректный белорусский мобильный номер (+375 и 9 цифр с кодом 25, 29, 33 или 44). Сейчас поддерживаются только белорусские мобильные номера, черновик не создан.";
            return new ToolOutcome(
                new
                {
                    ok = false,
                    error_code = "ERIP_INVALID_BY_PHONE",
                    error = invalidByPhoneMsg
                },
                "Отклонено: поддерживаются только белорусские мобильные номера (+375, коды 25/29/33/44)",
                "clarification_required",
                null, null,
                "ERIP_INVALID_BY_PHONE",
                invalidByPhoneMsg,
                "Проверка реквизитов");
        }

        // Защита от галлюцинации суммы LLM (напр., amount=10 по умолчанию), когда пользователь ещё не называл сумму пополнения
        if (isMobileService
            && amount > 0
            && !string.IsNullOrWhiteSpace(sanitizedUserMessage)
            && !HasUserSpecifiedAmountInSession(sessionId, sanitizedUserMessage))
        {
            amount = 0m;
        }

        // Для пополнения мобильной связи в ЕРИП нет фиксированного счёта-требования: если сумма не указана, просим пользователя выбрать сумму
        if (isMobileService && amount <= 0)
        {
            const string clarifyAmountMsg = "Для пополнения баланса мобильного телефона укажите сумму платежа в BYN.";
            return new ToolOutcome(
                new
                {
                    ok = false,
                    error_code = "ERIP_AMOUNT_REQUIRED",
                    error = clarifyAmountMsg
                },
                "Требуется указать сумму пополнения мобильного телефона",
                "clarification_required",
                null, null,
                "ERIP_AMOUNT_REQUIRED",
                clarifyAmountMsg,
                "Проверка реквизитов",
                QuickReplies: BuildSlotGroups(clientId, "amount"));
        }

        // Отсекаем фейковые/пустые заглушки вроде [REDACTED_SECRET], unknown, none, N/A, +375XXXXXXXXX
        if (!IsValidEripPayerIdentifier(payerAcc))
        {
            payerAcc = string.Empty;
        }

        if (isMobileService)
        {
            if (string.IsNullOrWhiteSpace(payerAcc))
            {
                const string clarifyPhoneMsg = "Для пополнения баланса мобильного телефона укажите реальный белорусский номер телефона получателя (+375 с кодом 25, 29, 33 или 44). Не создавайте черновик без реального номера.";
                return new ToolOutcome(
                    new
                    {
                        ok = false,
                        error_code = "ERIP_PHONE_REQUIRED",
                        error = clarifyPhoneMsg
                    },
                    "Требуется указать реальный белорусский номер мобильного телефона",
                    "clarification_required",
                    null, null,
                    "ERIP_PHONE_REQUIRED",
                    clarifyPhoneMsg,
                    "Проверка реквизитов");
            }

            if (!TryNormalizeBelarusMobilePhone(payerAcc, out var normalizedByPhone))
            {
                const string invalidByPhoneMsg = "Укажите корректный белорусский мобильный номер (+375 и 9 цифр с кодом 25, 29, 33 или 44). Сейчас поддерживаются только белорусские мобильные номера, черновик не создан.";
                return new ToolOutcome(
                    new
                    {
                        ok = false,
                        error_code = "ERIP_INVALID_BY_PHONE",
                        error = invalidByPhoneMsg
                    },
                    "Отклонено: поддерживаются только белорусские мобильные номера (+375, коды 25/29/33/44)",
                    "clarification_required",
                    null, null,
                    "ERIP_INVALID_BY_PHONE",
                    invalidByPhoneMsg,
                    "Проверка реквизитов");
            }

            if (!string.IsNullOrWhiteSpace(sanitizedUserMessage))
            {
                var (userPhones, latestPhoneToken) = GetUserValidBelarusPhonesInSession(sessionId, sanitizedUserMessage);
                if (userPhones.Count == 0)
                {
                    // Не допускаем подстановки сгаллюцинированного номера телефона, если пользователь сам его не вводил
                    const string clarifyPhoneMsg = "Для пополнения баланса мобильного телефона укажите реальный белорусский номер телефона получателя (+375 с кодом 25, 29, 33 или 44). Не создавайте черновик без реального номера.";
                    return new ToolOutcome(
                        new
                        {
                            ok = false,
                            error_code = "ERIP_PHONE_REQUIRED",
                            error = clarifyPhoneMsg
                        },
                        "Требуется указать реальный белорусский номер мобильного телефона",
                        "clarification_required",
                        null, null,
                        "ERIP_PHONE_REQUIRED",
                        clarifyPhoneMsg,
                        "Проверка реквизитов");
                }

                if (!userPhones.Contains(normalizedByPhone))
                {
                    var hint = !string.IsNullOrWhiteSpace(latestPhoneToken)
                        ? $" Передайте в payer_account_number точный токен {latestPhoneToken} из сообщения пользователя."
                        : " Передайте точный номер, который указал пользователь.";
                    var mismatchMsg = $"Вы передали вымышленный номер, которого пользователь не вводил в текущем диалоге.{hint}";
                    return new ToolOutcome(
                        new
                        {
                            ok = false,
                            error_code = "ERIP_PHONE_REQUIRED",
                            error = mismatchMsg
                        },
                        "Отклонено: номер не совпадает с номером из сообщения пользователя",
                        "clarification_required",
                        null, null,
                        "ERIP_PHONE_REQUIRED",
                        mismatchMsg,
                        "Проверка реквизитов");
                }
            }

            payerAcc = normalizedByPhone;
        }

        // Имитация биллинга АИС «Расчёт» (ЕРИП): если есть реальный лицевой счёт / номер студенческого билета, а сумма не указана (amount <= 0),
        // ЕРИП сам возвращает выставленную к оплате сумму требования!
        string? autoBilledNote = null;
        if (amount <= 0 && !string.IsNullOrWhiteSpace(payerAcc) && !isMobileService)
        {
            (amount, serviceCodeOrName, autoBilledNote) = ResolveEripAutoInvoice(svcLower, serviceCodeOrName, payerAcc);
        }

        if (amount <= 0)
        {
            var navFromAcc = isLegacyClient
                ? ResolveAccountRefByPhrase(clientId, rawSourceArg, "acc_main")
                : (_b2bBank.GetClientAccountsWithBalances(
                        _b2bBank.ResolveB2bClientId(clientId),
                        b2bActor ?? new B2bActorContext(clientId, "Owner", 30700047, 1100000025),
                        traceId).Data?.FirstOrDefault()?.AccountNumber ?? string.Empty);

            var nav = new UiNavigationAction(
                Screen: "erip_payment",
                Title: "Оплата в системе «Расчёт» (ЕРИП)",
                Subtitle: "Выберите услугу ЕРИП (госпошлина, налоги, интернет, связь А1/МТС, коммунальные платежи) и укажите сумму в BYN.",
                Prefill: new Dictionary<string, string>
                {
                    ["service_name"] = serviceCodeOrName,
                    ["recipient"] = string.IsNullOrWhiteSpace(payerAcc) ? serviceCodeOrName : payerAcc,
                    ["from_account_ref"] = navFromAcc,
                    ["identifier_label"] = EripTreeSearchService.ResolveRequiredIdentifier(null, serviceCodeOrName)
                });
            return new ToolOutcome(new { ok = true, action = "open_screen", screen = "erip_payment", deep_link = "bankapp://erip/pay" },
                $"Открыто окно оплаты ЕРИП ({serviceCodeOrName})", "navigate", null, nav, null, null, "Навигация в приложении");
        }

        var idPart = string.IsNullOrWhiteSpace(payerAcc)
            ? string.Empty
            : (isMobileService ? $" (номер {payerAcc})" : $" (лицевой счёт / идентификатор № {payerAcc})");

        var purpose = $"Оплата ЕРИП: {serviceCodeOrName}"
                      + idPart
                      + (autoBilledNote != null ? $" [{autoBilledNote}]" : "")
                      + (saveTemplate ? $" [шаблон: {templateName ?? serviceCodeOrName}]" : "");

        var eripRecipientLabel = string.IsNullOrWhiteSpace(payerAcc)
            ? serviceCodeOrName
            : $"{serviceCodeOrName} · {payerAcc}";

        if (!isLegacyClient)
        {
            var b2bClientId = _b2bBank.ResolveB2bClientId(clientId);
            var actor = b2bActor ?? new B2bActorContext(clientId, "Owner", 30700047, 1100000025);
            var clientRes = _b2bBank.GetClient(b2bClientId, actor, traceId);
            if (!clientRes.IsSuccess || clientRes.Data == null)
            {
                return BuildB2bErrorOutcome($"/api/v1/clients/{b2bClientId}", "GET", clientRes.HttpStatus,
                    clientRes.ErrorCode ?? "CLIENT_NOT_FOUND", clientRes.ErrorMessage ?? "Профиль организации не найден.",
                    "Повторите запрос чуть позже или проверьте профиль организации.");
            }

            var accRes = _b2bBank.GetClientAccountsWithBalances(b2bClientId, actor, traceId);
            if (!accRes.IsSuccess || accRes.Data == null)
            {
                return BuildB2bErrorOutcome($"/api/v1/clients/{b2bClientId}", "GET", accRes.HttpStatus,
                    accRes.ErrorCode ?? "API_ERROR", accRes.ErrorMessage ?? "Ошибка получения счетов организации.",
                    "Сервис счетов временно недоступен.");
            }

            if (accRes.Data.Count == 0)
            {
                return new ToolOutcome(
                    new { ok = false, error_code = "NO_ACCOUNTS", error = "У организации нет открытых расчётных счетов для оплаты через ЕРИП." },
                    "Нет открытых расчётных счетов", "error", null, null, "NO_ACCOUNTS",
                    "У организации отсутствуют открытые расчётные счета.", "Проверка счетов",
                    TraceDataGaps: ["У организации отсутствуют открытые расчётные счета в банке."]);
            }

            var requestedSource = CleanDraftField(sessionId, rawSourceArg);
            var sourceAcc = (!string.IsNullOrWhiteSpace(requestedSource)
                ? accRes.Data.FirstOrDefault(a =>
                    string.Equals(a.AccountNumber, requestedSource, StringComparison.OrdinalIgnoreCase)
                    || a.Title.Contains(requestedSource, StringComparison.OrdinalIgnoreCase))
                : null) ?? accRes.Data[0];

            var createRes = _b2bBank.CreateDocument(
                b2bClientId,
                new CreateB2bDocumentRequest("PAYDOCBY", "MOBILE_CLIENT", actor.UserId),
                actor,
                traceId,
                Guid.NewGuid().ToString("N"));

            if (!createRes.IsSuccess)
            {
                return BuildB2bErrorOutcome($"/api/v1/clients/{b2bClientId}/documents", "POST", createRes.HttpStatus,
                    createRes.ErrorCode ?? "CREATE_FAILED", createRes.ErrorMessage ?? "Не удалось создать черновик оплаты ЕРИП.",
                    "Повторите попытку чуть позже.");
            }

            var newDocId = createRes.Data;
            var eripAttrs = new List<B2bDocumentAttribute>
            {
                new() { EnumName = "COMMON_COLUMNS_CUSTOMER_UNP", Value = clientRes.Data.Unp },
                new() { EnumName = "COMMON_COLUMNS_CUSTOMER_ACCOUNT", Value = sourceAcc.AccountNumber },
                new() { EnumName = "COMMON_COLUMNS_AMOUNT", Value = amount.ToString("0.00", CultureInfo.InvariantCulture) },
                new() { EnumName = "PAYMENT_PURPOSE", Value = purpose },
                new() { EnumName = "COMMON_COLUMNS_CONTRAGENT", Value = eripRecipientLabel },
                new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER", Value = "190701606" },
                new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_ACCOUNT", Value = "BY04NBRB36009000000020000000" },
                new() { EnumName = "CONTRAGENT_BANK_NAME", Value = "ЕРИП (АИС «Расчёт»)" },
                new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_BIC", Value = "NBRBBY2X" },
                new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_COUNTRY_CODE", Value = "112" }
            };

            var patchRes = _b2bBank.PatchDocument(b2bClientId, newDocId, new PatchB2bDocumentRequest(Attributes: eripAttrs), actor, traceId);
            if (!patchRes.IsSuccess || patchRes.Data == null)
            {
                return BuildB2bErrorOutcome($"/api/v1/clients/{b2bClientId}/documents/{newDocId}", "PATCH", patchRes.HttpStatus,
                    patchRes.ErrorCode ?? "PATCH_FAILED", patchRes.ErrorMessage ?? "Ошибка заполнения реквизитов оплаты ЕРИП.",
                    "Проверьте сумму и права роли на формирование документа.");
            }

            var doc = patchRes.Data;
            var sufficientFunds = sourceAcc.BalanceAmount >= amount;
            var b2bCard = new ConfirmationActionCard(
                IntentId: Guid.NewGuid(),
                ActionType: "erip_payment",
                Title: $"Оплата ЕРИП: {serviceCodeOrName}",
                FromAccount: $"{sourceAcc.Title} ({sourceAcc.AccountNumber})",
                Recipient: eripRecipientLabel,
                AmountRub: amount,
                CommissionRub: 0m,
                TotalDebitRub: amount,
                Purpose: purpose,
                Risk115Fz: sufficientFunds ? "green" : "yellow",
                ExpiresAtUtc: DateTime.UtcNow.AddMinutes(15),
                ConfirmEndpoint: $"/api/v1/clients/{b2bClientId}/documents/{doc.Id}/sign",
                BankName: "ЕРИП (АИС «Расчёт»)",
                Channel: "OTP_SMS / ЭЦП",
                RiskComment: sufficientFunds ? null : $"Недостаточно средств на счёте ({sourceAcc.Balance} BYN < {amount:N2} BYN)",
                Currency: "BYN",
                DocumentId: doc.Id);

            var facts = new List<string>
            {
                $"Выбран счёт списания {sourceAcc.AccountNumber} (остаток {sourceAcc.Balance} BYN).",
                $"Подготовлен черновик оплаты ЕРИП № {doc.Id} на сумму {amount:N2} BYN ({eripRecipientLabel})."
            };
            if (!sufficientFunds)
            {
                facts.Add($"Внимание: остаток на счёте ({sourceAcc.Balance} BYN) меньше суммы оплаты ({amount:N2} BYN).");
            }

            return new ToolOutcome(
                Result: new
                {
                    ok = true,
                    status = "pending_confirmation",
                    hitl_level = "OTP_SMS / ЭЦП",
                    draft_id = b2bCard.IntentId,
                    deep_link = $"bankapp://confirm/{b2bCard.IntentId}?mode=OTP_SMS",
                    document_id = doc.Id,
                    doc_number = doc.GetAttr("COMMON_COLUMNS_DOC_NUMBER"),
                    amount_byn = amount,
                    recipient = eripRecipientLabel,
                    source_account = sourceAcc.AccountNumber,
                    source_balance_byn = sourceAcc.Balance,
                    sufficient_funds = sufficientFunds,
                    purpose,
                    message = "Черновик оплаты ЕРИП подготовлен. Подтвердите отправку."
                },
                Summary: $"Подготовлен платёж ЕРИП «{serviceCodeOrName}» на {amount:N2} BYN",
                Status: "pending_confirmation",
                Card: b2bCard,
                Nav: null,
                ErrorCode: null,
                Reason: b2bCard.RiskComment,
                Source: "Оплата ЕРИП",
                TraceFacts: facts);
        }

        var fromAcc = ResolveAccountRefByPhrase(clientId, rawSourceArg, "acc_main");
        var prep = _bank.PrepareCustomTransfer(clientId, "erip_payment", fromAcc, eripRecipientLabel, "ЕРИП (АИС «Расчёт»)", amount, purpose, traceId);
        if (!prep.IsSuccess || prep.Data == null)
        {
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Платёж ЕРИП отклонён: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Комплаенс и проверка лимитов");
        }

        var intent = prep.Data;
        var card = BuildConfirmationCard(clientId, intent, $"Оплата ЕРИП: {serviceCodeOrName}", intent.CounterpartyName ?? serviceCodeOrName, "ЕРИП", "2FA / Confirm");
        return BuildDraftOutcome(intent, card, "2FA / Confirm", $"Подготовлен платёж ЕРИП «{serviceCodeOrName}» на {intent.Amount:N2} BYN", "Оплата ЕРИП");
    }

    private static bool IsValidEripPayerIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var v = value.Trim();
        if (v.Contains("REDACTED", StringComparison.OrdinalIgnoreCase)) return false;
        if (Regex.IsMatch(v, @"[xXхХ]{2,}|[\*•_]{2,}|\.{3,}")) return false;
        if (v.Equals("none", StringComparison.OrdinalIgnoreCase)
            || v.Equals("null", StringComparison.OrdinalIgnoreCase)
            || v.Equals("unknown", StringComparison.OrdinalIgnoreCase)
            || v.Equals("n/a", StringComparison.OrdinalIgnoreCase)
            || v.Equals("нет", StringComparison.OrdinalIgnoreCase)
            || v.Contains("не указан", StringComparison.OrdinalIgnoreCase)
            || v.Contains("пример", StringComparison.OrdinalIgnoreCase)
            || v.Contains("формат", StringComparison.OrdinalIgnoreCase)
            || v.Contains("placeholder", StringComparison.OrdinalIgnoreCase)
            || v.Contains("example", StringComparison.OrdinalIgnoreCase)
            || Regex.IsMatch(v, @"(?i)^(?:номер|телефон|phone|your_|user_)"))
        {
            return false;
        }

        // Валидный идентификатор ЕРИП — либо PII-токен ([PHONE_1], [PASSPORT_1] и т.п.), либо строка с цифрами (л/с, договор, студ. билет, УНП)
        return Regex.IsMatch(v, @"^\[[A-Z_]+_\d+\]$") || (v.Length >= 3 && v.Any(char.IsDigit));
    }

    private static bool TryNormalizeBelarusMobilePhone(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (!IsValidEripPayerIdentifier(value)) return false;
        var v = value!.Trim();
        if (Regex.IsMatch(v, @"\p{L}")) return false;
        var compact = Regex.Replace(v, @"[\s\-()]+", string.Empty);
        if (!Regex.IsMatch(compact, @"^\+375(?:25|29|33|44)\d{7}$", RegexOptions.CultureInvariant))
            return false;

        normalized = compact;
        return true;
    }

    private static bool IsValidMobilePhoneIdentifier(string? value)
        => TryNormalizeBelarusMobilePhone(value, out _);

    private static (decimal AmountByn, string CanonicalService, string InvoiceNote) ResolveEripAutoInvoice(
        string svcLower,
        string originalService,
        string payerAccount)
    {
        if (svcLower.Contains("общежит"))
            return (48.00m, originalService, $"Счёт-требование ЕРИП за общежитие по лицевому счёту № {payerAccount}: 48,00 BYN");
        if (svcLower.Contains("обучен") || svcLower.Contains("образов") || svcLower.Contains("универ") || svcLower.Contains("колледж") || svcLower.Contains("институт"))
            return (1_850.00m, originalService, $"Счёт-требование ЕРИП за обучение по лицевому счёту № {payerAccount}: 1 850,00 BYN");
        if (svcLower.Contains("жкх") || svcLower.Contains("коммунал") || svcLower.Contains("квартплат"))
            return (142.80m, originalService, $"Начисление АИС «Расчёт-ЖКУ» по л/с № {payerAccount}: 142,80 BYN");
        if (svcLower.Contains("белтелеком") || svcLower.Contains("byfly") || svcLower.Contains("интернет"))
            return (54.00m, originalService, $"Выставлено по договору № {payerAccount}: 54,00 BYN");
        if (svcLower.Contains("электро") || svcLower.Contains("энерго"))
            return (68.40m, originalService, $"Показания счётчика по л/с № {payerAccount}: 68,40 BYN");
        return (100.00m, originalService, $"Выставлено требование в АИС «Расчёт» (ЕРИП) по л/с № {payerAccount}: 100,00 BYN");
    }

    private ToolOutcome ExecuteOpenOperationScreen(string sessionId, JsonElement args, string fallbackCardToken, string fallbackPhoneToken)
    {
        var screen = GetStringArg(args, "screen") ?? "transfer_card";
        var bankName = GetStringArg(args, "bank_name") ?? string.Empty;
        var serviceName = GetStringArg(args, "service_name") ?? string.Empty;
        var recipient = GetStringArg(args, "recipient");
        if (string.IsNullOrWhiteSpace(recipient))
            recipient = screen == "transfer_phone" ? fallbackPhoneToken : fallbackCardToken;

        var safeRecipient = !string.IsNullOrWhiteSpace(recipient)
            ? _piiVault.DeTokenizeForEditableForm(sessionId, recipient)
            : string.Empty;
        if (string.IsNullOrWhiteSpace(safeRecipient))
        {
            var fb = screen == "transfer_phone" ? fallbackPhoneToken : fallbackCardToken;
            if (!string.IsNullOrWhiteSpace(fb))
                safeRecipient = _piiVault.DeTokenizeForEditableForm(sessionId, fb);
        }
        var amount = GetDecimalArg(args, "amount_rub") > 0 ? GetDecimalArg(args, "amount_rub") : GetDecimalArg(args, "amount");

        var (title, subtitle) = screen switch
        {
            "transfer_phone" => ("Перевод по номеру телефона", "Укажите номер телефона (+375...), банк получателя в РБ и сумму в BYN."),
            "erip_payment" => ("Оплата через ЕРИП", "Укажите код/услугу ЕРИП, лицевой счёт или номер договора и сумму в BYN."),
            _ => ("Перевод на карту другого банка", "Перевод в BYN на карты банков Беларуси (Белкарт, Visa, Mastercard).")
        };

        var nav = new UiNavigationAction(
            Screen: screen,
            Title: title,
            Subtitle: subtitle,
            Prefill: new Dictionary<string, string>
            {
                ["recipient"] = safeRecipient,
                ["bank_name"] = bankName,
                ["service_name"] = serviceName,
                ["amount"] = amount > 0 ? amount.ToString(CultureInfo.InvariantCulture) : string.Empty
            });

        return new ToolOutcome(new { ok = true, action = "open_screen", screen, deep_link = $"bankapp://screen/{screen}" },
            $"Переход на экран «{title}»", "navigate", null, nav, null, null, "UI.Navigation");
    }

    private BankCard? MatchOwnedCardByTokenOrRef(IReadOnlyList<BankCard> clientCards, string sessionId, string tokenOrRef)
    {
        if (string.IsNullOrWhiteSpace(tokenOrRef)) return null;

        var byRef = clientCards.FirstOrDefault(c => string.Equals(c.CardRef, tokenOrRef.Trim(), StringComparison.OrdinalIgnoreCase));
        if (byRef != null) return byRef;

        var rawCard = _piiVault.DeTokenizeForEditableForm(sessionId, tokenOrRef);
        var digits = TeaMate.Core.Privacy.SensitiveDataDetector.ExtractDigits(rawCard);

        // Полный PAN (>= 13 цифр) сверяется СТРОГО по SHA-256 хешу всего номера карты
        if (digits.Length >= 13)
        {
            var inputPanHash = BankCard.ComputePanHash(digits);
            return clientCards.FirstOrDefault(c =>
                !string.IsNullOrEmpty(c.PanSha256) &&
                string.Equals(c.PanSha256, inputPanHash, StringComparison.OrdinalIgnoreCase));
        }

        if (digits.Length == 4)
            return clientCards.FirstOrDefault(c => c.Last4 == digits);

        return null;
    }

    private ConfirmationActionCard BuildConfirmationCard(
        long clientId,
        PaymentIntent intent,
        string title,
        string recipient,
        string? bankName = null,
        string? channel = null) =>
        new(
            IntentId: intent.IntentId,
            ActionType: intent.ActionType,
            Title: title,
            FromAccount: AccountLabel(clientId, intent.FromAccountRef),
            Recipient: recipient,
            AmountRub: intent.Amount,
            CommissionRub: intent.Commission,
            TotalDebitRub: intent.Amount + intent.Commission,
            Purpose: intent.Purpose,
            Risk115Fz: intent.RiskLevel115Fz,
            ExpiresAtUtc: intent.ExpiresAtUtc,
            ConfirmEndpoint: "/api/bank/payments/confirm",
            BankName: bankName,
            Channel: channel,
            RiskComment: intent.RiskComment,
            Currency: intent.Currency);

    private static ToolOutcome BuildDraftOutcome(
        PaymentIntent intent,
        ConfirmationActionCard card,
        string hitlLevel,
        string summary,
        string source)
    {
        return new ToolOutcome(
            new
            {
                ok = true,
                status = "pending_confirmation",
                hitl_level = hitlLevel,
                draft_id = intent.IntentId,
                intent_id = intent.IntentId,
                deep_link = $"bankapp://confirm/{intent.IntentId}?mode={Uri.EscapeDataString(hitlLevel)}",
                action_type = intent.ActionType,
                from_account_id = intent.FromAccountRef,
                recipient = intent.CounterpartyName,
                amount_byn = intent.Amount,
                commission_byn = intent.Commission,
                total_debit_byn = intent.Amount + intent.Commission,
                currency = intent.Currency,
                risk_level = intent.RiskLevel115Fz,
                risk_comment = intent.RiskComment,
                message = $"Черновик операции подготовлен (уровень подтверждения: {hitlLevel}). Подтвердите действие на экране приложения."
            },
            summary,
            "pending_confirmation",
            card,
            null,
            null,
            intent.RiskComment,
            source);
    }

    private string CleanDraftField(string sessionId, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var detok = _piiVault.DeTokenizeForEditableForm(sessionId, raw);
        detok = Regex.Replace(detok, @"\[(?:REDACTED_SECRET|SECRET)\]", string.Empty, RegexOptions.IgnoreCase);
        return Regex.Replace(detok, @"[ \t]{2,}", " ").Trim();
    }
}
