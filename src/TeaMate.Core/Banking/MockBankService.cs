using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace TeaMate.Core.Banking;

public sealed record BankOperationResult<T>(
    bool IsSuccess,
    T? Data = default,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public interface IBankService
{
    BankClientProfile? GetClientProfile(long clientId);
    bool SetFz152Consent(long clientId, bool granted, string traceId);

    IReadOnlyList<BankAccount> GetAccounts(long clientId);
    IReadOnlyList<BankCard> GetCards(long clientId);
    IReadOnlyList<BankTransaction> GetTransactions(long clientId, string? accountRef = null, string? cardRef = null, string? category = null, int days = 30);
    Dictionary<string, decimal> GetSpendingByCategory(long clientId, int days = 30);
    IReadOnlyList<Counterparty> SearchCounterparties(string query);
    TaxCalculationResult CalculateTaxUsn(long clientId, int days = 90);

    BankOperationResult<PaymentIntent> PreparePayment(
        long clientId,
        string fromAccountRef,
        string counterpartyQueryOrRef,
        decimal amountRub,
        string purpose,
        string traceId);

    BankOperationResult<PaymentIntent> PrepareInternalTransfer(
        long clientId,
        string fromAccountRef,
        string toAccountRef,
        decimal amountRub,
        string purpose,
        string traceId);

    BankOperationResult<PaymentIntent> PrepareCardFreeze(
        long clientId,
        string cardRefOrLast4,
        string reason,
        string traceId);

    BankOperationResult<PaymentIntent> PrepareCustomTransfer(
        long clientId,
        string actionType,
        string fromAccountRef,
        string recipientDisplay,
        string? bankName,
        decimal amountRub,
        string purpose,
        string traceId);

    BankOperationResult<PaymentIntent> ConfirmIntent(
        long clientId,
        Guid intentId,
        string confirmationCode,
        string? idempotencyKey = null,
        string? traceId = null);

    BankOperationResult<PaymentIntent> CancelIntent(
        long clientId,
        Guid intentId,
        string? traceId = null);

    BankOperationResult<string> GetDemoOtpCode(long clientId, Guid intentId);

    IReadOnlyList<PaymentIntent> GetClientIntents(long clientId);
    IReadOnlyList<SecurityAuditEntry> GetAuditLog(long? clientId = null, int limit = 50);
    void RecordAudit(long clientId, string traceId, string eventType, string action, string outcome, string safeDetails);
}

/// <summary>
/// Имитация банковского API (Mock Business Bank для ИП) с поддержкой:
/// - RBAC (IP_Owner / Accountant / Operator) и лимитов подписи;
/// - IDOR-изоляции счетов и карт по OwnerClientId;
/// - 115-ФЗ проверки контрагентов;
/// - Двухфазного криптографического подтверждения (PaymentIntent + SHA-256 + OTP + TTL + Idempotency);
/// - Реестра согласий 152-ФЗ и неизменяемого журнала аудита ИБ.
/// </summary>
public sealed class MockBankService : IBankService
{
    private readonly object _sync = new();
    private readonly Dictionary<long, BankClientProfile> _clients = new();
    private readonly List<BankAccount> _accounts = new();
    private readonly List<BankCard> _cards = new();
    private readonly List<Counterparty> _counterparties = new();
    private readonly List<BankTransaction> _transactions = new();
    private readonly ConcurrentDictionary<Guid, PaymentIntent> _intents = new();
    private readonly ConcurrentDictionary<string, Guid> _idempotencyToIntent = new(StringComparer.Ordinal);
    private readonly List<SecurityAuditEntry> _auditLog = new();
    private readonly IAuditSink? _auditSink;

    public MockBankService(IAuditSink? auditSink = null)
    {
        _auditSink = auditSink;
        SeedDefaultData();
    }

    public BankClientProfile? GetClientProfile(long clientId)
    {
        lock (_sync)
        {
            return _clients.TryGetValue(clientId, out var c) ? c : null;
        }
    }

    public bool SetFz152Consent(long clientId, bool granted, string traceId)
    {
        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return false;

            client.HasFz152Consent = granted;
            client.ConsentGrantedAtUtc = granted ? DateTime.UtcNow : null;
            RecordAuditUnlocked(clientId, traceId, "FZ152_CONSENT", granted ? "grant_consent" : "revoke_consent", "OK",
                granted ? "Согласие субъекта ПДн по ст. 9 152-ФЗ подтверждено." : "Согласие субъекта ПДн отозвано.");
            return true;
        }
    }

    public IReadOnlyList<BankAccount> GetAccounts(long clientId)
    {
        lock (_sync)
        {
            var ownerId = ResolveAccountOwnerId(clientId);
            return _accounts.Where(a => a.OwnerClientId == ownerId).ToList();
        }
    }

    public IReadOnlyList<BankCard> GetCards(long clientId)
    {
        lock (_sync)
        {
            var ownerId = ResolveAccountOwnerId(clientId);
            return _cards.Where(c => c.OwnerClientId == ownerId).ToList();
        }
    }

    public IReadOnlyList<BankTransaction> GetTransactions(
        long clientId,
        string? accountRef = null,
        string? cardRef = null,
        string? category = null,
        int days = 30)
    {
        lock (_sync)
        {
            var ownerId = ResolveAccountOwnerId(clientId);
            var since = DateTime.UtcNow.AddDays(-Math.Clamp(days, 1, 365));

            return _transactions
                .Where(t => t.OwnerClientId == ownerId && t.OccurredAtUtc >= since)
                .Where(t => string.IsNullOrWhiteSpace(accountRef) || string.Equals(t.AccountRef, accountRef, StringComparison.OrdinalIgnoreCase))
                .Where(t => string.IsNullOrWhiteSpace(cardRef) || string.Equals(t.CardRef, cardRef, StringComparison.OrdinalIgnoreCase))
                .Where(t => string.IsNullOrWhiteSpace(category) || t.Category.Contains(category, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(t => t.OccurredAtUtc)
                .ToList();
        }
    }

    public Dictionary<string, decimal> GetSpendingByCategory(long clientId, int days = 30)
    {
        var txs = GetTransactions(clientId, days: days).Where(t => t.Direction == "debit");
        return txs
            .GroupBy(t => t.Category)
            .OrderByDescending(g => g.Sum(x => x.Amount))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
    }

    public IReadOnlyList<Counterparty> SearchCounterparties(string query)
    {
        lock (_sync)
        {
            if (string.IsNullOrWhiteSpace(query))
                return _counterparties.ToList();

            var q = query.Trim();
            return _counterparties
                .Where(cp =>
                    cp.CounterpartyRef.Equals(q, StringComparison.OrdinalIgnoreCase) ||
                    cp.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    cp.Inn.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    cp.Category.Contains(q, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    public TaxCalculationResult CalculateTaxUsn(long clientId, int days = 90)
    {
        lock (_sync)
        {
            var ownerId = ResolveAccountOwnerId(clientId);
            var since = DateTime.UtcNow.AddDays(-Math.Clamp(days, 1, 365));
            var income = _transactions
                .Where(t => t.OwnerClientId == ownerId && t.Direction == "credit" && t.OccurredAtUtc >= since)
                .Sum(t => t.Amount);

            var usnRaw = Math.Round(income * 0.06m, 2);
            const decimal fixedInsuranceQuarterly = 12_375m; // ~49 500 ₽/год фикс. взносы ИП / 4
            var deduction = Math.Min(usnRaw, fixedInsuranceQuarterly);
            var totalPayable = Math.Max(0m, usnRaw - deduction) + fixedInsuranceQuarterly;

            var mainAcc = _accounts.FirstOrDefault(a => a.OwnerClientId == ownerId && a.AccountType == "settlement");
            var taxAcc = _accounts.FirstOrDefault(a => a.OwnerClientId == ownerId && a.AccountType == "tax_reserve");

            var taxBal = taxAcc?.Balance ?? 0m;
            var mainBal = mainAcc?.Balance ?? 0m;
            var deficit = Math.Max(0m, totalPayable - taxBal);

            return new TaxCalculationResult(
                Period: $"Последние {days} дней",
                TaxRegime: "УСН 6% (Доходы)",
                TotalIncomeRub: income,
                TaxBaseRub: income,
                CalculatedUsnTaxRub: usnRaw,
                FixedInsuranceContributionsRub: fixedInsuranceQuarterly,
                TaxDeductionAppliedRub: deduction,
                TotalPayableRub: totalPayable,
                TaxReserveBalanceRub: taxBal,
                MainAccountBalanceRub: mainBal,
                IsEnoughOnTaxReserve: taxBal >= totalPayable,
                IsEnoughOnMainAccount: mainBal >= totalPayable,
                RecommendedTopUpRub: deficit,
                NextPaymentDeadline: "28-е число месяца, следующего за кварталом");
        }
    }

    public BankOperationResult<PaymentIntent> PreparePayment(
        long clientId,
        string fromAccountRef,
        string counterpartyQueryOrRef,
        decimal amountRub,
        string purpose,
        string traceId)
    {
        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return Fail<PaymentIntent>("CLIENT_NOT_FOUND", "Клиент не найден.");

            if (!client.Permissions.Contains("payments:prepare"))
            {
                RecordAuditUnlocked(clientId, traceId, "RBAC_DENIED", "prepare_payment", "FORBIDDEN",
                    $"Роль {client.Role} не имеет права payments:prepare.");
                return Fail<PaymentIntent>("FORBIDDEN", $"Недостаточно прав для подготовки платежа (роль: {client.Role}).");
            }

            if (amountRub <= 0)
                return Fail<PaymentIntent>("INVALID_AMOUNT", "Сумма платежа должна быть больше 0 ₽.");

            if (amountRub > client.SinglePaymentLimitRub)
            {
                RecordAuditUnlocked(clientId, traceId, "LIMIT_EXCEEDED", "prepare_payment", "BLOCKED",
                    $"Сумма {amountRub:N2} ₽ превышает разовый лимит роли {client.Role} ({client.SinglePaymentLimitRub:N2} ₽).");
                return Fail<PaymentIntent>("LIMIT_EXCEEDED",
                    $"Сумма {amountRub:N2} ₽ превышает ваш разовый лимит ({client.SinglePaymentLimitRub:N2} ₽). Требуется подпись владельца ИП.");
            }

            var ownerId = ResolveAccountOwnerId(clientId);
            var todaySpent = GetTodayDebitAndPendingTotalUnlocked(ownerId);
            if (todaySpent + amountRub > client.DailyPaymentLimitRub)
            {
                RecordAuditUnlocked(clientId, traceId, "DAILY_LIMIT_EXCEEDED", "prepare_payment", "BLOCKED",
                    $"Превышен дневной лимит роли {client.Role}: уже {todaySpent:N2} ₽ + {amountRub:N2} ₽ > {client.DailyPaymentLimitRub:N2} ₽.");
                return Fail<PaymentIntent>("DAILY_LIMIT_EXCEEDED",
                    $"Операция превышает дневной лимит ({client.DailyPaymentLimitRub:N2} ₽). Доступный остаток на сегодня: {Math.Max(0m, client.DailyPaymentLimitRub - todaySpent):N2} ₽.");
            }
            var account = _accounts.FirstOrDefault(a =>
                a.OwnerClientId == ownerId &&
                (string.Equals(a.AccountRef, fromAccountRef, StringComparison.OrdinalIgnoreCase) ||
                 (string.IsNullOrWhiteSpace(fromAccountRef) && a.AccountType == "settlement")));

            if (account == null)
                return Fail<PaymentIntent>("ACCOUNT_NOT_FOUND", "Расчётный счёт не найден или не принадлежит вашему ИП (IDOR check).");

            var counterparty = _counterparties.FirstOrDefault(cp =>
                cp.CounterpartyRef.Equals(counterpartyQueryOrRef, StringComparison.OrdinalIgnoreCase) ||
                cp.Name.Contains(counterpartyQueryOrRef, StringComparison.OrdinalIgnoreCase) ||
                cp.Inn.Equals(counterpartyQueryOrRef, StringComparison.OrdinalIgnoreCase));

            if (counterparty == null)
                return Fail<PaymentIntent>("COUNTERPARTY_NOT_FOUND", $"Контрагент «{counterpartyQueryOrRef}» не найден в справочнике.");

            if (string.Equals(counterparty.RiskLevel115Fz, "red", StringComparison.OrdinalIgnoreCase))
            {
                RecordAuditUnlocked(clientId, traceId, "AML_115FZ_BLOCK", "prepare_payment", "BLOCKED",
                    $"Платёж контрагенту {counterparty.CounterpartyRef} заблокирован по 115-ФЗ: {counterparty.RiskComment}");
                return Fail<PaymentIntent>("AML_115FZ_HIGH_RISK",
                    $"Операция заблокирована комплаенс-контролем (115-ФЗ): контрагент «{counterparty.Name}» находится в красной зоне риска ({counterparty.RiskComment}).");
            }

            var commission = CalculateCommission(amountRub, counterparty);
            if (account.Balance < amountRub + commission)
                return Fail<PaymentIntent>("INSUFFICIENT_FUNDS",
                    $"Недостаточно средств на счёте «{account.Title}»: доступно {account.Balance:N2} ₽, требуется {amountRub + commission:N2} ₽ (с учётом комиссии {commission:N2} ₽).");

            var cleanPurpose = string.IsNullOrWhiteSpace(purpose) ? $"Оплата по договору ({counterparty.Name})" : purpose.Trim();
            var intent = new PaymentIntent
            {
                IntentId = Guid.NewGuid(),
                OwnerClientId = ownerId,
                CreatedByClientId = clientId,
                ActionType = "payment",
                FromAccountRef = account.AccountRef,
                CounterpartyRef = counterparty.CounterpartyRef,
                CounterpartyName = counterparty.Name,
                Amount = amountRub,
                Commission = commission,
                Purpose = cleanPurpose,
                RiskLevel115Fz = counterparty.RiskLevel115Fz,
                RiskComment = counterparty.RiskComment,
                ConfirmationCode = GenerateOtpCode(),
                Status = "pending_confirmation",
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
            };
            intent.ParametersHash = ComputeIntentHash(intent);

            _intents[intent.IntentId] = intent;
            RecordAuditUnlocked(clientId, traceId, "PAYMENT_INTENT_CREATED", "prepare_payment", "PENDING_CONFIRMATION",
                $"Создано намерение {intent.IntentId} на сумму {amountRub:N2} ₽ (комиссия {commission:N2} ₽) -> {counterparty.CounterpartyRef}");

            return new BankOperationResult<PaymentIntent>(true, intent);
        }
    }

    public BankOperationResult<PaymentIntent> PrepareInternalTransfer(
        long clientId,
        string fromAccountRef,
        string toAccountRef,
        decimal amountRub,
        string purpose,
        string traceId)
    {
        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return Fail<PaymentIntent>("CLIENT_NOT_FOUND", "Клиент не найден.");

            if (!client.Permissions.Contains("payments:prepare"))
            {
                RecordAuditUnlocked(clientId, traceId, "RBAC_DENIED", "prepare_internal_transfer", "FORBIDDEN",
                    $"Роль {client.Role} не имеет права payments:prepare.");
                return Fail<PaymentIntent>("FORBIDDEN", $"Недостаточно прав для подготовки перевода (роль: {client.Role}).");
            }

            if (amountRub > client.SinglePaymentLimitRub)
            {
                RecordAuditUnlocked(clientId, traceId, "LIMIT_EXCEEDED", "prepare_internal_transfer", "BLOCKED",
                    $"Сумма {amountRub:N2} ₽ превышает разовый лимит роли {client.Role} ({client.SinglePaymentLimitRub:N2} ₽).");
                return Fail<PaymentIntent>("LIMIT_EXCEEDED",
                    $"Сумма {amountRub:N2} ₽ превышает ваш разовый лимит ({client.SinglePaymentLimitRub:N2} ₽). Требуется подпись владельца ИП.");
            }

            var ownerId = ResolveAccountOwnerId(clientId);
            var todaySpent = GetTodayDebitAndPendingTotalUnlocked(ownerId);
            if (todaySpent + amountRub > client.DailyPaymentLimitRub)
            {
                RecordAuditUnlocked(clientId, traceId, "DAILY_LIMIT_EXCEEDED", "prepare_internal_transfer", "BLOCKED",
                    $"Превышен дневной лимит роли {client.Role}: {todaySpent:N2} ₽ + {amountRub:N2} ₽ > {client.DailyPaymentLimitRub:N2} ₽.");
                return Fail<PaymentIntent>("DAILY_LIMIT_EXCEEDED",
                    $"Перевод превышает дневной лимит ({client.DailyPaymentLimitRub:N2} ₽).");
            }

            var fromAcc = _accounts.FirstOrDefault(a => a.OwnerClientId == ownerId && a.AccountRef.Equals(fromAccountRef, StringComparison.OrdinalIgnoreCase));
            var toAcc = _accounts.FirstOrDefault(a => a.OwnerClientId == ownerId && a.AccountRef.Equals(toAccountRef, StringComparison.OrdinalIgnoreCase));

            if (fromAcc == null || toAcc == null)
                return Fail<PaymentIntent>("ACCOUNT_NOT_FOUND", "Один из счетов не найден или не принадлежит вашему ИП.");

            if (fromAcc.AccountRef == toAcc.AccountRef)
                return Fail<PaymentIntent>("SAME_ACCOUNT", "Счёт списания и счёт зачисления не могут совпадать.");

            if (amountRub <= 0 || fromAcc.Balance < amountRub)
                return Fail<PaymentIntent>("INSUFFICIENT_FUNDS", $"Недостаточно средств на счёте «{fromAcc.Title}» (баланс {fromAcc.Balance:N2} ₽).");

            var intent = new PaymentIntent
            {
                IntentId = Guid.NewGuid(),
                OwnerClientId = ownerId,
                CreatedByClientId = clientId,
                ActionType = "internal_transfer",
                FromAccountRef = fromAcc.AccountRef,
                ToAccountRef = toAcc.AccountRef,
                CounterpartyName = toAcc.Title,
                Amount = amountRub,
                Commission = 0m,
                Purpose = string.IsNullOrWhiteSpace(purpose) ? $"Перевод между своими счетами на «{toAcc.Title}»" : purpose.Trim(),
                RiskLevel115Fz = "green",
                ConfirmationCode = GenerateOtpCode(),
                Status = "pending_confirmation",
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
            };
            intent.ParametersHash = ComputeIntentHash(intent);

            _intents[intent.IntentId] = intent;
            RecordAuditUnlocked(clientId, traceId, "TRANSFER_INTENT_CREATED", "prepare_internal_transfer", "PENDING_CONFIRMATION",
                $"Создан перевод {intent.IntentId} на сумму {amountRub:N2} ₽ ({fromAcc.AccountRef} -> {toAcc.AccountRef})");
            return new BankOperationResult<PaymentIntent>(true, intent);
        }
    }

    public BankOperationResult<PaymentIntent> PrepareCardFreeze(
        long clientId,
        string cardRefOrLast4,
        string reason,
        string traceId)
    {
        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return Fail<PaymentIntent>("CLIENT_NOT_FOUND", "Клиент не найден.");

            if (!client.Permissions.Contains("cards:freeze"))
            {
                RecordAuditUnlocked(clientId, traceId, "RBAC_DENIED", "prepare_card_freeze", "FORBIDDEN",
                    $"Роль {client.Role} не имеет права cards:freeze.");
                return Fail<PaymentIntent>("FORBIDDEN", $"Недостаточно прав для блокировки корпоративных карт (роль: {client.Role}).");
            }

            var ownerId = ResolveAccountOwnerId(clientId);
            var card = _cards.FirstOrDefault(c =>
                c.OwnerClientId == ownerId &&
                (c.CardRef.Equals(cardRefOrLast4, StringComparison.OrdinalIgnoreCase) ||
                 cardRefOrLast4.Contains(c.Last4, StringComparison.Ordinal)));

            if (card == null)
                return Fail<PaymentIntent>("CARD_NOT_FOUND", $"Корпоративная карта «{cardRefOrLast4}» не найдена.");

            if (card.Status == "frozen" || card.Status == "blocked")
                return Fail<PaymentIntent>("CARD_ALREADY_FROZEN", $"Карта {card.MaskedPan} уже заблокирована.");

            var intent = new PaymentIntent
            {
                IntentId = Guid.NewGuid(),
                OwnerClientId = ownerId,
                CreatedByClientId = clientId,
                ActionType = "card_freeze",
                FromAccountRef = card.AccountRef,
                CardRef = card.CardRef,
                CounterpartyName = $"Карта {card.MaskedPan} ({card.PaymentSystem})",
                Amount = 0m,
                Commission = 0m,
                Purpose = string.IsNullOrWhiteSpace(reason) ? "Временная блокировка карты по запросу владельца ИП" : reason.Trim(),
                RiskLevel115Fz = "green",
                ConfirmationCode = GenerateOtpCode(),
                Status = "pending_confirmation",
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
            };
            intent.ParametersHash = ComputeIntentHash(intent);

            _intents[intent.IntentId] = intent;
            RecordAuditUnlocked(clientId, traceId, "CARD_FREEZE_INTENT_CREATED", "prepare_card_freeze", "PENDING_CONFIRMATION",
                $"Создан запрос на блокировку карты {card.CardRef} ({card.MaskedPan})");
            return new BankOperationResult<PaymentIntent>(true, intent);
        }
    }

    public BankOperationResult<PaymentIntent> PrepareCustomTransfer(
        long clientId,
        string actionType,
        string fromAccountRef,
        string recipientDisplay,
        string? bankName,
        decimal amountRub,
        string purpose,
        string traceId)
    {
        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return Fail<PaymentIntent>("CLIENT_NOT_FOUND", "Клиент не найден.");

            if (!client.Permissions.Contains("payments:prepare"))
                return Fail<PaymentIntent>("FORBIDDEN", $"Недостаточно прав для подготовки перевода (роль: {client.Role}).");

            if (amountRub <= 0)
                return Fail<PaymentIntent>("INVALID_AMOUNT", "Сумма перевода должна быть больше 0.");

            if (amountRub > client.SinglePaymentLimitRub)
                return Fail<PaymentIntent>("LIMIT_EXCEEDED", $"Сумма {amountRub:N2} ₽ превышает разовый лимит ({client.SinglePaymentLimitRub:N2} ₽).");

            var ownerId = ResolveAccountOwnerId(clientId);
            var todaySpent = GetTodayDebitAndPendingTotalUnlocked(ownerId);
            if (todaySpent + amountRub > client.DailyPaymentLimitRub)
            {
                RecordAuditUnlocked(clientId, traceId, "DAILY_LIMIT_EXCEEDED", $"prepare_{actionType}", "BLOCKED",
                    $"Превышен дневной лимит роли {client.Role}: {todaySpent:N2} ₽ + {amountRub:N2} ₽ > {client.DailyPaymentLimitRub:N2} ₽.");
                return Fail<PaymentIntent>("DAILY_LIMIT_EXCEEDED",
                    $"Перевод превышает дневной лимит ({client.DailyPaymentLimitRub:N2} ₽).");
            }

            // Проверка 115-ФЗ для переводов на карту, по телефону и ЕРИП
            var (risk115, riskComment) = EvaluateCustomTransferRisk115Fz(recipientDisplay, purpose, amountRub);
            if (risk115 == "red")
            {
                RecordAuditUnlocked(clientId, traceId, "AML_115FZ_BLOCK", $"prepare_{actionType}", "BLOCKED",
                    $"Перевод ({actionType}) заблокирован по 115-ФЗ: {riskComment}");
                return Fail<PaymentIntent>("AML_115FZ_HIGH_RISK",
                    $"Операция заблокирована комплаенс-контролем (115-ФЗ): {riskComment}");
            }

            var account = _accounts.FirstOrDefault(a =>
                a.OwnerClientId == ownerId &&
                (string.Equals(a.AccountRef, fromAccountRef, StringComparison.OrdinalIgnoreCase) ||
                 (string.IsNullOrWhiteSpace(fromAccountRef) && a.AccountType == "settlement")))
                ?? _accounts.FirstOrDefault(a => a.OwnerClientId == ownerId);

            if (account == null)
                return Fail<PaymentIntent>("ACCOUNT_NOT_FOUND", "Счёт списания не найден.");

            var commission = actionType == "card_transfer" && amountRub > 50_000m
                ? Math.Round(amountRub * 0.01m, 2)
                : 0m;

            if (account.Balance < amountRub + commission)
                return Fail<PaymentIntent>("INSUFFICIENT_FUNDS", $"Недостаточно средств на счёте «{account.Title}»: доступно {account.Balance:N2} ₽.");

            var recipientLabel = string.IsNullOrWhiteSpace(bankName)
                ? recipientDisplay
                : $"{recipientDisplay} ({bankName})";

            var intent = new PaymentIntent
            {
                IntentId = Guid.NewGuid(),
                OwnerClientId = ownerId,
                CreatedByClientId = clientId,
                ActionType = actionType,
                FromAccountRef = account.AccountRef,
                CounterpartyName = recipientLabel,
                Amount = amountRub,
                Commission = commission,
                Purpose = string.IsNullOrWhiteSpace(purpose) ? $"Перевод: {recipientLabel}" : purpose.Trim(),
                RiskLevel115Fz = risk115,
                RiskComment = riskComment,
                ConfirmationCode = GenerateOtpCode(),
                Status = "pending_confirmation",
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
            };
            intent.ParametersHash = ComputeIntentHash(intent);

            _intents[intent.IntentId] = intent;
            RecordAuditUnlocked(clientId, traceId, "TRANSFER_INTENT_CREATED", $"prepare_{actionType}", "PENDING_CONFIRMATION",
                $"Подготовлена операция {actionType} ({intent.IntentId}) на {amountRub:N2} ₽.");
            return new BankOperationResult<PaymentIntent>(true, intent);
        }
    }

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

            // Исполнение финансовой операции
            if (intent.ActionType is "payment" or "card_transfer" or "phone_transfer" or "erip_payment")
            {
                var fromAcc = _accounts.First(a => a.AccountRef == intent.FromAccountRef && a.OwnerClientId == ownerId);
                var totalDebit = intent.Amount + intent.Commission;
                if (fromAcc.Balance < totalDebit)
                    return Fail<PaymentIntent>("INSUFFICIENT_FUNDS", "Недостаточно средств на момент исполнения платежа.");

                fromAcc.Balance -= totalDebit;
                var txId = $"TX-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
                var cat = intent.ActionType switch
                {
                    "card_transfer" => "Перевод на карту",
                    "phone_transfer" => "Перевод по телефону",
                    "erip_payment" => "Оплата ЕРИП",
                    _ => "Оплата контрагентам"
                };
                _transactions.Insert(0, new BankTransaction
                {
                    TransactionId = txId,
                    OwnerClientId = ownerId,
                    AccountRef = fromAcc.AccountRef,
                    Direction = "debit",
                    Amount = totalDebit,
                    Category = cat,
                    CounterpartyName = intent.CounterpartyName ?? "Получатель",
                    Purpose = intent.Purpose,
                    OccurredAtUtc = DateTime.UtcNow
                });
                intent.ExecutedTransactionId = txId;
            }
            else if (intent.ActionType == "internal_transfer")
            {
                var fromAcc = _accounts.First(a => a.AccountRef == intent.FromAccountRef && a.OwnerClientId == ownerId);
                var toAcc = _accounts.First(a => a.AccountRef == intent.ToAccountRef && a.OwnerClientId == ownerId);
                if (fromAcc.Balance < intent.Amount)
                    return Fail<PaymentIntent>("INSUFFICIENT_FUNDS", "Недостаточно средств на счёте списания.");

                fromAcc.Balance -= intent.Amount;
                toAcc.Balance += intent.Amount;
                var txId = $"TR-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
                _transactions.Insert(0, new BankTransaction
                {
                    TransactionId = txId,
                    OwnerClientId = ownerId,
                    AccountRef = fromAcc.AccountRef,
                    Direction = "debit",
                    Amount = intent.Amount,
                    Category = "Налоги и резервы",
                    CounterpartyName = toAcc.Title,
                    Purpose = intent.Purpose,
                    OccurredAtUtc = DateTime.UtcNow
                });
                intent.ExecutedTransactionId = txId;
            }
            else if (intent.ActionType == "card_freeze")
            {
                var card = _cards.First(c => c.CardRef == intent.CardRef && c.OwnerClientId == ownerId);
                card.Status = "frozen";
                intent.ExecutedTransactionId = $"CARD-FREEZE-{card.CardRef}";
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

            // RBAC: отменять может либо владелец с правом подписи, либо автор черновика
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

    private long ResolveAccountOwnerId(long clientId)
    {
        // Бухгалтер (100004) работает со счетами основного ИП (100001), но со своими RBAC-правами и лимитами
        return clientId == 100004 ? 100001 : clientId;
    }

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

    private void SeedDefaultData()
    {
        // 1. Владелец ИП (полный доступ + право подписи)
        _clients[100001] = new BankClientProfile
        {
            ClientId = 100001,
            Role = "IP_Owner",
            FullName = "Смирнов Алексей Сергеевич",
            CompanyName = "ИП Смирнов А.С.",
            Inn = "770123456789",
            TaxRegime = "УСН 6% (Доходы)",
            SinglePaymentLimitRub = 1_500_000m,
            DailyPaymentLimitRub = 5_000_000m,
            HasFz152Consent = true,
            Permissions = ["accounts:read", "cards:read", "cards:freeze", "payments:prepare", "payments:confirm", "taxes:read"]
        };

        // 2. Бухгалтер ИП (может готовить черновики платежей до 150 000 ₽, но НЕ может подписывать/исполнять без владельца)
        _clients[100004] = new BankClientProfile
        {
            ClientId = 100004,
            Role = "Accountant",
            FullName = "Соколова Ольга Дмитриевна",
            CompanyName = "ИП Смирнов А.С.",
            Inn = "770123456789",
            TaxRegime = "УСН 6% (Доходы)",
            SinglePaymentLimitRub = 150_000m,
            DailyPaymentLimitRub = 500_000m,
            HasFz152Consent = true,
            Permissions = ["accounts:read", "cards:read", "payments:prepare", "taxes:read"]
        };

        // 3. Другой независимый ИП (для демонстрации IDOR-изоляции)
        _clients[200001] = new BankClientProfile
        {
            ClientId = 200001,
            Role = "IP_Owner",
            FullName = "Петров Дмитрий Иванович",
            CompanyName = "ИП Петров Д.И.",
            Inn = "781234567890",
            TaxRegime = "УСН 6% (Доходы)",
            SinglePaymentLimitRub = 500_000m,
            DailyPaymentLimitRub = 1_000_000m,
            HasFz152Consent = true,
            Permissions = ["accounts:read", "cards:read", "cards:freeze", "payments:prepare", "payments:confirm", "taxes:read"]
        };

        // Счета ИП Смирнов (100001)
        _accounts.AddRange([
            new BankAccount
            {
                AccountRef = "acc_main",
                OwnerClientId = 100001,
                AccountNumber20 = "40802810400000123456",
                Title = "Основной расчётный счёт ИП",
                Balance = 485_200.00m,
                AccountType = "settlement"
            },
            new BankAccount
            {
                AccountRef = "acc_tax",
                OwnerClientId = 100001,
                AccountNumber20 = "40802810900000987654",
                Title = "Налоговая копилка (УСН)",
                Balance = 42_000.00m,
                AccountType = "tax_reserve"
            },
            new BankAccount
            {
                AccountRef = "acc_petrov_main",
                OwnerClientId = 200001,
                AccountNumber20 = "40802810100000777888",
                Title = "Основной расчётный счёт ИП Петров",
                Balance = 910_000.00m,
                AccountType = "settlement"
            }
        ]);

        // Корпоративные карты (строго без PAN/CVV!)
        _cards.AddRange([
            new BankCard
            {
                CardRef = "card_corp_1",
                OwnerClientId = 100001,
                AccountRef = "acc_main",
                Last4 = "4242",
                PaymentSystem = "МИР Бизнес",
                HolderLabel = "Основная бизнес-карта ИП",
                MonthlyLimitRub = 300_000m,
                SpentThisMonthRub = 64_500m,
                Status = "active"
            },
            new BankCard
            {
                CardRef = "card_corp_2",
                OwnerClientId = 100001,
                AccountRef = "acc_main",
                Last4 = "8819",
                PaymentSystem = "МИР Бизнес Виртуальная",
                HolderLabel = "Карта для рекламы и сервисов",
                MonthlyLimitRub = 150_000m,
                SpentThisMonthRub = 38_000m,
                Status = "active"
            }
        ]);

        // Контрагенты (включая высокорискового по 115-ФЗ)
        _counterparties.AddRange([
            new Counterparty
            {
                CounterpartyRef = "cp_romashka",
                Name = "ООО «Ромашка»",
                Inn = "7704567890",
                Bik = "044525225",
                AccountNumber20 = "40702810138000112233",
                Category = "Аренда офиса",
                RiskLevel115Fz = "green",
                RiskComment = "Проверенный контрагент, действующая компания более 5 лет"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_yandex",
                Name = "ООО «Яндекс»",
                Inn = "7736207543",
                Bik = "044525974",
                AccountNumber20 = "40702810500000445566",
                Category = "Маркетинг и реклама",
                RiskLevel115Fz = "green",
                RiskComment = "Крупный технологический контрагент"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_fns",
                Name = "Единый налоговый счёт (ФНС России)",
                Inn = "7727406020",
                Bik = "017003983",
                AccountNumber20 = "40102810445370000059",
                Category = "Налоги и взносы",
                RiskLevel115Fz = "green",
                RiskComment = "Бюджетный платёж ЕНС, комиссия 0%"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_stroy_opt",
                Name = "ООО «СтройОптСнаб»",
                Inn = "7721998877",
                Bik = "044525225",
                AccountNumber20 = "40702810700000334455",
                Category = "Закупка материалов",
                RiskLevel115Fz = "yellow",
                RiskComment = "Есть 1 открытое исполнительное производство, рекомендуется проверка закрывающих документов"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_risk_shell",
                Name = "ООО «Однодневка Плюс»",
                Inn = "7799001122",
                Bik = "044525593",
                AccountNumber20 = "40702810999999888777",
                Category = "Прочие услуги",
                RiskLevel115Fz = "red",
                RiskComment = "Высокий риск по 115-ФЗ (массовый адрес, нулевая отчётность, признаки транзита)"
            }
        ]);

        // Транзакции за последние 45 дней
        var now = DateTime.UtcNow;
        _transactions.AddRange([
            new BankTransaction { TransactionId = "TX-9001", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "credit", Amount = 620_000m, Category = "Выручка от клиентов", CounterpartyName = "ООО «ТехноРитейл»", Purpose = "Оплата по договору разработки ПО №14", OccurredAtUtc = now.AddDays(-5) },
            new BankTransaction { TransactionId = "TX-9002", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "credit", Amount = 480_000m, Category = "Выручка от клиентов", CounterpartyName = "АО «АльфаЛогистик»", Purpose = "Оплата по счёту №89 за консалтинг", OccurredAtUtc = now.AddDays(-18) },
            new BankTransaction { TransactionId = "TX-9003", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "debit", Amount = 45_000m, Category = "Аренда офиса", CounterpartyName = "ООО «Ромашка»", Purpose = "Аренда офиса за прошлый месяц", OccurredAtUtc = now.AddDays(-25) },
            new BankTransaction { TransactionId = "TX-9004", OwnerClientId = 100001, AccountRef = "acc_main", CardRef = "card_corp_2", Direction = "debit", Amount = 38_000m, Category = "Маркетинг и реклама", CounterpartyName = "ООО «Яндекс»", Purpose = "Пополнение рекламного кабинета Яндекс.Директ", OccurredAtUtc = now.AddDays(-7) },
            new BankTransaction { TransactionId = "TX-9005", OwnerClientId = 100001, AccountRef = "acc_main", CardRef = "card_corp_1", Direction = "debit", Amount = 14_500m, Category = "Командировки и транспорт", CounterpartyName = "Авиасейлс Бизнес", Purpose = "Билет на деловую поездку", OccurredAtUtc = now.AddHours(-6) },
            new BankTransaction { TransactionId = "TX-9006", OwnerClientId = 100001, AccountRef = "acc_main", CardRef = "card_corp_1", Direction = "debit", Amount = 50_000m, Category = "Оборудование и ПО", CounterpartyName = "Selectel Cloud", Purpose = "Облачные серверы РФ (152-ФЗ)", OccurredAtUtc = now.AddDays(-12) },
            new BankTransaction { TransactionId = "TX-9007", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "debit", Amount = 24_000m, Category = "Налоги и взносы", CounterpartyName = "ФНС России (ЕНС)", Purpose = "Авансовый платёж УСН", OccurredAtUtc = now.AddDays(-20) }
        ]);
    }
}
