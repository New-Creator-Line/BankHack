using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TeaMate.Core.Privacy;

namespace TeaMate.Core.Banking;

public sealed partial class BankAiAgent
{
    [GeneratedRegex(@"(?<!\d)(\d{1,3}(?:[\s\u00A0\u202F]\d{3})+|\d{3,})(?:[.,](\d{1,2}))?\s*(?:BYN|бел\.?\s*руб(?:\.|лей|ля|ль)?|Br|₽|руб(?:\.|лей|ля|ль)?|RUB)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex RubAmountRegex();

    [GeneratedRegex(@"(?<!\d)(\d+(?:[.,]\d{1,2})?)(?!\d)", RegexOptions.Compiled)]
    private static partial Regex RawNumberRegex();

    [GeneratedRegex(@"`?\b((?:acc|card|cp)_[a-z0-9_]+)\b`?", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex InternalRefLeakRegex();

    [GeneratedRegex(@"<tool_call>[\s\S]*?(?:</tool_call>|$)|<function=[^>]+>[\s\S]*?(?:</function>|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex RawToolCallXmlRegex();

    private static readonly Lazy<Regex> RegisteredToolNameLeakRegexLazy = new(BuildRegisteredToolNameRegex);
    public static Regex RegisteredToolNameLeakRegex => RegisteredToolNameLeakRegexLazy.Value;

    private static Regex BuildRegisteredToolNameRegex()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Legacy names kept for leak-detection hygiene even after B2B toolset cleanup
            "resolve_user_products", "resolve_transaction", "get_accounts", "get_cards",
            "get_transactions", "get_spending_analytics", "find_counterparty", "calculate_tax_usn",
            "transfer_own_accounts", "transfer_p2p", "transfer_counterparty", "exchange_currency",
            "search_erip_tree", "pay_erip", "manage_autopayment", "get_account_details",
            "order_certificate", "get_transaction_receipt", "search_transactions",
            "manage_card_tokens", "set_card_limits", "manage_card_security",
            "toggle_online_loan_ban", "change_notification_channel", "manage_tariff_plan",
            "set_default_incoming_account", "initiate_chargeback", "order_cash_pickup",
            "toggle_account_visibility", "pay_budget_tax", "recall_payment_order",
            "transfer_ie_personal_income", "submit_currency_control_docs", "open_operation_screen"
        };
        foreach (var tool in BankingTools ?? GetBankingToolDeclarations())
        {
            var el = JsonSerializer.SerializeToElement(tool);
            if (el.TryGetProperty("function", out var fn) && fn.TryGetProperty("name", out var n) && n.GetString() is { Length: > 0 } name)
            {
                names.Add(Regex.Escape(name));
            }
        }
        var alt = string.Join("|", names);
        return new Regex(
            $@"\s*\(\s*`?\b(?:{alt})\b`?\s*\)|`?\b(?:{alt})\b`?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
    }

    [GeneratedRegex(@"[\u2600-\u27BF]|[\uD83C-\uDBFF][\uDC00-\uDFFF]|\uFE0F", RegexOptions.Compiled)]
    private static partial Regex EmojiStripRegex();

    [GeneratedRegex(@"(?i)(?:\n\s*(?:\*\*)?Источник(?:\s+данных)?(?:\*\*)?\s*:.*$|\(\s*(?:источник|данные\s+из)\s*:?\s*(?:(?:GET|POST|PUT|PATCH|DELETE)\s+)?`?/api/v\d+/[^)\n]*\)|`?(?:(?:GET|POST|PUT|PATCH|DELETE)\s+)?/api/v\d+/[^\s`)\],;]+`?)", RegexOptions.Multiline | RegexOptions.Compiled)]
    private static partial Regex TechApiPathLeakRegex();

    [GeneratedRegex(@"(?i)\s*\bPAYDOCBY\b", RegexOptions.Compiled)]
    private static partial Regex TechDocTypeLeakRegex();

    [GeneratedRegex(@"\[(?:REDACTED_SECRET|SECRET)\]", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex RedactedSecretLeakRegex();

    private Dictionary<string, string> BuildClientRefMap(long clientId)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var acc in _bank.GetAccounts(clientId))
        {
            if (!string.IsNullOrWhiteSpace(acc.AccountRef))
                map[acc.AccountRef] = acc.Title;
        }
        foreach (var card in _bank.GetCards(clientId))
        {
            if (!string.IsNullOrWhiteSpace(card.CardRef))
                map[card.CardRef] = $"{card.PaymentSystem} **** {card.Last4}";
        }
        foreach (var cp in _bank.SearchCounterparties(string.Empty))
        {
            if (!string.IsNullOrWhiteSpace(cp.CounterpartyRef))
                map[cp.CounterpartyRef] = cp.Name;
        }
        return map;
    }

    private string ReplaceInternalRefsForUser(long clientId, string text) =>
        SanitizeTextWithRefMap(text, BuildClientRefMap(clientId));

    private static string SanitizeTextWithRefMap(string text, IReadOnlyDictionary<string, string> refMap)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var cleaned = EmojiStripRegex().Replace(text, string.Empty);
        cleaned = RawToolCallXmlRegex().Replace(cleaned, string.Empty);
        cleaned = RegisteredToolNameLeakRegex.Replace(cleaned, string.Empty);
        cleaned = TechApiPathLeakRegex().Replace(cleaned, string.Empty);
        cleaned = TechDocTypeLeakRegex().Replace(cleaned, string.Empty);
        cleaned = RedactedSecretLeakRegex().Replace(cleaned, string.Empty);
        cleaned = Regex.Replace(cleaned, @"(?i)\s*\(\s*(?:например[,:]?\s*|в\s+формате[,:]?\s*)?\+?375[\s\-()]*[xXхХ]{2,}[\d\s\-()xXхХ]*\s*\)", string.Empty);
        cleaned = Regex.Replace(cleaned, @"(?i)(?:например[,:]?\s*|в\s+формате[,:]?\s*)?\+?375[\s\-()]*[xXхХ]{2,}[\d\s\-()xXхХ]*(?:\s*[,;]\s*)?", string.Empty);
        cleaned = Regex.Replace(cleaned, @"\(\s+", "(");
        cleaned = Regex.Replace(cleaned, @"\(\s*\)", string.Empty);
        cleaned = Regex.Replace(cleaned, @"[ \t]{2,}", " ");
        cleaned = Regex.Replace(cleaned, @" +([.,;:!?])", "$1");
        cleaned = Regex.Replace(cleaned, @"\s*(?:—|-)\s*(?=[.,;!?]|$)", string.Empty);
        return InternalRefLeakRegex().Replace(cleaned, m =>
        {
            var raw = m.Groups[1].Value;
            if (refMap.TryGetValue(raw, out var label))
                return label;

            var lower = raw.ToLowerInvariant();
            if (lower.StartsWith("acc_", StringComparison.Ordinal)) return "счёт";
            if (lower.StartsWith("card_", StringComparison.Ordinal)) return "карта";
            if (lower.StartsWith("cp_", StringComparison.Ordinal)) return "контрагент";
            return raw;
        });
    }

    private static void MergeTokenizationStats(
        PiiTokenizationResult res,
        ref int totalProtected,
        ref int hardBlocked,
        Dictionary<string, int> byCat,
        List<string> warnings)
    {
        totalProtected += res.TotalRedacted;
        hardBlocked += res.HardBlockedSecrets;
        foreach (var kv in res.CategoriesCount)
        {
            byCat[kv.Key] = byCat.TryGetValue(kv.Key, out var cur) ? cur + kv.Value : kv.Value;
        }
        foreach (var w in res.SecurityWarnings)
        {
            if (!warnings.Contains(w)) warnings.Add(w);
        }
    }

    private static PiiProtectionReport BuildReport(
        int totalProtected,
        int hardBlocked,
        Dictionary<string, int> byCat,
        List<string> warnings) =>
        new(
            Fz152Compliant: true,
            TotalItemsProtected: totalProtected,
            HardBlockedSecrets: hardBlocked,
            ProtectedByCategory: byCat,
            Warnings: warnings);

    private static GroundingReport VerifyAnswerGrounding(string answerText, List<string> toolOutputs)
    {
        var knownNumbers = new HashSet<decimal>();
        foreach (var src in toolOutputs)
        {
            foreach (Match m in RawNumberRegex().Matches(src))
            {
                if (decimal.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var num))
                {
                    knownNumbers.Add(Math.Round(num, 2));
                }
            }
        }

        var checkedCount = 0;
        var unverified = new List<decimal>();
        foreach (Match m in RubAmountRegex().Matches(answerText))
        {
            var intPart = new string(m.Groups[1].Value.Where(char.IsDigit).ToArray());
            var fracPart = m.Groups[2].Success ? m.Groups[2].Value : null;
            var normalized = fracPart != null ? $"{intPart}.{fracPart}" : intPart;
            if (!decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount))
                continue;

            checkedCount++;
            var rounded = Math.Round(amount, 2);
            if (!knownNumbers.Contains(rounded) && !unverified.Contains(rounded))
            {
                unverified.Add(rounded);
            }
        }

        var verified = unverified.Count == 0;
        var note = checkedCount == 0
            ? "Денежные суммы в ответе отсутствуют."
            : verified
                ? $"Все указанные суммы ({checkedCount}) подтверждены данными банковских инструментов."
                : $"В ответе найдены суммы ({unverified.Count}), не совпавшие напрямую с полями инструментов (возможны расчётные итоги).";
        return new GroundingReport(verified, checkedCount, unverified, note);
    }

    private static string? GetStringArg(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()
            : null;

    private static int GetIntArg(JsonElement args, string name, int fallback) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var p) && p.TryGetInt32(out var v)
            ? v
            : fallback;

    private static decimal GetDecimalArg(JsonElement args, string name)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var p))
            return 0m;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetDecimal(out var d))
            return d;
        if (p.ValueKind == JsonValueKind.String && decimal.TryParse(p.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var ds))
            return ds;
        return 0m;
    }

    private string AccountLabel(long clientId, string accountRef)
    {
        var acc = _bank.GetAccounts(clientId).FirstOrDefault(a => a.AccountRef == accountRef);
        return acc != null ? $"{acc.Title} ({acc.AccountNumber20})" : accountRef;
    }

    private static string BuildInstantCardSummary(ConfirmationActionCard? card, UiNavigationAction? nav)
    {
        if (card != null)
        {
            if (card.ActionType == "b2b_product_application" && card.DocumentId.HasValue)
            {
                var warnPart = !string.IsNullOrWhiteSpace(card.RiskComment) ? $" Обратите внимание: {card.RiskComment}." : string.Empty;
                return $"Черновик заявления подготовлен. Подтвердите отправку: {card.Title}, стоимость {card.AmountRub.ToString("N2", CultureInfo.InvariantCulture)} {card.Currency}, со счёта {card.FromAccount}, описание: {card.Purpose}.{warnPart}";
            }

            if (card.ActionType == "erip_payment" && card.DocumentId.HasValue)
            {
                var warnPart = !string.IsNullOrWhiteSpace(card.RiskComment) ? $" Обратите внимание: {card.RiskComment}." : string.Empty;
                return $"Черновик оплаты ЕРИП подготовлен. Подтвердите отправку: {card.AmountRub.ToString("N2", CultureInfo.InvariantCulture)} {card.Currency}, услуга {card.Recipient}, со счёта {card.FromAccount}, назначение: {card.Purpose}.{warnPart}";
            }

            if (card.ActionType == "b2b_bank_message")
            {
                return $"Черновик обращения в банк подготовлен. Подтвердите отправку: тема «{card.Title}», получатель {card.Recipient}, сообщение: {card.Purpose}.";
            }

            if (card.ActionType is "b2b_document_sign" or "b2b_document_reject")
            {
                var actionLabel = card.ActionType == "b2b_document_reject"
                    ? "Черновик отзыва/отклонения документа подготовлен"
                    : "Черновик платежа подготовлен";
                return $"{actionLabel}. Подтвердите отправку: {card.AmountRub.ToString("N2", CultureInfo.InvariantCulture)} {card.Currency}, получатель {card.Recipient}, со счёта {card.FromAccount}, назначение: {card.Purpose}.";
            }

            var amountPart = card.AmountRub > 0
                ? $" на {card.AmountRub.ToString("N2", CultureInfo.InvariantCulture)} {card.Currency}"
                : string.Empty;
            var bankPart = !string.IsNullOrWhiteSpace(card.BankName) ? $" ({card.BankName})" : string.Empty;
            var purposePart = !string.IsNullOrWhiteSpace(card.Purpose) ? $" — {card.Purpose}" : string.Empty;
            return $"Черновик подготовлен: {card.Title}{amountPart}, {card.Recipient}{bankPart}{purposePart}. Подтвердите в карточке ниже.";
        }

        if (nav != null)
        {
            return $"{nav.Title}: {nav.Subtitle}. Откройте форму в карточке ниже.";
        }

        return "Черновик операции подготовлен. Подтвердите в карточке ниже.";
    }

    /// <summary>
    /// Детерминированная фабрика интерактивных чип-слайдеров по точным идентификаторам слотов
    /// (вызывается напрямую из инструментов при clarification_required и из ask_user_choice — без парсинга текста ответа!).
    /// </summary>
    private List<QuickReplyGroup> BuildSlotGroups(long clientId, params string[] slotIds)
    {
        var groups = new List<QuickReplyGroup>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawSlot in slotIds)
        {
            var slot = rawSlot.Trim().ToLowerInvariant();
            if (!seen.Add(slot)) continue;

            switch (slot)
            {
                case "phone_intent_type":
                    groups.Add(new QuickReplyGroup(
                        SlotId: "phone_intent_type",
                        Title: "Выберите тип операции",
                        Options:
                        [
                            new("Пополнить баланс мобильного", "Хочу пополнить баланс мобильного телефона через ЕРИП", "ЕРИП · Связь"),
                            new("Перевод в банк по номеру", "Хочу перевести деньги человеку в банк по номеру телефона", "СМП / P2P")
                        ]));
                    break;

                case "mobile_operator":
                    groups.Add(new QuickReplyGroup(
                        SlotId: "mobile_operator",
                        Title: "Мобильный оператор",
                        Options:
                        [
                            new("А1", "Оператор А1 (код услуги ЕРИП 440211)", "ЕРИП · 440211"),
                            new("МТС", "Оператор МТС (код услуги ЕРИП 393931)", "ЕРИП · 393931"),
                            new("life:)", "Оператор life:) (код услуги ЕРИП 4417781)", "ЕРИП · 4417781")
                        ]));
                    break;

                case "statement_account":
                case "statement_accounts":
                case "accounts":
                {
                    var b2bId = _b2bBank.ResolveB2bClientId(clientId);
                    var b2bAccs = _b2bBank.GetClientAccountsWithBalances(b2bId, new B2bActorContext(clientId, "Owner", 30700047), "slot-stmt-acc").Data;
                    if (b2bAccs is { Count: > 0 })
                    {
                        var opts = new List<QuickReplyOption>();
                        if (b2bAccs.Count > 1)
                        {
                            opts.Add(new QuickReplyOption(
                                Label: "Все счета (объединённая)",
                                Value: "Объединённая выписка по всем счетам",
                                Sublabel: $"{b2bAccs.Count} сч. · один PDF"));
                        }
                        opts.AddRange(b2bAccs.Select(a => new QuickReplyOption(
                            Label: a.Title,
                            Value: $"Счёт: {a.AccountNumber}",
                            Sublabel: $"{a.Balance} {a.Currency.AlphaCode}")));
                        groups.Add(new QuickReplyGroup(
                            SlotId: "statement_account",
                            Title: "Счёт для выписки",
                            Options: opts));
                    }
                    break;
                }

                case "period":
                case "date":
                case "dates":
                case "date_range":
                case "statement_period":
                {
                    var today = DateTime.UtcNow.Date;
                    var last30From = today.AddDays(-30);
                    var quarterFrom = today.AddMonths(-3);
                    groups.Add(new QuickReplyGroup(
                        SlotId: "period",
                        Title: "Период выписки",
                        Options:
                        [
                            new("За ноябрь 2026", "Период: с 2026-11-01 по 2026-11-30", "01.11 — 30.11.2026"),
                            new("За декабрь 2026", "Период: с 2026-12-01 по 2026-12-31", "Текущий месяц"),
                            new("За последние 30 дней", $"Период: с {last30From:yyyy-MM-dd} по {today:yyyy-MM-dd}", "30 дней"),
                            new("За квартал", $"Период: с {quarterFrom:yyyy-MM-dd} по {today:yyyy-MM-dd}", "90 дней")
                        ]));
                    break;
                }

                case "recipient_bank":
                    groups.Add(new QuickReplyGroup(
                        SlotId: "recipient_bank",
                        Title: "Банк получателя",
                        Options:
                        [
                            new("Беларусбанк", "Банк получателя: Беларусбанк"),
                            new("Альфа-Банк", "Банк получателя: Альфа-Банк Беларусь"),
                            new("Сбер Банк", "Банк получателя: Сбер Банк"),
                            new("Приорбанк", "Банк получателя: Приорбанк"),
                            new("МТБанк", "Банк получателя: МТБанк"),
                            new("Белгазпромбанк", "Банк получателя: Белгазпромбанк")
                        ]));
                    break;

                case "account":
                {
                    var b2bId = _b2bBank.ResolveB2bClientId(clientId);
                    var b2bAccs = _b2bBank.GetClientAccountsWithBalances(b2bId, new B2bActorContext(clientId, "Owner", 30700047), "slot-acc").Data;
                    if (b2bAccs is { Count: > 1 })
                    {
                        groups.Add(new QuickReplyGroup(
                            SlotId: "account",
                            Title: "Расчётный счёт",
                            Options: b2bAccs.Select(a => new QuickReplyOption(
                                Label: a.Title,
                                Value: $"Счёт: {a.AccountNumber}",
                                Sublabel: $"{a.Balance} {a.Currency.AlphaCode}")).ToList()));
                    }
                    else if (b2bAccs == null)
                    {
                        var accounts = _bank.GetAccounts(clientId);
                        if (accounts.Count > 1)
                        {
                            groups.Add(new QuickReplyGroup(
                                SlotId: "account",
                                Title: "Счёт ИП",
                                Options: accounts.Select(a => new QuickReplyOption(
                                    Label: a.Title.Replace(" ИП", ""),
                                    Value: $"Счёт: {a.Title}",
                                    Sublabel: $"{a.Balance:N0} {a.Currency}")).ToList()));
                        }
                    }
                    break;
                }

                case "card":
                {
                    var cards = _bank.GetCards(clientId);
                    if (cards.Count <= 1) break;
                    groups.Add(new QuickReplyGroup(
                        SlotId: "card",
                        Title: "Карта ИП",
                        Options: cards.Select(c => new QuickReplyOption(
                            Label: $"{c.PaymentSystem} {c.MaskedPan}",
                            Value: $"Карта {c.PaymentSystem} {c.MaskedPan}",
                            Sublabel: c.HolderLabel)).ToList()));
                    break;
                }

                case "dispute_reason":
                    groups.Add(new QuickReplyGroup(
                        SlotId: "dispute_reason",
                        Title: "Причина оспаривания",
                        Options:
                        [
                            new("Дублирующее списание", "Причина: дублирующее списание (duplicate)"),
                            new("Услуга не оказана", "Причина: услуга не предоставлена (not_received)"),
                            new("Мошенничество", "Причина: мошенническая операция (fraud)")
                        ]));
                    break;

                case "limit_type":
                    groups.Add(new QuickReplyGroup(
                        SlotId: "limit_type",
                        Title: "Тип лимита по карте",
                        Options:
                        [
                            new("Оплата в интернете", "Тип лимита: оплата в интернете (online)"),
                            new("Снятие наличных", "Тип лимита: снятие наличных в банкоматах (atm)"),
                            new("Бесконтактная оплата", "Тип лимита: бесконтактные платежи (contactless)"),
                            new("За границей", "Тип лимита: операции за границей (abroad)")
                        ]));
                    break;

                case "target_tariff":
                    groups.Add(new QuickReplyGroup(
                        SlotId: "target_tariff",
                        Title: "Тарифный план РКО",
                        Options:
                        [
                            new("СберБизнес Старт BYN", "Тариф: СберБизнес Старт BYN", "19 BYN / мес"),
                            new("СберБизнес Оптимум BYN", "Тариф: СберБизнес Оптимум BYN", "45 BYN / мес"),
                            new("ВЭД Премиум РБ", "Тариф: ВЭД Премиум РБ", "95 BYN / мес"),
                            new("Отключить страховку", "Отключить платную страховку по тарифу", "9,50 BYN / мес")
                        ]));
                    break;

                case "notification_channel":
                    groups.Add(new QuickReplyGroup(
                        SlotId: "notification_channel",
                        Title: "Канал уведомлений",
                        Options:
                        [
                            new("Push-уведомления", "Канал уведомлений: push", "Бесплатно"),
                            new("SMS-оповещения", "Канал уведомлений: sms"),
                            new("Отключить", "Отключить уведомления (none)")
                        ]));
                    break;

                case "amount":
                    groups.Add(new QuickReplyGroup(
                        SlotId: "amount",
                        Title: "Сумма",
                        Options:
                        [
                            new("20 BYN", "Сумма 20 BYN"),
                            new("50 BYN", "Сумма 50 BYN"),
                            new("100 BYN", "Сумма 100 BYN"),
                            new("200 BYN", "Сумма 200 BYN"),
                            new("500 BYN", "Сумма 500 BYN")
                        ]));
                    break;
            }
        }

        return groups;
    }

    /// <summary>
    /// Потоковая детокенизация текста LLM: фрагмент отдаётся клиенту только когда в нём нет
    /// незакрытого PII-токена (например «[CAR» ... «D_1]»), затем безопасно детокенизируется.
    /// </summary>
    private sealed class DetokenizingStreamer(
        IPiiVaultService vault,
        string sessionId,
        IReadOnlyDictionary<string, string> clientRefMap,
        Func<BankStreamEvent, ValueTask> onEvent)
    {
        private readonly StringBuilder _pending = new();
        public bool HasEmitted { get; private set; }

        public async ValueTask OnDeltaAsync(string? piece)
        {
            if (piece == null)
            {
                _pending.Clear();
                if (HasEmitted) await onEvent(new BankStreamEvent("reset", null));
                HasEmitted = false;
                return;
            }

            _pending.Append(piece);
            var text = _pending.ToString();
            var cut = text.LastIndexOf('[');
            var safeLen = cut >= 0 && text.IndexOf(']', cut) < 0 && text.Length - cut <= 32 ? cut : text.Length;
            // Не отдаём незакрытый XML <tool_call>...</tool_call>
            var xmlCut = text.LastIndexOf("<tool_call", StringComparison.OrdinalIgnoreCase);
            if (xmlCut >= 0 && text.IndexOf("</tool_call>", xmlCut, StringComparison.OrdinalIgnoreCase) < 0)
            {
                safeLen = Math.Min(safeLen, xmlCut);
            }
            // Также не разрываем технические идентификаторы acc_... / card_... / cp_... и snake_case имена тулов на границе чанка
            var tailMatch = Regex.Match(text[..safeLen], @"`?\b[a-z]+_[a-z0-9_]*$", RegexOptions.IgnoreCase);
            if (tailMatch.Success && safeLen - tailMatch.Index <= 36)
            {
                safeLen = tailMatch.Index;
            }
            if (safeLen == 0) return;

            await EmitAsync(text[..safeLen]);
            _pending.Remove(0, safeLen);
        }

        public async ValueTask FlushAsync()
        {
            if (_pending.Length == 0) return;
            await EmitAsync(_pending.ToString());
            _pending.Clear();
        }

        private async ValueTask EmitAsync(string chunk)
        {
            HasEmitted = true;
            var detokenized = vault.SafeDeTokenizeForUser(sessionId, chunk);
            await onEvent(new BankStreamEvent("delta", SanitizeTextWithRefMap(detokenized, clientRefMap)));
        }
    }
}
