using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace TeaMate.Core.Banking;

/// <summary>
/// Имитация банковского API (Mock Business Bank для ИП) с поддержкой:
/// - RBAC (IP_Owner / Accountant / Operator) и лимитов подписи;
/// - IDOR-изоляции счетов и карт по OwnerClientId;
/// - 115-ФЗ проверки контрагентов;
/// - Двухфазного криптографического подтверждения (PaymentIntent + SHA-256 + OTP + TTL + Idempotency);
/// - Реестра согласий 152-ФЗ и неизменяемого журнала аудита ИБ.
/// </summary>
public sealed partial class MockBankService : IBankService
{
    private readonly object _sync = new();
    private readonly Dictionary<long, BankClientProfile> _clients = new();
    private readonly List<BankAccount> _accounts = new();
    private readonly List<BankCard> _cards = new();
    private readonly List<Counterparty> _counterparties = new();
    private readonly List<BankTransaction> _transactions = new();
    private readonly List<MerchantSubscriptionToken> _merchantTokens = new();
    private readonly List<AutopaymentRule> _autopayments = new();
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

    public IReadOnlyList<MerchantSubscriptionToken> GetCardMerchantTokens(long clientId, string? cardRef = null)
    {
        lock (_sync)
        {
            var ownerId = ResolveAccountOwnerId(clientId);
            var ownedCards = _cards.Where(c => c.OwnerClientId == ownerId).Select(c => c.CardRef).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return _merchantTokens
                .Where(t => ownedCards.Contains(t.CardRef))
                .Where(t => string.IsNullOrWhiteSpace(cardRef) || t.CardRef.Equals(cardRef, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    public IReadOnlyList<AutopaymentRule> GetAutopayments(long clientId)
    {
        lock (_sync)
        {
            var ownerId = ResolveAccountOwnerId(clientId);
            return _autopayments.Where(a => a.OwnerClientId == ownerId && a.Status != "deleted").ToList();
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

    private static string NormalizeForSearch(string s) =>
        Regex.Replace(s, @"[«»""'""'„“\s]", "").ToLowerInvariant();

    public IReadOnlyList<Counterparty> SearchCounterparties(string query)
    {
        lock (_sync)
        {
            if (string.IsNullOrWhiteSpace(query))
                return _counterparties.ToList();

            var q = query.Trim();
            var qNorm = NormalizeForSearch(q);
            return _counterparties
                .Where(cp =>
                    cp.CounterpartyRef.Equals(q, StringComparison.OrdinalIgnoreCase) ||
                    cp.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(qNorm) && NormalizeForSearch(cp.Name).Contains(qNorm, StringComparison.OrdinalIgnoreCase)) ||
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
            const decimal fixedInsuranceQuarterly = 12_375m;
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

            var qNorm = NormalizeForSearch(counterpartyQueryOrRef);
            var counterparty = _counterparties.FirstOrDefault(cp =>
                cp.CounterpartyRef.Equals(counterpartyQueryOrRef, StringComparison.OrdinalIgnoreCase) ||
                cp.Name.Contains(counterpartyQueryOrRef, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(qNorm) && NormalizeForSearch(cp.Name).Contains(qNorm, StringComparison.OrdinalIgnoreCase)) ||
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
                $"Подготовлена операция {actionType} ({intent.IntentId}) на {amountRub:N2} BYN.");
            return new BankOperationResult<PaymentIntent>(true, intent);
        }
    }

    public BankOperationResult<PaymentIntent> PrepareActionIntent(
        long clientId,
        string actionType,
        string titleOrRecipient,
        string fromAccountRef,
        decimal amountByn,
        string purpose,
        string traceId,
        string? toAccountRef = null,
        string? cardRef = null,
        string? requiredPermission = null,
        Dictionary<string, string>? actionMetadata = null)
    {
        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return Fail<PaymentIntent>("CLIENT_NOT_FOUND", "Клиент не найден.");

            var perm = requiredPermission ?? "payments:prepare";
            if (!client.Permissions.Contains(perm))
            {
                RecordAuditUnlocked(clientId, traceId, "RBAC_DENIED", actionType, "FORBIDDEN",
                    $"Роль {client.Role} не имеет права {perm} для операции {actionType}.");
                return Fail<PaymentIntent>("FORBIDDEN", $"Недостаточно прав для подготовки операции (роль: {client.Role}).");
            }

            if (amountByn > 0 && amountByn > client.SinglePaymentLimitRub)
            {
                return Fail<PaymentIntent>("LIMIT_EXCEEDED",
                    $"Сумма {amountByn:N2} BYN превышает разовый лимит ({client.SinglePaymentLimitRub:N2} BYN). Требуется подпись владельца ИП.");
            }

            var ownerId = ResolveAccountOwnerId(clientId);
            var account = _accounts.FirstOrDefault(a =>
                a.OwnerClientId == ownerId &&
                (string.Equals(a.AccountRef, fromAccountRef, StringComparison.OrdinalIgnoreCase) ||
                 (string.IsNullOrWhiteSpace(fromAccountRef) && a.AccountType == "settlement")))
                ?? _accounts.FirstOrDefault(a => a.OwnerClientId == ownerId);

            if (account == null)
                return Fail<PaymentIntent>("ACCOUNT_NOT_FOUND", "Счёт ИП не найден.");

            if (amountByn > 0 && account.Balance < amountByn)
            {
                return Fail<PaymentIntent>("INSUFFICIENT_FUNDS",
                    $"Недостаточно средств на счёте «{account.Title}»: доступно {account.Balance:N2} {account.Currency}, требуется {amountByn:N2} {account.Currency}.");
            }

            var (risk, riskComment) = amountByn > 0
                ? EvaluateCustomTransferRisk115Fz(titleOrRecipient, purpose, amountByn)
                : ("green", "Операция соответствует правилам банковской безопасности РБ.");

            if (risk == "red")
            {
                RecordAuditUnlocked(clientId, traceId, "AML_115FZ_BLOCK", actionType, "BLOCKED", riskComment);
                return Fail<PaymentIntent>("AML_115FZ_HIGH_RISK", $"Операция заблокирована комплаенс-контролем: {riskComment}");
            }

            var intent = new PaymentIntent
            {
                IntentId = Guid.NewGuid(),
                OwnerClientId = ownerId,
                CreatedByClientId = clientId,
                ActionType = actionType,
                FromAccountRef = account.AccountRef,
                ToAccountRef = toAccountRef,
                CardRef = cardRef,
                CounterpartyName = titleOrRecipient,
                Amount = Math.Max(0m, amountByn),
                Commission = 0m,
                Currency = account.Currency,
                ActionMetadata = actionMetadata != null ? new Dictionary<string, string>(actionMetadata, StringComparer.OrdinalIgnoreCase) : null,
                Purpose = string.IsNullOrWhiteSpace(purpose) ? titleOrRecipient : purpose.Trim(),
                RiskLevel115Fz = risk,
                RiskComment = riskComment,
                ConfirmationCode = GenerateOtpCode(),
                Status = "pending_confirmation",
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
            };
            intent.ParametersHash = ComputeIntentHash(intent);

            _intents[intent.IntentId] = intent;
            RecordAuditUnlocked(clientId, traceId, "INTENT_CREATED", actionType, "PENDING_CONFIRMATION",
                $"Подготовлен черновик {actionType} ({intent.IntentId}), сумма={amountByn:N2} {account.Currency}.");
            return new BankOperationResult<PaymentIntent>(true, intent);
        }
    }
}
