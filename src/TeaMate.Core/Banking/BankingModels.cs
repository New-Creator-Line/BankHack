using System.Text.Json.Serialization;

namespace TeaMate.Core.Banking;

public sealed class BankClientProfile
{
    public long ClientId { get; set; }
    public string Role { get; set; } = "IP_Owner"; // IP_Owner, Accountant, Operator
    public string FullName { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string Inn { get; set; } = string.Empty;
    public string TaxRegime { get; set; } = "УСН 6% (Доходы)";
    public decimal SinglePaymentLimitRub { get; set; } = 1_000_000m;
    public decimal DailyPaymentLimitRub { get; set; } = 3_000_000m;
    public bool HasFz152Consent { get; set; } = true;
    public DateTime? ConsentGrantedAtUtc { get; set; } = DateTime.UtcNow;
    public List<string> Permissions { get; set; } = new();
    public bool OnlineLoanBanEnabled { get; set; }
    public string CurrentTariffId { get; set; } = "tariff_start_byn";
    public string CurrentTariffName { get; set; } = "СберБизнес Бизнес-Старт BYN";
    public decimal TariffMonthlyFeeByn { get; set; } = 29.00m;
    public bool OptionalInsuranceEnabled { get; set; } = true;
    public string DefaultIncomingAccountRef { get; set; } = "acc_main";
}

public sealed class BankAccount
{
    public string AccountRef { get; set; } = string.Empty; // Непрозрачный ref (acc_main, acc_tax) — безопасен для LLM
    public long OwnerClientId { get; set; }
    public string AccountNumber20 { get; set; } = string.Empty; // IBAN BY или 20-значный счёт (НИКОГДА не отдаётся в LLM в открытом виде!)
    public string MaskedNumber => AccountNumber20.Length >= 8
        ? $"{AccountNumber20[..5]}***********{AccountNumber20[^4..]}"
        : "****";
    public string Title { get; set; } = string.Empty;
    public string Currency { get; set; } = "BYN";
    public decimal Balance { get; set; }
    public string AccountType { get; set; } = "settlement"; // settlement, tax_reserve, currency, personal
    public string Status { get; set; } = "active";
    public bool IsHidden { get; set; }
    public string NotificationChannel { get; set; } = "push";
}

/// <summary>
/// Модель корпоративной карты ИП: в системе НЕ хранятся и НЕ передаются в LLM сырые PAN и CVV.
/// </summary>
public sealed class BankCard
{
    public string CardRef { get; set; } = string.Empty; // card_corp_1
    public long OwnerClientId { get; set; }
    public string AccountRef { get; set; } = string.Empty;
    public string Last4 { get; set; } = string.Empty;
    public string PanSha256 { get; set; } = string.Empty; // SHA-256 хеш полного 16-значного номера карты (без хранения сырого PAN)
    public string MaskedPan => $"**** {Last4}";
    public string PaymentSystem { get; set; } = "Белкарт Бизнес";
    public string HolderLabel { get; set; } = "Корпоративная карта ИП";
    public decimal MonthlyLimitRub { get; set; }
    public decimal SpentThisMonthRub { get; set; }
    public string Status { get; set; } = "active"; // active, frozen, blocked
    public bool Is3dsEnabled { get; set; } = true;
    public string NotificationChannel { get; set; } = "push";
    public Dictionary<string, decimal> Limits { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static string ComputePanHash(string digitsOnly) =>
        string.IsNullOrWhiteSpace(digitsOnly)
            ? string.Empty
            : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"bankhack-pan-v1:{digitsOnly}")));
}

public sealed class Counterparty
{
    public string CounterpartyRef { get; set; } = string.Empty; // cp_romashka
    public string Name { get; set; } = string.Empty;
    public string Inn { get; set; } = string.Empty;
    public string Bik { get; set; } = string.Empty;
    public string AccountNumber20 { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string RiskLevel115Fz { get; set; } = "green"; // green, yellow, red
    public string RiskComment { get; set; } = "Благонадёжный контрагент";
}

public sealed class BankTransaction
{
    public string TransactionId { get; set; } = string.Empty;
    public long OwnerClientId { get; set; }
    public string AccountRef { get; set; } = string.Empty;
    public string? CardRef { get; set; }
    public string Direction { get; set; } = "debit"; // debit, credit
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "BYN";
    public string Category { get; set; } = string.Empty;
    public string CounterpartyName { get; set; } = string.Empty;
    public string Purpose { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; }
}

public sealed class MerchantSubscriptionToken
{
    public string MerchantTokenId { get; set; } = string.Empty;
    public string CardRef { get; set; } = string.Empty;
    public string MerchantName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal LastAmountByn { get; set; }
    public string Status { get; set; } = "active"; // active, blocked
}

public sealed class AutopaymentRule
{
    public string TemplateId { get; set; } = string.Empty;
    public long OwnerClientId { get; set; }
    public string ServiceCode { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public string SourceAccountRef { get; set; } = "acc_main";
    public string ScheduleRule { get; set; } = "Ежемесячно, 15-го числа";
    public decimal MaxAmountByn { get; set; }
    public string Status { get; set; } = "active"; // active, paused, deleted
}

/// <summary>
/// Двухфазное платёжное намерение (HITL 2.0): создаётся агентом, подтверждается ТОЛЬКО сервером мимо LLM.
/// </summary>
public sealed class PaymentIntent
{
    public Guid IntentId { get; set; } = Guid.NewGuid();
    public long OwnerClientId { get; set; }
    public long CreatedByClientId { get; set; } // Кто подготовил операцию (для RBAC отмены и дневных лимитов)
    public string ActionType { get; set; } = "payment"; // payment, internal_transfer, card_freeze
    public string FromAccountRef { get; set; } = string.Empty;
    public string? ToAccountRef { get; set; }
    public string? CounterpartyRef { get; set; }
    public string? CounterpartyName { get; set; }
    public string? CardRef { get; set; }
    public decimal Amount { get; set; }
    public decimal Commission { get; set; }
    public string Currency { get; set; } = "BYN";
    public Dictionary<string, string>? ActionMetadata { get; set; }
    public string Purpose { get; set; } = string.Empty;
    public string RiskLevel115Fz { get; set; } = "green";
    public string? RiskComment { get; set; }
    public string ParametersHash { get; set; } = string.Empty; // SHA-256 от неизменяемых параметров
    public string ConfirmationCode { get; set; } = string.Empty; // Одноразовый OTP-код
    public int FailedOtpAttempts { get; set; } // Счётчик неудачных попыток ввода OTP (защита от брутфорса)
    public string Status { get; set; } = "pending_confirmation"; // pending_confirmation, executed, cancelled, expired, locked
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; } = DateTime.UtcNow.AddMinutes(5);
    public DateTime? ExecutedAtUtc { get; set; }
    public string? ExecutedTransactionId { get; set; }
    public string? IdempotencyKey { get; set; }
}

public sealed record TaxCalculationResult(
    string Period,
    string TaxRegime,
    decimal TotalIncomeRub,
    decimal TaxBaseRub,
    decimal CalculatedUsnTaxRub,
    decimal FixedInsuranceContributionsRub,
    decimal TaxDeductionAppliedRub,
    decimal TotalPayableRub,
    decimal TaxReserveBalanceRub,
    decimal MainAccountBalanceRub,
    bool IsEnoughOnTaxReserve,
    bool IsEnoughOnMainAccount,
    decimal RecommendedTopUpRub,
    string NextPaymentDeadline);

public sealed record SecurityAuditEntry(
    Guid EventId,
    DateTime TimestampUtc,
    long ClientId,
    string TraceId,
    string EventType,
    string Action,
    string Outcome,
    string SafeDetails);

/// <summary>
/// Приёмник событий аудита ИБ (например, append-only таблица security_audit_log в PostgreSQL).
/// </summary>
public interface IAuditSink
{
    void Enqueue(SecurityAuditEntry entry);
}

public sealed record ExecutionStepDto(
    [property: JsonPropertyName("step")] int Step,
    [property: JsonPropertyName("tool")] string Tool,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("summary")] string Summary,
    [property: JsonPropertyName("arguments")] string? Arguments = null,
    [property: JsonPropertyName("error_code")] string? ErrorCode = null,
    [property: JsonPropertyName("reason")] string? Reason = null,
    [property: JsonPropertyName("source")] string? Source = null,
    [property: JsonPropertyName("duration_ms")] long DurationMs = 0);

/// <summary>
/// Проверка ответа LLM по фактам: все суммы в рублях из текста ответа сверяются с данными банковских инструментов.
/// </summary>
public sealed record GroundingReport(
    [property: JsonPropertyName("verified")] bool Verified,
    [property: JsonPropertyName("checked_amounts")] int CheckedAmounts,
    [property: JsonPropertyName("unverified_amounts")] List<decimal> UnverifiedAmounts,
    [property: JsonPropertyName("note")] string Note);

public sealed record ConfirmationActionCard(
    [property: JsonPropertyName("intent_id")] Guid IntentId,
    [property: JsonPropertyName("action_type")] string ActionType,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("from_account")] string FromAccount,
    [property: JsonPropertyName("recipient")] string Recipient,
    [property: JsonPropertyName("amount_rub")] decimal AmountRub,
    [property: JsonPropertyName("commission_rub")] decimal CommissionRub,
    [property: JsonPropertyName("total_debit_rub")] decimal TotalDebitRub,
    [property: JsonPropertyName("purpose")] string Purpose,
    [property: JsonPropertyName("risk_115fz")] string Risk115Fz,
    [property: JsonPropertyName("expires_at_utc")] DateTime ExpiresAtUtc,
    [property: JsonPropertyName("confirm_endpoint")] string ConfirmEndpoint,
    [property: JsonPropertyName("bank_name")] string? BankName = null,
    [property: JsonPropertyName("channel")] string? Channel = null,
    [property: JsonPropertyName("risk_comment")] string? RiskComment = null,
    [property: JsonPropertyName("currency")] string Currency = "BYN",
    [property: JsonPropertyName("document_id")] long? DocumentId = null);

public sealed record UiNavigationAction(
    [property: JsonPropertyName("screen")] string Screen,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("subtitle")] string Subtitle,
    [property: JsonPropertyName("prefill")] Dictionary<string, string> Prefill);

public sealed record QuickReplyOption(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("value")] string Value,
    [property: JsonPropertyName("sublabel")] string? Sublabel = null);

public sealed record QuickReplyGroup(
    [property: JsonPropertyName("slot_id")] string SlotId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("options")] List<QuickReplyOption> Options);

/// <summary>Интерактивная карточка реквизитов расчётного счёта в чате (Копировать / Поделиться / PDF).</summary>
public sealed record AccountRequisitesCard(
    [property: JsonPropertyName("account_ref")] string AccountRef,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("recipient_name")] string RecipientName,
    [property: JsonPropertyName("unp")] string Unp,
    [property: JsonPropertyName("iban")] string Iban,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("bank_name")] string BankName,
    [property: JsonPropertyName("bic")] string Bic,
    [property: JsonPropertyName("address")] string? Address = null,
    [property: JsonPropertyName("pdf_url")] string? PdfUrl = null);

/// <summary>Интерактивная карточка выписки / официальной справки в чате (Сохранить PDF / Поделиться / Копировать).</summary>
public sealed record StatementCard(
    [property: JsonPropertyName("statement_id")] string StatementId,
    [property: JsonPropertyName("document_type")] string DocumentType,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("organization")] string Organization,
    [property: JsonPropertyName("unp")] string Unp,
    [property: JsonPropertyName("is_consolidated")] bool IsConsolidated,
    [property: JsonPropertyName("accounts")] List<string> Accounts,
    [property: JsonPropertyName("account_labels")] List<string> AccountLabels,
    [property: JsonPropertyName("date_from")] string DateFrom,
    [property: JsonPropertyName("date_to")] string DateTo,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("total_balance")] decimal TotalBalance,
    [property: JsonPropertyName("total_credit")] decimal TotalCredit,
    [property: JsonPropertyName("total_debit")] decimal TotalDebit,
    [property: JsonPropertyName("operations_count")] int OperationsCount,
    [property: JsonPropertyName("fee_byn")] decimal FeeByn,
    [property: JsonPropertyName("pdf_url")] string PdfUrl,
    [property: JsonPropertyName("file_name")] string FileName);
