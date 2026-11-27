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

    // 2. Расчётный / корреспондентский / казначейский счёт РФ (20 цифр, начинается с 401-409 / 301-302 / 423 / 426, допускаются пробелы/дефисы)
    [GeneratedRegex(@"(?<!\d)(?:40[1-9]|30[12]|42[36])(?:[ -]?\d){17}(?!\d)", RegexOptions.Compiled)]
    private static partial Regex BankAccount20Regex();

    // 3. Кандидаты на номер банковской карты (13-19 цифр с опциональными пробелами/дефисами/точками/подчёркиваниями)
    [GeneratedRegex(@"(?<!\d)\d(?:[ \-._]?\d){12,18}(?!\d)", RegexOptions.Compiled)]
    private static partial Regex CardCandidateRegex();

    // 4. Паспорт РФ (серия 4 цифры + номер 6 цифр) с контекстом (в т.ч. слитно 10 цифр) или явным форматом с разделителем
    [GeneratedRegex(@"(?i)(?:паспорт[а-я]*\s*(?:рф\s*)?(?:серия\s*(?:и\s*номер\s*)?)?[:№#-]?\s*(?:\d{2}\s?\d{2}[\s-]?\d{6}|\d{10})\b|\b\d{2}\s?\d{2}\s+\d{6}\b|\b\d{4}[-\s]\d{6}\b)", RegexOptions.Compiled)]
    private static partial Regex PassportRegex();

    // 5. СНИЛС (XXX-XXX-XXX XX или слитно 11 цифр с контекстом «СНИЛС»)
    [GeneratedRegex(@"(?i)(?:(?<!\d)\d{3}-\d{3}-\d{3}[\s-]\d{2}(?!\d)|\bснилс\s*[:№#-]?\s*\d{11}\b)", RegexOptions.Compiled)]
    private static partial Regex SnilsRegex();

    // 6. ИНН (10 или 12 цифр с контекстом)
    [GeneratedRegex(@"(?i)\b(?:инн|inn)\s*[:№#-]?\s*(\d{10}|\d{12})\b", RegexOptions.Compiled)]
    private static partial Regex InnRegex();

    // 7. БИК (9 цифр, начинается с 04)
    [GeneratedRegex(@"(?i)\b(?:бик|bik)\s*[:№#-]?\s*(04\d{7})\b", RegexOptions.Compiled)]
    private static partial Regex BikRegex();

    // 8. Номер телефона (РФ +7/8, Беларусь +375, СНГ)
    [GeneratedRegex(@"(?<!\d)(?:(?:\+7|8)[\s\-]?\(?\d{3}\)?[\s\-]?\d{3}[\s\-]?\d{2}[\s\-]?\d{2}|\+(?:375|380|99[2-8]|37[0-4])[\s\-]?\(?\d{2,3}\)?[\s\-]?\d{3}[\s\-]?\d{2}[\s\-]?\d{2})(?!\d)", RegexOptions.Compiled)]
    private static partial Regex PhoneRegex();

    // 9. Email
    [GeneratedRegex(@"\b[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}\b", RegexOptions.Compiled)]
    private static partial Regex EmailRegex();

    // 10. ФИО / ИП (например: «ИП Смирнов Алексей Сергеевич» или «Иванов Иван Иванович»; точные суффиксы отчеств без ложных срабатываний)
    [GeneratedRegex(@"\b(?:ИП\s+)?[А-ЯЁ][а-яё]{1,25}\s+[А-ЯЁ][а-яё]{1,25}\s+[А-ЯЁ][а-яё]{2,25}(?:ович|евич|ич|овна|евна|ична|инична|оглы|кызы)\b", RegexOptions.Compiled)]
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

        foreach (Match m in CardCandidateRegex().Matches(text))
        {
            var digits = ExtractDigits(m.Value);
            // Принимаем 16-значные номера карт с типичными банковскими префиксами (2..6: МИР, Visa, MC, Maestro, UnionPay)
            // даже если пользователь ввёл тестовый/произвольный 16-значный номер без контрольной суммы Луна,
            // либо 13..19 цифр, прошедшие проверку Луна.
            bool isSixteenDigitCard = digits.Length == 16 && digits[0] is >= '2' and <= '6';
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
        AddMatches(rawMatches, InnRegex(), text, SensitiveDataCategory.Inn, isHardBlocked: false);
        AddMatches(rawMatches, BikRegex(), text, SensitiveDataCategory.Bik, isHardBlocked: false);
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
        if (digits.Length < 4) return "••••";
        return $"•••• {digits[^4..]}";
    }

    public static string MaskAccount20(string rawAccount)
    {
        var digits = ExtractDigits(rawAccount);
        if (digits.Length < 8) return "••••";
        return $"{digits[..5]}•••••••••••{digits[^4..]}";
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
