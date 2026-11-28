using System.Security.Cryptography;
using System.Text;

namespace TeaMate.Core.Banking;

public sealed partial class MockBankService
{
    public BankOperationResult<PaymentIntent> ConfirmIntent(
        long clientId,
        Guid intentId,
        string confirmationCode,
        string? idempotencyKey = null,
        string? traceId = null)
    {
        var effectiveTrace = traceId ?? Guid.NewGuid().ToString("N");
        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return Fail<PaymentIntent>("CLIENT_NOT_FOUND", "Клиент не найден.");

            if (!client.Permissions.Contains("payments:confirm"))
            {
                RecordAuditUnlocked(clientId, effectiveTrace, "RBAC_DENIED", "confirm_intent", "FORBIDDEN",
                    $"Роль {client.Role} не имеет права подтверждать финансовые операции.");
                return Fail<PaymentIntent>("FORBIDDEN", $"Роль «{client.Role}» не имеет права подписи платежей.");
            }

            var ownerId = ResolveAccountOwnerId(clientId);
            var scopedIdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : $"{ownerId}:{idempotencyKey.Trim()}";

            if (scopedIdempotencyKey != null &&
                _idempotencyToIntent.TryGetValue(scopedIdempotencyKey, out var existingId) &&
                _intents.TryGetValue(existingId, out var replayed) &&
                replayed.OwnerClientId == ownerId)
            {
                return new BankOperationResult<PaymentIntent>(true, replayed);
            }

            if (!_intents.TryGetValue(intentId, out var intent))
                return Fail<PaymentIntent>("INTENT_NOT_FOUND", "Операция подтверждения не найдена.");

            if (intent.OwnerClientId != ownerId)
            {
                RecordAuditUnlocked(clientId, effectiveTrace, "IDOR_BLOCKED", "confirm_intent", "FORBIDDEN",
                    $"Попытка подтверждения чужого intent {intentId}.");
                return Fail<PaymentIntent>("FORBIDDEN", "Доступ к этой операции запрещён.");
            }

            if (intent.Status == "executed")
                return new BankOperationResult<PaymentIntent>(true, intent);

            if (intent.Status != "pending_confirmation")
                return Fail<PaymentIntent>("INVALID_STATE", $"Операция уже находится в статусе '{intent.Status}'.");

            if (DateTime.UtcNow > intent.ExpiresAtUtc)
            {
                intent.Status = "expired";
                return Fail<PaymentIntent>("INTENT_EXPIRED", "Срок действия кода подтверждения истёк (TTL 5 мин). Подготовьте платёж заново.");
            }

            // Проверка целостности параметров (защита от подмены между подготовкой и подтверждением)
            if (!string.Equals(intent.ParametersHash, ComputeIntentHash(intent), StringComparison.Ordinal))
                return Fail<PaymentIntent>("INTEGRITY_ERROR", "Нарушена целостность параметров операции (hash mismatch).");

            const int maxOtpAttempts = 3;
            if (!FixedTimeCodeEquals(intent.ConfirmationCode, confirmationCode?.Trim() ?? string.Empty))
            {
                intent.FailedOtpAttempts++;
                if (intent.FailedOtpAttempts >= maxOtpAttempts)
                {
                    intent.Status = "locked";
                    RecordAuditUnlocked(clientId, effectiveTrace, "OTP_BRUTEFORCE_LOCKED", "confirm_intent", "LOCKED",
                        $"Операция {intentId} заблокирована после {intent.FailedOtpAttempts} неверных попыток ввода OTP.");
                    return Fail<PaymentIntent>("OTP_MAX_ATTEMPTS_EXCEEDED",
                        "Превышено максимальное количество неверных попыток ввода кода (3). Операция заблокирована — подготовьте её заново.");
                }

                RecordAuditUnlocked(clientId, effectiveTrace, "INVALID_OTP", "confirm_intent", "DENIED",
                    $"Неверный код подтверждения для intent {intentId} (попытка {intent.FailedOtpAttempts}/{maxOtpAttempts}).");
                return Fail<PaymentIntent>("INVALID_OTP",
                    $"Неверный одноразовый код подтверждения (осталось попыток: {maxOtpAttempts - intent.FailedOtpAttempts}).");
            }

            // Исполнение финансовой или сервисной операции
            if (intent.ActionType is "payment" or "card_transfer" or "phone_transfer" or "erip_payment"
                or "transfer_p2p" or "transfer_counterparty" or "pay_erip" or "pay_budget_tax"
                or "transfer_ie_personal_income" or "order_cash_pickup")
            {
                var fromAcc = _accounts.First(a => a.AccountRef == intent.FromAccountRef && a.OwnerClientId == ownerId);
                var totalDebit = intent.Amount + intent.Commission;
                if (totalDebit > 0 && fromAcc.Balance < totalDebit)
                    return Fail<PaymentIntent>("INSUFFICIENT_FUNDS", "Недостаточно средств на момент исполнения платежа.");

                fromAcc.Balance -= totalDebit;
                var txId = $"TX-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
                var cat = intent.ActionType switch
                {
                    "card_transfer" or "transfer_p2p" => "Перевод на карту / по телефону",
                    "phone_transfer" => "Перевод по телефону",
                    "erip_payment" or "pay_erip" => "Оплата ЕРИП",
                    "pay_budget_tax" => "Налоги и взносы ИМНС / ФСЗН",
                    "transfer_ie_personal_income" => "Вывод личного дохода ИП",
                    "order_cash_pickup" => "Заказ наличных в кассе",
                    _ => "Оплата контрагентам"
                };
                _transactions.Insert(0, new BankTransaction
                {
                    TransactionId = txId,
                    OwnerClientId = ownerId,
                    AccountRef = fromAcc.AccountRef,
                    Direction = "debit",
                    Amount = totalDebit,
                    Currency = fromAcc.Currency,
                    Category = cat,
                    CounterpartyName = intent.CounterpartyName ?? "Получатель",
                    Purpose = intent.Purpose,
                    OccurredAtUtc = DateTime.UtcNow
                });
                intent.ExecutedTransactionId = txId;
            }
            else if (intent.ActionType is "internal_transfer" or "transfer_own_accounts" or "exchange_currency")
            {
                var fromAcc = _accounts.First(a => a.AccountRef == intent.FromAccountRef && a.OwnerClientId == ownerId);
                var toAcc = _accounts.FirstOrDefault(a => a.AccountRef == intent.ToAccountRef && a.OwnerClientId == ownerId)
                    ?? _accounts.First(a => a.OwnerClientId == ownerId && a.AccountRef != fromAcc.AccountRef);
                if (fromAcc.Balance < intent.Amount)
                    return Fail<PaymentIntent>("INSUFFICIENT_FUNDS", "Недостаточно средств на счёте списания.");

                fromAcc.Balance -= intent.Amount;
                var creditedAmount = intent.ActionType == "exchange_currency" && fromAcc.Currency != toAcc.Currency
                    ? (fromAcc.Currency == "USD" ? Math.Round(intent.Amount * 3.28m, 2) : Math.Round(intent.Amount / 3.28m, 2))
                    : intent.Amount;
                toAcc.Balance += creditedAmount;
                var txId = $"TR-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
                _transactions.Insert(0, new BankTransaction
                {
                    TransactionId = txId,
                    OwnerClientId = ownerId,
                    AccountRef = fromAcc.AccountRef,
                    Direction = "debit",
                    Amount = intent.Amount,
                    Currency = fromAcc.Currency,
                    Category = intent.ActionType == "exchange_currency" ? "Валютно-обменные операции" : "Перевод между своими счетами",
                    CounterpartyName = toAcc.Title,
                    Purpose = intent.Purpose,
                    OccurredAtUtc = DateTime.UtcNow
                });
                intent.ExecutedTransactionId = txId;
            }
            else if (intent.ActionType is "card_freeze" or "manage_card_security")
            {
                var card = _cards.FirstOrDefault(c => c.CardRef == intent.CardRef && c.OwnerClientId == ownerId);
                if (card != null)
                {
                    if (intent.Purpose.Contains("разблок", StringComparison.OrdinalIgnoreCase) || intent.Purpose.Contains("unfreeze", StringComparison.OrdinalIgnoreCase))
                        card.Status = "active";
                    else if (intent.Purpose.Contains("3ds", StringComparison.OrdinalIgnoreCase))
                        card.Is3dsEnabled = !intent.Purpose.Contains("откл", StringComparison.OrdinalIgnoreCase);
                    else if (!intent.Purpose.Contains("pin", StringComparison.OrdinalIgnoreCase))
                        card.Status = "frozen";
                }
                intent.ExecutedTransactionId = $"SEC-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
            }
            else
            {
                // Все остальные сервисные 2FA / Confirm / ЭЦП операции (лимиты карт, подписки, тарифы, чарджбэк, отзыв платёжки, валютный контроль, автоплатёж)
                intent.ExecutedTransactionId = $"ACT-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
            }

            intent.Status = "executed";
            intent.ExecutedAtUtc = DateTime.UtcNow;
            intent.IdempotencyKey = idempotencyKey;
            if (scopedIdempotencyKey != null)
            {
                _idempotencyToIntent[scopedIdempotencyKey] = intent.IntentId;
            }

            RecordAuditUnlocked(clientId, effectiveTrace, "PAYMENT_EXECUTED", $"confirm_{intent.ActionType}", "EXECUTED",
                $"Операция {intent.IntentId} ({intent.ActionType}) исполнена. TX={intent.ExecutedTransactionId}, сумма={intent.Amount:N2} ₽.");

            return new BankOperationResult<PaymentIntent>(true, intent);
        }
    }

    public BankOperationResult<PaymentIntent> CancelIntent(long clientId, Guid intentId, string? traceId = null)
    {
        var effectiveTrace = traceId ?? Guid.NewGuid().ToString("N");
        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return Fail<PaymentIntent>("CLIENT_NOT_FOUND", "Клиент не найден.");

            if (!_intents.TryGetValue(intentId, out var intent))
                return Fail<PaymentIntent>("INTENT_NOT_FOUND", "Операция не найдена.");

            if (intent.OwnerClientId != ResolveAccountOwnerId(clientId))
                return Fail<PaymentIntent>("FORBIDDEN", "Доступ запрещён.");

            var canCancel = client.Permissions.Contains("payments:confirm") || intent.CreatedByClientId == clientId;
            if (!canCancel)
            {
                RecordAuditUnlocked(clientId, effectiveTrace, "RBAC_DENIED", "cancel_intent", "FORBIDDEN",
                    $"Роль {client.Role} не имеет права отменять чужой черновик {intentId}.");
                return Fail<PaymentIntent>("FORBIDDEN", $"Роль «{client.Role}» не может отменять операции других сотрудников.");
            }

            if (intent.Status != "pending_confirmation")
                return Fail<PaymentIntent>("INVALID_STATE", $"Нельзя отменить операцию в статусе '{intent.Status}'.");

            intent.Status = "cancelled";
            RecordAuditUnlocked(clientId, effectiveTrace, "INTENT_CANCELLED", "cancel_intent", "CANCELLED",
                $"Операция {intentId} отменена пользователем.");
            return new BankOperationResult<PaymentIntent>(true, intent);
        }
    }

    public BankOperationResult<string> GetDemoOtpCode(long clientId, Guid intentId)
    {
        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return Fail<string>("CLIENT_NOT_FOUND", "Клиент не найден.");

            if (!client.Permissions.Contains("payments:confirm"))
                return Fail<string>("FORBIDDEN", $"Роль «{client.Role}» не имеет права получения SMS-кода подписи.");

            if (!_intents.TryGetValue(intentId, out var intent))
                return Fail<string>("INTENT_NOT_FOUND", "Операция не найдена.");

            if (intent.OwnerClientId != ResolveAccountOwnerId(clientId))
                return Fail<string>("FORBIDDEN", "Доступ запрещён.");

            if (intent.Status != "pending_confirmation")
                return Fail<string>("INVALID_STATE", $"Операция находится в статусе '{intent.Status}'.");

            if (DateTime.UtcNow > intent.ExpiresAtUtc)
            {
                intent.Status = "expired";
                return Fail<string>("INTENT_EXPIRED", "Срок действия кода истёк.");
            }

            return new BankOperationResult<string>(true, intent.ConfirmationCode);
        }
    }

    public IReadOnlyList<PaymentIntent> GetClientIntents(long clientId)
    {
        lock (_sync)
        {
            var ownerId = ResolveAccountOwnerId(clientId);
            return _intents.Values
                .Where(i => i.OwnerClientId == ownerId)
                .OrderByDescending(i => i.CreatedAtUtc)
                .ToList();
        }
    }

    public IReadOnlyList<SecurityAuditEntry> GetAuditLog(long? clientId = null, int limit = 50)
    {
        lock (_sync)
        {
            return _auditLog
                .Where(e => !clientId.HasValue || e.ClientId == clientId.Value)
                .Take(Math.Clamp(limit, 1, 200))
                .ToList();
        }
    }

    public void RecordAudit(long clientId, string traceId, string eventType, string action, string outcome, string safeDetails)
    {
        lock (_sync)
        {
            RecordAuditUnlocked(clientId, traceId, eventType, action, outcome, safeDetails);
        }
    }

    private void RecordAuditUnlocked(long clientId, string traceId, string eventType, string action, string outcome, string safeDetails)
    {
        var entry = new SecurityAuditEntry(
            Guid.NewGuid(),
            DateTime.UtcNow,
            clientId,
            traceId,
            eventType,
            action,
            outcome,
            safeDetails);
        _auditLog.Insert(0, entry);
        if (_auditLog.Count > 1000)
        {
            _auditLog.RemoveRange(1000, _auditLog.Count - 1000);
        }
        _auditSink?.Enqueue(entry);
    }

    private decimal GetTodayDebitAndPendingTotalUnlocked(long ownerId)
    {
        var todayUtc = DateTime.UtcNow.Date;
        var executedToday = _transactions
            .Where(t => t.OwnerClientId == ownerId && t.Direction == "debit" && t.OccurredAtUtc >= todayUtc)
            .Sum(t => t.Amount);
        var pendingToday = _intents.Values
            .Where(i => i.OwnerClientId == ownerId && i.Status == "pending_confirmation" && i.ExpiresAtUtc > DateTime.UtcNow)
            .Sum(i => i.Amount);
        return executedToday + pendingToday;
    }

    private (string RiskLevel, string Comment) EvaluateCustomTransferRisk115Fz(string recipient, string purpose, decimal amountRub)
    {
        var combined = $"{recipient} {purpose}".ToLowerInvariant();
        if (combined.Contains("однодневка") || combined.Contains("обнал") || combined.Contains("транзит") || combined.Contains("криптообмен"))
        {
            return ("red", "Выявлены стоп-маркеры сомнительной операции по 115-ФЗ (признаки транзита/обналичивания).");
        }
        if (amountRub >= 300_000m)
        {
            return ("yellow", "Крупный перевод (≥ 300 000 ₽): рекомендуется сохранить подтверждающие документы по 115-ФЗ.");
        }
        return ("green", "Нарушений по 115-ФЗ не выявлено.");
    }

    private long ResolveAccountOwnerId(long clientId) => clientId == 100004 ? 100001 : clientId;

    private static decimal CalculateCommission(decimal amountRub, Counterparty cp)
    {
        if (cp.Category.Contains("Налоги", StringComparison.OrdinalIgnoreCase))
            return 0m;
        return amountRub <= 100_000m ? 0m : Math.Round(amountRub * 0.005m, 2);
    }

    private static string GenerateOtpCode() => RandomNumberGenerator.GetInt32(100000, 999999).ToString();

    private static string ComputeIntentHash(PaymentIntent i)
    {
        var canonical = $"{i.OwnerClientId}|{i.ActionType}|{i.FromAccountRef}|{i.ToAccountRef}|{i.CounterpartyRef}|{i.CardRef}|{i.Amount:F2}|{i.Commission:F2}|{i.Purpose}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static bool FixedTimeCodeEquals(string expected, string provided)
    {
        var a = Encoding.UTF8.GetBytes(expected);
        var b = Encoding.UTF8.GetBytes(provided);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    private static BankOperationResult<T> Fail<T>(string code, string message) => new(false, default, code, message);
}
