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
        string Source);

    private ToolOutcome ExecuteBankingTool(
        long clientId,
        string sessionId,
        string toolName,
        JsonElement args,
        string traceId,
        string sanitizedUserMessage = "")
    {
        var fallbackCardToken = CardTokenInTextRegex().Match(sanitizedUserMessage).Value;
        var fallbackPhoneToken = PhoneTokenInTextRegex().Match(sanitizedUserMessage).Value;

        switch (toolName)
        {
            case "get_accounts":
            {
                var accounts = _bank.GetAccounts(clientId).Select(a => new
                {
                    account_ref = a.AccountRef,
                    title = a.Title,
                    masked_number = a.MaskedNumber,
                    balance_rub = a.Balance,
                    currency = a.Currency,
                    type = a.AccountType,
                    status = a.Status
                }).ToList();
                return new ToolOutcome(new { accounts }, $"Получено счетов ИП: {accounts.Count}", "ok", null, null, null, null, "MockBankService.Accounts");
            }

            case "get_cards":
            {
                var cards = _bank.GetCards(clientId).Select(c => new
                {
                    card_ref = c.CardRef,
                    account_ref = c.AccountRef,
                    masked_pan = c.MaskedPan,
                    payment_system = c.PaymentSystem,
                    holder_label = c.HolderLabel,
                    monthly_limit_rub = c.MonthlyLimitRub,
                    spent_this_month_rub = c.SpentThisMonthRub,
                    status = c.Status
                }).ToList();
                return new ToolOutcome(new { cards }, $"Получено корпоративных карт: {cards.Count} (только маскированные last4)", "ok", null, null, null, null, "MockBankService.Cards");
            }

            case "get_transactions":
            {
                var accRef = GetStringArg(args, "account_ref");
                var cardRef = GetStringArg(args, "card_ref");
                var category = GetStringArg(args, "category");
                var days = GetIntArg(args, "days", 30);
                var txs = _bank.GetTransactions(clientId, accRef, cardRef, category, days).Select(t => new
                {
                    tx_id = t.TransactionId,
                    account_ref = t.AccountRef,
                    card_ref = t.CardRef,
                    direction = t.Direction,
                    amount_rub = t.Amount,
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
                return new ToolOutcome(new { period_days = days, total_spent_rub = total, categories = byCat },
                    $"Проанализированы расходы за {days} дн. (итого {total:N0} ₽)", "ok", null, null, null, null, "MockBankService.Analytics");
            }

            case "find_counterparty":
            {
                var query = GetStringArg(args, "query") ?? string.Empty;
                var list = _bank.SearchCounterparties(query).Select(cp => new
                {
                    counterparty_ref = cp.CounterpartyRef,
                    name = cp.Name,
                    category = cp.Category,
                    risk_115fz = cp.RiskLevel115Fz,
                    risk_comment = cp.RiskComment
                }).ToList();
                return new ToolOutcome(new { counterparties = list }, $"Найдено контрагентов по запросу «{query}»: {list.Count}", "ok", null, null, null, null, "Compliance.115FZ");
            }

            case "calculate_tax_usn":
            {
                var days = GetIntArg(args, "days", 90);
                var calc = _bank.CalculateTaxUsn(clientId, days);
                return new ToolOutcome(calc, $"Рассчитан налог УСН 6% к уплате: {calc.TotalPayableRub:N0} ₽", "ok", null, null, null, null, "TaxEngine.USN6");
            }

            case "prepare_payment":
                return ExecutePreparePayment(clientId, args, traceId);

            case "prepare_card_transfer":
                return ExecutePrepareCardTransfer(clientId, sessionId, args, traceId, fallbackCardToken);

            case "prepare_phone_transfer":
                return ExecutePreparePhoneTransfer(clientId, sessionId, args, traceId, fallbackPhoneToken);

            case "prepare_erip_payment":
                return ExecutePrepareEripPayment(clientId, args, traceId);

            case "open_operation_screen":
                return ExecuteOpenOperationScreen(sessionId, args, fallbackCardToken, fallbackPhoneToken);

            case "prepare_internal_transfer":
                return ExecutePrepareInternalTransfer(clientId, args, traceId);

            case "prepare_card_freeze":
                return ExecutePrepareCardFreeze(clientId, args, traceId);

            default:
                return new ToolOutcome(new { ok = false, error = $"Неизвестный инструмент: {toolName}" },
                    $"Неизвестный инструмент {toolName}", "error", null, null, "UNKNOWN_TOOL", $"Инструмент {toolName} не зарегистрирован", "Agent");
        }
    }

    private ToolOutcome ExecutePreparePayment(long clientId, JsonElement args, string traceId)
    {
        var fromAcc = GetStringArg(args, "from_account_ref") ?? "acc_main";
        var cpRef = GetStringArg(args, "counterparty_ref") ?? GetStringArg(args, "counterparty") ?? string.Empty;
        var amount = GetDecimalArg(args, "amount_rub");
        var purpose = GetStringArg(args, "purpose") ?? string.Empty;

        var prep = _bank.PreparePayment(clientId, fromAcc, cpRef, amount, purpose, traceId);
        if (!prep.IsSuccess || prep.Data == null)
        {
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Подготовка платежа отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Compliance.RBAC_115FZ");
        }

        var intent = prep.Data;
        var card = BuildConfirmationCard(clientId, intent, $"Подтверждение платежа: {intent.CounterpartyName}", intent.CounterpartyName ?? cpRef);

        return new ToolOutcome(new
        {
            ok = true,
            status = "pending_confirmation",
            intent_id = intent.IntentId,
            from_account_ref = intent.FromAccountRef,
            recipient = intent.CounterpartyName,
            amount_rub = intent.Amount,
            commission_rub = intent.Commission,
            total_debit_rub = intent.Amount + intent.Commission,
            risk_115fz = intent.RiskLevel115Fz,
            risk_comment = intent.RiskComment,
            message = "Черновик платежа создан и ожидает подтверждения владельцем ИП через защищённый эндпоинт подтверждения."
        }, $"Подготовлен платёж {intent.Amount:N0} ₽ -> {intent.CounterpartyName} (ожидает подтверждения)", "pending_confirmation", card, null, null, intent.RiskComment, "HITL2.PaymentIntent");
    }

    private ToolOutcome ExecutePrepareCardTransfer(long clientId, string sessionId, JsonElement args, string traceId, string fallbackCardToken)
    {
        var fromAcc = GetStringArg(args, "from_account_ref") ?? "acc_main";
        var cardToken = GetStringArg(args, "recipient_card_token");
        if (string.IsNullOrWhiteSpace(cardToken)) cardToken = fallbackCardToken;
        var bankName = GetStringArg(args, "bank_name");
        var amount = GetDecimalArg(args, "amount_rub");
        var safeCardDisplay = !string.IsNullOrWhiteSpace(cardToken)
            ? _piiVault.DeTokenizeForEditableForm(sessionId, cardToken)
            : string.Empty;
        if (string.IsNullOrWhiteSpace(safeCardDisplay) && !string.IsNullOrWhiteSpace(fallbackCardToken))
        {
            safeCardDisplay = _piiVault.DeTokenizeForEditableForm(sessionId, fallbackCardToken);
        }

        if (amount <= 0 || string.IsNullOrWhiteSpace(safeCardDisplay))
        {
            var nav = new UiNavigationAction(
                Screen: "transfer_card",
                Title: "Перевод на карту другого банка",
                Subtitle: "Вы можете перевести деньги на карты других банков (Visa, Mastercard, Белкарт и МИР).",
                Prefill: new Dictionary<string, string>
                {
                    ["recipient"] = safeCardDisplay,
                    ["bank_name"] = bankName ?? string.Empty,
                    ["amount"] = amount > 0 ? amount.ToString(CultureInfo.InvariantCulture) : string.Empty,
                    ["from_account_ref"] = fromAcc
                });
            return new ToolOutcome(new { ok = true, action = "open_screen", screen = "transfer_card" },
                "Открыта форма «Перевод на карту другого банка» с предзаполнением", "navigate", null, nav, null, null, "UI.Navigation");
        }

        var prep = _bank.PrepareCustomTransfer(
            clientId, "card_transfer", fromAcc, safeCardDisplay, bankName, amount,
            $"Перевод на {safeCardDisplay}" + (string.IsNullOrWhiteSpace(bankName) ? "" : $" ({bankName})"), traceId);
        if (!prep.IsSuccess || prep.Data == null)
        {
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Перевод на карту отклонён: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Compliance.RBAC_115FZ");
        }

        var intent = prep.Data;
        var card = BuildConfirmationCard(clientId, intent, "Перевод на карту другого банка", safeCardDisplay, bankName, "Карта -> Карта");

        return new ToolOutcome(new { ok = true, status = "pending_confirmation", intent_id = intent.IntentId, amount_rub = intent.Amount, commission_rub = intent.Commission, risk_115fz = intent.RiskLevel115Fz, risk_comment = intent.RiskComment },
            $"Подготовлен перевод {intent.Amount:N0} ₽ на {safeCardDisplay}", "pending_confirmation", card, null, null, intent.RiskComment, "HITL2.CardTransfer");
    }

    private ToolOutcome ExecutePreparePhoneTransfer(long clientId, string sessionId, JsonElement args, string traceId, string fallbackPhoneToken)
    {
        var fromAcc = GetStringArg(args, "from_account_ref") ?? "acc_main";
        var phoneToken = GetStringArg(args, "recipient_phone_token");
        if (string.IsNullOrWhiteSpace(phoneToken)) phoneToken = fallbackPhoneToken;
        var bankName = GetStringArg(args, "bank_name") ?? "Альфа-Банк";
        var amount = GetDecimalArg(args, "amount_rub");
        var safePhone = !string.IsNullOrWhiteSpace(phoneToken)
            ? _piiVault.DeTokenizeForEditableForm(sessionId, phoneToken)
            : string.Empty;
        if (string.IsNullOrWhiteSpace(safePhone) && !string.IsNullOrWhiteSpace(fallbackPhoneToken))
        {
            safePhone = _piiVault.DeTokenizeForEditableForm(sessionId, fallbackPhoneToken);
        }

        if (amount <= 0 || string.IsNullOrWhiteSpace(safePhone))
        {
            var nav = new UiNavigationAction(
                Screen: "transfer_phone",
                Title: "Перевод по номеру телефона",
                Subtitle: "Быстрый перевод по номеру телефона (СБП / межбанк) с защитой 152-ФЗ.",
                Prefill: new Dictionary<string, string>
                {
                    ["recipient"] = safePhone,
                    ["bank_name"] = bankName,
                    ["amount"] = amount > 0 ? amount.ToString(CultureInfo.InvariantCulture) : string.Empty,
                    ["from_account_ref"] = fromAcc
                });
            return new ToolOutcome(new { ok = true, action = "open_screen", screen = "transfer_phone" },
                $"Открыта форма перевода по номеру телефона ({bankName})", "navigate", null, nav, null, null, "UI.Navigation");
        }

        var prep = _bank.PrepareCustomTransfer(
            clientId, "phone_transfer", fromAcc, safePhone, bankName, amount,
            $"Перевод по номеру телефона в {bankName}", traceId);
        if (!prep.IsSuccess || prep.Data == null)
        {
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Перевод по телефону отклонён: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Compliance.RBAC_115FZ");
        }

        var intent = prep.Data;
        var card = BuildConfirmationCard(clientId, intent, $"Перевод по номеру ({bankName})", safePhone, bankName, "СБП / По телефону");

        return new ToolOutcome(new { ok = true, status = "pending_confirmation", intent_id = intent.IntentId, amount_rub = intent.Amount, risk_115fz = intent.RiskLevel115Fz, risk_comment = intent.RiskComment },
            $"Подготовлен перевод {intent.Amount:N0} ₽ по телефону в {bankName}", "pending_confirmation", card, null, null, intent.RiskComment, "HITL2.PhoneTransfer");
    }

    private ToolOutcome ExecutePrepareEripPayment(long clientId, JsonElement args, string traceId)
    {
        var fromAcc = GetStringArg(args, "from_account_ref") ?? "acc_main";
        var serviceName = GetStringArg(args, "service_name") ?? "Оплата ЕРИП";
        var accountOrContract = GetStringArg(args, "contract_number") ?? string.Empty;
        var amount = GetDecimalArg(args, "amount_rub");

        if (amount <= 0)
        {
            var nav = new UiNavigationAction(
                Screen: "erip_payment",
                Title: "Оплата через ЕРИП",
                Subtitle: "Выберите услугу ЕРИП (интернет, связь, налоги, коммунальные услуги) и укажите сумму.",
                Prefill: new Dictionary<string, string>
                {
                    ["service_name"] = serviceName,
                    ["recipient"] = accountOrContract,
                    ["from_account_ref"] = fromAcc
                });
            return new ToolOutcome(new { ok = true, action = "open_screen", screen = "erip_payment" },
                $"Открыто окно оплаты ЕРИП ({serviceName})", "navigate", null, nav, null, null, "UI.Navigation");
        }

        var prep = _bank.PrepareCustomTransfer(
            clientId, "erip_payment", fromAcc, serviceName, "ЕРИП", amount,
            $"Оплата через ЕРИП: {serviceName}" + (string.IsNullOrWhiteSpace(accountOrContract) ? "" : $" (№ {accountOrContract})"), traceId);
        if (!prep.IsSuccess || prep.Data == null)
        {
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Платёж ЕРИП отклонён: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Compliance.RBAC_115FZ");
        }

        var intent = prep.Data;
        var card = BuildConfirmationCard(clientId, intent, $"Оплата ЕРИП: {serviceName}", serviceName, "ЕРИП", "ЕРИП");

        return new ToolOutcome(new { ok = true, status = "pending_confirmation", intent_id = intent.IntentId, amount_rub = intent.Amount, risk_115fz = intent.RiskLevel115Fz },
            $"Подготовлен платёж ЕРИП «{serviceName}» на {intent.Amount:N0} ₽", "pending_confirmation", card, null, null, intent.RiskComment, "HITL2.EripPayment");
    }

    private ToolOutcome ExecuteOpenOperationScreen(string sessionId, JsonElement args, string fallbackCardToken, string fallbackPhoneToken)
    {
        var screen = GetStringArg(args, "screen") ?? "transfer_card";
        var bankName = GetStringArg(args, "bank_name") ?? string.Empty;
        var serviceName = GetStringArg(args, "service_name") ?? string.Empty;
        var recipient = GetStringArg(args, "recipient");
        if (string.IsNullOrWhiteSpace(recipient))
        {
            recipient = screen == "transfer_phone" ? fallbackPhoneToken : fallbackCardToken;
        }
        var safeRecipient = !string.IsNullOrWhiteSpace(recipient)
            ? _piiVault.DeTokenizeForEditableForm(sessionId, recipient)
            : string.Empty;
        if (string.IsNullOrWhiteSpace(safeRecipient))
        {
            var fb = screen == "transfer_phone" ? fallbackPhoneToken : fallbackCardToken;
            if (!string.IsNullOrWhiteSpace(fb))
                safeRecipient = _piiVault.DeTokenizeForEditableForm(sessionId, fb);
        }
        var amount = GetDecimalArg(args, "amount_rub");

        var (title, subtitle) = screen switch
        {
            "transfer_phone" => ("Перевод по номеру телефона", "Укажите номер телефона, банк получателя и сумму перевода."),
            "erip_payment" => ("Оплата через ЕРИП", "Укажите услугу ЕРИП, номер договора/телефона и сумму платежа."),
            _ => ("Перевод на карту другого банка", "Вы можете перевести деньги на карты других банков (Visa, Mastercard, Белкарт и МИР).")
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

        return new ToolOutcome(new { ok = true, action = "open_screen", screen },
            $"Переход на экран «{title}»", "navigate", null, nav, null, null, "UI.Navigation");
    }

    private ToolOutcome ExecutePrepareInternalTransfer(long clientId, JsonElement args, string traceId)
    {
        var fromAcc = GetStringArg(args, "from_account_ref") ?? "acc_main";
        var toAcc = GetStringArg(args, "to_account_ref") ?? "acc_tax";
        var amount = GetDecimalArg(args, "amount_rub");
        var purpose = GetStringArg(args, "purpose") ?? "Пополнение налоговой копилки";

        var prep = _bank.PrepareInternalTransfer(clientId, fromAcc, toAcc, amount, purpose, traceId);
        if (!prep.IsSuccess || prep.Data == null)
        {
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Подготовка перевода отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Compliance.RBAC");
        }

        var intent = prep.Data;
        var card = BuildConfirmationCard(clientId, intent, "Подтверждение перевода между счетами ИП", intent.CounterpartyName ?? toAcc);

        return new ToolOutcome(new
        {
            ok = true,
            status = "pending_confirmation",
            intent_id = intent.IntentId,
            amount_rub = intent.Amount,
            commission_rub = 0m,
            message = "Перевод между своими счетами подготовлен и ожидает подтверждения."
        }, $"Подготовлен перевод {intent.Amount:N0} ₽ ({fromAcc} -> {toAcc})", "pending_confirmation", card, null, null, null, "HITL2.InternalTransfer");
    }

    private ToolOutcome ExecutePrepareCardFreeze(long clientId, JsonElement args, string traceId)
    {
        var cardRef = GetStringArg(args, "card_ref") ?? GetStringArg(args, "last4") ?? string.Empty;
        var reason = GetStringArg(args, "reason") ?? "Утеря/компрометация карты";

        var prep = _bank.PrepareCardFreeze(clientId, cardRef, reason, traceId);
        if (!prep.IsSuccess || prep.Data == null)
        {
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Блокировка карты отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Compliance.RBAC");
        }

        var intent = prep.Data;
        var card = new ConfirmationActionCard(
            IntentId: intent.IntentId,
            ActionType: intent.ActionType,
            Title: $"Подтверждение блокировки: {intent.CounterpartyName}",
            FromAccount: intent.FromAccountRef,
            Recipient: intent.CounterpartyName ?? cardRef,
            AmountRub: 0m,
            CommissionRub: 0m,
            TotalDebitRub: 0m,
            Purpose: intent.Purpose,
            Risk115Fz: "green",
            ExpiresAtUtc: intent.ExpiresAtUtc,
            ConfirmEndpoint: "/api/bank/payments/confirm");

        return new ToolOutcome(new
        {
            ok = true,
            status = "pending_confirmation",
            intent_id = intent.IntentId,
            card = intent.CounterpartyName,
            message = "Запрос на блокировку карты подготовлен и ожидает подтверждения."
        }, $"Подготовлена блокировка {intent.CounterpartyName}", "pending_confirmation", card, null, null, null, "HITL2.CardFreeze");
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
            RiskComment: intent.RiskComment);
}
