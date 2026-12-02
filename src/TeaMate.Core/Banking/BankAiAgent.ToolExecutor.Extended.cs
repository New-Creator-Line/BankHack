using System.Globalization;
using System.Text.Json;

namespace TeaMate.Core.Banking;

public sealed partial class BankAiAgent
{
    // === 0. Служебные Read-Only резолверы и структурированный генератор UI-слайдеров ===
    private ToolOutcome ExecuteAskUserChoice(long clientId, JsonElement args, string sanitizedUserMessage = "")
    {
        var slotIds = new List<string>();
        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("slots", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } s)
                    slotIds.Add(s.Trim().ToLowerInvariant());
            }
        }
        else if (GetStringArg(args, "slot_id") is { Length: > 0 } single)
        {
            slotIds.Add(single.Trim().ToLowerInvariant());
        }

        if (slotIds.Count == 0) slotIds.Add("phone_intent_type");

        // Если запрошен первый шаг выбора типа операции по номеру (phone_intent_type) — отдаём ТОЛЬКО его (Progressive Disclosure)
        if (slotIds.Contains("phone_intent_type"))
        {
            slotIds = ["phone_intent_type"];
        }

        // Если пользователь уже явно указал мобильного оператора (А1 / МТС / life:)) в сообщении — не переспрашиваем mobile_operator
        if (slotIds.Count > 1
            && slotIds.Contains("mobile_operator")
            && !string.IsNullOrWhiteSpace(sanitizedUserMessage)
            && System.Text.RegularExpressions.Regex.IsMatch(
                sanitizedUserMessage,
                @"(?i)(?:\b(?:а1|a1|мтс|mts|life|лайф)\b|life:\)|440211|393931|4417781)"))
        {
            slotIds.RemoveAll(s => s == "mobile_operator");
        }

        var groups = BuildSlotGroups(clientId, slotIds.ToArray());
        return new ToolOutcome(
            new
            {
                ok = true,
                rendered_sliders = groups.Select(g => new { g.SlotId, g.Title, options = g.Options.Select(o => o.Label) })
            },
            $"Отрисованы интерактивные слайдеры выбора: {string.Join(", ", groups.Select(g => g.SlotId))}",
            "ok",
            null, null, null, null,
            "UI.SlotSliders",
            QuickReplies: groups);
    }

    private ToolOutcome ExecuteResolveUserProducts(long clientId, string sessionId, JsonElement args, string sanitizedUserMessage)
    {
        var query = (GetStringArg(args, "query") ?? string.Empty).Trim().ToLowerInvariant();
        var accounts = _bank.GetAccounts(clientId);
        var cards = _bank.GetCards(clientId);

        var matchedAccounts = accounts
            .Where(a => string.IsNullOrEmpty(query)
                        || a.AccountRef.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || a.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || a.Currency.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || (query.Contains("налог") || query.Contains("копилк") || query.Contains("усн")) && a.AccountType == "tax_reserve"
                        || (query.Contains("основн") || query.Contains("расчет") || query.Contains("расчёт") || query.Contains("бизнес")) && a.AccountType == "settlement"
                        || (query.Contains("валют") || query.Contains("доллар") || query.Contains("usd")) && a.Currency == "USD")
            .Select(a => new
            {
                account_id = a.AccountRef,
                title = a.Title,
                masked_iban = a.MaskedNumber,
                currency = a.Currency,
                balance = a.Balance,
                type = a.AccountType
            }).ToList();

        var matchedCards = cards
            .Where(c => string.IsNullOrEmpty(query)
                        || c.CardRef.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || c.PaymentSystem.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || c.HolderLabel.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || c.Last4.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || (query.Contains("основн") || query.Contains("белкарт") || query.Contains("корп")) && c.CardRef == "card_corp_1"
                        || (query.Contains("виртуал") || query.Contains("реклам") || query.Contains("личн") || query.Contains("зарплат") || query.Contains("visa")) && c.CardRef == "card_corp_2")
            .Select(c => new
            {
                card_id = c.CardRef,
                linked_account_id = c.AccountRef,
                masked_pan = c.MaskedPan,
                payment_system = c.PaymentSystem,
                holder_label = c.HolderLabel,
                status = c.Status
            }).ToList();

        if (matchedAccounts.Count == 0) matchedAccounts = accounts.Select(a => new { account_id = a.AccountRef, title = a.Title, masked_iban = a.MaskedNumber, currency = a.Currency, balance = a.Balance, type = a.AccountType }).ToList();
        if (matchedCards.Count == 0) matchedCards = cards.Select(c => new { card_id = c.CardRef, linked_account_id = c.AccountRef, masked_pan = c.MaskedPan, payment_system = c.PaymentSystem, holder_label = c.HolderLabel, status = c.Status }).ToList();

        var tokenChecks = BuildCardOwnershipChecks(cards, sessionId, sanitizedUserMessage);

        return new ToolOutcome(
            new { query, accounts = matchedAccounts, cards = matchedCards, input_card_ownership_checks = tokenChecks },
            $"Резолвер продуктов: счетов={matchedAccounts.Count}, карт={matchedCards.Count}",
            "ok", null, null, null, null, "Resolver.UserProducts");
    }

    private ToolOutcome ExecuteResolveTransaction(long clientId, JsonElement args)
    {
        var query = (GetStringArg(args, "query") ?? string.Empty).Trim().ToLowerInvariant();
        // Всегда ищем минимум за 60 дней, даже если пользователь сказал «вчера», а платёж был раньше
        var days = Math.Max(GetIntArg(args, "days", 60), 60);
        var all = _bank.GetTransactions(clientId, days: days);

        bool wantsRent = query.Contains("аренд") || query.Contains("офис") || query.Contains("ромашк");
        bool wantsHosting = query.Contains("хостинг") || query.Contains("облак") || query.Contains("сервер") || query.Contains("hoster");
        bool wantsAds = query.Contains("реклам") || query.Contains("директ");
        bool wantsTax = query.Contains("налог") || query.Contains("имнс") || query.Contains("усн") || query.Contains("фсзн");
        bool wantsTaxi = query.Contains("такси") || query.Contains("поездк") || query.Contains("трансфер") || (!wantsRent && !wantsHosting && !wantsAds && !wantsTax && query.Contains("вчера"));

        var matches = all.Where(t =>
        {
            if (string.IsNullOrEmpty(query)) return true;
            var blob = $"{t.TransactionId} {t.CounterpartyName} {t.Purpose} {t.Category} {t.Amount}".ToLowerInvariant();
            if (wantsRent && blob.Contains("ромашк")) return true;
            if (wantsHosting && (blob.Contains("hoster") || blob.Contains("облач"))) return true;
            if (wantsAds && blob.Contains("директ")) return true;
            if (wantsTax && blob.Contains("налог")) return true;
            if (wantsTaxi && (blob.Contains("такси") || blob.Contains("транспорт"))) return true;
            if (!wantsRent && !wantsHosting && !wantsAds && !wantsTax && !wantsTaxi && blob.Contains(query)) return true;
            return false;
        }).Select(t => new
        {
            transaction_id = t.TransactionId,
            account_id = t.AccountRef,
            card_id = t.CardRef,
            direction = t.Direction,
            amount_byn = t.Amount,
            currency = t.Currency,
            merchant_name = t.CounterpartyName,
            category = t.Category,
            purpose = t.Purpose,
            occurred_at_utc = t.OccurredAtUtc.ToString("yyyy-MM-dd HH:mm")
        }).ToList();

        return new ToolOutcome(
            new { query, matches_count = matches.Count, transactions = matches },
            $"Резолвер транзакций по «{query}»: найдено {matches.Count}",
            "ok", null, null, null, null, "Resolver.Transaction");
    }

    // === 1.4 Обмен валюты ===
    private ToolOutcome ExecuteExchangeCurrency(long clientId, JsonElement args, string traceId)
    {
        var fromAcc = ResolveAccountRefByPhrase(clientId, GetStringArg(args, "source_account_id"), "acc_main");
        var toAcc = ResolveAccountRefByPhrase(clientId, GetStringArg(args, "target_account_id"), fromAcc == "acc_usd" ? "acc_main" : "acc_usd");
        var accounts = _bank.GetAccounts(clientId);
        var fromCurrency = accounts.FirstOrDefault(a => a.AccountRef == fromAcc)?.Currency ?? "BYN";
        var toCurrency = accounts.FirstOrDefault(a => a.AccountRef == toAcc)?.Currency ?? (fromCurrency == "USD" ? "BYN" : "USD");

        var amount = GetDecimalArg(args, "amount");
        var amountCurrency = (GetStringArg(args, "amount_currency") ?? fromCurrency).ToUpperInvariant();
        const decimal usdRate = 3.28m;

        decimal debitAmount;
        decimal creditAmount;
        if (fromCurrency == "BYN" && toCurrency == "USD")
        {
            if (amountCurrency == "USD")
            {
                creditAmount = amount;
                debitAmount = Math.Round(amount * usdRate, 2);
            }
            else
            {
                debitAmount = amount;
                creditAmount = Math.Round(amount / usdRate, 2);
            }
        }
        else if (fromCurrency == "USD" && toCurrency == "BYN")
        {
            if (amountCurrency == "BYN")
            {
                creditAmount = amount;
                debitAmount = Math.Round(amount / usdRate, 2);
            }
            else
            {
                debitAmount = amount;
                creditAmount = Math.Round(amount * usdRate, 2);
            }
        }
        else
        {
            debitAmount = amount;
            creditAmount = amount;
        }

        var convertedInfo = $"{debitAmount:N2} {fromCurrency} -> {creditAmount:N2} {toCurrency} (курс НБ РБ / банка 1 USD = {usdRate} BYN)";

        var prep = _bank.PrepareActionIntent(
            clientId, "exchange_currency", $"Обмен валюты ({convertedInfo})", fromAcc, debitAmount,
            $"Валютно-обменная операция: {convertedInfo}", traceId, toAccountRef: toAcc,
            actionMetadata: new Dictionary<string, string>
            {
                ["fx_credit_amount"] = creditAmount.ToString(CultureInfo.InvariantCulture),
                ["fx_credit_currency"] = toCurrency
            });
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Обмен валюты отклонён: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "FX.Exchange");

        var card = BuildConfirmationCard(clientId, prep.Data, "Подтверждение обмена валюты", convertedInfo, "Валютный курс 3.28 BYN/USD", "Confirm");
        return BuildDraftOutcome(prep.Data, card, "Confirm", $"Подготовлен обмен валюты: {convertedInfo}", "HITL2.ExchangeCurrency");
    }

    // === 2.2 Управление автоплатежами ЕРИП ===
    private ToolOutcome ExecuteManageAutopayment(long clientId, JsonElement args, string traceId)
    {
        var action = (GetStringArg(args, "action") ?? "create").ToLowerInvariant();
        var templateId = GetStringArg(args, "template_id") ?? "auto_a1";
        var schedule = GetStringArg(args, "schedule_rule") ?? "Ежемесячно, 10-го числа";
        var maxAmount = GetDecimalArg(args, "max_amount");
        var sourceAcc = ResolveAccountRefByPhrase(clientId, GetStringArg(args, "source_account_id"), "acc_main");

        var actionRu = action switch
        {
            "pause" => "Приостановка автоплатежа ЕРИП",
            "delete" => "Удаление автоплатежа ЕРИП",
            _ => "Создание автоплатежа ЕРИП"
        };
        var details = $"{actionRu} «{templateId}» ({schedule}" + (maxAmount > 0 ? $", лимит до {maxAmount:N2} BYN" : "") + ")";

        var prep = _bank.PrepareActionIntent(clientId, "manage_autopayment", details, sourceAcc, 0m, details, traceId,
            actionMetadata: new Dictionary<string, string>
            {
                ["autopayment_action"] = action,
                ["template_id"] = templateId,
                ["schedule_rule"] = schedule,
                ["max_amount"] = maxAmount.ToString(CultureInfo.InvariantCulture)
            });
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Управление автоплатежом отклонено: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "ERIP.Autopayment");

        var card = BuildConfirmationCard(clientId, prep.Data, actionRu, templateId, "ЕРИП Автооплата", "Confirm");
        return BuildDraftOutcome(prep.Data, card, "Confirm", details, "HITL2.ManageAutopayment");
    }

    // === 3. Реквизиты, история и справки (Read-Only) ===
    private ToolOutcome ExecuteGetAccountDetails(long clientId, JsonElement args, B2bActorContext? b2bActor = null)
    {
        var requestedAcc = GetStringArg(args, "account_id") ?? GetStringArg(args, "account_iban");
        var format = GetStringArg(args, "format") ?? "text";

        var b2bClientId = _b2bBank.ResolveB2bClientId(clientId);
        var actor = b2bActor ?? new B2bActorContext(clientId, "Owner", 30700047, 1100000025);
        var clientRes = _b2bBank.GetClient(b2bClientId, actor, "req-client");
        if (clientRes.IsSuccess && clientRes.Data != null)
        {
            var c = clientRes.Data;
            var accRes = _b2bBank.GetClientAccountsWithBalances(b2bClientId, actor, "req-acc");
            var allAccs = accRes.Data ?? [];
            if (allAccs.Count == 0)
            {
                return new ToolOutcome(
                    new { ok = true, client_name = c.Name, unp = c.Unp, accounts = Array.Empty<object>(), message = "У клиента нет открытых расчётных счетов." },
                    "Открытых расчётных счетов нет", "ok", null, null, null, null, "ReadOnly.AccountDetails");
            }

            var selected = allAccs.ToList();
            if (!string.IsNullOrWhiteSpace(requestedAcc))
            {
                var q = requestedAcc.Trim();
                var matched = allAccs.Where(a =>
                    a.AccountNumber.Equals(q, StringComparison.OrdinalIgnoreCase) ||
                    a.AccountNumber.EndsWith(q, StringComparison.OrdinalIgnoreCase) ||
                    a.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
                if (matched.Count > 0)
                    selected = matched;
            }

            var bic = string.IsNullOrWhiteSpace(c.Branch.Bic) ? "BPSBBY2X" : c.Branch.Bic;
            var bankName = string.IsNullOrWhiteSpace(c.Branch.NameBic) ? "ОАО «Сбер Банк», г. Минск" : c.Branch.NameBic;
            var address = c.LawAddress?.Address?.Replace("\n", " ").Trim();

            var cards = selected.Select(a => new AccountRequisitesCard(
                AccountRef: a.AccountNumber,
                Title: a.Title,
                RecipientName: c.Name,
                Unp: c.Unp,
                Iban: a.AccountNumber,
                Currency: a.Currency.AlphaCode,
                BankName: bankName,
                Bic: bic,
                Address: address,
                PdfUrl: $"/api/bank/documents/requisites-{a.AccountNumber}.pdf")).ToList();

            var first = cards[0];
            var result = new
            {
                ok = true,
                account_id = first.AccountRef,
                title = first.Title,
                iban = first.Iban,
                currency = first.Currency,
                bank_name = first.BankName,
                bic = first.Bic,
                unp = first.Unp,
                recipient_title = first.RecipientName,
                address = first.Address,
                accounts_count = cards.Count,
                accounts = cards.Select(x => new { x.Title, x.Iban, x.Currency, x.PdfUrl }),
                format,
                download_url = first.PdfUrl,
                ui_card_rendered = true
            };
            return new ToolOutcome(
                result,
                $"Сформированы реквизиты ({cards.Count} сч.) для отправки",
                "ok", null, null, null, null, "ReadOnly.AccountDetails",
                RequisitesCards: cards);
        }

        var accId = ResolveAccountRefByPhrase(clientId, requestedAcc, "acc_main");
        var profile = _bank.GetClientProfile(clientId);
        var acc = _bank.GetAccounts(clientId).FirstOrDefault(a => a.AccountRef == accId) ?? _bank.GetAccounts(clientId).First();
        var legacyCard = new AccountRequisitesCard(
            AccountRef: acc.AccountRef,
            Title: acc.Title,
            RecipientName: profile?.CompanyName ?? "ИП Смирнов А.С.",
            Unp: profile?.Inn ?? "193456789",
            Iban: acc.AccountNumber20,
            Currency: acc.Currency,
            BankName: "ЗАО «Сбер Банк» / Бизнес-Банк Беларусь, г. Минск",
            Bic: "BPSBBY2X",
            Address: "Республика Беларусь, г. Минск",
            PdfUrl: $"/api/bank/documents/requisites-{acc.AccountRef}.pdf");

        var legacyResult = new
        {
            ok = true,
            account_id = acc.AccountRef,
            title = acc.Title,
            iban = acc.AccountNumber20,
            currency = acc.Currency,
            balance = acc.Balance,
            bank_name = legacyCard.BankName,
            bic = legacyCard.Bic,
            unp = legacyCard.Unp,
            recipient_title = legacyCard.RecipientName,
            format,
            download_url = legacyCard.PdfUrl,
            ui_card_rendered = true
        };
        return new ToolOutcome(
            legacyResult,
            $"Сформированы реквизиты счёта «{acc.Title}» ({format})",
            "ok", null, null, null, null, "ReadOnly.AccountDetails",
            RequisitesCards: [legacyCard]);
    }

    private ToolOutcome ExecuteOrderCertificate(long clientId, string sessionId, JsonElement args, B2bActorContext? b2bActor = null)
    {
        var certType = (GetStringArg(args, "certificate_type") ?? "balance").Trim().ToLowerInvariant();
        var rawAccId = GetStringArg(args, "account_id");
        if (!string.IsNullOrWhiteSpace(rawAccId))
            rawAccId = _piiVault.DeTokenizeForEditableForm(sessionId, rawAccId);
        var mergeAccounts = GetBoolArg(args, "merge_accounts", false);
        var requestedAccIds = new List<string>();
        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("account_ids", out var accIdsEl) && accIdsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in accIdsEl.EnumerateArray())
            {
                var v = item.GetString();
                if (!string.IsNullOrWhiteSpace(v))
                    requestedAccIds.Add(_piiVault.DeTokenizeForEditableForm(sessionId, v.Trim()));
            }
        }

        var rawDateFrom = GetStringArg(args, "date_from");
        var rawDateTo = GetStringArg(args, "date_to");
        var dateFrom = rawDateFrom ?? DateTime.UtcNow.AddDays(-30).ToString("yyyy-MM-dd");
        var dateTo = rawDateTo ?? DateTime.UtcNow.ToString("yyyy-MM-dd");
        var lang = GetStringArg(args, "language") ?? "ru";
        var delivery = GetStringArg(args, "delivery") ?? "pdf";

        var certId = $"CERT-BY-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(100, 999)}";

        var b2bClientId = _b2bBank.ResolveB2bClientId(clientId);
        var actor = b2bActor ?? new B2bActorContext(clientId, "Owner", 30700047, 1100000025);
        var clientRes = _b2bBank.GetClient(b2bClientId, actor, "cert-client");
        if (clientRes.IsSuccess && clientRes.Data != null)
        {
            var accRes = _b2bBank.GetClientAccountsWithBalances(b2bClientId, actor, "cert-acc");
            if (!accRes.IsSuccess || accRes.Data == null)
            {
                return new ToolOutcome(
                    new { ok = false, error_code = "B2B_API_ERROR", error = "Сервис справок временно недоступен." },
                    "Ошибка при заказе справки", "error", null, null, "B2B_API_ERROR", null, "Заказ справок и выписок");
            }
            if (accRes.Data.Count == 0)
            {
                return new ToolOutcome(
                    new { ok = false, error_code = "NO_ACCOUNTS", error = "У организации нет открытых расчётных счетов для формирования справки." },
                    "Нет открытых счетов для справки", "error", null, null, "NO_ACCOUNTS", null, "Заказ справок и выписок",
                    TraceDataGaps: ["У организации отсутствуют открытые расчётные счета в банке."]);
            }

            var wantsAll = mergeAccounts
                || (!string.IsNullOrWhiteSpace(rawAccId) && (
                    rawAccId.Equals("all", StringComparison.OrdinalIgnoreCase)
                    || rawAccId.Equals("all_accounts", StringComparison.OrdinalIgnoreCase)
                    || rawAccId.Contains("все", StringComparison.OrdinalIgnoreCase)
                    || rawAccId.Contains("объедин", StringComparison.OrdinalIgnoreCase)));

            if (certType == "statement")
            {
                var missingSlots = new List<string>();
                if (accRes.Data.Count > 1 && !wantsAll && string.IsNullOrWhiteSpace(rawAccId) && requestedAccIds.Count == 0)
                    missingSlots.Add("statement_account");
                if (string.IsNullOrWhiteSpace(rawDateFrom) && string.IsNullOrWhiteSpace(rawDateTo))
                    missingSlots.Add("period");

                if (missingSlots.Count > 0)
                {
                    var slotGroups = BuildSlotGroups(clientId, missingSlots.ToArray());
                    return new ToolOutcome(
                        new
                        {
                            ok = false,
                            status = "clarification_required",
                            error_code = "STATEMENT_PARAMS_REQUIRED",
                            missing_slots = missingSlots,
                            message = "Интерактивные чипы выбора счёта и периода выписки отрисованы в чате. Кратко попросите пользователя выбрать нужные параметры ниже."
                        },
                        $"Запрошено уточнение параметров выписки ({string.Join(", ", missingSlots)})",
                        "clarification_required",
                        null, null,
                        "STATEMENT_PARAMS_REQUIRED",
                        "Для формирования выписки нужно выбрать период и счёт",
                        "Заказ справок и выписок",
                        QuickReplies: slotGroups,
                        ClarificationReason: "Для формирования выписки нужно выбрать период и счёт");
                }
            }

            List<B2bAccountBalance> selectedAccs;
            if (requestedAccIds.Count > 0)
            {
                selectedAccs = accRes.Data.Where(a => requestedAccIds.Any(q =>
                    a.AccountNumber.Equals(q, StringComparison.OrdinalIgnoreCase)
                    || a.AccountNumber.EndsWith(q, StringComparison.OrdinalIgnoreCase)
                    || a.Title.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
                if (selectedAccs.Count == 0)
                    selectedAccs = wantsAll ? accRes.Data.ToList() : [accRes.Data[0]];
            }
            else if (wantsAll)
            {
                selectedAccs = accRes.Data.ToList();
            }
            else if (!string.IsNullOrWhiteSpace(rawAccId))
            {
                var matched = accRes.Data.FirstOrDefault(a =>
                    string.Equals(a.AccountNumber, rawAccId, StringComparison.OrdinalIgnoreCase)
                    || a.AccountNumber.EndsWith(rawAccId, StringComparison.OrdinalIgnoreCase)
                    || a.Title.Contains(rawAccId, StringComparison.OrdinalIgnoreCase));
                selectedAccs = [matched ?? accRes.Data[0]];
            }
            else
            {
                selectedAccs = [accRes.Data[0]];
            }

            var isConsolidated = selectedAccs.Count > 1;
            var typeTitle = certType switch
            {
                "no_debt" => "Справка об отсутствии задолженности перед банком",
                "statement" => isConsolidated
                    ? $"Объединённая выписка ({selectedAccs.Count} сч.) за {dateFrom} — {dateTo}"
                    : $"Выписка по счёту за {dateFrom} — {dateTo}",
                _ => "Справка о наличии счёта и остатке денежных средств"
            };

            var selectedSet = selectedAccs.Select(a => a.AccountNumber).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var totalBalance = selectedAccs.Sum(a => a.BalanceAmount);
            var primaryCurrency = selectedAccs[0].Currency.AlphaCode;

            decimal totalDebit = 0m;
            decimal totalCredit = 0m;
            int opsCount = 0;

            var docs = _b2bBank.GetDocuments(b2bClientId, actor, "cert-docs", dateFrom: dateFrom, dateTo: dateTo, limit: 100).Data ?? [];
            foreach (var d in docs.Where(d => d.Status.Id is 17041 or 17020))
            {
                var accNo = d.GetAttr("COMMON_COLUMNS_CUSTOMER_ACCOUNT") ?? string.Empty;
                if (selectedSet.Contains(accNo))
                {
                    totalDebit += d.GetAmount();
                    opsCount++;
                }
            }

            var incoming = _b2bBank.GetIncomingPayments(b2bClientId, actor, "cert-in", dateFrom: dateFrom, dateTo: dateTo, limit: 100).Data ?? [];
            foreach (var p in incoming)
            {
                if (selectedSet.Contains(p.AccountNumber))
                {
                    totalCredit += p.Amount;
                    opsCount++;
                }
            }

            var tier = _b2bBank.GetClientSubscriptionTier(b2bClientId);
            var hasSub = tier is "subscription_plus" or "subscription_prime";
            decimal fee = certType == "statement"
                ? 0m
                : (hasSub ? 0m : (certType == "no_debt" ? 15.00m : 10.00m));
            var subTitle = tier switch
            {
                "subscription_prime" => "СберБизнес Прайм",
                "subscription_plus" => "СберБизнес Плюс",
                _ => "Без подписки"
            };
            var subNote = certType == "statement"
                ? "Выписка формируется бесплатно"
                : (hasSub
                    ? $"Бесплатно по активной подписке «{subTitle}» (вместо {(certType == "no_debt" ? "15.00" : "10.00")} BYN)"
                    : "Стоимость по базовому тарифу (с подпиской «СберБизнес Плюс» или «Прайм» — 0.00 BYN)");

            var accParam = Uri.EscapeDataString(string.Join(",", selectedAccs.Select(a => a.AccountNumber)));
            var pdfUrl = $"/api/bank/certificates/{certId}.pdf?type={Uri.EscapeDataString(certType)}&dateFrom={Uri.EscapeDataString(dateFrom)}&dateTo={Uri.EscapeDataString(dateTo)}&accounts={accParam}";
            var fileName = certType == "statement"
                ? (isConsolidated ? $"statement-consolidated-{dateFrom}_{dateTo}.pdf" : $"statement-{selectedAccs[0].AccountNumber[^4..]}-{dateFrom}_{dateTo}.pdf")
                : $"{certId}.pdf";

            var statementCard = new StatementCard(
                StatementId: certId,
                DocumentType: certType,
                Title: typeTitle,
                Organization: clientRes.Data.Name,
                Unp: clientRes.Data.Unp,
                IsConsolidated: isConsolidated,
                Accounts: selectedAccs.Select(a => a.AccountNumber).ToList(),
                AccountLabels: selectedAccs.Select(a => a.Title).ToList(),
                DateFrom: dateFrom,
                DateTo: dateTo,
                Currency: primaryCurrency,
                TotalBalance: totalBalance,
                TotalCredit: totalCredit,
                TotalDebit: totalDebit,
                OperationsCount: opsCount,
                FeeByn: fee,
                PdfUrl: pdfUrl,
                FileName: fileName);

            var b2bResult = new
            {
                ok = true,
                certificate_id = certId,
                certificate_type = certType,
                title = typeTitle,
                is_consolidated = isConsolidated,
                organization = clientRes.Data.Name,
                unp = clientRes.Data.Unp,
                account_title = isConsolidated ? $"Объединённая ({selectedAccs.Count} сч.)" : selectedAccs[0].Title,
                account_number = selectedAccs[0].AccountNumber,
                accounts = selectedAccs.Select(a => new { a.Title, a.AccountNumber, a.Balance }),
                currency = primaryCurrency,
                current_balance_byn = totalBalance.ToString("0.00", CultureInfo.InvariantCulture),
                total_credit_byn = totalCredit.ToString("0.00", CultureInfo.InvariantCulture),
                total_debit_byn = totalDebit.ToString("0.00", CultureInfo.InvariantCulture),
                operations_count = opsCount,
                period = new { date_from = dateFrom, date_to = dateTo },
                language = lang,
                delivery,
                with_digital_stamp = true,
                fee_byn = fee,
                subscription_tier = subTitle,
                subscription_note = subNote,
                pdf_ready = true,
                pdf_file_name = fileName,
                ui_statement_card_rendered = true
            };
            var facts = new List<string>
            {
                isConsolidated
                    ? $"Объединены {selectedAccs.Count} счёта (суммарный остаток {totalBalance:N2} {primaryCurrency}), операций за период: {opsCount} (поступления +{totalCredit:N2}, списания -{totalDebit:N2})."
                    : $"Проверены счёт {selectedAccs[0].AccountNumber} (остаток {selectedAccs[0].Balance} {primaryCurrency}) и тарифный уровень «{subTitle}».",
                $"Сформирован документ {certId} ({typeTitle}) в формате PDF с ЭЦП банка. Стоимость: {fee:N2} BYN."
            };
            return new ToolOutcome(b2bResult, $"Сформирован документ «{typeTitle}» ({certId})", "ok", null, null, null, null,
                "Заказ справок и выписок", TraceFacts: facts, StatementCards: [statementCard]);
        }

        var accId = ResolveAccountRefByPhrase(clientId, rawAccId, "acc_main");
        var acc = _bank.GetAccounts(clientId).FirstOrDefault(a => a.AccountRef == accId) ?? _bank.GetAccounts(clientId).First();
        var legacyTitle = certType switch
        {
            "no_debt" => "Справка об отсутствии задолженности перед банком",
            "statement" => $"Выписка по счёту за период {dateFrom} — {dateTo}",
            _ => "Справка о наличии счёта и остатке денежных средств"
        };

        var result = new
        {
            ok = true,
            certificate_id = certId,
            certificate_type = certType,
            title = legacyTitle,
            account_title = acc.Title,
            currency = acc.Currency,
            current_balance = acc.Balance,
            period = new { date_from = dateFrom, date_to = dateTo },
            language = lang,
            delivery,
            with_digital_stamp = true,
            download_url = $"/api/bank/certificates/{certId}.pdf"
        };
        return new ToolOutcome(result, $"Выпущена справка «{legacyTitle}» ({certId})", "ok", null, null, null, null, "ReadOnly.Certificates");
    }

    private ToolOutcome ExecuteApplyBusinessProduct(
        long clientId,
        string sessionId,
        JsonElement args,
        string traceId,
        B2bActorContext? b2bActor = null)
    {
        var b2bClientId = _b2bBank.ResolveB2bClientId(clientId);
        var actor = b2bActor ?? new B2bActorContext(clientId, "Owner", 30700047, 1100000025);
        var action = (GetStringArg(args, "action") ?? "catalog").Trim().ToLowerInvariant();
        var productType = (GetStringArg(args, "product_type") ?? string.Empty).Trim().ToLowerInvariant();
        var details = CleanDraftField(sessionId, GetStringArg(args, "details"));
        var sourceIbanArg = CleanDraftField(sessionId, GetStringArg(args, "source_account_iban"));

        var currentTier = _b2bBank.GetClientSubscriptionTier(b2bClientId);
        var currentTierName = currentTier switch
        {
            "subscription_prime" => "СберБизнес Прайм",
            "subscription_plus" => "СберБизнес Плюс",
            _ => "Базовый (без платной подписки)"
        };

        if (action == "catalog" || string.IsNullOrWhiteSpace(productType))
        {
            var cardPrice = currentTier switch { "subscription_prime" => 1.00m, "subscription_plus" => 12.50m, _ => 25.00m };
            var acquiringPrice = currentTier == "subscription_prime" ? 29.00m : 49.00m;
            var catalog = new
            {
                ok = true,
                current_subscription = currentTierName,
                subscriptions = new[]
                {
                    new { product_type = "subscription_plus", name = "Подписка «СберБизнес Плюс» (1 мес.)", price_byn = 39.00m, benefits = "Скидка 50% на выпуск корпоративных карт, бесплатные справки с ЭЦП (0 BYN), 30 бесплатных платежей" },
                    new { product_type = "subscription_prime", name = "Подписка «СберБизнес Прайм» (1 мес.)", price_byn = 79.00m, benefits = "Выпуск бизнес-карты за 1 BYN, все справки 0 BYN, скидка на эквайринг и овердрафт, ВЭД-поддержка" }
                },
                products = new[]
                {
                    new { product_type = "business_card", name = "Выпуск корпоративной карты (Белкарт Бизнес / Visa Business)", price_byn = cardPrice },
                    new { product_type = "acquiring", name = "Подключение торгового/интернет-эквайринга", price_byn = acquiringPrice },
                    new { product_type = "overdraft", name = "Подключение бизнес-овердрафта", price_byn = currentTier == "subscription_prime" ? 19.00m : 35.00m },
                    new { product_type = "salary_project", name = "Подключение зарплатного проекта", price_byn = currentTier is "subscription_plus" or "subscription_prime" ? 15.00m : 29.00m }
                }
            };

            var sliders = new List<QuickReplyGroup>
            {
                new(
                    SlotId: "business_product",
                    Title: "Продукты и подписки",
                    Options:
                    [
                        new("СберБизнес Плюс", "Оформи заявление на подключение подписки СберБизнес Плюс", "39 BYN/мес · карты -50%"),
                        new("СберБизнес Прайм", "Оформи заявление на подключение подписки СберБизнес Прайм", "79 BYN/мес · карты 1 BYN"),
                        new("Корпоративная карта", "Оформи заявление на выпуск корпоративной карты Белкарт Бизнес", $"{cardPrice:N2} BYN"),
                        new("Эквайринг", "Оформи заявление на подключение эквайринга", $"{acquiringPrice:N2} BYN")
                    ])
            };

            return new ToolOutcome(
                catalog,
                $"Показан каталог продуктов и подписок (тариф: {currentTierName})",
                "ok", null, null, null, null, "Заявление на банковский продукт",
                QuickReplies: sliders,
                TraceFacts: [$"Проверены доступные подписки и продукты для тарифа «{currentTierName}»."]);
        }

        var clientRes = _b2bBank.GetClient(b2bClientId, actor, traceId);
        if (!clientRes.IsSuccess || clientRes.Data == null)
        {
            return BuildB2bErrorOutcome($"/api/v1/clients/{b2bClientId}", "GET", clientRes.HttpStatus,
                clientRes.ErrorCode ?? "CLIENT_NOT_FOUND", clientRes.ErrorMessage ?? "Клиент не найден.",
                "Повторите запрос чуть позже.");
        }

        var accRes = _b2bBank.GetClientAccountsWithBalances(b2bClientId, actor, traceId);
        if (!accRes.IsSuccess || accRes.Data == null)
        {
            return BuildB2bErrorOutcome($"/api/v1/clients/{b2bClientId}", "GET", accRes.HttpStatus,
                accRes.ErrorCode ?? "API_ERROR", accRes.ErrorMessage ?? "Ошибка получения счетов.",
                "Сервис счетов временно недоступен.");
        }
        if (accRes.Data.Count == 0)
        {
            return new ToolOutcome(
                new { ok = false, error_code = "NO_ACCOUNTS", error = "У организации нет открытых расчётных счетов для оформления заявления и оплаты сервиса." },
                "Нет открытых расчётных счетов", "error", null, null, "NO_ACCOUNTS",
                "У организации отсутствуют открытые расчётные счета.", "Проверка счетов",
                TraceDataGaps: ["В АБС отсутствуют открытые расчётные счета клиента."]);
        }

        var sourceAcc = (!string.IsNullOrWhiteSpace(sourceIbanArg)
            ? accRes.Data.FirstOrDefault(a =>
                string.Equals(a.AccountNumber, sourceIbanArg, StringComparison.OrdinalIgnoreCase)
                || a.Title.Contains(sourceIbanArg, StringComparison.OrdinalIgnoreCase))
            : null) ?? accRes.Data[0];

        var (productTitle, baseFee, fee, discountNote) = productType switch
        {
            "subscription_plus" => ("Подключение подписки «СберБизнес Плюс» (1 мес.)", 39.00m, 39.00m, "Включает бесплатные справки и скидку 50% на карты"),
            "subscription_prime" => ("Подключение подписки «СберБизнес Прайм» (1 мес.)", 79.00m, 79.00m, "Включает бесплатные справки и карты за 1 BYN"),
            "business_card" => currentTier switch
            {
                "subscription_prime" => ("Заявление на выпуск корпоративной карты", 25.00m, 1.00m, "Спеццена по подписке «СберБизнес Прайм»"),
                "subscription_plus" => ("Заявление на выпуск корпоративной карты", 25.00m, 12.50m, "Скидка 50% по подписке «СберБизнес Плюс»"),
                _ => ("Заявление на выпуск корпоративной карты", 25.00m, 25.00m, "Стандартный тариф")
            },
            "acquiring" => currentTier == "subscription_prime"
                ? ("Заявление на подключение эквайринга", 49.00m, 29.00m, "Льготный тариф по подписке «СберБизнес Прайм»")
                : ("Заявление на подключение эквайринга", 49.00m, 49.00m, "Стандартный тариф"),
            "overdraft" => currentTier == "subscription_prime"
                ? ("Заявление на подключение бизнес-овердрафта", 35.00m, 19.00m, "Льготный тариф по подписке «СберБизнес Прайм»")
                : ("Заявление на подключение бизнес-овердрафта", 35.00m, 35.00m, "Стандартный тариф"),
            "salary_project" => currentTier is "subscription_plus" or "subscription_prime"
                ? ("Заявление на подключение зарплатного проекта", 29.00m, 15.00m, $"Скидка по подписке «{currentTierName}»")
                : ("Заявление на подключение зарплатного проекта", 29.00m, 29.00m, "Стандартный тариф"),
            "tariff_switch" => details.Contains("ВЭД", StringComparison.OrdinalIgnoreCase) || details.Contains("Премиум", StringComparison.OrdinalIgnoreCase)
                ? ("Заявление на смену тарифа РКО (ВЭД Премиум)", 95.00m, 95.00m, "Ежемесячный платёж по тарифу")
                : (details.Contains("Старт", StringComparison.OrdinalIgnoreCase)
                    ? ("Заявление на смену тарифа РКО (Старт)", 19.00m, 19.00m, "Ежемесячный платёж по тарифу")
                    : ("Заявление на смену тарифа РКО (Оптимум)", 45.00m, 45.00m, "Ежемесячный платёж по тарифу")),
            _ => ("Заявление на банковский сервис", 25.00m, 25.00m, "Стандартный тариф")
        };

        var detailsPart = string.IsNullOrWhiteSpace(details) ? string.Empty : $" ({details})";
        var purpose = $"Заявление на продукт/сервис: {productTitle}{detailsPart} [{discountNote}]";

        var createRes = _b2bBank.CreateDocument(
            b2bClientId,
            new CreateB2bDocumentRequest("PAYDOCBY", "MOBILE_CLIENT", actor.UserId),
            actor,
            traceId,
            Guid.NewGuid().ToString("N"));
        if (!createRes.IsSuccess)
        {
            return BuildB2bErrorOutcome($"/api/v1/clients/{b2bClientId}/documents", "POST", createRes.HttpStatus,
                createRes.ErrorCode ?? "CREATE_FAILED", createRes.ErrorMessage ?? "Не удалось создать заявление.",
                "Повторите попытку чуть позже.");
        }

        var docId = createRes.Data;
        var attrs = new List<B2bDocumentAttribute>
        {
            new() { EnumName = "COMMON_COLUMNS_CUSTOMER_UNP", Value = clientRes.Data.Unp },
            new() { EnumName = "COMMON_COLUMNS_CUSTOMER_ACCOUNT", Value = sourceAcc.AccountNumber },
            new() { EnumName = "COMMON_COLUMNS_AMOUNT", Value = fee.ToString("0.00", CultureInfo.InvariantCulture) },
            new() { EnumName = "PAYMENT_PURPOSE", Value = purpose },
            new() { EnumName = "COMMON_COLUMNS_CONTRAGENT", Value = "ОАО 'СБЕР БАНК' Г.МИНСК (Бизнес-сервисы)" },
            new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER", Value = "100219673" },
            new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_ACCOUNT", Value = "BY04BPSB36009000000030000000" },
            new() { EnumName = "CONTRAGENT_BANK_NAME", Value = "ОАО 'СБЕР БАНК' Г.МИНСК" },
            new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_BIC", Value = "BPSBBY2X" },
            new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_COUNTRY_CODE", Value = "112" }
        };

        var patchRes = _b2bBank.PatchDocument(b2bClientId, docId, new PatchB2bDocumentRequest(Attributes: attrs), actor, traceId);
        if (!patchRes.IsSuccess || patchRes.Data == null)
        {
            return BuildB2bErrorOutcome($"/api/v1/clients/{b2bClientId}/documents/{docId}", "PATCH", patchRes.HttpStatus,
                patchRes.ErrorCode ?? "PATCH_FAILED", patchRes.ErrorMessage ?? "Ошибка оформления заявления.",
                "Проверьте права роли и остаток на счёте.");
        }

        var doc = patchRes.Data;
        var sufficientFunds = sourceAcc.BalanceAmount >= fee;
        var card = new ConfirmationActionCard(
            IntentId: Guid.NewGuid(),
            ActionType: "b2b_product_application",
            Title: productTitle,
            FromAccount: $"{sourceAcc.Title} ({sourceAcc.AccountNumber})",
            Recipient: "ОАО «Сбер Банк» (Бизнес-сервисы)",
            AmountRub: fee,
            CommissionRub: 0m,
            TotalDebitRub: fee,
            Purpose: purpose,
            Risk115Fz: sufficientFunds ? "green" : "yellow",
            ExpiresAtUtc: DateTime.UtcNow.AddMinutes(15),
            ConfirmEndpoint: $"/api/v1/clients/{b2bClientId}/documents/{doc.Id}/sign",
            BankName: "СберБизнес",
            Channel: "OTP_SMS / ЭЦП",
            RiskComment: sufficientFunds ? null : $"Недостаточно средств на счёте ({sourceAcc.Balance} BYN < {fee:N2} BYN)",
            Currency: "BYN",
            DocumentId: doc.Id);

        var facts = new List<string>
        {
            $"Проверена текущая бизнес-подписка «{currentTierName}» и остаток по счёту {sourceAcc.AccountNumber} ({sourceAcc.Balance} BYN).",
            $"Подготовлено заявление № {doc.Id} («{productTitle}») со стоимостью {fee:N2} BYN (базовая цена {baseFee:N2} BYN; {discountNote})."
        };

        return new ToolOutcome(
            Result: new
            {
                ok = true,
                status = "pending_confirmation",
                hitl_level = "OTP_SMS / ЭЦП",
                draft_id = card.IntentId,
                document_id = doc.Id,
                product_type = productType,
                product_title = productTitle,
                current_subscription = currentTierName,
                base_fee_byn = baseFee,
                applied_fee_byn = fee,
                discount_note = discountNote,
                source_account = sourceAcc.AccountNumber,
                sufficient_funds = sufficientFunds,
                purpose,
                message = "Черновик заявления подготовлен. Подтвердите отправку."
            },
            Summary: $"Подготовлено заявление № {doc.Id}: {productTitle} ({fee:N2} BYN)",
            Status: "pending_confirmation",
            Card: card,
            Nav: null,
            ErrorCode: null,
            Reason: card.RiskComment,
            Source: "Заявление на банковский продукт",
            TraceFacts: facts);
    }

    private ToolOutcome ExecuteGetTransactionReceipt(long clientId, JsonElement args)
    {
        var txId = GetStringArg(args, "transaction_id");
        if (string.IsNullOrWhiteSpace(txId))
        {
            const string msg = "Не указан transaction_id. Сначала найдите транзакцию через resolve_transaction или уточните у пользователя, по какой операции нужна квитанция.";
            return new ToolOutcome(new { ok = false, error_code = "TRANSACTION_ID_REQUIRED", error = msg },
                "Требуется уточнить операцию для квитанции", "clarification_required", null, null, "TRANSACTION_ID_REQUIRED", msg, "ReadOnly.Receipt");
        }
        var withStamp = GetBoolArg(args, "with_bank_stamp", true);
        var tx = _bank.GetTransactions(clientId, days: 90)
            .FirstOrDefault(t => t.TransactionId.Equals(txId, StringComparison.OrdinalIgnoreCase));

        if (tx == null)
            return new ToolOutcome(new { ok = false, error = $"Транзакция {txId} не найдена." },
                $"Транзакция {txId} не найдена", "error", null, null, "TX_NOT_FOUND", "Операция не найдена", "ReadOnly.Receipt");

        var result = new
        {
            ok = true,
            receipt_id = $"RCP-{tx.TransactionId}",
            transaction_id = tx.TransactionId,
            amount_byn = tx.Amount,
            currency = tx.Currency,
            direction = tx.Direction,
            counterparty = tx.CounterpartyName,
            purpose = tx.Purpose,
            category = tx.Category,
            occurred_at_utc = tx.OccurredAtUtc.ToString("yyyy-MM-dd HH:mm"),
            with_bank_stamp = withStamp,
            stamp_status = withStamp ? "Подписано ЭЦП банка (ГосСУОК РБ)" : "Без штампа",
            pdf_url = $"/api/bank/receipts/{tx.TransactionId}.pdf"
        };
        return new ToolOutcome(result, $"Сформирована квитанция по операции {tx.TransactionId} ({tx.Amount:N2} {tx.Currency})", "ok", null, null, null, null, "ReadOnly.Receipt");
    }

    private ToolOutcome ExecuteSearchTransactions(long clientId, JsonElement args)
    {
        var dateFromStr = GetStringArg(args, "date_from");
        var dateToStr = GetStringArg(args, "date_to");
        var merchant = GetStringArg(args, "merchant_name");
        var category = GetStringArg(args, "category");
        var minAmt = GetDecimalArg(args, "min_amount");
        var maxAmt = GetDecimalArg(args, "max_amount");
        var accId = GetStringArg(args, "account_id");

        DateTime.TryParse(dateFromStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var fromDt);
        if (fromDt == default) fromDt = DateTime.UtcNow.AddDays(-45);
        DateTime.TryParse(dateToStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var toDt);
        if (toDt == default) toDt = DateTime.UtcNow.AddDays(1);
        else toDt = toDt.Date.AddDays(1).AddSeconds(-1);

        var list = _bank.GetTransactions(clientId, accId, null, category, 365)
            .Where(t => t.OccurredAtUtc >= fromDt && t.OccurredAtUtc <= toDt)
            .Where(t => string.IsNullOrWhiteSpace(merchant) || t.CounterpartyName.Contains(merchant, StringComparison.OrdinalIgnoreCase) || t.Purpose.Contains(merchant, StringComparison.OrdinalIgnoreCase))
            .Where(t => minAmt <= 0 || t.Amount >= minAmt)
            .Where(t => maxAmt <= 0 || t.Amount <= maxAmt)
            .Select(t => new
            {
                transaction_id = t.TransactionId,
                account_id = t.AccountRef,
                card_id = t.CardRef,
                direction = t.Direction,
                amount_byn = t.Amount,
                currency = t.Currency,
                merchant_name = t.CounterpartyName,
                category = t.Category,
                purpose = t.Purpose,
                date_utc = t.OccurredAtUtc.ToString("yyyy-MM-dd HH:mm")
            }).ToList();

        return new ToolOutcome(
            new { count = list.Count, total_byn = list.Sum(x => x.amount_byn), transactions = list },
            $"Найдено операций по фильтру: {list.Count}",
            "ok", null, null, null, null, "ReadOnly.SearchTransactions");
    }

    // === 4. Безопасность, лимиты и подписки ===
    private ToolOutcome ExecuteManageCardTokens(long clientId, JsonElement args, string traceId)
    {
        var cardRef = ResolveCardRefByPhrase(clientId, GetStringArg(args, "card_id"));
        var action = (GetStringArg(args, "action") ?? "list").ToLowerInvariant();
        var tokenId = GetStringArg(args, "merchant_token_id");
        var tokens = _bank.GetCardMerchantTokens(clientId, cardRef);

        if (action == "list")
        {
            return new ToolOutcome(
                new { card_id = cardRef, subscriptions_count = tokens.Count, merchant_tokens = tokens },
                $"Загружены привязанные сервисы/подписки карты ({tokens.Count})",
                "ok", null, null, null, null, "ReadOnly.CardTokens");
        }

        if (string.IsNullOrWhiteSpace(tokenId))
        {
            var available = tokens.Select(t => $"{t.MerchantName} ({t.MerchantTokenId})").ToArray();
            var msg = $"Для блокировки/разблокировки подписки необходимо указать конкретный сервис (merchant_token_id). Доступные подписки: {string.Join(", ", available)}. Уточните у пользователя, какую подписку нужно изменить.";
            var subGroup = new QuickReplyGroup(
                SlotId: "merchant_token",
                Title: "Подписки по карте",
                Options: tokens.Select(t => new QuickReplyOption(t.MerchantName, $"Подписка: {t.MerchantName}", $"{t.LastAmountByn:N2} BYN")).ToList());
            return new ToolOutcome(new { ok = false, error_code = "MERCHANT_TOKEN_REQUIRED", available_subscriptions = tokens, error = msg },
                "Требуется уточнить подписку мерчанта", "clarification_required", null, null, "MERCHANT_TOKEN_REQUIRED", msg, "Security.CardTokens",
                QuickReplies: [subGroup]);
        }

        var targetSub = tokens.FirstOrDefault(t => t.MerchantTokenId.Equals(tokenId, StringComparison.OrdinalIgnoreCase)
                                                   || t.MerchantName.Contains(tokenId, StringComparison.OrdinalIgnoreCase));
        var subName = targetSub?.MerchantName ?? tokenId ?? "Подписка мерчанта";
        var actTitle = action == "unblock" ? $"Разблокировка списаний: {subName}" : $"Блокировка подписки: {subName}";

        var prep = _bank.PrepareActionIntent(clientId, "manage_card_tokens", actTitle, "acc_main", 0m, actTitle, traceId, cardRef: cardRef,
            actionMetadata: new Dictionary<string, string>
            {
                ["merchant_token_id"] = targetSub?.MerchantTokenId ?? tokenId ?? string.Empty,
                ["token_action"] = action
            });
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Операция с подпиской отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Security.CardTokens");

        var card = BuildConfirmationCard(clientId, prep.Data, actTitle, subName, "Токены и подписки карты", "Confirm");
        return BuildDraftOutcome(prep.Data, card, "Confirm", actTitle, "HITL2.ManageCardTokens");
    }

    private ToolOutcome ExecuteSetCardLimits(long clientId, JsonElement args, string traceId)
    {
        var cardRef = ResolveCardRefByPhrase(clientId, GetStringArg(args, "card_id"));
        var limitType = (GetStringArg(args, "limit_type") ?? string.Empty).ToLowerInvariant();
        var limitAmount = GetDecimalArg(args, "limit_amount");
        if (string.IsNullOrWhiteSpace(limitType) || limitAmount <= 0)
        {
            const string msg = "Для установки лимита по карте необходимо уточнить у пользователя тип лимита (снятие наличных atm, покупки в интернете online, бесконтактные платежи contactless или операции за границей abroad) и сумму лимита в BYN.";
            return new ToolOutcome(new { ok = false, error_code = "CARD_LIMIT_PARAMS_REQUIRED", error = msg },
                "Требуется уточнить тип и сумму лимита по карте", "clarification_required", null, null, "CARD_LIMIT_PARAMS_REQUIRED", msg, "Security.CardLimits",
                QuickReplies: BuildSlotGroups(clientId, "limit_type", "amount"));
        }
        var period = GetStringArg(args, "period") ?? "month";
        var countries = GetStringArg(args, "allowed_countries");

        var limitLabel = limitType switch
        {
            "atm" => "Снятие наличных в банкоматах",
            "contactless" => "Бесконтактные платежи",
            "abroad" => $"Операции за границей ({countries ?? "все страны"})",
            _ => "Оплата в интернете (онлайн)"
        };
        var periodLabel = period == "day" ? "в сутки" : "в месяц";
        var title = $"Установка лимита по карте: {limitAmount:N2} BYN {periodLabel}";
        var purpose = $"{limitLabel}: лимит {limitAmount:N2} BYN ({periodLabel})";

        var prep = _bank.PrepareActionIntent(clientId, "set_card_limits", title, "acc_main", 0m, purpose, traceId, cardRef: cardRef,
            actionMetadata: new Dictionary<string, string>
            {
                ["limit_type"] = limitType,
                ["limit_amount"] = limitAmount.ToString(CultureInfo.InvariantCulture),
                ["period"] = period
            });
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Установка лимита отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Security.CardLimits");

        var card = BuildConfirmationCard(clientId, prep.Data, title, limitLabel, "2FA Лимиты карты", "2FA");
        return BuildDraftOutcome(prep.Data, card, "2FA", title, "HITL2.SetCardLimits");
    }

    private ToolOutcome ExecuteManageCardSecurity(long clientId, JsonElement args, string traceId)
    {
        var rawCard = GetStringArg(args, "card_id") ?? GetStringArg(args, "card_ref") ?? GetStringArg(args, "last4");
        var cardRef = ResolveCardRefByPhrase(clientId, rawCard);
        var action = (GetStringArg(args, "action") ?? "freeze").ToLowerInvariant();
        var enabled = GetBoolArg(args, "enabled", true);

        if (action == "freeze")
        {
            var reason = GetStringArg(args, "reason") ?? "Заморозка карты по запросу клиента";
            var freezePrep = _bank.PrepareCardFreeze(clientId, cardRef, reason, traceId);
            if (!freezePrep.IsSuccess || freezePrep.Data == null)
                return new ToolOutcome(new { ok = false, error_code = freezePrep.ErrorCode, error = freezePrep.ErrorMessage },
                    $"Блокировка карты отклонена: {freezePrep.ErrorCode}", "blocked", null, null, freezePrep.ErrorCode, freezePrep.ErrorMessage, "Compliance.RBAC");

            var fCard = BuildConfirmationCard(clientId, freezePrep.Data, $"Заморозка карты: {freezePrep.Data.CounterpartyName}", freezePrep.Data.CounterpartyName ?? cardRef, "Безопасность карты", "2FA / Биометрия");
            return BuildDraftOutcome(freezePrep.Data, fCard, "2FA / Биометрия", $"Подготовлена заморозка {freezePrep.Data.CounterpartyName}", "HITL2.CardFreeze");
        }

        var actionDesc = action switch
        {
            "unfreeze" => "Разморозка корпоративной карты",
            "change_pin" => "Запрос на смену PIN-кода через защищённый PIN-пад приложения (без передачи PIN в чат)",
            "toggle_3ds" => enabled ? "Включение 3D-Secure по карте" : "Отключение 3D-Secure по карте",
            _ => $"Настройка безопасности карты ({action})"
        };

        var prep = _bank.PrepareActionIntent(clientId, "manage_card_security", actionDesc, "acc_main", 0m, actionDesc, traceId, cardRef: cardRef, requiredPermission: "cards:freeze");
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Настройка безопасности карты отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Security.CardSecurity");

        var card = BuildConfirmationCard(clientId, prep.Data, actionDesc, $"Карта {cardRef}", "2FA / Биометрия (Нативный экран ИБ)", "2FA / Биометрия");
        return BuildDraftOutcome(prep.Data, card, "2FA / Биометрия", actionDesc, "HITL2.ManageCardSecurity");
    }

    private ToolOutcome ExecuteToggleOnlineLoanBan(long clientId, JsonElement args, string traceId)
    {
        var enabled = GetBoolArg(args, "enabled", true);
        var title = enabled ? "Включение самозапрета на онлайн-кредиты" : "Снятие самозапрета на онлайн-кредиты";
        var prep = _bank.PrepareActionIntent(clientId, "toggle_online_loan_ban", title, "acc_main", 0m, title, traceId,
            actionMetadata: new Dictionary<string, string> { ["loan_ban_enabled"] = enabled ? "true" : "false" });
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Операция отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Security.LoanBan");

        var card = BuildConfirmationCard(clientId, prep.Data, title, "Кредитный профиль ИП", "Кредитный регистр НБ РБ", "2FA");
        return BuildDraftOutcome(prep.Data, card, "2FA", title, "HITL2.OnlineLoanBan");
    }

    // === 5. Скрытые настройки и решение проблем ===
    private ToolOutcome ExecuteChangeNotificationChannel(long clientId, JsonElement args, string traceId)
    {
        var prodId = GetStringArg(args, "product_id") ?? "acc_main";
        var channel = (GetStringArg(args, "channel") ?? "push").ToLowerInvariant();
        var title = $"Смена канала уведомлений на {channel.ToUpperInvariant()}";

        var prep = _bank.PrepareActionIntent(clientId, "change_notification_channel", title, "acc_main", 0m, $"{title} для продукта {prodId}", traceId,
            actionMetadata: new Dictionary<string, string>
            {
                ["product_id"] = prodId,
                ["notification_channel"] = channel
            });
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Операция отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Settings.Notifications");

        var card = BuildConfirmationCard(clientId, prep.Data, title, $"Канал: {channel.ToUpperInvariant()}", "Уведомления", "Confirm");
        return BuildDraftOutcome(prep.Data, card, "Confirm", title, "HITL2.NotificationChannel");
    }

    private ToolOutcome ExecuteManageTariffPlan(long clientId, JsonElement args, string traceId)
    {
        var action = (GetStringArg(args, "action") ?? "view").ToLowerInvariant();
        var targetTariff = GetStringArg(args, "target_tariff_id");

        if (action == "view")
        {
            var profile = _bank.GetClientProfile(clientId);
            var info = new
            {
                current_tariff = profile?.CurrentTariffName ?? "СберБизнес Бизнес-Старт BYN",
                monthly_fee_byn = profile?.TariffMonthlyFeeByn ?? 29.00m,
                free_payments_left = 15,
                optional_insurance_enabled = profile?.OptionalInsuranceEnabled ?? true,
                insurance_fee_byn = 9.50m,
                available_tariffs = new[]
                {
                    new { tariff_id = "tariff_start_byn", name = "СберБизнес Старт BYN", fee_byn = 19.00m },
                    new { tariff_id = "tariff_optimum_byn", name = "СберБизнес Оптимум BYN", fee_byn = 45.00m },
                    new { tariff_id = "tariff_ved_by", name = "ВЭД Премиум РБ", fee_byn = 95.00m }
                }
            };
            return new ToolOutcome(info, "Получена информация по текущему тарифу РКО ИП", "ok", null, null, null, null, "ReadOnly.TariffPlan");
        }

        if (action == "switch" && string.IsNullOrWhiteSpace(targetTariff))
        {
            const string msg = "Уточните у пользователя, на какой тарифный план РКО он хочет перейти: «СберБизнес Старт BYN» (19 BYN/мес), «СберБизнес Оптимум BYN» (45 BYN/мес) или «ВЭД Премиум РБ» (95 BYN/мес).";
            return new ToolOutcome(new { ok = false, error_code = "TARGET_TARIFF_REQUIRED", error = msg },
                "Требуется уточнить целевой тарифный план РКО", "clarification_required", null, null, "TARGET_TARIFF_REQUIRED", msg, "Settings.Tariff",
                QuickReplies: BuildSlotGroups(clientId, "target_tariff"));
        }
        targetTariff ??= "Отключение страховки";

        var title = action == "disable_insurance"
            ? "Отключение платной страховки по счёту ИП"
            : $"Смена тарифного плана РКО на «{targetTariff}»";

        var prep = _bank.PrepareActionIntent(clientId, "manage_tariff_plan", title, "acc_main", 0m, title, traceId,
            actionMetadata: new Dictionary<string, string>
            {
                ["tariff_action"] = action,
                ["target_tariff"] = targetTariff
            });
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Смена тарифа отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Settings.Tariff");

        var card = BuildConfirmationCard(clientId, prep.Data, title, targetTariff, "Тарифы РКО", "2FA");
        return BuildDraftOutcome(prep.Data, card, "2FA", title, "HITL2.ManageTariffPlan");
    }

    private ToolOutcome ExecuteSetDefaultIncomingAccount(long clientId, JsonElement args, string traceId)
    {
        var accId = ResolveAccountRefByPhrase(clientId, GetStringArg(args, "account_id"), "acc_main");
        var sys = (GetStringArg(args, "transfer_system") ?? "phone").ToUpperInvariant();
        var accLabel = AccountLabel(clientId, accId);
        var title = $"Назначение счёта по умолчанию для входящих переводов ({sys})";

        var prep = _bank.PrepareActionIntent(clientId, "set_default_incoming_account", title, accId, 0m, $"{title}: {accLabel}", traceId);
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Операция отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Settings.DefaultAccount");

        var card = BuildConfirmationCard(clientId, prep.Data, title, accLabel, sys, "Confirm");
        return BuildDraftOutcome(prep.Data, card, "Confirm", title, "HITL2.SetDefaultIncomingAccount");
    }

    private ToolOutcome ExecuteInitiateChargeback(long clientId, JsonElement args, string traceId)
    {
        var txId = GetStringArg(args, "transaction_id");
        if (string.IsNullOrWhiteSpace(txId))
        {
            const string msg = "Не указан transaction_id спорной операции. Сначала найдите транзакцию через resolve_transaction или уточните у пользователя, какую операцию нужно оспорить.";
            return new ToolOutcome(new { ok = false, error_code = "TRANSACTION_ID_REQUIRED", error = msg },
                "Требуется уточнить операцию для чарджбэка", "clarification_required", null, null, "TRANSACTION_ID_REQUIRED", msg, "Disputes.Chargeback");
        }
        var reason = (GetStringArg(args, "dispute_reason") ?? "duplicate").ToLowerInvariant();
        var comment = GetStringArg(args, "comment") ?? "Заявление клиента на оспаривание карточной операции";
        var tx = _bank.GetTransactions(clientId, days: 90)
            .FirstOrDefault(t => t.TransactionId.Equals(txId, StringComparison.OrdinalIgnoreCase));

        var reasonRu = reason switch
        {
            "fraud" => "Мошенническая операция (Код диспута 10.4)",
            "not_received" => "Услуга/товар не предоставлены (Код диспута 13.1)",
            _ => "Дублирующее списание (Код диспута 12.6)"
        };
        var claimNumber = $"DSP-BY-{DateTime.UtcNow:yyyyMMdd}-{txId.Replace("TX-", "")}";
        var txLabel = tx != null ? $"{tx.TransactionId} ({tx.CounterpartyName}, {tx.Amount:N2} {tx.Currency})" : txId;
        var title = $"Заявка на чарджбэк № {claimNumber}";
        var purpose = $"Регистрация претензии № {claimNumber} в платёжной системе по операции {txLabel}. Основание: {reasonRu}. Пояснение: {comment}. Срок рассмотрения банком-эквайером: до 15 рабочих дней.";

        var prep = _bank.PrepareActionIntent(clientId, "initiate_chargeback", title, "acc_main", 0m, purpose, traceId,
            actionMetadata: new Dictionary<string, string>
            {
                ["claim_number"] = claimNumber,
                ["transaction_id"] = txId
            });
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Заявка на чарджбэк отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Disputes.Chargeback");

        var card = BuildConfirmationCard(clientId, prep.Data, $"Заявление на оспаривание (Chargeback № {claimNumber})", txLabel, reasonRu, "Confirm");
        return BuildDraftOutcome(prep.Data, card, "Confirm", title, "HITL2.InitiateChargeback");
    }

    private ToolOutcome ExecuteOrderCashPickup(long clientId, JsonElement args, string traceId)
    {
        var amount = GetDecimalArg(args, "amount");
        var currency = (GetStringArg(args, "currency") ?? "BYN").ToUpperInvariant();
        var branch = GetStringArg(args, "branch_id");
        if (amount <= 0 || string.IsNullOrWhiteSpace(branch))
        {
            const string msg = "Для заказа наличных необходимо уточнить у пользователя сумму, валюту (BYN / USD) и отделение банка.";
            return new ToolOutcome(new { ok = false, error_code = "CASH_PICKUP_PARAMS_REQUIRED", error = msg },
                "Требуется уточнить сумму или отделение для заказа наличных", "clarification_required", null, null, "CASH_PICKUP_PARAMS_REQUIRED", msg, "Cash.OrderPickup");
        }
        var pickupDate = GetStringArg(args, "pickup_date") ?? DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
        var sourceAcc = ResolveAccountRefByPhrase(clientId, GetStringArg(args, "source_account_id"), currency == "USD" ? "acc_usd" : "acc_main");

        var title = $"Заказ наличных в кассе: {amount:N2} {currency}";
        var purpose = $"Выдача наличных {amount:N2} {currency} в отделении «{branch}» на дату {pickupDate}";

        var prep = _bank.PrepareActionIntent(clientId, "order_cash_pickup", branch, sourceAcc, amount, purpose, traceId);
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Заказ наличных отклонён: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Cash.OrderPickup");

        var card = BuildConfirmationCard(clientId, prep.Data, title, branch, $"Дата получения: {pickupDate}", "Confirm");
        return BuildDraftOutcome(prep.Data, card, "Confirm", title, "HITL2.OrderCashPickup");
    }

    private ToolOutcome ExecuteToggleAccountVisibility(long clientId, JsonElement args, string traceId)
    {
        var accId = ResolveAccountRefByPhrase(clientId, GetStringArg(args, "account_id"), "acc_tax");
        var isHidden = GetBoolArg(args, "is_hidden", true);
        var accLabel = AccountLabel(clientId, accId);
        var title = isHidden ? $"Скрытие счёта с главного экрана" : $"Отображение счёта на главном экране";

        var prep = _bank.PrepareActionIntent(clientId, "toggle_account_visibility", title, accId, 0m, $"{title}: {accLabel}", traceId,
            actionMetadata: new Dictionary<string, string> { ["is_hidden"] = isHidden ? "true" : "false" });
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Операция отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Settings.Visibility");

        var card = BuildConfirmationCard(clientId, prep.Data, title, accLabel, "Видимость продукта", "Confirm");
        return BuildDraftOutcome(prep.Data, card, "Confirm", title, "HITL2.ToggleAccountVisibility");
    }

    // === 6. Бизнес и ИП (Беларусь) ===
    private ToolOutcome ExecutePayBudgetTax(long clientId, JsonElement args, string traceId)
    {
        var sourceAcc = ResolveAccountRefByPhrase(clientId, GetStringArg(args, "source_account_id"), "acc_tax");
        var taxCode = GetStringArg(args, "tax_code") ?? "01401 (Налог при УСН)";
        var payerStatus = GetStringArg(args, "payer_status") ?? "ИП";
        var taxPeriod = GetStringArg(args, "tax_period") ?? "IV квартал 2026";
        var amount = GetDecimalArg(args, "amount");
        var taxOffice = GetStringArg(args, "tax_office_id") ?? "ГУ МФ РБ по г. Минску (ИМНС)";
        var purpose = GetStringArg(args, "purpose") ?? $"Уплата налога в бюджет РБ (код {taxCode}, период {taxPeriod}, плательщик {payerStatus})";

        var prep = _bank.PrepareActionIntent(clientId, "pay_budget_tax", $"{taxOffice} · Код {taxCode}", sourceAcc, amount, purpose, traceId);
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Налоговый платёж отклонён: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Tax.BudgetPaymentBY");

        var card = BuildConfirmationCard(clientId, prep.Data, $"Платёж в бюджет РБ ({taxCode})", taxOffice, "ИМНС / ФСЗН РБ", "2FA / ЭЦП");
        return BuildDraftOutcome(prep.Data, card, "2FA / ЭЦП", $"Подготовлен бюджетный платёж {amount:N2} BYN ({taxCode})", "HITL2.PayBudgetTax");
    }

    private ToolOutcome ExecuteRecallPaymentOrder(long clientId, JsonElement args, string traceId)
    {
        var orderId = GetStringArg(args, "payment_order_id");
        if (string.IsNullOrWhiteSpace(orderId))
        {
            const string msg = "Не указан номер платёжного поручения (payment_order_id). Сначала найдите платёж через resolve_transaction или уточните у пользователя, какое платёжное поручение нужно отозвать.";
            return new ToolOutcome(new { ok = false, error_code = "PAYMENT_ORDER_ID_REQUIRED", error = msg },
                "Требуется уточнить платёжное поручение для отзыва", "clarification_required", null, null, "PAYMENT_ORDER_ID_REQUIRED", msg, "Business.RecallOrder");
        }
        var reason = GetStringArg(args, "recall_reason") ?? "Ошибочно указанные реквизиты / сумма";
        var title = $"Отзыв платёжного поручения № {orderId}";

        var prep = _bank.PrepareActionIntent(clientId, "recall_payment_order", title, "acc_main", 0m, $"Причина отзыва: {reason}", traceId,
            actionMetadata: new Dictionary<string, string> { ["payment_order_id"] = orderId });
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Отзыв платёжного поручения отклонён: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Business.RecallOrder");

        var card = BuildConfirmationCard(clientId, prep.Data, title, $"Платёжное поручение {orderId}", "БИСС / Расчётный центр", "2FA / ЭЦП");
        return BuildDraftOutcome(prep.Data, card, "2FA / ЭЦП", title, "HITL2.RecallPaymentOrder");
    }

    private ToolOutcome ExecuteTransferIePersonalIncome(long clientId, string sessionId, JsonElement args, string traceId, string fallbackCardToken)
    {
        var bizAcc = ResolveAccountRefByPhrase(clientId, GetStringArg(args, "business_account_id"), "acc_main");
        var rawCard = GetStringArg(args, "personal_card_id");
        if (string.IsNullOrWhiteSpace(rawCard) && !string.IsNullOrWhiteSpace(fallbackCardToken))
            rawCard = fallbackCardToken;
        var amount = GetDecimalArg(args, "amount");
        var period = GetStringArg(args, "period") ?? "текущий месяц";

        var detokCard = !string.IsNullOrWhiteSpace(rawCard) ? _piiVault.DeTokenizeForEditableForm(sessionId, rawCard) : string.Empty;
        var resolvedCardRef = ResolveCardRefByPhrase(clientId, rawCard);
        var cardDisplay = !string.IsNullOrWhiteSpace(detokCard) && detokCard != rawCard
            ? detokCard
            : (_bank.GetCards(clientId).FirstOrDefault(c => c.CardRef == resolvedCardRef)?.MaskedPan ?? "Личная карта ИП");

        var purpose = $"Перечисление личного дохода индивидуального предпринимателя за {period} (после уплаты налогов)";
        var prep = _bank.PrepareActionIntent(
            clientId, "transfer_ie_personal_income", $"Личный доход ИП -> {cardDisplay}", bizAcc, amount, purpose, traceId, cardRef: resolvedCardRef);
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Вывод личного дохода ИП отклонён: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "Business.PersonalIncome");

        var card = BuildConfirmationCard(clientId, prep.Data, "Вывод личного дохода ИП", cardDisplay, "Без комиссии в рамках лимита ИП", "2FA");
        return BuildDraftOutcome(prep.Data, card, "2FA", $"Подготовлен вывод личного дохода ИП: {amount:N2} BYN", "HITL2.TransferIePersonalIncome");
    }

    private ToolOutcome ExecuteSubmitCurrencyControlDocs(long clientId, JsonElement args, string traceId)
    {
        var transferId = GetStringArg(args, "incoming_transfer_id") ?? "TX-9001";
        var docType = (GetStringArg(args, "doc_type") ?? "contract").ToLowerInvariant();
        var fileIds = GetStringArg(args, "file_ids") ?? "contract_ved.pdf";
        var comment = GetStringArg(args, "comment") ?? "Подтверждающие документы по внешнеторговому договору";

        var docLabel = docType switch
        {
            "invoice" => "Инвойс (счёт-фактура)",
            "act" => "Акт выполненных работ",
            _ => "Внешнеэкономический договор"
        };
        var title = $"Подача документов валютного контроля ({docLabel})";
        var purpose = $"Операция {transferId}: {docLabel} [{fileIds}]. {comment}";

        var prep = _bank.PrepareActionIntent(clientId, "submit_currency_control_docs", title, "acc_main", 0m, purpose, traceId);
        if (!prep.IsSuccess || prep.Data == null)
            return new ToolOutcome(new { ok = false, error_code = prep.ErrorCode, error = prep.ErrorMessage },
                $"Подача документов ВК отклонена: {prep.ErrorCode}", "blocked", null, null, prep.ErrorCode, prep.ErrorMessage, "FX.CurrencyControl");

        var card = BuildConfirmationCard(clientId, prep.Data, title, $"{docLabel} ({fileIds})", "Валютный контроль РБ", "Confirm");
        return BuildDraftOutcome(prep.Data, card, "Confirm", title, "HITL2.CurrencyControlDocs");
    }

    private string ResolveAccountRefByPhrase(long clientId, string? rawRefOrPhrase, string fallback = "acc_main")
    {
        if (string.IsNullOrWhiteSpace(rawRefOrPhrase)) return fallback;
        var accounts = _bank.GetAccounts(clientId);
        var exact = accounts.FirstOrDefault(a => a.AccountRef.Equals(rawRefOrPhrase.Trim(), StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact.AccountRef;

        var q = rawRefOrPhrase.Trim().ToLowerInvariant();
        if (q.Contains("налог") || q.Contains("копилк") || q.Contains("усн") || q.Contains("tax"))
            return accounts.FirstOrDefault(a => a.AccountType == "tax_reserve")?.AccountRef ?? fallback;
        if (q.Contains("валют") || q.Contains("usd") || q.Contains("доллар"))
            return accounts.FirstOrDefault(a => a.Currency == "USD")?.AccountRef ?? fallback;
        return accounts.FirstOrDefault(a => a.AccountType == "settlement")?.AccountRef ?? fallback;
    }

    private string ResolveCardRefByPhrase(long clientId, string? rawRefOrPhrase, string fallback = "card_corp_1")
    {
        if (string.IsNullOrWhiteSpace(rawRefOrPhrase)) return fallback;
        var cards = _bank.GetCards(clientId);
        var exact = cards.FirstOrDefault(c => c.CardRef.Equals(rawRefOrPhrase.Trim(), StringComparison.OrdinalIgnoreCase)
                                              || rawRefOrPhrase.Contains(c.Last4, StringComparison.Ordinal));
        if (exact != null) return exact.CardRef;

        var q = rawRefOrPhrase.Trim().ToLowerInvariant();
        if (q.Contains("виртуал") || q.Contains("реклам") || q.Contains("личн") || q.Contains("зарплат") || q.Contains("visa") || q.Contains("8819"))
            return cards.FirstOrDefault(c => c.CardRef == "card_corp_2")?.CardRef ?? fallback;
        return cards.FirstOrDefault()?.CardRef ?? fallback;
    }

    private static bool GetBoolArg(JsonElement args, string name, bool fallback)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var p))
            return fallback;
        if (p.ValueKind == JsonValueKind.True) return true;
        if (p.ValueKind == JsonValueKind.False) return false;
        if (p.ValueKind == JsonValueKind.String && bool.TryParse(p.GetString(), out var b)) return b;
        return fallback;
    }
}
