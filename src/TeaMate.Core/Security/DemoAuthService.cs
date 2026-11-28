using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TeaMate.Core.Security;

public sealed record DemoUser(long ClientId, string Login, string DisplayName, string Role);

public sealed record AuthTokenClaims(long ClientId, string Role, DateTime ExpiresAtUtc);

public sealed record LoginResult(
    bool IsSuccess,
    string? AccessToken = null,
    DateTime? ExpiresAtUtc = null,
    DemoUser? User = null,
    string? ErrorCode = null,
    string? ErrorMessage = null);

/// <summary>
/// Минимальная аутентификация прототипа: вход по логину/паролю демо-пользователей и подписанный HMAC-SHA256 токен доступа.
/// clientId берётся ТОЛЬКО из проверенного токена (никаких client_id из тела запроса или заголовков).
/// Пароли хранятся в виде PBKDF2-хешей, после 5 неудачных попыток логин блокируется на 5 минут.
/// </summary>
public sealed class DemoAuthService
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(8);

    private readonly byte[] _signingKey;
    private readonly Dictionary<string, (DemoUser User, byte[] Salt, byte[] Hash)> _users = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (int Failures, DateTime LockedUntilUtc)> _failures = new(StringComparer.Ordinal);

    public DemoAuthService(string? signingSecret = null, string? demoPassword = null)
    {
        var secret = signingSecret ?? Environment.GetEnvironmentVariable("AUTH_TOKEN_SECRET");
        _signingKey = string.IsNullOrWhiteSpace(secret)
            ? RandomNumberGenerator.GetBytes(32) // без секрета токены живут только до рестарта процесса
            : SHA256.HashData(Encoding.UTF8.GetBytes(secret));

        var password = demoPassword ?? Environment.GetEnvironmentVariable("DEMO_USER_PASSWORD") ?? "Demo2026!";

        AddUser(new DemoUser(100001, "375291000001", "ИП Смирнов А.С.", "IP_Owner"), password);
        AddUser(new DemoUser(100001, "79991000001", "ИП Смирнов А.С.", "IP_Owner"), password);
        AddUser(new DemoUser(100004, "accountant@ip-smirnov.by", "Соколова О.Д. (Бухгалтер)", "Accountant"), password);
        AddUser(new DemoUser(100004, "accountant@ip-smirnov.ru", "Соколова О.Д. (Бухгалтер)", "Accountant"), password);
        AddUser(new DemoUser(200001, "375292000001", "ИП Петров Д.И.", "IP_Owner"), password);
        AddUser(new DemoUser(200001, "79992000001", "ИП Петров Д.И.", "IP_Owner"), password);
    }

    public LoginResult Login(string? login, string? password)
    {
        var key = NormalizeLogin(login);
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(password))
            return new LoginResult(false, ErrorCode: "INVALID_CREDENTIALS", ErrorMessage: "Укажите логин и пароль.");

        if (_failures.TryGetValue(key, out var f) && f.LockedUntilUtc > DateTime.UtcNow)
            return new LoginResult(false, ErrorCode: "LOGIN_LOCKED", ErrorMessage: "Слишком много неудачных попыток входа. Повторите через 5 минут.");

        if (!_users.TryGetValue(key, out var entry) || !VerifyPassword(password, entry.Salt, entry.Hash))
        {
            var failures = (_failures.TryGetValue(key, out var cur) ? cur.Failures : 0) + 1;
            var lockedUntil = failures >= MaxFailedAttempts ? DateTime.UtcNow.Add(LockoutDuration) : DateTime.MinValue;
            _failures[key] = (failures >= MaxFailedAttempts ? 0 : failures, lockedUntil);
            return new LoginResult(false, ErrorCode: "INVALID_CREDENTIALS", ErrorMessage: "Неверный логин или пароль.");
        }

        _failures.TryRemove(key, out _);
        var expires = DateTime.UtcNow.Add(TokenLifetime);
        return new LoginResult(true, IssueToken(entry.User.ClientId, entry.User.Role, expires), expires, entry.User);
    }

    public string IssueToken(long clientId, string role, DateTime expiresAtUtc)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { cid = clientId, role, exp = new DateTimeOffset(expiresAtUtc).ToUnixTimeSeconds() });
        var body = Base64Url(payload);
        var sig = Base64Url(HMACSHA256.HashData(_signingKey, Encoding.ASCII.GetBytes(body)));
        return $"v1.{body}.{sig}";
    }

    public bool TryValidateToken(string? token, out AuthTokenClaims? claims)
    {
        claims = null;
        if (string.IsNullOrWhiteSpace(token)) return false;
        var parts = token.Split('.');
        if (parts.Length != 3 || parts[0] != "v1") return false;

        try
        {
            var expected = HMACSHA256.HashData(_signingKey, Encoding.ASCII.GetBytes(parts[1]));
            var provided = FromBase64Url(parts[2]);
            if (!CryptographicOperations.FixedTimeEquals(expected, provided)) return false;

            using var doc = JsonDocument.Parse(FromBase64Url(parts[1]));
            var root = doc.RootElement;
            var exp = DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("exp").GetInt64()).UtcDateTime;
            if (DateTime.UtcNow >= exp) return false;

            claims = new AuthTokenClaims(root.GetProperty("cid").GetInt64(), root.GetProperty("role").GetString() ?? string.Empty, exp);
            return claims.ClientId > 0;
        }
        catch
        {
            return false;
        }
    }

    public static string NormalizeLogin(string? login)
    {
        if (string.IsNullOrWhiteSpace(login)) return string.Empty;
        var trimmed = login.Trim().ToLowerInvariant();
        if (trimmed.Contains('@')) return trimmed;
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        if (digits.Length == 11 && digits[0] == '8') digits = "7" + digits[1..];
        return digits.Length > 0 ? digits : trimmed;
    }

    private void AddUser(DemoUser user, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        _users[user.Login] = (user, salt, Hash(password, salt));
    }

    private static byte[] Hash(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);

    private static bool VerifyPassword(string password, byte[] salt, byte[] expectedHash) =>
        CryptographicOperations.FixedTimeEquals(Hash(password, salt), expectedHash);

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string s)
    {
        var b64 = s.Replace('-', '+').Replace('_', '/');
        b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
        return Convert.FromBase64String(b64);
    }
}
