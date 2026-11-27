using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TeaMate.Core.Privacy;

namespace TeaMate.Core.Banking;

public sealed partial class BankAiAgent
{
    [GeneratedRegex(@"(?<!\d)(\d{1,3}(?:[\s\u00A0\u202F]\d{3})+|\d{3,})(?:[.,](\d{1,2}))?\s*(?:₽|руб(?:\.|лей|ля|ль)?|RUB)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex RubAmountRegex();

    [GeneratedRegex(@"(?<!\d)(\d+(?:[.,]\d{1,2})?)(?!\d)", RegexOptions.Compiled)]
    private static partial Regex RawNumberRegex();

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
            await onEvent(new BankStreamEvent("delta", vault.SafeDeTokenizeForUser(sessionId, chunk)));
        }
    }
}
