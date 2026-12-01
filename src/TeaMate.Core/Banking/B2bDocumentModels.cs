using System.Globalization;
using System.Text.Json.Serialization;

namespace TeaMate.Core.Banking;

public sealed record B2bBranch(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("bic")] string? Bic,
    [property: JsonPropertyName("nameBic")] string NameBic);

public sealed record B2bLegalType(
    [property: JsonPropertyName("id")] int? Id,
    [property: JsonPropertyName("nameShort")] string NameShort,
    [property: JsonPropertyName("description")] string Description);

public sealed record B2bAddress(
    [property: JsonPropertyName("address")] string Address,
    [property: JsonPropertyName("country")] string Country,
    [property: JsonPropertyName("region")] string? Region = null,
    [property: JsonPropertyName("zip")] string? Zip = null);

public sealed record B2bContacts(
    [property: JsonPropertyName("chiefName")] string? ChiefName,
    [property: JsonPropertyName("chiefPhone")] string? ChiefPhone);

public sealed class B2bClient
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("branch")]
    public B2bBranch Branch { get; set; } = new(342, "BPSBBY2X", "ОАО 'СБЕР БАНК' Г.МИНСК");

    [JsonPropertyName("unp")]
    public string Unp { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public B2bLegalType Type { get; set; } = new(1, "ИП", "Индивидуальный предприниматель");

    [JsonPropertyName("lawAddress")]
    public B2bAddress LawAddress { get; set; } = new(string.Empty, "Республика Беларусь");

    [JsonPropertyName("contacts")]
    public B2bContacts? Contacts { get; set; }

    [JsonPropertyName("accounts")]
    public List<string> Accounts { get; set; } = new();

    [JsonIgnore]
    public decimal? RequiresSecondSignThresholdByn { get; set; }
}

public sealed record B2bCurrency(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("alphaCode")] string AlphaCode);

public sealed class B2bAccountBalance
{
    [JsonPropertyName("accountNumber")]
    public string AccountNumber { get; set; } = string.Empty;

    [JsonPropertyName("clientId")]
    public long ClientId { get; set; }

    [JsonPropertyName("currency")]
    public B2bCurrency Currency { get; set; } = new("933", "BYN");

    [JsonIgnore]
    public decimal BalanceAmount { get; set; }

    [JsonPropertyName("balance")]
    public string Balance => BalanceAmount.ToString("0.00", CultureInfo.InvariantCulture);

    [JsonIgnore]
    public string Title { get; set; } = "Расчётный счёт";
}

public sealed class B2bCounterparty
{
    [JsonPropertyName("counterparty_id")]
    public string CounterpartyId { get; set; } = string.Empty;

    [JsonIgnore]
    public List<long> OwnerClientIds { get; set; } = new();

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("unp")]
    public string Unp { get; set; } = string.Empty;

    [JsonPropertyName("account")]
    public string Account { get; set; } = string.Empty;

    [JsonPropertyName("bank")]
    public string Bank { get; set; } = string.Empty;

    [JsonPropertyName("bic")]
    public string Bic { get; set; } = string.Empty;
}

public sealed class B2bDocumentAttribute
{
    [JsonPropertyName("enumName")]
    public string EnumName { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public string? Value { get; set; }
}

public sealed class B2bDocumentStatus
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("businessDescription")]
    public string? BusinessDescription { get; set; }

    [JsonPropertyName("iconName")]
    public string IconName { get; set; } = "Warning";

    [JsonPropertyName("statusColor")]
    public string StatusColor { get; set; } = "#6B7280";
}

public sealed class B2bDocument
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonIgnore]
    public long ClientId { get; set; }

    [JsonPropertyName("docType")]
    public string DocType { get; set; } = "PAYDOCBY";

    [JsonPropertyName("attributes")]
    public List<B2bDocumentAttribute> Attributes { get; set; } = new();

    [JsonPropertyName("status")]
    public B2bDocumentStatus Status { get; set; } = new();

    [JsonPropertyName("customerCreatorId")]
    public long CustomerCreatorId { get; set; }

    [JsonPropertyName("postClientCreatorId")]
    public long? PostClientCreatorId { get; set; }

    [JsonPropertyName("serviceType")]
    public string ServiceType { get; set; } = "MOBILE_CLIENT";

    [JsonPropertyName("isFavorite")]
    public bool IsFavorite { get; set; }

    [JsonIgnore]
    public List<long> SignedByUsers { get; set; } = new();

    public string? GetAttr(string enumName) =>
        Attributes.FirstOrDefault(a => string.Equals(a.EnumName, enumName, StringComparison.OrdinalIgnoreCase))?.Value;

    public void SetAttr(string enumName, string? value)
    {
        var existing = Attributes.FirstOrDefault(a => string.Equals(a.EnumName, enumName, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Value = value;
        }
        else
        {
            Attributes.Add(new B2bDocumentAttribute { EnumName = enumName, Value = value });
        }
    }

    public decimal GetAmount()
    {
        var raw = GetAttr("COMMON_COLUMNS_AMOUNT");
        if (string.IsNullOrWhiteSpace(raw)) return 0m;
        return decimal.TryParse(raw.Replace(',', '.').Replace(" ", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var val)
            ? val
            : 0m;
    }

    public B2bDocument Clone() => new()
    {
        Id = Id,
        ClientId = ClientId,
        DocType = DocType,
        Attributes = Attributes.Select(a => new B2bDocumentAttribute { EnumName = a.EnumName, Value = a.Value }).ToList(),
        Status = new B2bDocumentStatus
        {
            Id = Status.Id,
            Name = Status.Name,
            BusinessDescription = Status.BusinessDescription,
            IconName = Status.IconName,
            StatusColor = Status.StatusColor
        },
        CustomerCreatorId = CustomerCreatorId,
        PostClientCreatorId = PostClientCreatorId,
        ServiceType = ServiceType,
        IsFavorite = IsFavorite,
        SignedByUsers = SignedByUsers.ToList()
    };
}

public sealed record B2bActorContext(
    long AuthClientId,
    string Role,
    long UserId,
    long? PostClientId = null);

public sealed record CreateB2bDocumentRequest(
    [property: JsonPropertyName("docType")] string? DocType,
    [property: JsonPropertyName("serviceType")] string? ServiceType,
    [property: JsonPropertyName("customerCreatorId")] long? CustomerCreatorId = null);

public sealed record PatchB2bDocumentRequest(
    [property: JsonPropertyName("isFavorite")] bool? IsFavorite = null,
    [property: JsonPropertyName("attributes")] List<B2bDocumentAttribute>? Attributes = null);

public sealed record SignB2bDocumentRequest(
    [property: JsonPropertyName("signerId")] long? SignerId,
    [property: JsonPropertyName("postClientSignerId")] long? PostClientSignerId,
    [property: JsonPropertyName("signType")] string SignType,
    [property: JsonPropertyName("signature")] string Signature,
    [property: JsonPropertyName("certificateSerial")] string? CertificateSerial = null);

public sealed record RejectB2bDocumentRequest(
    [property: JsonPropertyName("reason")] string Reason);

public sealed record B2bChaosConfig(
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("statusCode")] int StatusCode = 500,
    [property: JsonPropertyName("targetPathPrefix")] string TargetPathPrefix = "/api/v1/clients/");

public sealed record B2bAuditEntry(
    [property: JsonPropertyName("timestampUtc")] DateTime TimestampUtc,
    [property: JsonPropertyName("requestId")] string RequestId,
    [property: JsonPropertyName("clientId")] long ClientId,
    [property: JsonPropertyName("actorRole")] string ActorRole,
    [property: JsonPropertyName("endpoint")] string Endpoint,
    [property: JsonPropertyName("httpStatus")] int HttpStatus,
    [property: JsonPropertyName("documentId")] long? DocumentId,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("confirmationStatus")] string ConfirmationStatus,
    [property: JsonPropertyName("durationMs")] long DurationMs,
    [property: JsonPropertyName("errorCode")] string? ErrorCode = null,
    [property: JsonPropertyName("details")] string? Details = null);

public sealed record B2bApiResult<T>(
    bool IsSuccess,
    int HttpStatus,
    T? Data = default,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public sealed record DocumentSliderItem(
    [property: JsonPropertyName("document_id")] long DocumentId,
    [property: JsonPropertyName("doc_type")] string DocType,
    [property: JsonPropertyName("doc_number")] string DocNumber,
    [property: JsonPropertyName("doc_date")] string DocDate,
    [property: JsonPropertyName("status_id")] int StatusId,
    [property: JsonPropertyName("status_name")] string StatusName,
    [property: JsonPropertyName("filter_bucket")] string FilterBucket,
    [property: JsonPropertyName("status_color")] string StatusColor,
    [property: JsonPropertyName("icon_name")] string IconName,
    [property: JsonPropertyName("business_description")] string? BusinessDescription,
    [property: JsonPropertyName("amount")] decimal Amount,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("payment_type_label")] string PaymentTypeLabel,
    [property: JsonPropertyName("counterparty_name")] string CounterpartyName,
    [property: JsonPropertyName("counterparty_unp")] string CounterpartyUnp,
    [property: JsonPropertyName("counterparty_account_masked")] string CounterpartyAccountMasked,
    [property: JsonPropertyName("customer_account_masked")] string CustomerAccountMasked,
    [property: JsonPropertyName("purpose")] string Purpose,
    [property: JsonPropertyName("is_favorite")] bool IsFavorite,
    [property: JsonPropertyName("allowed_actions")] List<string> AllowedActions,
    [property: JsonPropertyName("role_restriction_note")] string? RoleRestrictionNote = null);

public sealed record DocumentSliderGroup(
    [property: JsonPropertyName("group_id")] string GroupId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("active_filter")] string ActiveFilter,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("documents")] List<DocumentSliderItem> Documents);

public sealed record ApiCallTrace(
    [property: JsonPropertyName("endpoint")] string Endpoint,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("http_status")] int HttpStatus,
    [property: JsonPropertyName("key_numbers")] List<string> KeyNumbers,
    [property: JsonPropertyName("raw_record_ids")] List<string> RawRecordIds);

public sealed record DecisionTraceRecord(
    [property: JsonPropertyName("trace_id")] string TraceId,
    [property: JsonPropertyName("timestamp_utc")] DateTime TimestampUtc,
    [property: JsonPropertyName("user_query")] string UserQuery,
    [property: JsonPropertyName("api_calls")] List<ApiCallTrace> ApiCalls,
    [property: JsonPropertyName("facts_from_api")] List<string> FactsFromApi,
    [property: JsonPropertyName("assumptions")] List<string> Assumptions,
    [property: JsonPropertyName("data_gaps")] List<string> DataGaps,
    [property: JsonPropertyName("clarification_reason")] string? ClarificationReason = null,
    [property: JsonPropertyName("error_explanation")] string? ErrorExplanation = null);

public sealed record CashflowForecastResult(
    [property: JsonPropertyName("client_id")] long ClientId,
    [property: JsonPropertyName("horizon_days")] int HorizonDays,
    [property: JsonPropertyName("accounts_count")] int AccountsCount,
    [property: JsonPropertyName("total_balance_byn")] decimal TotalBalanceByn,
    [property: JsonPropertyName("pending_documents_count")] int PendingDocumentsCount,
    [property: JsonPropertyName("pending_documents_sum_byn")] decimal PendingDocumentsSumByn,
    [property: JsonPropertyName("balance_after_pending_byn")] decimal BalanceAfterPendingByn,
    [property: JsonPropertyName("avg_historical_outflow_byn")] decimal AvgHistoricalOutflowByn,
    [property: JsonPropertyName("projected_remainder_byn")] decimal ProjectedRemainderByn,
    [property: JsonPropertyName("deficit_byn")] decimal DeficitByn,
    [property: JsonPropertyName("is_sufficient")] bool IsSufficient,
    [property: JsonPropertyName("facts")] List<string> Facts,
    [property: JsonPropertyName("assumptions")] List<string> Assumptions,
    [property: JsonPropertyName("data_gaps")] List<string> DataGaps);
