using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace TeaMate.Core.Banking;

/// <summary>
/// Контекст изолированной демо-песочницы текущего HTTP-запроса (по заголовку X-Demo-Sandbox),
/// позволяющий нескольким пользователям/устройствам (например, жюри) работать с независимыми балансами.
/// </summary>
public static partial class DemoSandboxContext
{
    private static readonly AsyncLocal<string?> CurrentId = new();

    [GeneratedRegex(@"^[a-zA-Z0-9_-]{1,64}$", RegexOptions.Compiled)]
    private static partial Regex SafeSandboxIdRegex();

    public static string Current => string.IsNullOrWhiteSpace(CurrentId.Value) ? "default" : CurrentId.Value!;

    public static string Normalize(string? sandboxId)
    {
        var trimmed = (sandboxId ?? string.Empty).Trim();
        return trimmed.Length > 0 && SafeSandboxIdRegex().IsMatch(trimmed) ? trimmed : "default";
    }

    public static IDisposable Use(string? sandboxId)
    {
        var previous = CurrentId.Value;
        CurrentId.Value = Normalize(sandboxId);
        return new Scope(previous);
    }

    private sealed class Scope(string? previous) : IDisposable
    {
        public void Dispose() => CurrentId.Value = previous;
    }
}

/// <summary>
/// Маршрутизатор изолированных B2B-песочниц по устройству (`X-Demo-Sandbox`).
/// Для каждого нового sandboxId лениво создаётся отдельный экземпляр B2bMockBankService с исходными балансами и документами.
/// </summary>
public sealed class ScopedB2bBankService : IB2bBankApiService
{
    private sealed class Box(B2bMockBankService service)
    {
        public B2bMockBankService Service { get; } = service;
        public DateTime LastAccessUtc { get; set; } = DateTime.UtcNow;
    }

    private readonly IAuditSink? _auditSink;
    private readonly TimeSpan _ttl;
    private readonly int _maxSandboxes;
    private readonly ConcurrentDictionary<string, Box> _sandboxes = new(StringComparer.Ordinal);

    public ScopedB2bBankService(
        IAuditSink? auditSink = null,
        TimeSpan? ttl = null,
        int maxSandboxes = 200)
    {
        _auditSink = auditSink;
        _ttl = ttl ?? TimeSpan.FromMinutes(60);
        _maxSandboxes = Math.Max(10, maxSandboxes);
        _sandboxes["default"] = new Box(new B2bMockBankService(_auditSink));
    }

    private B2bMockBankService Active
    {
        get
        {
            var id = DemoSandboxContext.Current;
            if (_sandboxes.TryGetValue(id, out var existing))
            {
                existing.LastAccessUtc = DateTime.UtcNow;
                return existing.Service;
            }

            if (_sandboxes.Count >= _maxSandboxes)
            {
                PurgeExpired();
                if (_sandboxes.Count >= _maxSandboxes)
                {
                    var oldestKey = _sandboxes
                        .Where(kv => kv.Key != "default")
                        .OrderBy(kv => kv.Value.LastAccessUtc)
                        .Select(kv => kv.Key)
                        .FirstOrDefault();
                    if (oldestKey != null) _sandboxes.TryRemove(oldestKey, out _);
                }
            }

            var created = _sandboxes.GetOrAdd(id, _ => new Box(new B2bMockBankService(_auditSink)));
            created.LastAccessUtc = DateTime.UtcNow;
            return created.Service;
        }
    }

    public int PurgeExpired()
    {
        var cutoff = DateTime.UtcNow - _ttl;
        int removed = 0;
        foreach (var kv in _sandboxes)
        {
            if (kv.Key == "default") continue;
            if (kv.Value.LastAccessUtc < cutoff && _sandboxes.TryRemove(kv.Key, out _))
            {
                removed++;
            }
        }
        return removed;
    }

    public long ResolveB2bClientId(long authClientId) => Active.ResolveB2bClientId(authClientId);
    public bool CanAccessClient(long authClientId, long targetClientId) => Active.CanAccessClient(authClientId, targetClientId);
    public B2bChaosConfig GetChaosConfig() => Active.GetChaosConfig();
    public B2bChaosConfig SetChaosConfig(B2bChaosConfig config) => Active.SetChaosConfig(config);
    public int? CheckSimulatedError(string requestPath, int? headerErrorStatus = null) => Active.CheckSimulatedError(requestPath, headerErrorStatus);
    public B2bApiResult<B2bClient> GetClient(long clientId, B2bActorContext actor, string requestId, int? simulatedError = null) => Active.GetClient(clientId, actor, requestId, simulatedError);
    public B2bApiResult<B2bAccountBalance> GetAccountBalance(string accountNumber, B2bActorContext actor, string requestId, int? simulatedError = null) => Active.GetAccountBalance(accountNumber, actor, requestId, simulatedError);
    public B2bApiResult<IReadOnlyList<B2bAccountBalance>> GetClientAccountsWithBalances(long clientId, B2bActorContext actor, string requestId, int? simulatedError = null) => Active.GetClientAccountsWithBalances(clientId, actor, requestId, simulatedError);
    public B2bApiResult<IReadOnlyList<B2bCounterparty>> GetCounterparties(long clientId, B2bActorContext actor, string requestId, string? unp = null, string? name = null, int? simulatedError = null) => Active.GetCounterparties(clientId, actor, requestId, unp, name, simulatedError);

    public B2bApiResult<IReadOnlyList<B2bDocument>> GetDocuments(
        long clientId, B2bActorContext actor, string requestId, string? docType = null, int? statusId = null,
        string? statusGroup = null, string? dateFrom = null, string? dateTo = null, bool? isFavorite = null,
        string? counterparty = null, int limit = 20, int offset = 0, int? simulatedError = null)
        => Active.GetDocuments(clientId, actor, requestId, docType, statusId, statusGroup, dateFrom, dateTo, isFavorite, counterparty, limit, offset, simulatedError);

    public B2bApiResult<B2bDocument> GetDocumentById(long clientId, long documentId, B2bActorContext actor, string requestId, int? simulatedError = null)
        => Active.GetDocumentById(clientId, documentId, actor, requestId, simulatedError);

    public B2bApiResult<long> CreateDocument(long clientId, CreateB2bDocumentRequest request, B2bActorContext actor, string requestId, string idempotencyKey, int? simulatedError = null)
        => Active.CreateDocument(clientId, request, actor, requestId, idempotencyKey, simulatedError);

    public B2bApiResult<B2bDocument> PatchDocument(long clientId, long documentId, PatchB2bDocumentRequest request, B2bActorContext actor, string requestId, int? simulatedError = null)
        => Active.PatchDocument(clientId, documentId, request, actor, requestId, simulatedError);

    public B2bApiResult<B2bDocument> SignDocument(long clientId, long documentId, SignB2bDocumentRequest request, B2bActorContext actor, string requestId, string idempotencyKey, int? simulatedError = null)
        => Active.SignDocument(clientId, documentId, request, actor, requestId, idempotencyKey, simulatedError);

    public B2bApiResult<B2bDocument> RejectDocument(long clientId, long documentId, RejectB2bDocumentRequest request, B2bActorContext actor, string requestId, int? simulatedError = null)
        => Active.RejectDocument(clientId, documentId, request, actor, requestId, simulatedError);

    public B2bApiResult<string> GetDemoOtpForDocument(long clientId, long documentId, B2bActorContext actor)
        => Active.GetDemoOtpForDocument(clientId, documentId, actor);

    public B2bApiResult<CashflowForecastResult> ComputeForecast(long clientId, B2bActorContext actor, string requestId, int horizonDays = 30, int? simulatedError = null)
        => Active.ComputeForecast(clientId, actor, requestId, horizonDays, simulatedError);

    public B2bApiResult<IReadOnlyList<B2bIncomingPayment>> GetIncomingPayments(long clientId, B2bActorContext actor, string requestId, string? payer = null, string? dateFrom = null, string? dateTo = null, string? accountNumber = null, int limit = 20, int? simulatedError = null)
        => Active.GetIncomingPayments(clientId, actor, requestId, payer, dateFrom, dateTo, accountNumber, limit, simulatedError);

    public B2bApiResult<B2bCounterpartyRiskReport> CheckCounterpartyRisk(long clientId, B2bActorContext actor, string requestId, string? query = null, string? unp = null, int? simulatedError = null)
        => Active.CheckCounterpartyRisk(clientId, actor, requestId, query, unp, simulatedError);

    public B2bApiResult<IReadOnlyList<B2bBankMessage>> GetBankCorrespondence(long clientId, B2bActorContext actor, string requestId, string? filter = null, string? topic = null, int limit = 20, int? simulatedError = null)
        => Active.GetBankCorrespondence(clientId, actor, requestId, filter, topic, limit, simulatedError);

    public B2bApiResult<B2bBankMessage> SendBankMessage(long clientId, SendB2bBankMessageRequest request, B2bActorContext actor, string requestId, int? simulatedError = null)
        => Active.SendBankMessage(clientId, request, actor, requestId, simulatedError);

    public B2bApiResult<IReadOnlyList<B2bAccountRestriction>> GetAccountRestrictions(long clientId, B2bActorContext actor, string requestId, string? accountNumber = null, bool includeResolved = false, int? simulatedError = null)
        => Active.GetAccountRestrictions(clientId, actor, requestId, accountNumber, includeResolved, simulatedError);

    public List<DocumentSliderItem> BuildSliderItems(IReadOnlyList<B2bDocument> docs, string actorRole)
        => Active.BuildSliderItems(docs, actorRole);

    public void RecordB2bAudit(B2bAuditEntry entry) => Active.RecordB2bAudit(entry);
    public IReadOnlyList<B2bAuditEntry> GetB2bAuditLog(long? clientId = null, int limit = 50) => Active.GetB2bAuditLog(clientId, limit);
    public string GetClientSubscriptionTier(long clientId) => Active.GetClientSubscriptionTier(clientId);
    public void SetClientSubscriptionTier(long clientId, string tier) => Active.SetClientSubscriptionTier(clientId, tier);
    public void ResetSeedData() => Active.ResetSeedData();
}

/// <summary>
/// Маршрутизатор изолированных песочниц для IBankService (счета, карты, интенты и согласия) по `X-Demo-Sandbox`.
/// </summary>
public sealed class ScopedBankService : IBankService
{
    private sealed class Box(MockBankService service)
    {
        public MockBankService Service { get; } = service;
        public DateTime LastAccessUtc { get; set; } = DateTime.UtcNow;
    }

    private readonly IAuditSink? _auditSink;
    private readonly TimeSpan _ttl;
    private readonly int _maxSandboxes;
    private readonly ConcurrentDictionary<string, Box> _sandboxes = new(StringComparer.Ordinal);

    public ScopedBankService(
        IAuditSink? auditSink = null,
        TimeSpan? ttl = null,
        int maxSandboxes = 200)
    {
        _auditSink = auditSink;
        _ttl = ttl ?? TimeSpan.FromMinutes(60);
        _maxSandboxes = Math.Max(10, maxSandboxes);
        _sandboxes["default"] = new Box(new MockBankService(_auditSink));
    }

    private MockBankService Active
    {
        get
        {
            var id = DemoSandboxContext.Current;
            if (_sandboxes.TryGetValue(id, out var existing))
            {
                existing.LastAccessUtc = DateTime.UtcNow;
                return existing.Service;
            }

            if (_sandboxes.Count >= _maxSandboxes)
            {
                PurgeExpired();
                if (_sandboxes.Count >= _maxSandboxes)
                {
                    var oldestKey = _sandboxes
                        .Where(kv => kv.Key != "default")
                        .OrderBy(kv => kv.Value.LastAccessUtc)
                        .Select(kv => kv.Key)
                        .FirstOrDefault();
                    if (oldestKey != null) _sandboxes.TryRemove(oldestKey, out _);
                }
            }

            var created = _sandboxes.GetOrAdd(id, _ => new Box(new MockBankService(_auditSink)));
            created.LastAccessUtc = DateTime.UtcNow;
            return created.Service;
        }
    }

    public int PurgeExpired()
    {
        var cutoff = DateTime.UtcNow - _ttl;
        int removed = 0;
        foreach (var kv in _sandboxes)
        {
            if (kv.Key == "default") continue;
            if (kv.Value.LastAccessUtc < cutoff && _sandboxes.TryRemove(kv.Key, out _))
            {
                removed++;
            }
        }
        return removed;
    }

    public BankClientProfile? GetClientProfile(long clientId) => Active.GetClientProfile(clientId);
    public bool SetFz152Consent(long clientId, bool granted, string traceId) => Active.SetFz152Consent(clientId, granted, traceId);
    public IReadOnlyList<BankAccount> GetAccounts(long clientId) => Active.GetAccounts(clientId);
    public IReadOnlyList<BankCard> GetCards(long clientId) => Active.GetCards(clientId);
    public IReadOnlyList<BankTransaction> GetTransactions(long clientId, string? accountRef = null, string? cardRef = null, string? category = null, int days = 30) => Active.GetTransactions(clientId, accountRef, cardRef, category, days);
    public IReadOnlyList<MerchantSubscriptionToken> GetCardMerchantTokens(long clientId, string? cardRef = null) => Active.GetCardMerchantTokens(clientId, cardRef);
    public IReadOnlyList<AutopaymentRule> GetAutopayments(long clientId) => Active.GetAutopayments(clientId);
    public Dictionary<string, decimal> GetSpendingByCategory(long clientId, int days = 30) => Active.GetSpendingByCategory(clientId, days);
    public IReadOnlyList<Counterparty> SearchCounterparties(string query) => Active.SearchCounterparties(query);
    public TaxCalculationResult CalculateTaxUsn(long clientId, int days = 90) => Active.CalculateTaxUsn(clientId, days);

    public BankOperationResult<PaymentIntent> PrepareActionIntent(long clientId, string actionType, string titleOrRecipient, string fromAccountRef, decimal amountByn, string purpose, string traceId, string? toAccountRef = null, string? cardRef = null, string? requiredPermission = null, Dictionary<string, string>? actionMetadata = null)
        => Active.PrepareActionIntent(clientId, actionType, titleOrRecipient, fromAccountRef, amountByn, purpose, traceId, toAccountRef, cardRef, requiredPermission, actionMetadata);

    public BankOperationResult<PaymentIntent> PreparePayment(long clientId, string fromAccountRef, string counterpartyQueryOrRef, decimal amountRub, string purpose, string traceId)
        => Active.PreparePayment(clientId, fromAccountRef, counterpartyQueryOrRef, amountRub, purpose, traceId);

    public BankOperationResult<PaymentIntent> PrepareInternalTransfer(long clientId, string fromAccountRef, string toAccountRef, decimal amountRub, string purpose, string traceId)
        => Active.PrepareInternalTransfer(clientId, fromAccountRef, toAccountRef, amountRub, purpose, traceId);

    public BankOperationResult<PaymentIntent> PrepareCardFreeze(long clientId, string cardRefOrLast4, string reason, string traceId)
        => Active.PrepareCardFreeze(clientId, cardRefOrLast4, reason, traceId);

    public BankOperationResult<PaymentIntent> PrepareCustomTransfer(long clientId, string actionType, string fromAccountRef, string recipientDisplay, string? bankName, decimal amountRub, string purpose, string traceId)
        => Active.PrepareCustomTransfer(clientId, actionType, fromAccountRef, recipientDisplay, bankName, amountRub, purpose, traceId);

    public BankOperationResult<PaymentIntent> ConfirmIntent(long clientId, Guid intentId, string confirmationCode, string? idempotencyKey = null, string? traceId = null)
        => Active.ConfirmIntent(clientId, intentId, confirmationCode, idempotencyKey, traceId);

    public BankOperationResult<PaymentIntent> CancelIntent(long clientId, Guid intentId, string? traceId = null)
        => Active.CancelIntent(clientId, intentId, traceId);

    public BankOperationResult<string> GetDemoOtpCode(long clientId, Guid intentId) => Active.GetDemoOtpCode(clientId, intentId);
    public IReadOnlyList<PaymentIntent> GetClientIntents(long clientId) => Active.GetClientIntents(clientId);
    public IReadOnlyList<SecurityAuditEntry> GetAuditLog(long? clientId = null, int limit = 50) => Active.GetAuditLog(clientId, limit);
    public void RecordAudit(long clientId, string traceId, string eventType, string action, string outcome, string safeDetails) => Active.RecordAudit(clientId, traceId, eventType, action, outcome, safeDetails);
}
