using System.Text.RegularExpressions;

namespace TeaMate.Core.Privacy;

public enum SensitiveDataCategory
{
    CardPan,
    CardCvv,
    SecretPinOrOtp,
    BankAccount20,
    RussianPassport,
    Snils,
    Inn,
    Bik,
    Phone,
    Email,
    FioOrIpName
}

public sealed record SensitiveMatch(
    SensitiveDataCategory Category,
    string Value,
    int StartIndex,
    int Length,
    bool IsHardBlockedSecret);

/// <summary>
/// Детектор персональных данных (152-ФЗ) и платёжных реквизитов (PCI DSS / банковская тайна).
/// Проверяет номера карт по алгоритму Луна (Luhn), жёстко блокирует CVV/PIN/OTP,
/// выявляет 20-значные банковские счета, паспорта РФ, СНИЛС, ИНН, БИК, телефоны, email и ФИО.
/// </summary>
public static partial class SensitiveDataDetector
{
    // 1. CVV / CVC / PIN / OTP с контекстным маркером — всегда HARD REDACT (не сохраняется даже в Vault)
    [GeneratedRegex(@"(?i)(?:\b(?:cvv2?|cvc2?|security\s*code|код\s*безопасности|код\s*(?:с|на)\s*обороте|код\s*карты|три\s*цифры\s*(?:на\s*обороте|сзади)))\s*[:=\-#]?\s*(\d{3,4})\b", RegexOptions.Compiled)]
    private static partial Regex CvvRegex();

    [GeneratedRegex(@"(?i)\b(?:pin(?:-?код)?|пин(?:-?код)?|otp|смс-?код|код\s*из\s*смс|пароль|password)\s*[:=\-#]?\s*([A-Za-z0-9]{4,12})\b", RegexOptions.Compiled)]
    private static partial Regex PinOrOtpRegex();

    // 2. Белорусский IBAN (BY + 2 контрольные цифры + 4 символа кода банка + 20 символов счёта) или 20-значный счёт
    [GeneratedRegex(@"(?:(?i)\bBY\d{2}[A-Z0-9]{4}\d{4}[A-Z0-9]{16}\b|(?<!\d)(?:40[1-9]|30[12]|42[36])(?:[ -]?\d){17}(?!\d))", RegexOptions.Compiled)]
    private static partial Regex BankAccount20Regex();

    // 3. Кандидаты на номер банковской карты (13-19 цифр с опциональными пробелами/дефисами/точками/подчёркиваниями)
    [GeneratedRegex(@"(?<![A-Za-z0-9])\d(?:[ \-._]?\d){12,18}(?![A-Za-z0-9])", RegexOptions.Compiled)]
    private static partial Regex CardCandidateRegex();

    // Технические UUID (intent_id / draft_id / trace_id) — не являются номерами карт
    [GeneratedRegex(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b", RegexOptions.Compiled)]
    private static partial Regex UuidRegex();

    // 4. Паспорт РБ (серия AB/BM/HB/KH/MP/MC/KB/PP + 7 цифр), паспорт РФ (4 + 6 цифр) и MRZ-строки паспорта (ICAO 9303)
    [GeneratedRegex(@"(?i)(?:P<[A-Z]{3}[A-Z<]{10,44}|[A-Z0-9<]{9}\d[A-Z]{3}\d{7}[MF<]\d{7}[A-Z0-9<]{10,20}|паспорт[а-я]*\s*(?:рб|рф)?\s*(?:серия\s*(?:и\s*номер\s*)?)?[:№#-]?\s*(?:[A-ZА-Я]{2}\s?\d{7}|\d{2}\s?\d{2}[\s-]?\d{6}|\d{10})\b|\b(?:AB|BM|HB|KH|MP|MC|KB|PP)\d{7}\b|\b\d{2}\s?\d{2}\s+\d{6}\b|\b\d{4}[-\s]\d{6}\b)", RegexOptions.Compiled)]
    private static partial Regex PassportRegex();

    // 5. Идентификационный номер гражданина РБ / СНИЛС
    [GeneratedRegex(@"(?i)(?:(?<!\d)\d{3}-\d{3}-\d{3}[\s-]\d{2}(?!\d)|\bснилс\s*[:№#-]?\s*\d{11}\b|\b\d{7}[A-Z]\d{3}(?:PB|BA|BI)\d\b)", RegexOptions.Compiled)]
    private static partial Regex SnilsRegex();

    // 6. УНП РБ (9 цифр) или ИНН (10/12 цифр) с контекстом (в т.ч. Markdown **УНП:**, unp=..., JSON-поля "unp"/"inn" и EAV PAYDOCBY)
    [GeneratedRegex(@"(?i)(?:\b(?:унп|unp|инн|inn)\b(?!\\?""\s*:)[*_`""']*\s*[:№#=\-]\s*[*_`""']*\s*|\b(?:унп|unp|инн|inn)\b[*_`""']*\s+[*_`""']*)(\d{9}|\d{10}|\d{12})\b", RegexOptions.Compiled)]
    private static partial Regex InnRegex();

    [GeneratedRegex(@"(?i)\\?""(?:[a-z0-9_]*_)?(?:unp|inn|tax_id)\\?""\s*:\s*\\?""(\d{9}|\d{10}|\d{12})\\?""", RegexOptions.Compiled)]
    private static partial Regex JsonUnpRegex();

    [GeneratedRegex(@"(?i)\\?""enumName\\?""\s*:\s*\\?""(?:COMMON_COLUMNS_CUSTOMER_UNP|COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER)\\?""\s*,\s*\\?""value\\?""\s*:\s*\\?""(\d{9}|\d{10}|\d{12})\\?""", RegexOptions.Compiled)]
    private static partial Regex EavUnpRegex();

    [GeneratedRegex(@"(?i)\\?""chiefPhone\\?""\s*:\s*\\?""(375\d{9})\\?""", RegexOptions.Compiled)]
    private static partial Regex ChiefPhoneJsonRegex();

    // 7. БИК банка РБ (SWIFT/BIC 8-11 символов, например ALFABY2X, AKBBBY2X) или 9-значный БИК
    [GeneratedRegex(@"(?i)\\?""(?:[a-z0-9_]*_)?(?:bic|bik)\\?""\s*:\s*\\?""(04\d{7}|[A-Z]{4}BY[A-Z0-9]{2,5})\\?""", RegexOptions.Compiled)]
    private static partial Regex JsonBikRegex();

    [GeneratedRegex(@"(?i)(?:\b(?:бик|bik|bic)\b(?!\\?""\s*:)[*_`""']*\s*[:№#=\-]\s*[*_`""']*\s*|\b(?:бик|bik|bic)\b[*_`""']*\s+[*_`""']*)(04\d{7}|[A-Z]{4}BY[A-Z0-9]{2,5})\b", RegexOptions.Compiled)]
    private static partial Regex BikRegex();

    // 8. Номер телефона (Беларусь +375 и национальный формат 8 (029|033|044|025|017) XXX-XX-XX, РФ +7/8, СНГ)
    // Границы (?<![A-Za-z0-9]) / (?![A-Za-z0-9]) исключают ложные срабатывания на буквенно-цифровые ID и hex-токены
    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:8[\s\-]?\(?0(?:29|33|44|25|17|15|16|21|22|23)\)?[\s\-]?\d{3}[\s\-]?\d{2}[\s\-]?\d{2}|(?:\+7|8)[\s\-]?\(?\d{3}\)?[\s\-]?\d{3}[\s\-]?\d{2}[\s\-]?\d{2}|\+(?:375|380|99[2-8]|37[0-4])[\s\-]?\(?\d{2,3}\)?[\s\-]?\d{3}[\s\-]?\d{2}[\s\-]?\d{2})(?![A-Za-z0-9])", RegexOptions.Compiled)]
    private static partial Regex PhoneRegex();

    // 9. Email
    [GeneratedRegex(@"\b[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}\b", RegexOptions.Compiled)]
    private static partial Regex EmailRegex();

    // 10. ФИО / ИП (полное ФИО или сокращённое с маркером «ИП Фамилия И.О.»)
    [GeneratedRegex(@"(?:\b(?:ИП\s+)?[А-ЯЁ][а-яё]{1,25}\s+[А-ЯЁ][а-яё]{1,25}\s+[А-ЯЁ][а-яё]{2,25}(?:ович|евич|ич|овна|евна|ична|инична|оглы|кызы)\b|\bИП\s+[А-ЯЁ][а-яё]{1,25}\s+[А-ЯЁ]\.\s*[А-ЯЁ]\.)", RegexOptions.Compiled)]
    private static partial Regex FioRegex();

    public static List<SensitiveMatch> DetectAll(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var rawMatches = new List<SensitiveMatch>();

        // Порядок приоритета: от самых критичных секретов и длинных реквизитов к более коротким
        AddMatches(rawMatches, CvvRegex(), text, SensitiveDataCategory.CardCvv, isHardBlocked: true);
        AddMatches(rawMatches, PinOrOtpRegex(), text, SensitiveDataCategory.SecretPinOrOtp, isHardBlocked: true);
        AddMatches(rawMatches, BankAccount20Regex(), text, SensitiveDataCategory.BankAccount20, isHardBlocked: false);

        List<(int Start, int End)>? uuidSpans = null;
        foreach (Match um in UuidRegex().Matches(text))
        {
            uuidSpans ??= [];
            uuidSpans.Add((um.Index, um.Index + um.Length));
        }

        foreach (Match m in CardCandidateRegex().Matches(text))
        {
            if (uuidSpans != null && uuidSpans.Any(u => m.Index >= u.Start && m.Index + m.Length <= u.End))
                continue;

            var digits = ExtractDigits(m.Value);
            // Принимаем любой 16-значный номер карты (даже если пользователь ввёл тестовый/рандомный номер вроде 1234432112344242),
            // либо 13..19 цифр, прошедшие проверку Луна.
            bool isSixteenDigitCard = digits.Length == 16;
            if ((digits.Length is >= 13 and <= 19 && IsValidLuhn(digits)) || isSixteenDigitCard)
            {
                rawMatches.Add(new SensitiveMatch(
                    SensitiveDataCategory.CardPan,
                    m.Value,
                    m.Index,
                    m.Length,
                    IsHardBlockedSecret: false));
            }
        }

        AddMatches(rawMatches, SnilsRegex(), text, SensitiveDataCategory.Snils, isHardBlocked: false);
        AddMatches(rawMatches, PassportRegex(), text, SensitiveDataCategory.RussianPassport, isHardBlocked: false);
        AddGroupMatches(rawMatches, EavUnpRegex(), text, SensitiveDataCategory.Inn, groupIndex: 1);
        AddGroupMatches(rawMatches, JsonUnpRegex(), text, SensitiveDataCategory.Inn, groupIndex: 1);
        AddGroupMatches(rawMatches, InnRegex(), text, SensitiveDataCategory.Inn, groupIndex: 1);
        AddGroupMatches(rawMatches, JsonBikRegex(), text, SensitiveDataCategory.Bik, groupIndex: 1);
        AddGroupMatches(rawMatches, BikRegex(), text, SensitiveDataCategory.Bik, groupIndex: 1);
        AddGroupMatches(rawMatches, ChiefPhoneJsonRegex(), text, SensitiveDataCategory.Phone, groupIndex: 1);
        AddMatches(rawMatches, PhoneRegex(), text, SensitiveDataCategory.Phone, isHardBlocked: false);
        AddMatches(rawMatches, EmailRegex(), text, SensitiveDataCategory.Email, isHardBlocked: false);
        AddMatches(rawMatches, FioRegex(), text, SensitiveDataCategory.FioOrIpName, isHardBlocked: false);

        // Разрешаем пересечения: приоритет более раннему/длинному совпадению
        var ordered = rawMatches
            .OrderBy(m => m.StartIndex)
            .ThenByDescending(m => m.IsHardBlockedSecret)
            .ThenByDescending(m => m.Length)
            .ToList();

        var resolved = new List<SensitiveMatch>(ordered.Count);
        int lastEnd = -1;
        foreach (var match in ordered)
        {
            if (match.StartIndex >= lastEnd)
            {
                resolved.Add(match);
                lastEnd = match.StartIndex + match.Length;
            }
        }

        return resolved;
    }

    /// <summary>
    /// Быстрая проверка для fail-closed Outbound DLP Guard: содержит ли строка любые сырые ПДн/реквизиты (152-ФЗ).
    /// </summary>
    public static List<SensitiveMatch> DetectCriticalLeaks(string text)
    {
        return DetectAll(text);
    }

    public static bool IsValidLuhn(string digitsOnly)
    {
        if (string.IsNullOrEmpty(digitsOnly) || digitsOnly.Length < 13 || digitsOnly.Length > 19)
            return false;

        int sum = 0;
        bool alternate = false;
        for (int i = digitsOnly.Length - 1; i >= 0; i--)
        {
            char ch = digitsOnly[i];
            if (ch < '0' || ch > '9') return false;
            int n = ch - '0';
            if (alternate)
            {
                n *= 2;
                if (n > 9) n -= 9;
            }
            sum += n;
            alternate = !alternate;
        }
        return sum % 10 == 0;
    }

    public static string ExtractDigits(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        Span<char> buffer = stackalloc char[input.Length];
        int pos = 0;
        foreach (var c in input)
        {
            if (c is >= '0' and <= '9')
            {
                buffer[pos++] = c;
            }
        }
        return new string(buffer[..pos]);
    }

    public static string MaskCardPan(string rawPan)
    {
        var digits = ExtractDigits(rawPan);
        if (digits.Length < 4) return "****";
        return $"**** {digits[^4..]}";
    }

    public static string MaskAccount20(string rawAccount)
    {
        var trimmed = rawAccount?.Trim() ?? string.Empty;
        if (trimmed.StartsWith("BY", StringComparison.OrdinalIgnoreCase) && trimmed.Length >= 10)
            return $"{trimmed[..5].ToUpperInvariant()}***********{trimmed[^4..]}";

        var digits = ExtractDigits(trimmed);
        if (digits.Length < 8) return "****";
        return $"{digits[..5]}***********{digits[^4..]}";
    }

    private static void AddGroupMatches(
        List<SensitiveMatch> target,
        Regex regex,
        string text,
        SensitiveDataCategory category,
        int groupIndex)
    {
        foreach (Match m in regex.Matches(text))
        {
            if (m.Success && m.Groups.Count > groupIndex && m.Groups[groupIndex].Length > 0)
            {
                var g = m.Groups[groupIndex];
                target.Add(new SensitiveMatch(category, g.Value, g.Index, g.Length, IsHardBlockedSecret: false));
            }
        }
    }

    private static void AddMatches(
        List<SensitiveMatch> target,
        Regex regex,
        string text,
        SensitiveDataCategory category,
        bool isHardBlocked)
    {
        foreach (Match m in regex.Matches(text))
        {
            if (m.Success && m.Length > 0)
            {
                target.Add(new SensitiveMatch(category, m.Value, m.Index, m.Length, isHardBlocked));
            }
        }
    }
}
