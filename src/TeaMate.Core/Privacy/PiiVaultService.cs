using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TeaMate.Core.Privacy;

public sealed record PiiTokenizationResult(
    string SanitizedText,
    int TotalRedacted,
    int HardBlockedSecrets,
    Dictionary<string, int> CategoriesCount,
    List<string> SecurityWarnings);

public sealed record PiiProtectionReport(
    bool Fz152Compliant,
    int TotalItemsProtected,
    int HardBlockedSecrets,
    Dictionary<string, int> ProtectedByCategory,
    List<string> Warnings,
    string VaultEncryptionAlgorithm = "AES-256-GCM");

public interface IPiiVaultService
{
    /// <summary>
    /// Обезличивает текст для отправки во внешнюю LLM в рамках сессии.
    /// Секреты (CVV/PIN/OTP) жёстко удаляются без сохранения.
    /// Остальные ПДн шифруются AES-256-GCM и заменяются детерминированными токенами ([CARD_1], [ACCOUNT_1] и т.д.).
    /// </summary>
    PiiTokenizationResult TokenizeForLlm(string sessionId, string inputText);

    /// <summary>
    /// Регистрирует известную сущность из банковского API (например, имя контрагента или маскированную карту),
    /// чтобы LLM видела только токен, а пользователь получил безопасное отображаемое значение.
    /// </summary>
    string RegisterDisplayEntity(string sessionId, SensitiveDataCategory category, string rawOrSafeDisplayValue);

    /// <summary>
    /// Восстанавливает ТОЛЬКО безопасные отображаемые значения на выходе пользователю.
    /// Полные номера карт (PAN), паспорта, СНИЛС и секреты НИКОГДА не восстанавливаются в открытом виде.
    /// </summary>
    string SafeDeTokenizeForUser(string sessionId, string llmOutputText);

    /// <summary>
    /// Восстанавливает полный номер карты/телефона/счёта для редактирования пользователем в форме перевода
    /// и во всплывающем окне подтверждения (вызывается только сервером для UI-полей, никогда не передаётся в LLM).
    /// </summary>
    string DeTokenizeForEditableForm(string sessionId, string tokenOrText);

    /// <summary>
    /// Привязывает сессию к владельцу (clientId). Возвращает false, если сессия уже принадлежит другому клиенту.
    /// </summary>
    bool TryBindSessionOwner(string sessionId, long ownerClientId);

    /// <summary>
    /// Эфемерный предпросмотр DLP (без сохранения в общий _sessions и без доступа к чужим сессиям).
    /// </summary>
    (PiiTokenizationResult Tokenized, string SafeUserDisplay) PreviewEphemeral(string inputText);

    /// <summary>
    /// Полная очистка Vault-записей сессии (право на удаление по ст. 21 152-ФЗ).
    /// </summary>
    int PurgeSession(string sessionId);

    /// <summary>
    /// Очистка просроченных записей по TTL.
    /// </summary>
    int PurgeExpired();
}

/// <summary>
/// Локальный PII Vault (контур РФ, 152-ФЗ) с шифрованием значений AES-256-GCM, KDF PBKDF2-SHA256 и автоматическим TTL.
/// </summary>
public sealed partial class PiiVaultService : IPiiVaultService
{
    private static readonly byte[] KdfSalt = Encoding.UTF8.GetBytes("bankhack-fz152-vault-kdf-salt-v1");
    private readonly byte[] _encryptionKey;
    private readonly TimeSpan _ttl;
    private readonly ConcurrentDictionary<string, SessionVault> _sessions = new(StringComparer.Ordinal);

    [GeneratedRegex(@"(?:\[(?<tok>(?:CARD|ACCOUNT|PASSPORT|SNILS|PERSONAL_ID|INN|BIK|PHONE|EMAIL|CLIENT_FIO)_\d+)\]|(?<![A-Za-z0-9_\[])(?<tok>(?:CARD|ACCOUNT|PASSPORT|SNILS|PERSONAL_ID|INN|BIK|PHONE|EMAIL|CLIENT_FIO)_\d+)(?![A-Za-z0-9_\]]))", RegexOptions.Compiled)]
    private static partial Regex TokenPatternRegex();

    public PiiVaultService(string? base64OrPlainKey = null, TimeSpan? ttl = null)
    {
        var rawKey = base64OrPlainKey ?? Environment.GetEnvironmentVariable("PII_VAULT_ENCRYPTION_KEY");
        _encryptionKey = string.IsNullOrWhiteSpace(rawKey)
            ? RandomNumberGenerator.GetBytes(32) // эфемерный криптостойкий ключ на процесс, если переменная не задана
            : Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(rawKey), KdfSalt, 100_000, HashAlgorithmName.SHA256, 32);
        _ttl = ttl ?? TimeSpan.FromMinutes(30);
    }

    public bool TryBindSessionOwner(string sessionId, long ownerClientId)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || ownerClientId <= 0)
            return false;

        var vault = GetOrCreateSessionVault(sessionId);
        lock (vault.SyncLock)
        {
            if (vault.OwnerClientId is null)
            {
                vault.OwnerClientId = ownerClientId;
                return true;
            }
            return vault.OwnerClientId == ownerClientId;
        }
    }

    public (PiiTokenizationResult Tokenized, string SafeUserDisplay) PreviewEphemeral(string inputText)
    {
        var ephemeralSessionId = $"ephemeral-{Guid.NewGuid():N}";
        try
        {
            var tokenized = TokenizeForLlm(ephemeralSessionId, inputText);
            var safeDisplay = SafeDeTokenizeForUser(ephemeralSessionId, tokenized.SanitizedText);
            return (tokenized, safeDisplay);
        }
        finally
        {
            PurgeSession(ephemeralSessionId);
        }
    }

    public PiiTokenizationResult TokenizeForLlm(string sessionId, string inputText)
    {
        if (string.IsNullOrEmpty(inputText))
        {
            return new PiiTokenizationResult(string.Empty, 0, 0, new Dictionary<string, int>(), []);
        }

        var matches = SensitiveDataDetector.DetectAll(inputText);
        if (matches.Count == 0)
        {
            return new PiiTokenizationResult(inputText, 0, 0, new Dictionary<string, int>(), []);
        }

        var vault = GetOrCreateSessionVault(sessionId);
        var sb = new StringBuilder(inputText.Length);
        var categoriesCount = new Dictionary<string, int>(StringComparer.Ordinal);
        var warnings = new List<string>();
        int hardBlocked = 0;
        int cursor = 0;

        foreach (var match in matches)
        {
            sb.Append(inputText, cursor, match.StartIndex - cursor);

            var catName = match.Category.ToString();
            categoriesCount[catName] = categoriesCount.TryGetValue(catName, out var c) ? c + 1 : 1;

            if (match.IsHardBlockedSecret)
            {
                hardBlocked++;
                sb.Append("[REDACTED_SECRET]");
                var warning = match.Category == SensitiveDataCategory.CardCvv
                    ? "Обнаружен и заблокирован CVV/CVC-код. Никогда не передавайте защитный код карты в чат."
                    : "Обнаружен и заблокирован PIN/OTP-код или пароль. Секретные коды не передаются в AI.";
                if (!warnings.Contains(warning))
                {
                    warnings.Add(warning);
                }
            }
            else
            {
                var token = GetOrCreateToken(vault, match.Category, match.Value);
                sb.Append(token);
            }

            cursor = match.StartIndex + match.Length;
        }

        sb.Append(inputText, cursor, inputText.Length - cursor);

        return new PiiTokenizationResult(
            SanitizedText: sb.ToString(),
            TotalRedacted: matches.Count,
            HardBlockedSecrets: hardBlocked,
            CategoriesCount: categoriesCount,
            SecurityWarnings: warnings);
    }

    public string RegisterDisplayEntity(string sessionId, SensitiveDataCategory category, string rawOrSafeDisplayValue)
    {
        if (string.IsNullOrWhiteSpace(rawOrSafeDisplayValue))
            return string.Empty;

        var vault = GetOrCreateSessionVault(sessionId);
        return GetOrCreateToken(vault, category, rawOrSafeDisplayValue);
    }

    public string SafeDeTokenizeForUser(string sessionId, string llmOutputText)
    {
        if (string.IsNullOrEmpty(llmOutputText))
            return string.Empty;

        if (!_sessions.TryGetValue(sessionId, out var vault) || DateTime.UtcNow > vault.ExpiresAtUtc)
        {
            return llmOutputText;
        }

        return TokenPatternRegex().Replace(llmOutputText, m =>
        {
            var token = $"[{m.Groups["tok"].Value}]";
            if (!vault.TokenToEntry.TryGetValue(token, out var entry))
            {
                return m.Value;
            }

            var decrypted = Decrypt(entry.EncryptedValue);
            return entry.Category switch
            {
                // Критично: полный PAN, паспорт и СНИЛС никогда не раскрываются обратно в открытом виде!
                // Номер расчётного счёта (IBAN) возвращается владельцу без маскирования, чтобы он мог сверить реквизиты черновика.
                SensitiveDataCategory.CardPan => $"карта {SensitiveDataDetector.MaskCardPan(decrypted)}",
                SensitiveDataCategory.RussianPassport => "паспорт *********",
                SensitiveDataCategory.Snils => decrypted.Length == 14 && char.IsLetter(decrypted[7])
                    ? $"ид. номер **********{decrypted[^3..]}"
                    : "СНИЛС ***-***-*** **",
                // Безопасные отображаемые поля для владельца сессии
                _ => decrypted
            };
        });
    }

    public string DeTokenizeForEditableForm(string sessionId, string tokenOrText)
    {
        if (string.IsNullOrEmpty(tokenOrText))
            return string.Empty;

        if (!_sessions.TryGetValue(sessionId, out var vault) || DateTime.UtcNow > vault.ExpiresAtUtc)
        {
            return tokenOrText;
        }

        return TokenPatternRegex().Replace(tokenOrText, m =>
        {
            var token = $"[{m.Groups["tok"].Value}]";
            if (!vault.TokenToEntry.TryGetValue(token, out var entry))
            {
                // Если LLM придумала токен (например "[CARD_1]"), которого пользователь не вводил в этой сессии —
                // возвращаем пустую строку, чтобы в поле ввода формы не попадал сырой текст "[CARD_1]".
                return string.Empty;
            }
            return Decrypt(entry.EncryptedValue);
        }).Trim();
    }

    public int PurgeSession(string sessionId)
    {
        if (_sessions.TryRemove(sessionId, out var removed))
        {
            var count = removed.TokenToEntry.Count;
            removed.TokenToEntry.Clear();
            removed.ValueHashToToken.Clear();
            return count;
        }
        return 0;
    }

    public int PurgeExpired()
    {
        var now = DateTime.UtcNow;
        int purged = 0;
        foreach (var kv in _sessions)
        {
            if (now > kv.Value.ExpiresAtUtc && _sessions.TryRemove(kv.Key, out var expired))
            {
                purged += expired.TokenToEntry.Count;
            }
        }
        return purged;
    }

    private SessionVault GetOrCreateSessionVault(string sessionId)
    {
        if (_sessions.Count > 256)
        {
            PurgeExpired();
        }
        var key = string.IsNullOrWhiteSpace(sessionId) ? "default-session" : sessionId;
        var now = DateTime.UtcNow;
        var vault = _sessions.GetOrAdd(key, _ => new SessionVault(now.Add(_ttl)));
        if (now > vault.ExpiresAtUtc)
        {
            var prevOwner = vault.OwnerClientId;
            vault = new SessionVault(now.Add(_ttl)) { OwnerClientId = prevOwner };
            _sessions[key] = vault;
        }
        else
        {
            vault.ExpiresAtUtc = now.Add(_ttl);
        }
        return vault;
    }

    private string GetOrCreateToken(SessionVault vault, SensitiveDataCategory category, string rawValue)
    {
        var normalized = NormalizeValue(category, rawValue);
        var hashKey = $"{category}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))}";

        lock (vault.SyncLock)
        {
            if (vault.ValueHashToToken.TryGetValue(hashKey, out var existingToken))
            {
                return existingToken;
            }

            var prefix = GetPrefix(category, rawValue);
            var nextNum = vault.CategoryCounters.TryGetValue(category, out var cur) ? cur + 1 : 1;
            vault.CategoryCounters[category] = nextNum;

            var token = $"[{prefix}_{nextNum}]";
            var encrypted = Encrypt(rawValue);
            vault.ValueHashToToken[hashKey] = token;
            vault.TokenToEntry[token] = new VaultEntry(category, encrypted);
            return token;
        }
    }

    private static string NormalizeValue(SensitiveDataCategory category, string value) => category switch
    {
        SensitiveDataCategory.CardPan or SensitiveDataCategory.BankAccount20 or SensitiveDataCategory.Phone
            => SensitiveDataDetector.ExtractDigits(value),
        _ => value.Trim().ToLowerInvariant()
    };

    private static string GetPrefix(SensitiveDataCategory category, string rawValue) => category switch
    {
        SensitiveDataCategory.CardPan => "CARD",
        SensitiveDataCategory.BankAccount20 => "ACCOUNT",
        SensitiveDataCategory.RussianPassport => "PASSPORT",
        SensitiveDataCategory.Snils => rawValue.Length == 14 && char.IsLetter(rawValue[7]) ? "PERSONAL_ID" : "SNILS",
        SensitiveDataCategory.Inn => "INN",
        SensitiveDataCategory.Bik => "BIK",
        SensitiveDataCategory.Phone => "PHONE",
        SensitiveDataCategory.Email => "EMAIL",
        SensitiveDataCategory.FioOrIpName => "CLIENT_FIO",
        _ => "PII"
    };

    private byte[] Encrypt(string plaintext)
    {
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cipher = new byte[plainBytes.Length];

        using var aes = new AesGcm(_encryptionKey, 16);
        aes.Encrypt(nonce, plainBytes, cipher, tag);

        var combined = new byte[12 + 16 + cipher.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, 12);
        Buffer.BlockCopy(tag, 0, combined, 12, 16);
        Buffer.BlockCopy(cipher, 0, combined, 28, cipher.Length);
        return combined;
    }

    private string Decrypt(byte[] combined)
    {
        var nonce = combined.AsSpan(0, 12);
        var tag = combined.AsSpan(12, 16);
        var cipher = combined.AsSpan(28);
        var plain = new byte[cipher.Length];

        using var aes = new AesGcm(_encryptionKey, 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }

    private sealed record VaultEntry(SensitiveDataCategory Category, byte[] EncryptedValue);

    private sealed class SessionVault(DateTime expiresAtUtc)
    {
        public object SyncLock { get; } = new();
        public long? OwnerClientId { get; set; }
        public DateTime ExpiresAtUtc { get; set; } = expiresAtUtc;
        public Dictionary<SensitiveDataCategory, int> CategoryCounters { get; } = new();
        public Dictionary<string, string> ValueHashToToken { get; } = new(StringComparer.Ordinal);
        public ConcurrentDictionary<string, VaultEntry> TokenToEntry { get; } = new(StringComparer.Ordinal);
    }
}
