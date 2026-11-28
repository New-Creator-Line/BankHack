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

    [GeneratedRegex(@"`?\b(acc_main|acc_tax|acc_usd|acc_petrov_main|card_corp_1|card_corp_2|cp_romashka|cp_yandex|cp_fns|cp_stroy_opt|cp_risk_shell)\b`?", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex InternalRefLeakRegex();

    [GeneratedRegex(@"[\u2600-\u27BF]|[\uD83C-\uDBFF][\uDC00-\uDFFF]|\uFE0F", RegexOptions.Compiled)]
    private static partial Regex EmojiStripRegex();

    private static string ReplaceInternalRefsForUser(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var cleaned = EmojiStripRegex().Replace(text, string.Empty);
        return InternalRefLeakRegex().Replace(cleaned, m =>
        {
            var raw = m.Groups[1].Value.ToLowerInvariant();
            return raw switch
            {
                "acc_main" => "Основной расчётный счёт ИП",
                "acc_tax" => "Налоговая копилка (УСН)",
                "acc_usd" => "Валютный счёт ИП (USD)",
                "acc_petrov_main" => "Основной расчётный счёт ИП",
                "card_corp_1" => "Бизнес-карта Белкарт •••• 4242",
                "card_corp_2" => "Виртуальная карта Visa •••• 8819",
                "cp_romashka" => "ООО «РомашкаБел»",
                "cp_yandex" => "ООО «ЯндексБел»",
                "cp_fns" => "ГУ МФ РБ (ИМНС / ФСЗН)",
                "cp_stroy_opt" => "ООО «СтройОптСнаб»",
                "cp_risk_shell" => "ООО «Однодневка Плюс»",
                _ => m.Value
            };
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
        return acc != null ? $"{acc.Title} ({acc.MaskedNumber})" : accountRef;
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
                            new("А1", "Оператор А1", "ЕРИП · 440211"),
                            new("МТС", "Оператор МТС", "ЕРИП · МТС"),
                            new("life:)", "Оператор life:)", "ЕРИП · life:)"),
                            new("Белтелеком", "Белтелеком (ByFly)", "Интернет / телефон")
                        ]));
                    break;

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
                    var accounts = _bank.GetAccounts(clientId);
                    groups.Add(new QuickReplyGroup(
                        SlotId: "account",
                        Title: "Счёт ИП",
                        Options: accounts.Select(a => new QuickReplyOption(
                            Label: a.Title.Replace(" ИП", ""),
                            Value: $"Счёт: {a.Title}",
                            Sublabel: $"{a.Balance:N0} {a.Currency}")).ToList()));
                    break;
                }

                case "card":
                {
                    var cards = _bank.GetCards(clientId);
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
    private sealed class DetokenizingStreamer(IPiiVaultService vault, string sessionId, Func<BankStreamEvent, ValueTask> onEvent)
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
            // Также не разрываем технические идентификаторы acc_... / card_... / cp_... на границе чанка
            var tailMatch = Regex.Match(text[..safeLen], @"`?\b(?:acc|card|cp)_[a-z0-9_]*$", RegexOptions.IgnoreCase);
            if (tailMatch.Success && safeLen - tailMatch.Index <= 24)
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
            await onEvent(new BankStreamEvent("delta", ReplaceInternalRefsForUser(detokenized)));
        }
    }
}
