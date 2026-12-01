namespace TeaMate.Core.Banking;

public interface IB2bBankApiService
{
    long ResolveB2bClientId(long authClientId);
    bool CanAccessClient(long authClientId, long targetClientId);

    B2bChaosConfig GetChaosConfig();
    B2bChaosConfig SetChaosConfig(B2bChaosConfig config);
    int? CheckSimulatedError(string requestPath, int? headerErrorStatus = null);

    B2bApiResult<B2bClient> GetClient(long clientId, B2bActorContext actor, string requestId, int? simulatedError = null);
    B2bApiResult<B2bAccountBalance> GetAccountBalance(string accountNumber, B2bActorContext actor, string requestId, int? simulatedError = null);
    B2bApiResult<IReadOnlyList<B2bAccountBalance>> GetClientAccountsWithBalances(long clientId, B2bActorContext actor, string requestId, int? simulatedError = null);
    B2bApiResult<IReadOnlyList<B2bCounterparty>> GetCounterparties(long clientId, B2bActorContext actor, string requestId, string? unp = null, string? name = null, int? simulatedError = null);

    B2bApiResult<IReadOnlyList<B2bDocument>> GetDocuments(
        long clientId,
        B2bActorContext actor,
        string requestId,
        string? docType = null,
        int? statusId = null,
        string? statusGroup = null,
        string? dateFrom = null,
        string? dateTo = null,
        bool? isFavorite = null,
        string? counterparty = null,
        int limit = 20,
        int offset = 0,
        int? simulatedError = null);

    B2bApiResult<B2bDocument> GetDocumentById(long clientId, long documentId, B2bActorContext actor, string requestId, int? simulatedError = null);

    B2bApiResult<long> CreateDocument(
        long clientId,
        CreateB2bDocumentRequest request,
        B2bActorContext actor,
        string requestId,
        string idempotencyKey,
        int? simulatedError = null);

    B2bApiResult<B2bDocument> PatchDocument(
        long clientId,
        long documentId,
        PatchB2bDocumentRequest request,
        B2bActorContext actor,
        string requestId,
        int? simulatedError = null);

    B2bApiResult<B2bDocument> SignDocument(
        long clientId,
        long documentId,
        SignB2bDocumentRequest request,
        B2bActorContext actor,
        string requestId,
        string idempotencyKey,
        int? simulatedError = null);

    B2bApiResult<B2bDocument> RejectDocument(
        long clientId,
        long documentId,
        RejectB2bDocumentRequest request,
        B2bActorContext actor,
        string requestId,
        int? simulatedError = null);

    B2bApiResult<string> GetDemoOtpForDocument(long clientId, long documentId, B2bActorContext actor);

    B2bApiResult<CashflowForecastResult> ComputeForecast(
        long clientId,
        B2bActorContext actor,
        string requestId,
        int horizonDays = 30,
        int? simulatedError = null);

    B2bApiResult<IReadOnlyList<B2bIncomingPayment>> GetIncomingPayments(
        long clientId,
        B2bActorContext actor,
        string requestId,
        string? payer = null,
        string? dateFrom = null,
        string? dateTo = null,
        string? accountNumber = null,
        int limit = 20,
        int? simulatedError = null);

    B2bApiResult<B2bCounterpartyRiskReport> CheckCounterpartyRisk(
        long clientId,
        B2bActorContext actor,
        string requestId,
        string? query = null,
        string? unp = null,
        int? simulatedError = null);

    B2bApiResult<IReadOnlyList<B2bBankMessage>> GetBankCorrespondence(
        long clientId,
        B2bActorContext actor,
        string requestId,
        string? filter = null,
        string? topic = null,
        int limit = 20,
        int? simulatedError = null);

    B2bApiResult<B2bBankMessage> SendBankMessage(
        long clientId,
        SendB2bBankMessageRequest request,
        B2bActorContext actor,
        string requestId,
        int? simulatedError = null);

    B2bApiResult<IReadOnlyList<B2bAccountRestriction>> GetAccountRestrictions(
        long clientId,
        B2bActorContext actor,
        string requestId,
        string? accountNumber = null,
        bool includeResolved = false,
        int? simulatedError = null);

    List<DocumentSliderItem> BuildSliderItems(IReadOnlyList<B2bDocument> docs, string actorRole);

    void RecordB2bAudit(B2bAuditEntry entry);
    IReadOnlyList<B2bAuditEntry> GetB2bAuditLog(long? clientId = null, int limit = 50);
    string GetClientSubscriptionTier(long clientId);
    void SetClientSubscriptionTier(long clientId, string tier);
    void ResetSeedData();
}
