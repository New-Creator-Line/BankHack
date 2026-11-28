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
    IReadOnlyList<MerchantSubscriptionToken> GetCardMerchantTokens(long clientId, string? cardRef = null);
    IReadOnlyList<AutopaymentRule> GetAutopayments(long clientId);
    Dictionary<string, decimal> GetSpendingByCategory(long clientId, int days = 30);
    IReadOnlyList<Counterparty> SearchCounterparties(string query);
    TaxCalculationResult CalculateTaxUsn(long clientId, int days = 90);

    BankOperationResult<PaymentIntent> PrepareActionIntent(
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
        Dictionary<string, string>? actionMetadata = null);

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
