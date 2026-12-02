using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;

namespace TeaMate.Core.Banking;

public sealed record EripServiceItem(
    string DetailId,
    string ServiceCode,
    string Name,
    string? TreePath = null,
    string? RequiredIdentifier = null);

public sealed record EripTreeSearchResult(
    bool IsSuccess,
    string Query,
    int TotalFound,
    bool TooManyResults,
    IReadOnlyList<EripServiceItem> Items,
    string? Error = null,
    bool AcronymExpanded = false);

/// <summary>
/// Лёгкий клиент живого поиска по официальному дереву ЕРИП Беларуси (raschet.by/derevo).
/// Отправляет ТОЛЬКО обезличенное название услуги (Zero-PII), кэширует результаты на 30 минут,
/// fail-safe при таймауте или недоступности внешнего сайта.
/// </summary>
public sealed partial class EripTreeSearchService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(4)
    };

    private static readonly ConcurrentDictionary<string, (DateTime ExpiresUtc, EripTreeSearchResult Result)> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, (DateTime ExpiresUtc, string? Path)> DetailCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);

    static EripTreeSearchService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("BankHack-ERIP-Resolver/1.0");
    }

    [GeneratedRegex(@"Количество найденных услуг:\s*<b>(\d+)</b>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex CountRegex();

    [GeneratedRegex(@"data-target-id=""(\d+)""[\s\S]*?<div class=""name"">([\s\S]*?)</div>[\s\S]*?№\s*услуги:\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ItemRegex();

    [GeneratedRegex(@"<div class=""bc-item""[^>]*>[\s\S]*?<div class=""structure__inner"">([\s\S]*?)</div>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex BreadcrumbRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();

    public static EripTreeSearchResult SearchSync(string query) =>
        SearchAsync(query).GetAwaiter().GetResult();

    public static bool IsExpandableAcronym(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return false;
        return KnownAcronyms.Any(k =>
            Regex.IsMatch(query, $@"(?<!\p{{L}}){Regex.Escape(k.Acronym)}(?!\p{{L}})", RegexOptions.IgnoreCase));
    }

    public static async Task<EripTreeSearchResult> SearchAsync(string query, CancellationToken ct = default)
    {
        var normalized = NormalizeEripQuery(query);
        if (normalized.Length < 2)
        {
            return new EripTreeSearchResult(false, normalized, 0, false, [], "Запрос слишком короткий.");
        }

        if (Cache.TryGetValue(normalized, out var cached) && cached.ExpiresUtc > DateTime.UtcNow)
        {
            return cached.Result;
        }

        try
        {
            var url = $"https://raschet.by/local/ajax/tree.search.new.php?term={Uri.EscapeDataString(normalized)}";
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new EripTreeSearchResult(false, normalized, 0, false, [], $"raschet.by HTTP {(int)resp.StatusCode}");
            }

            var html = await resp.Content.ReadAsStringAsync(ct);
            int totalFound = 0;
            var countMatch = CountRegex().Match(html);
            if (countMatch.Success)
            {
                int.TryParse(countMatch.Groups[1].Value, out totalFound);
            }

            bool tooMany = html.Contains("Найдено слишком много услуг", StringComparison.OrdinalIgnoreCase);
            var items = ParseItems(html, 25);

            // Если запрос содержал аббревиатуру вуза РБ и нашлось <= 2 услуг (часто только филиал),
            // автоматически дозапрашиваем по полному названию, чтобы вернуть и головной вуз, и филиалы за 1 вызов.
            bool acronymExpanded = false;
            if (!tooMany && items.Count <= 2 && TryExpandAcronymQuery(normalized, out var expandedQuery))
            {
                acronymExpanded = true;
                var extraItems = await FetchRawItemsAsync(expandedQuery, ct);
                foreach (var ex in extraItems)
                {
                    if (!items.Any(i => string.Equals(i.ServiceCode, ex.ServiceCode, StringComparison.OrdinalIgnoreCase)))
                    {
                        items.Add(ex);
                    }
                }
                if (items.Count > totalFound) totalFound = items.Count;
            }

            if (items.Count == 0 && (tooMany || TryRewriteCompositeCityServiceQuery(normalized, out _)))
            {
                if (TryRewriteCompositeCityServiceQuery(normalized, out var compositeFallback))
                {
                    var fallbackItems = await FetchRawItemsAsync(compositeFallback, ct);
                    if (fallbackItems.Count > 0)
                    {
                        items = fallbackItems;
                        tooMany = false;
                    }
                }
            }

            if (items.Count == 0 && !tooMany)
            {
                var stripped = StripEripFillerWords(normalized);
                if (stripped.Length >= 2 && !string.Equals(stripped, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    items = await FetchRawItemsAsync(stripped, ct);
                }
            }

            if (items.Count == 0 && TryGetBuiltInMobileOperatorFallback(normalized, out var builtIn))
            {
                items = [builtIn];
                totalFound = 1;
                tooMany = false;
            }

            items = FilterRelevantItems(normalized, items);
            if (items.Count > 0)
            {
                tooMany = false;
                if (totalFound < items.Count || totalFound == 0) totalFound = items.Count;
            }

            // Для компактного набора 1..6 топ-результатов параллельно подтягиваем хлебные крошки дерева ЕРИП
            if (items.Count >= 1)
            {
                var pathLimit = Math.Min(items.Count, 6);
                var toHydrate = items.Take(pathLimit)
                    .Where(i => !string.Equals(i.DetailId, i.ServiceCode, StringComparison.Ordinal))
                    .ToList();
                if (toHydrate.Count > 0)
                {
                    var pathTasks = toHydrate.Select(it => FetchTreePathAsync(it.DetailId, ct)).ToArray();
                    var paths = await Task.WhenAll(pathTasks);
                    for (int k = 0; k < toHydrate.Count; k++)
                    {
                        if (!string.IsNullOrWhiteSpace(paths[k]))
                        {
                            var idx = items.FindIndex(x => x.DetailId == toHydrate[k].DetailId && x.ServiceCode == toHydrate[k].ServiceCode);
                            if (idx >= 0)
                            {
                                items[idx] = items[idx] with
                                {
                                    TreePath = paths[k],
                                    RequiredIdentifier = ResolveRequiredIdentifier(paths[k], items[idx].Name)
                                };
                            }
                        }
                    }
                    items = FilterRelevantItems(normalized, items);
                }
            }

            if (totalFound == 0) totalFound = items.Count;
            var result = new EripTreeSearchResult(true, normalized, totalFound, tooMany, items, AcronymExpanded: acronymExpanded);
            if (Cache.Count > 512) Cache.Clear();
            Cache[normalized] = (DateTime.UtcNow + CacheTtl, result);
            return result;
        }
        catch (Exception ex)
        {
            if (TryGetBuiltInMobileOperatorFallback(normalized, out var builtIn))
            {
                return new EripTreeSearchResult(true, normalized, 1, false, [builtIn]);
            }
            return new EripTreeSearchResult(false, normalized, 0, false, [], ex.Message);
        }
    }

    public static List<EripServiceItem> FilterRelevantItems(string originalQuery, IReadOnlyList<EripServiceItem> items)
    {
        if (items.Count == 0) return [];

        var list = items
            .GroupBy(i => i.ServiceCode, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        var q = NormalizeEripQuery(originalQuery);

        // 1. Точность коротких кириллических аббревиатур: запрос "БГУ" не должен возвращать только "БГУИР"/"БГУФК"/"БГУКИ"
        var queryAcronyms = Regex.Matches(q, @"(?<!\p{L})[А-ЯЁ]{2,5}(?!\p{L})")
            .Select(m => m.Value)
            .Where(a => a is not ("ЕРИП" or "РБ" or "МВД" or "ГАИ"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var acr in queryAcronyms)
        {
            var expansion = KnownAcronyms
                .FirstOrDefault(k => string.Equals(k.Acronym, acr, StringComparison.OrdinalIgnoreCase))
                .Expansion;
            var expWords = string.IsNullOrWhiteSpace(expansion)
                ? Array.Empty<string>()
                : expansion.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            var exactOnly = list.Where(item =>
            {
                var text = $"{item.Name} {item.TreePath}";
                if (Regex.IsMatch(text, $@"(?<!\p{{L}}){Regex.Escape(acr)}(?!\p{{L}})", RegexOptions.IgnoreCase))
                    return true;

                if (expWords.Length > 0 && expWords.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)))
                {
                    bool hasLongerCompetingAcronym = Regex.IsMatch(text, $@"(?<!\p{{L}}){Regex.Escape(acr)}[А-ЯЁ]+(?!\p{{L}})");
                    return !hasLongerCompetingAcronym;
                }
                return false;
            }).ToList();

            if (exactOnly.Count > 0)
                list = exactOnly;
        }

        // 2. Ключевые организации/бренды в запросе должны жёстко совпадать (убирает сторонние водоканалы/мебель и т.п.)
        var orgAnchors = new[] { "Минскводоканал", "Белтелеком", "byfly", "Белтехосмотр", "Минскэнерго" };
        foreach (var anchor in orgAnchors)
        {
            if (q.Contains(anchor, StringComparison.OrdinalIgnoreCase))
            {
                var anchored = list.Where(i =>
                    $"{i.Name} {i.TreePath}".Contains(anchor, StringComparison.OrdinalIgnoreCase)).ToList();
                if (anchored.Count > 0)
                    list = anchored;
            }
        }

        // 3. Если в запросе есть город (например, Минск / Минске) — поднимаем/оставляем минские услуги
        if (Regex.IsMatch(q, @"(?<!\p{L})минск\w*(?!\p{L})", RegexOptions.IgnoreCase))
        {
            var minskOnly = list.Where(i =>
                Regex.IsMatch($"{i.Name} {i.TreePath}", @"минск", RegexOptions.IgnoreCase)).ToList();
            if (minskOnly.Count > 0)
                list = minskOnly;
        }

        // 4. Ранжирование для B2B: (юр. лица и ИП) и более короткие точные совпадения выше
        return list
            .OrderByDescending(i => i.Name.Contains("юр. лиц", StringComparison.OrdinalIgnoreCase) || i.Name.Contains("ип", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(i => Regex.IsMatch(i.Name, @"минск", RegexOptions.IgnoreCase))
            .ThenBy(i => i.Name.Length)
            .ToList();
    }

    private static string NormalizeEripQuery(string? raw)
    {
        var n = (raw ?? string.Empty).Trim();
        n = Regex.Replace(n, @"(?<![А-ЯЁа-яёA-Za-z])А1(?![А-ЯЁа-яёA-Za-z0-9])", "A1", RegexOptions.IgnoreCase);
        n = Regex.Replace(n, @"(?<!\p{L})белгостехосмотр\w*(?!\p{L})", "Белтехосмотр", RegexOptions.IgnoreCase);
        if (n.Contains("Белтехосмотр", StringComparison.OrdinalIgnoreCase))
        {
            n = Regex.Replace(n, @"(?<!\p{L})техосмотр\w*(?!\p{L})", " ", RegexOptions.IgnoreCase);
        }
        return Regex.Replace(n, @"\s+", " ").Trim();
    }

    private static bool TryRewriteCompositeCityServiceQuery(string query, out string rewritten)
    {
        if (query.Contains("минскводоканал", StringComparison.OrdinalIgnoreCase))
        {
            rewritten = "водоканал Минск";
            return true;
        }
        if (Regex.IsMatch(query, @"(?i)паспорт\w*") && Regex.IsMatch(query, @"(?i)фрунзенск\w*"))
        {
            rewritten = "паспорт Фрунзенский";
            return true;
        }
        rewritten = string.Empty;
        return false;
    }

    private static List<EripServiceItem> ParseItems(string html, int maxCount)
    {
        var list = new List<EripServiceItem>();
        foreach (Match m in ItemRegex().Matches(html))
        {
            var detailId = m.Groups[1].Value.Trim();
            var name = CleanHtml(m.Groups[2].Value);
            var code = m.Groups[3].Value.Trim();
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(code))
            {
                list.Add(new EripServiceItem(detailId, code, name, RequiredIdentifier: ResolveRequiredIdentifier(null, name)));
            }
            if (list.Count >= maxCount) break;
        }
        return list;
    }

    private static string StripEripFillerWords(string query)
    {
        var cleaned = Regex.Replace(
            query,
            @"(?<!\p{L})(?:за|в|на|по|для|о|об|от|из|оплата|оплату|оплатить|пополнение|пополнить|связи|связь|мобильной|мобильную|мобильный|телефона|телефон|баланса|баланс|услуги|услуг|услугу|ерип|счёта|счета|коммунальные|коммунальных|госпошлина|госпошлину|госпошлины|интернет|интернета|выдача|выдачу|замена|замену|обмен|район|района|г\.)(?!\p{L})",
            " ",
            RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"(?<!\p{L})паспорта(?!\p{L})", "паспорт", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"(?<!\p{L})общежития(?!\p{L})", "общежитие", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"(?<!\p{L})обучения(?!\p{L})", "обучение", RegexOptions.IgnoreCase);
        return Regex.Replace(cleaned, @"\s+", " ").Trim();
    }

    private static bool TryGetBuiltInMobileOperatorFallback(string query, out EripServiceItem item)
    {
        var stripped = StripEripFillerWords(query).ToLowerInvariant();
        if (Regex.IsMatch(stripped, @"(?<!\p{L})(?:a1|а1|velcom)(?!\p{L})", RegexOptions.IgnoreCase))
        {
            item = new EripServiceItem("440211", "440211", "A1 (Мобильная связь)", "Мобильная связь -> A1", "Номер мобильного телефона (+375...)");
            return true;
        }
        if (Regex.IsMatch(stripped, @"(?<!\p{L})(?:мтс|mts)(?!\p{L})", RegexOptions.IgnoreCase))
        {
            item = new EripServiceItem("393931", "393931", "МТС (Мобильная связь)", "Мобильная связь -> МТС", "Номер мобильного телефона (+375...)");
            return true;
        }
        if (Regex.IsMatch(stripped, @"(?:life:?\)|лайф)", RegexOptions.IgnoreCase) || Regex.IsMatch(stripped, @"(?<!\p{L})life(?!\p{L})", RegexOptions.IgnoreCase))
        {
            item = new EripServiceItem("4417781", "4417781", "life:) (Мобильная связь)", "Мобильная связь -> life:)", "Номер мобильного телефона (+375...)");
            return true;
        }
        item = null!;
        return false;
    }

    private static readonly (string Acronym, string Expansion)[] KnownAcronyms =
    [
        ("БГУИР", "информатики радиоэлектроники"),
        ("БНТУ", "национальный технический университет"),
        ("БГЭУ", "государственный экономический университет"),
        ("БГМУ", "государственный медицинский университет"),
        ("БГТУ", "государственный технологический университет"),
        ("БГПУ", "государственный педагогический университет"),
        ("МГЛУ", "лингвистический университет"),
        ("БГУ", "Белорусский государственный университет")
    ];

    private static bool TryExpandAcronymQuery(string query, out string expanded)
    {
        foreach (var (acr, exp) in KnownAcronyms)
        {
            if (Regex.IsMatch(query, $@"(?<!\p{{L}}){acr}(?!\p{{L}})", RegexOptions.IgnoreCase))
            {
                var replaced = Regex.Replace(query, $@"(?<!\p{{L}}){acr}(?!\p{{L}})", exp, RegexOptions.IgnoreCase);
                replaced = Regex.Replace(replaced, @"(?<!\p{L})минск\w*(?!\p{L})", "", RegexOptions.IgnoreCase);
                expanded = Regex.Replace(replaced, @"\s+", " ").Trim();
                return !string.IsNullOrWhiteSpace(expanded) && !string.Equals(expanded, query, StringComparison.OrdinalIgnoreCase);
            }
        }
        expanded = string.Empty;
        return false;
    }

    private static async Task<List<EripServiceItem>> FetchRawItemsAsync(string query, CancellationToken ct)
    {
        var list = new List<EripServiceItem>();
        try
        {
            var url = $"https://raschet.by/local/ajax/tree.search.new.php?term={Uri.EscapeDataString(query)}";
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return list;

            var html = await resp.Content.ReadAsStringAsync(ct);
            foreach (Match m in ItemRegex().Matches(html))
            {
                var detailId = m.Groups[1].Value.Trim();
                var name = CleanHtml(m.Groups[2].Value);
                var code = m.Groups[3].Value.Trim();
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(code))
                {
                    list.Add(new EripServiceItem(detailId, code, name, RequiredIdentifier: ResolveRequiredIdentifier(null, name)));
                }
                if (list.Count >= 6) break;
            }
        }
        catch { }
        return list;
    }

    private static async Task<string?> FetchTreePathAsync(string detailId, CancellationToken ct)
    {
        if (DetailCache.TryGetValue(detailId, out var cached) && cached.ExpiresUtc > DateTime.UtcNow)
        {
            return cached.Path;
        }

        try
        {
            var html = await Http.GetStringAsync($"https://raschet.by/derevo/?detailId={Uri.EscapeDataString(detailId)}", ct);
            var parts = new List<string>();
            foreach (Match m in BreadcrumbRegex().Matches(html))
            {
                var text = CleanHtml(m.Groups[1].Value);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    parts.Add(text);
                }
            }

            var path = parts.Count > 0 ? string.Join(" -> ", parts) : null;
            if (DetailCache.Count > 512) DetailCache.Clear();
            DetailCache[detailId] = (DateTime.UtcNow + CacheTtl, path);
            return path;
        }
        catch
        {
            return null;
        }
    }

    public static string ResolveRequiredIdentifier(string? treePath, string? serviceName)
    {
        var text = $"{treePath} {serviceName}".ToLowerInvariant();
        if (text.Contains("штраф"))
            return "Номер постановления или регистрационный номер правонарушения";
        if (text.Contains("гаи") || text.Contains("мвд") || text.Contains("паспорт") || text.Contains("гражданство и миграция") || text.Contains("водительское удостоверение"))
            return "Идентификационный номер паспорта (14 символов)";
        if (text.Contains("техосмотр"))
            return "Регистрационный знак (госномер) ТС";
        if (text.Contains("высшее образование") || text.Contains("среднее специальное") || text.Contains("универ") || text.Contains("колледж") || text.Contains("институт") || text.Contains("обучен") || text.Contains("общежит"))
            return "Номер студенческого билета или договора";
        if (text.Contains("детск") || text.Contains("дошкольн") || text.Contains("школ") || text.Contains("гимназ"))
            return "Лицевой счёт ребёнка / учащегося";
        if (text.Contains("мобильн") || text.Contains("а1") || text.Contains("мтс") || text.Contains("life"))
            return "Номер мобильного телефона (+375...)";
        if (text.Contains("интернет") || text.Contains("белтелеком") || text.Contains("byfly") || text.Contains("телевидение"))
            return "Номер договора или лицевой счёт";
        if (text.Contains("налог") || text.Contains("фсзн") || text.Contains("имнс"))
            return "УНП плательщика (9 цифр)";
        if (text.Contains("коммунал") || text.Contains("жкх") || text.Contains("жэс") || text.Contains("водоканал") || text.Contains("энерго") || text.Contains("домофон"))
            return "Лицевой счёт плательщика";
        return "Лицевой счёт / номер договора / идентификатор плательщика";
    }

    private static string CleanHtml(string raw)
    {
        var noTags = HtmlTagRegex().Replace(raw, " ");
        var decoded = WebUtility.HtmlDecode(noTags);
        return Regex.Replace(decoded, @"\s+", " ").Trim();
    }
}
