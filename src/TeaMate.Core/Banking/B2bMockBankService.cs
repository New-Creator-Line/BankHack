using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TeaMate.Core.Banking;

public sealed partial class B2bMockBankService : IB2bBankApiService
{
    private static readonly Regex IbanByRegex = new(@"^BY\d{2}[A-Z0-9]{4}\d{20}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Unp9Regex = new(@"^\d{9}$", RegexOptions.Compiled);

    private static readonly string[] RequiredAttributesForSign =
    [
        "PAYMENT_TYPE",
        "PAYMENT_URGENCY",
        "CHARGES_TYPE",
        "COMMON_COLUMNS_DOC_DATE",
        "COMMON_COLUMNS_DOC_NUMBER",
        "COMMON_COLUMNS_CUSTOMER_UNP",
        "COMMON_COLUMNS_CUSTOMER_ACCOUNT",
        "COMMON_COLUMNS_CUSTOMER_CURRENCY_CODE",
        "COMMON_COLUMNS_AMOUNT",
        "PAYMENT_PURPOSE",
        "COMMON_COLUMNS_CONTRAGENT",
        "COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER",
        "COMMON_COLUMNS_CONTRAGENT_ACCOUNT",
        "CONTRAGENT_BANK_NAME",
        "COMMON_COLUMNS_CONTRAGENT_BANK_BIC",
        "COMMON_COLUMNS_CONTRAGENT_BANK_COUNTRY_CODE"
    ];

    private static readonly HashSet<string> ReadOnlyAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "COMMON_COLUMNS_DOC_REFERENCE",
        "COMMON_COLUMNS_DATE_RECEIVED",
        "COMMON_COLUMNS_DATE_EXECUTION"
    };

    private sealed record IdempotencyRecord(string RequestHash, int HttpStatus, string JsonBody);

    private readonly object _sync = new();
    private readonly IAuditSink? _auditSink;
    private readonly Dictionary<long, B2bClient> _clients = new();
    private readonly Dictionary<string, B2bAccountBalance> _accounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<B2bCounterparty> _counterparties = new();
    private readonly List<B2bDocument> _documents = new();
    private readonly Dictionary<long, string> _clientSubscriptions = new();
    private readonly Dictionary<long, string> _documentOtps = new();
    private readonly Dictionary<string, IdempotencyRecord> _idempotency = new(StringComparer.Ordinal);
    private readonly List<B2bAuditEntry> _auditLog = new();
    private B2bChaosConfig _chaos = new(false, 500, "/api/v1/clients/");
    private long _nextDocumentId = 20096013;

    public B2bMockBankService(IAuditSink? auditSink = null)
    {
        _auditSink = auditSink;
        SeedB2bDataset();
    }

    public void ResetSeedData()
    {
        lock (_sync)
        {
            _clients.Clear();
            _accounts.Clear();
            _counterparties.Clear();
            _documents.Clear();
            _clientSubscriptions.Clear();
            _documentOtps.Clear();
            _idempotency.Clear();
            _auditLog.Clear();
            ClearExtendedServicesData();
            _chaos = new B2bChaosConfig(false, 500, "/api/v1/clients/");
            _nextDocumentId = 20096013;
            SeedB2bDataset();
        }
    }

    public string GetClientSubscriptionTier(long clientId)
    {
        lock (_sync)
        {
            return _clientSubscriptions.TryGetValue(clientId, out var tier) ? tier : "none";
        }
    }

    public void SetClientSubscriptionTier(long clientId, string tier)
    {
        lock (_sync)
        {
            _clientSubscriptions[clientId] = string.IsNullOrWhiteSpace(tier) ? "none" : tier.Trim();
        }
    }

    public long ResolveB2bClientId(long authClientId) => authClientId switch
    {
        100001 => 2000000020,
        100004 => 2000000030,
        200001 => 2000000021,
        _ => authClientId
    };

    public bool CanAccessClient(long authClientId, long targetClientId) =>
        ResolveB2bClientId(authClientId) == targetClientId;

    public B2bChaosConfig GetChaosConfig()
    {
        lock (_sync) { return _chaos; }
    }

    public B2bChaosConfig SetChaosConfig(B2bChaosConfig config)
    {
        var code = config.StatusCode is 500 or 502 or 504 ? config.StatusCode : 500;
        var prefix = string.IsNullOrWhiteSpace(config.TargetPathPrefix) ? "/api/v1/clients/" : config.TargetPathPrefix.Trim();
        lock (_sync)
        {
            _chaos = new B2bChaosConfig(config.Enabled, code, prefix);
            return _chaos;
        }
    }

    public int? CheckSimulatedError(string requestPath, int? headerErrorStatus = null)
    {
        if (headerErrorStatus is 500 or 502 or 504)
            return headerErrorStatus;

        lock (_sync)
        {
            if (_chaos.Enabled && requestPath.StartsWith(_chaos.TargetPathPrefix, StringComparison.OrdinalIgnoreCase))
                return _chaos.StatusCode;
        }
        return null;
    }

    public B2bApiResult<B2bClient> GetClient(long clientId, B2bActorContext actor, string requestId, int? simulatedError = null)
    {
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<B2bClient>(clientId, actor, requestId, $"/api/v1/clients/{clientId}", simulatedError.Value, "SIMULATED_ERROR", "Сервис АБС временно недоступен.", "get_client");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<B2bClient>(clientId, actor, requestId, $"/api/v1/clients/{clientId}", 403, "FORBIDDEN", "Нет доступа к профилю другого клиента.", "get_client");

        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var c))
                return FailAudit<B2bClient>(clientId, actor, requestId, $"/api/v1/clients/{clientId}", 404, "CLIENT_NOT_FOUND", $"Клиент {clientId} не найден.", "get_client");

            var copy = new B2bClient
            {
                Id = c.Id,
                Name = c.Name,
                Branch = c.Branch,
                Unp = c.Unp,
                Type = c.Type,
                LawAddress = c.LawAddress,
                Contacts = c.Contacts,
                Accounts = c.Accounts.ToList(),
                RequiresSecondSignThresholdByn = c.RequiresSecondSignThresholdByn
            };
            OkAudit(clientId, actor, requestId, $"/api/v1/clients/{clientId}", 200, null, "get_client", "n/a");
            return new B2bApiResult<B2bClient>(true, 200, copy);
        }
    }

    public B2bApiResult<B2bAccountBalance> GetAccountBalance(string accountNumber, B2bActorContext actor, string requestId, int? simulatedError = null)
    {
        var path = $"/api/v1/accounts/{accountNumber}/balance";
        var b2bClientId = ResolveB2bClientId(actor.AuthClientId);

        if (simulatedError is 500 or 502 or 504)
            return FailAudit<B2bAccountBalance>(b2bClientId, actor, requestId, path, simulatedError.Value, "ABS_UNAVAILABLE", "АБС не ответила на запрос баланса.", "get_balance");

        if (string.IsNullOrWhiteSpace(accountNumber) || !IbanByRegex.IsMatch(accountNumber.Trim()))
            return FailAudit<B2bAccountBalance>(b2bClientId, actor, requestId, path, 400, "INVALID_IBAN", "Некорректный формат IBAN (ожидается 28 символов BY...).", "get_balance");

        lock (_sync)
        {
            if (!_accounts.TryGetValue(accountNumber.Trim(), out var acc))
                return FailAudit<B2bAccountBalance>(b2bClientId, actor, requestId, path, 404, "ACCOUNT_NOT_FOUND", "Счёт не найден.", "get_balance");

            if (!CanAccessClient(actor.AuthClientId, acc.ClientId))
                return FailAudit<B2bAccountBalance>(b2bClientId, actor, requestId, path, 403, "FORBIDDEN", "Доступ к балансу чужого счёта запрещён.", "get_balance");

            var copy = new B2bAccountBalance
            {
                AccountNumber = acc.AccountNumber,
                ClientId = acc.ClientId,
                Currency = acc.Currency,
                BalanceAmount = acc.BalanceAmount,
                Title = acc.Title
            };
            OkAudit(acc.ClientId, actor, requestId, path, 200, null, "get_balance", "n/a");
            return new B2bApiResult<B2bAccountBalance>(true, 200, copy);
        }
    }

    public B2bApiResult<IReadOnlyList<B2bAccountBalance>> GetClientAccountsWithBalances(long clientId, B2bActorContext actor, string requestId, int? simulatedError = null)
    {
        var clientRes = GetClient(clientId, actor, requestId, simulatedError);
        if (!clientRes.IsSuccess || clientRes.Data == null)
            return new B2bApiResult<IReadOnlyList<B2bAccountBalance>>(false, clientRes.HttpStatus, null, clientRes.ErrorCode, clientRes.ErrorMessage);

        var list = new List<B2bAccountBalance>();
        foreach (var iban in clientRes.Data.Accounts)
        {
            var balRes = GetAccountBalance(iban, actor, requestId, simulatedError);
            if (!balRes.IsSuccess)
                return new B2bApiResult<IReadOnlyList<B2bAccountBalance>>(false, balRes.HttpStatus, null, balRes.ErrorCode, balRes.ErrorMessage);
            if (balRes.Data != null) list.Add(balRes.Data);
        }
        return new B2bApiResult<IReadOnlyList<B2bAccountBalance>>(true, 200, list);
    }

    public B2bApiResult<IReadOnlyList<B2bCounterparty>> GetCounterparties(long clientId, B2bActorContext actor, string requestId, string? unp = null, string? name = null, int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/counterparties";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<IReadOnlyList<B2bCounterparty>>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Справочник контрагентов временно недоступен.", "get_counterparties");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<IReadOnlyList<B2bCounterparty>>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к контрагентам другого клиента.", "get_counterparties");

        lock (_sync)
        {
            if (!_clients.ContainsKey(clientId))
                return FailAudit<IReadOnlyList<B2bCounterparty>>(clientId, actor, requestId, path, 404, "CLIENT_NOT_FOUND", "Клиент не найден.", "get_counterparties");

            IEnumerable<B2bCounterparty> q = _counterparties.Where(c => c.OwnerClientIds.Contains(clientId));
            if (!string.IsNullOrWhiteSpace(unp))
            {
                var u = unp.Trim();
                q = q.Where(c => string.Equals(c.Unp, u, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(name))
            {
                var n = NormalizeSearchText(name);
                q = q.Where(c => NormalizeSearchText(c.Name).Contains(n, StringComparison.OrdinalIgnoreCase));
            }
            var res = q.ToList();
            OkAudit(clientId, actor, requestId, path, 200, null, "get_counterparties", "n/a");
            return new B2bApiResult<IReadOnlyList<B2bCounterparty>>(true, 200, res);
        }
    }

    public B2bApiResult<IReadOnlyList<B2bDocument>> GetDocuments(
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
        int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/documents";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<IReadOnlyList<B2bDocument>>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Сервис документов АБС вернул ошибку.", "get_documents");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<IReadOnlyList<B2bDocument>>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к документам другого клиента.", "get_documents");

        DateOnly? fromDate = TryParseIsoDate(dateFrom);
        DateOnly? toDate = TryParseIsoDate(dateTo);

        lock (_sync)
        {
            if (!_clients.ContainsKey(clientId))
                return FailAudit<IReadOnlyList<B2bDocument>>(clientId, actor, requestId, path, 404, "CLIENT_NOT_FOUND", "Клиент не найден.", "get_documents");

            IEnumerable<B2bDocument> q = _documents.Where(d => d.ClientId == clientId);

            if (!string.IsNullOrWhiteSpace(docType))
                q = q.Where(d => string.Equals(d.DocType, docType.Trim(), StringComparison.OrdinalIgnoreCase));

            if (statusId.HasValue)
                q = q.Where(d => d.Status.Id == statusId.Value);

            if (!string.IsNullOrWhiteSpace(statusGroup) && !string.Equals(statusGroup, "all", StringComparison.OrdinalIgnoreCase))
            {
                q = statusGroup.Trim().ToLowerInvariant() switch
                {
                    "pending_sign" => q.Where(d => d.Status.Id is 17010 or 17015),
                    "draft" => q.Where(d => d.Status.Id == 17000),
                    "in_progress" => q.Where(d => d.Status.Id == 17020),
                    "executed" => q.Where(d => d.Status.Id == 17041),
                    "rejected" => q.Where(d => d.Status.Id == 17050),
                    "favorites" => q.Where(d => d.IsFavorite),
                    _ => q
                };
            }

            if (isFavorite.HasValue)
                q = q.Where(d => d.IsFavorite == isFavorite.Value);

            if (!string.IsNullOrWhiteSpace(counterparty))
            {
                var cp = NormalizeSearchText(counterparty);
                q = q.Where(d =>
                    NormalizeSearchText(d.GetAttr("COMMON_COLUMNS_CONTRAGENT")).Contains(cp, StringComparison.OrdinalIgnoreCase) ||
                    (d.GetAttr("COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER")?.Contains(cp, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            if (fromDate.HasValue || toDate.HasValue)
            {
                q = q.Where(d =>
                {
                    if (!TryParseDocDate(d.GetAttr("COMMON_COLUMNS_DOC_DATE"), out var dt)) return false;
                    if (fromDate.HasValue && dt < fromDate.Value) return false;
                    if (toDate.HasValue && dt > toDate.Value) return false;
                    return true;
                });
            }

            var safeLimit = Math.Clamp(limit, 1, 100);
            var safeOffset = Math.Max(0, offset);
            var list = q
                .OrderByDescending(d => TryParseDocDate(d.GetAttr("COMMON_COLUMNS_DOC_DATE"), out var dt) ? dt : DateOnly.MinValue)
                .ThenByDescending(d => d.Id)
                .Skip(safeOffset)
                .Take(safeLimit)
                .Select(d => d.Clone())
                .ToList();

            OkAudit(clientId, actor, requestId, path, 200, null, "get_documents", "n/a");
            return new B2bApiResult<IReadOnlyList<B2bDocument>>(true, 200, list);
        }
    }

    public B2bApiResult<B2bDocument> GetDocumentById(long clientId, long documentId, B2bActorContext actor, string requestId, int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/documents/{documentId}";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Сервис документов АБС вернул ошибку.", "get_document_details");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к документу другого клиента.", "get_document_details");

        lock (_sync)
        {
            var doc = _documents.FirstOrDefault(d => d.ClientId == clientId && d.Id == documentId);
            if (doc == null)
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 404, "DOCUMENT_NOT_FOUND", $"Документ {documentId} не найден.", "get_document_details");

            OkAudit(clientId, actor, requestId, path, 200, documentId, "get_document_details", "n/a");
            return new B2bApiResult<B2bDocument>(true, 200, doc.Clone());
        }
    }

    public B2bApiResult<long> CreateDocument(
        long clientId,
        CreateB2bDocumentRequest request,
        B2bActorContext actor,
        string requestId,
        string idempotencyKey,
        int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/documents";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<long>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Ошибка АБС при создании черновика.", "create_document");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<long>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к созданию документов для другого клиента.", "create_document");

        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return FailAudit<long>(clientId, actor, requestId, path, 400, "MISSING_IDEMPOTENCY_KEY", "Заголовок X-Idempotency-Key обязателен.", "create_document");

        var docType = string.IsNullOrWhiteSpace(request.DocType) ? "PAYDOCBY" : request.DocType.Trim().ToUpperInvariant();
        if (docType is not ("PAYDOCBY" or "INTERNAL_TRANSFER" or "CURRENCY_PAYMENT"))
            return FailAudit<long>(clientId, actor, requestId, path, 400, "INVALID_DOC_TYPE", $"Неподдерживаемый тип документа: {docType}.", "create_document");

        var serviceType = string.IsNullOrWhiteSpace(request.ServiceType) ? "MOBILE_CLIENT" : request.ServiceType.Trim().ToUpperInvariant();
        if (serviceType is not ("MOBILE_CLIENT" or "INTERNET_CLIENT"))
            return FailAudit<long>(clientId, actor, requestId, path, 400, "INVALID_SERVICE_TYPE", "Допустимы только MOBILE_CLIENT или INTERNET_CLIENT.", "create_document");

        var idemKey = $"create:{clientId}:{idempotencyKey.Trim()}";
        var payloadHash = Sha256($"{clientId}:{docType}:{serviceType}:{request.CustomerCreatorId ?? actor.UserId}");

        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return FailAudit<long>(clientId, actor, requestId, path, 404, "CLIENT_NOT_FOUND", "Клиент не найден.", "create_document");

            if (_idempotency.TryGetValue(idemKey, out var cached))
            {
                if (!string.Equals(cached.RequestHash, payloadHash, StringComparison.Ordinal))
                    return FailAudit<long>(clientId, actor, requestId, path, 409, "IDEMPOTENCY_CONFLICT", "X-Idempotency-Key уже использован с другими параметрами.", "create_document");

                var replayId = long.Parse(cached.JsonBody, CultureInfo.InvariantCulture);
                OkAudit(clientId, actor, requestId, path, 201, replayId, "create_document_idempotent_replay", "requested");
                return new B2bApiResult<long>(true, 201, replayId);
            }

            var newId = _nextDocumentId++;
            var today = DateTime.UtcNow.AddHours(3).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
            var docNum = (2026300 + (newId - 20096000)).ToString(CultureInfo.InvariantCulture);
            var defaultAcc = client.Accounts.FirstOrDefault() ?? string.Empty;

            var doc = new B2bDocument
            {
                Id = newId,
                ClientId = clientId,
                DocType = docType,
                CustomerCreatorId = request.CustomerCreatorId ?? actor.UserId,
                PostClientCreatorId = actor.PostClientId ?? ResolveDefaultPostId(actor.Role),
                ServiceType = serviceType,
                IsFavorite = false,
                Status = CreateStatus(17000, "Черновик ожидает заполнения обязательных реквизитов"),
                Attributes =
                [
                    new() { EnumName = "PAYMENT_TYPE", Value = "1" },
                    new() { EnumName = "PAYMENT_URGENCY", Value = "21" },
                    new() { EnumName = "CHARGES_TYPE", Value = "1" },
                    new() { EnumName = "COMMON_COLUMNS_DOC_DATE", Value = today },
                    new() { EnumName = "COMMON_COLUMNS_DOC_NUMBER", Value = docNum },
                    new() { EnumName = "COMMON_COLUMNS_CUSTOMER_UNP", Value = client.Unp },
                    new() { EnumName = "COMMON_COLUMNS_CUSTOMER_ACCOUNT", Value = defaultAcc },
                    new() { EnumName = "COMMON_COLUMNS_CUSTOMER_CURRENCY_CODE", Value = "933" },
                    new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_COUNTRY_CODE", Value = "112" }
                ]
            };

            _documents.Add(doc);
            _idempotency[idemKey] = new IdempotencyRecord(payloadHash, 201, newId.ToString(CultureInfo.InvariantCulture));
            OkAudit(clientId, actor, requestId, path, 201, newId, "create_document", "requested");
            return new B2bApiResult<long>(true, 201, newId);
        }
    }

    public B2bApiResult<B2bDocument> PatchDocument(
        long clientId,
        long documentId,
        PatchB2bDocumentRequest request,
        B2bActorContext actor,
        string requestId,
        int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/documents/{documentId}";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Ошибка АБС при обновлении документа.", "patch_document");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к изменению документа другого клиента.", "patch_document");

        lock (_sync)
        {
            var doc = _documents.FirstOrDefault(d => d.ClientId == clientId && d.Id == documentId);
            if (doc == null)
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 404, "DOCUMENT_NOT_FOUND", "Документ не найден.", "patch_document");

            // Переключение избранного разрешено для любого документа без нарушения статуса
            var onlyFavoriteToggle = request.IsFavorite.HasValue && (request.Attributes == null || request.Attributes.Count == 0);
            if (onlyFavoriteToggle)
            {
                doc.IsFavorite = request.IsFavorite!.Value;
                OkAudit(clientId, actor, requestId, path, 200, documentId, "toggle_favorite", "n/a");
                return new B2bApiResult<B2bDocument>(true, 200, doc.Clone());
            }

            if (doc.Status.Id is 17020 or 17041 or 17050)
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 409, "DOCUMENT_IMMUTABLE",
                    $"Документ в статусе «{doc.Status.Name}» ({doc.Status.Id}) нельзя редактировать.", "patch_document");

            if (request.Attributes is { Count: > 0 })
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var attr in request.Attributes)
                {
                    if (string.IsNullOrWhiteSpace(attr.EnumName))
                        return FailAudit<B2bDocument>(clientId, actor, requestId, path, 400, "INVALID_ATTRIBUTE", "Пустое имя атрибута.", "patch_document");
                    if (!seen.Add(attr.EnumName.Trim()))
                        return FailAudit<B2bDocument>(clientId, actor, requestId, path, 400, "DUPLICATE_ATTRIBUTE", $"Дублирующийся атрибут {attr.EnumName}.", "patch_document");
                    if (ReadOnlyAttributes.Contains(attr.EnumName.Trim()))
                        return FailAudit<B2bDocument>(clientId, actor, requestId, path, 400, "READONLY_ATTRIBUTE", $"Атрибут {attr.EnumName} доступен только для чтения.", "patch_document");
                }

                // Предварительная бизнес-валидация значений (422)
                foreach (var attr in request.Attributes)
                {
                    var name = attr.EnumName.Trim();
                    var val = attr.Value?.Trim();
                    if (string.Equals(name, "COMMON_COLUMNS_AMOUNT", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!decimal.TryParse(val?.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var amt) || amt <= 0)
                            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 422, "INVALID_AMOUNT", "Сумма платежа должна быть строго больше 0.", "patch_document");

                        if (string.Equals(actor.Role, "Employee", StringComparison.OrdinalIgnoreCase) && amt > 2_000m)
                            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 403, "ROLE_LIMIT_EXCEEDED", "Сотрудник (Employee) может формировать черновики не более чем на 2 000 BYN.", "patch_document");
                    }
                    else if (string.Equals(name, "COMMON_COLUMNS_CUSTOMER_ACCOUNT", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(name, "COMMON_COLUMNS_CONTRAGENT_ACCOUNT", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(val) && !IbanByRegex.IsMatch(val))
                            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 422, "INVALID_IBAN", $"Некорректный IBAN в {name} (ожидается 28 символов BY...).", "patch_document");
                    }
                    else if (string.Equals(name, "COMMON_COLUMNS_CUSTOMER_UNP", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(name, "COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(val) && !Unp9Regex.IsMatch(val))
                            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 422, "INVALID_UNP", $"УНП в {name} должен содержать ровно 9 цифр.", "patch_document");
                    }
                }

                foreach (var attr in request.Attributes)
                {
                    var name = attr.EnumName.Trim();
                    var val = attr.Value?.Trim();
                    if (string.Equals(name, "COMMON_COLUMNS_AMOUNT", StringComparison.OrdinalIgnoreCase) &&
                        decimal.TryParse(val?.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedAmt))
                    {
                        val = parsedAmt.ToString("0.00", CultureInfo.InvariantCulture);
                    }
                    doc.SetAttr(name, val);
                }
            }

            if (request.IsFavorite.HasValue)
                doc.IsFavorite = request.IsFavorite.Value;

            // Автоматическая проверка готовности к подписанию
            var missing = RequiredAttributesForSign
                .Where(reqAttr => string.IsNullOrWhiteSpace(doc.GetAttr(reqAttr)))
                .ToList();

            var docAmount = doc.GetAmount();
            if (missing.Count == 0 && docAmount <= 0)
                missing.Add("COMMON_COLUMNS_AMOUNT");

            if (missing.Count == 0)
            {
                doc.Status = CreateStatus(17010, null);
            }
            else
            {
                doc.Status = CreateStatus(17000, $"Не заполнены обязательные поля: {string.Join(", ", missing)}");
            }

            OkAudit(clientId, actor, requestId, path, 200, documentId, "patch_document", "requested");
            return new B2bApiResult<B2bDocument>(true, 200, doc.Clone());
        }
    }

    public B2bApiResult<string> GetDemoOtpForDocument(long clientId, long documentId, B2bActorContext actor)
    {
        if (!CanAccessClient(actor.AuthClientId, clientId))
            return new B2bApiResult<string>(false, 403, null, "FORBIDDEN", "Доступ к чужому документу запрещён.");

        if (!CanRoleSign(actor.Role))
            return new B2bApiResult<string>(false, 403, null, "FORBIDDEN", "Роль пользователя не имеет права подписи (RBAC).");

        lock (_sync)
        {
            var doc = _documents.FirstOrDefault(d => d.ClientId == clientId && d.Id == documentId);
            if (doc == null)
                return new B2bApiResult<string>(false, 404, null, "DOCUMENT_NOT_FOUND", "Документ не найден.");

            if (!_documentOtps.TryGetValue(documentId, out var code))
            {
                code = RandomNumberGenerator.GetInt32(100000, 999999).ToString(CultureInfo.InvariantCulture);
                _documentOtps[documentId] = code;
            }
            return new B2bApiResult<string>(true, 200, code);
        }
    }

    public B2bApiResult<B2bDocument> SignDocument(
        long clientId,
        long documentId,
        SignB2bDocumentRequest request,
        B2bActorContext actor,
        string requestId,
        string idempotencyKey,
        int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/documents/{documentId}/sign";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Ошибка АБС при подписании документа.", "sign_document");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к подписанию чужого документа.", "sign_document");

        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 400, "MISSING_IDEMPOTENCY_KEY", "Заголовок X-Idempotency-Key обязателен.", "sign_document");

        if (!CanRoleSign(actor.Role))
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 403, "FORBIDDEN",
                $"Роль «{actor.Role}» не имеет права подписания платёжных документов (требуется руководитель ИП/ЮЛ или второй подписант).", "sign_document");

        var signType = string.IsNullOrWhiteSpace(request.SignType) ? "OTP_SMS" : request.SignType.Trim().ToUpperInvariant();
        if (signType is not ("OTP_SMS" or "GOS_ECP"))
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 400, "INVALID_SIGN_TYPE", "Поддерживаются только OTP_SMS и GOS_ECP.", "sign_document");

        var signerId = request.SignerId ?? actor.UserId;
        var idemKey = $"sign:{clientId}:{documentId}:{idempotencyKey.Trim()}";
        var payloadHash = Sha256($"{clientId}:{documentId}:{signerId}:{signType}:{request.Signature}:{request.CertificateSerial}");

        lock (_sync)
        {
            if (_idempotency.TryGetValue(idemKey, out var cached))
            {
                if (!string.Equals(cached.RequestHash, payloadHash, StringComparison.Ordinal))
                    return FailAudit<B2bDocument>(clientId, actor, requestId, path, 409, "IDEMPOTENCY_CONFLICT", "X-Idempotency-Key уже использован с другими параметрами подписи.", "sign_document");

                var replayDoc = JsonSerializer.Deserialize<B2bDocument>(cached.JsonBody)!;
                OkAudit(clientId, actor, requestId, path, 200, documentId, "sign_document_idempotent_replay", "confirmed");
                return new B2bApiResult<B2bDocument>(true, 200, replayDoc);
            }

            if (!_clients.TryGetValue(clientId, out var client))
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 404, "CLIENT_NOT_FOUND", "Клиент не найден.", "sign_document");

            var doc = _documents.FirstOrDefault(d => d.ClientId == clientId && d.Id == documentId);
            if (doc == null)
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 404, "DOCUMENT_NOT_FOUND", "Документ не найден.", "sign_document");

            if (doc.Status.Id is not (17010 or 17015))
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 409, "INVALID_DOCUMENT_STATUS",
                    $"Подписание невозможно: текущий статус документа «{doc.Status.Name}» ({doc.Status.Id}).", "sign_document");

            if (doc.SignedByUsers.Contains(signerId))
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 409, "ALREADY_SIGNED_BY_USER",
                    "Этот документ уже подписан данным пользователем.", "sign_document");

            if (doc.Status.Id == 17015 && !string.Equals(actor.Role, "SecondSigner", StringComparison.OrdinalIgnoreCase) && !string.Equals(actor.Role, "Owner", StringComparison.OrdinalIgnoreCase))
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 403, "SECOND_SIGN_REQUIRED",
                    "Для завершения подписания требуется вторая подпись (финансовый директор).", "sign_document");

            // Проверка криптографической подписи / OTP
            if (signType == "OTP_SMS")
            {
                if (!_documentOtps.TryGetValue(documentId, out var expectedOtp))
                    return FailAudit<B2bDocument>(clientId, actor, requestId, path, 422, "OTP_NOT_REQUESTED", "Сначала запросите одноразовый SMS-код.", "sign_document");

                var providedBytes = Encoding.UTF8.GetBytes((request.Signature ?? string.Empty).Trim());
                var expectedBytes = Encoding.UTF8.GetBytes(expectedOtp);
                if (providedBytes.Length != expectedBytes.Length || !CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes))
                    return FailAudit<B2bDocument>(clientId, actor, requestId, path, 422, "INVALID_OTP", "Неверный код подтверждения.", "sign_document");
            }
            else // GOS_ECP
            {
                if (string.IsNullOrWhiteSpace(request.Signature))
                    return FailAudit<B2bDocument>(clientId, actor, requestId, path, 422, "EMPTY_ECP_SIGNATURE", "Подпись ЭЦП не может быть пустой.", "sign_document");
                if (!string.IsNullOrWhiteSpace(request.CertificateSerial) && request.CertificateSerial.Trim().StartsWith("REVOKED", StringComparison.OrdinalIgnoreCase))
                    return FailAudit<B2bDocument>(clientId, actor, requestId, path, 422, "CERT_REVOKED", "Сертификат ГосСУОК отозван.", "sign_document");
            }

            // Проверка достаточности средств на счёте списания
            var sourceIban = doc.GetAttr("COMMON_COLUMNS_CUSTOMER_ACCOUNT") ?? string.Empty;
            var amount = doc.GetAmount();
            if (!_accounts.TryGetValue(sourceIban, out var acc) || acc.ClientId != clientId)
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 422, "SOURCE_ACCOUNT_NOT_FOUND", "Счёт списания клиента не найден.", "sign_document");

            if (acc.BalanceAmount < amount)
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 422, "INSUFFICIENT_FUNDS",
                    $"Недостаточно средств на счёте {sourceIban}: доступно {acc.BalanceAmount:N2} BYN, требуется {amount:N2} BYN.", "sign_document");

            // Матрица 2-й подписи для ЮЛ
            doc.SignedByUsers.Add(signerId);
            var needsSecondSign = doc.Status.Id == 17010
                && client.RequiresSecondSignThresholdByn.HasValue
                && amount > client.RequiresSecondSignThresholdByn.Value
                && !string.Equals(actor.Role, "SecondSigner", StringComparison.OrdinalIgnoreCase);

            var nowStr = DateTime.UtcNow.AddHours(3).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
            doc.SetAttr("COMMON_COLUMNS_DATE_RECEIVED", nowStr);

            if (needsSecondSign)
            {
                doc.Status = CreateStatus(17015, "Подписано 1-й подписью; ожидает вторую подпись финансового директора");
                _documentOtps.Remove(documentId);
                var snapshot = doc.Clone();
                _idempotency[idemKey] = new IdempotencyRecord(payloadHash, 200, JsonSerializer.Serialize(snapshot));
                OkAudit(clientId, actor, requestId, path, 200, documentId, "sign_document_first", "confirmed");
                return new B2bApiResult<B2bDocument>(true, 200, snapshot);
            }

            // Финальное подписание -> Принят банком (17020) и резервирование/списание остатка
            acc.BalanceAmount -= amount;
            var reference = $"IFT{DateTime.UtcNow:yyyyMMdd}{documentId % 10000:D4}";
            doc.SetAttr("COMMON_COLUMNS_DOC_REFERENCE", reference);
            doc.Status = CreateStatus(17020, null);
            _documentOtps.Remove(documentId);

            var purposeAttr = doc.GetAttr("PAYMENT_PURPOSE") ?? string.Empty;
            if (purposeAttr.Contains("СберБизнес Прайм", StringComparison.OrdinalIgnoreCase))
                _clientSubscriptions[clientId] = "subscription_prime";
            else if (purposeAttr.Contains("СберБизнес Плюс", StringComparison.OrdinalIgnoreCase))
                _clientSubscriptions[clientId] = "subscription_plus";

            var finalSnapshot = doc.Clone();
            _idempotency[idemKey] = new IdempotencyRecord(payloadHash, 200, JsonSerializer.Serialize(finalSnapshot));
            OkAudit(clientId, actor, requestId, path, 200, documentId, "sign_document", "confirmed");
            return new B2bApiResult<B2bDocument>(true, 200, finalSnapshot);
        }
    }

    public B2bApiResult<B2bDocument> RejectDocument(
        long clientId,
        long documentId,
        RejectB2bDocumentRequest request,
        B2bActorContext actor,
        string requestId,
        int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/documents/{documentId}/reject";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Ошибка АБС при отклонении/отзыве документа.", "reject_document");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к документу другого клиента.", "reject_document");

        if (string.IsNullOrWhiteSpace(request.Reason))
            return FailAudit<B2bDocument>(clientId, actor, requestId, path, 400, "REASON_REQUIRED", "Укажите причину отклонения или отзыва документа.", "reject_document");

        lock (_sync)
        {
            var doc = _documents.FirstOrDefault(d => d.ClientId == clientId && d.Id == documentId);
            if (doc == null)
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 404, "DOCUMENT_NOT_FOUND", "Документ не найден.", "reject_document");

            if (doc.Status.Id == 17041)
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 409, "DOCUMENT_ALREADY_EXECUTED", "Исполненный документ (17041) нельзя отклонить или отозвать.", "reject_document");

            if (doc.Status.Id == 17050)
                return FailAudit<B2bDocument>(clientId, actor, requestId, path, 409, "DOCUMENT_ALREADY_REJECTED", "Документ уже отклонён.", "reject_document");

            // Если документ уже был принят банком (17020), возвращаем зарезервированную сумму на счёт при отзыве
            if (doc.Status.Id == 17020)
            {
                if (!CanRoleSign(actor.Role))
                    return FailAudit<B2bDocument>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Отзыв принятого банком документа доступен только руководителю/ИП.", "reject_document");

                var srcIban = doc.GetAttr("COMMON_COLUMNS_CUSTOMER_ACCOUNT") ?? string.Empty;
                if (_accounts.TryGetValue(srcIban, out var acc) && acc.ClientId == clientId)
                    acc.BalanceAmount += doc.GetAmount();
            }

            doc.Status = CreateStatus(17050, $"Отклонено/отозвано: {request.Reason.Trim()}");
            _documentOtps.Remove(documentId);
            OkAudit(clientId, actor, requestId, path, 200, documentId, "reject_document", "rejected");
            return new B2bApiResult<B2bDocument>(true, 200, doc.Clone());
        }
    }

    public B2bApiResult<CashflowForecastResult> ComputeForecast(
        long clientId,
        B2bActorContext actor,
        string requestId,
        int horizonDays = 30,
        int? simulatedError = null)
    {
        var accRes = GetClientAccountsWithBalances(clientId, actor, requestId, simulatedError);
        if (!accRes.IsSuccess || accRes.Data == null)
            return new B2bApiResult<CashflowForecastResult>(false, accRes.HttpStatus, null, accRes.ErrorCode, accRes.ErrorMessage);

        var docsRes = GetDocuments(clientId, actor, requestId, limit: 100, simulatedError: simulatedError);
        if (!docsRes.IsSuccess || docsRes.Data == null)
            return new B2bApiResult<CashflowForecastResult>(false, docsRes.HttpStatus, null, docsRes.ErrorCode, docsRes.ErrorMessage);

        var accounts = accRes.Data;
        var docs = docsRes.Data;
        var totalBalance = accounts.Sum(a => a.BalanceAmount);
        var pendingDocs = docs.Where(d => d.Status.Id is 17010 or 17015).ToList();
        var draftDocs = docs.Where(d => d.Status.Id == 17000).ToList();
        var pendingSum = pendingDocs.Sum(d => d.GetAmount());
        var historicalDocs = docs.Where(d => d.Status.Id is 17041 or 17020).ToList();
        var historicalOutflow = historicalDocs.Sum(d => d.GetAmount());

        var afterPending = totalBalance - pendingSum;
        var projectedRemainder = totalBalance - pendingSum - historicalOutflow;
        var deficit = totalBalance < pendingSum ? pendingSum - totalBalance : (projectedRemainder < 0 ? Math.Abs(projectedRemainder) : 0m);
        var isSufficient = accounts.Count > 0 && afterPending >= 0m && projectedRemainder >= 0m;

        var facts = new List<string>();
        if (accounts.Count == 0)
        {
            facts.Add("У организации нет открытых расчётных счетов в банке.");
        }
        else
        {
            facts.Add($"По вашим расчётным счетам ({accounts.Count} сч.) общий остаток составляет {totalBalance.ToString("N2", CultureInfo.InvariantCulture)} BYN.");
        }

        facts.Add($"Ожидают подписи: {pendingDocs.Count} док. на сумму {pendingSum.ToString("N2", CultureInfo.InvariantCulture)} BYN; черновиков: {draftDocs.Count}.");
        facts.Add($"Ранее за период уже списано или принято к оплате: {historicalDocs.Count} док. на сумму {historicalOutflow.ToString("N2", CultureInfo.InvariantCulture)} BYN.");

        if (totalBalance < pendingSum)
        {
            var directDeficit = pendingSum - totalBalance;
            facts.Add($"После оплаты ожидающих документов не хватит {directDeficit.ToString("N2", CultureInfo.InvariantCulture)} BYN (расчётный остаток {(totalBalance - pendingSum).ToString("N2", CultureInfo.InvariantCulture)} BYN).");
        }

        var assumptions = new List<string>
        {
            $"Учитывается возможное повторение прошлых регулярных расходов ({historicalOutflow.ToString("N2", CultureInfo.InvariantCulture)} BYN) за ближайшие {horizonDays} дн.",
            "Все документы, которые сейчас ожидают подписи, будут оплачены в этом периоде.",
            "Новые незапланированные поступления от покупателей и заказчиков не заложены (осторожный расчёт)."
        };

        var dataGaps = new List<string>
        {
            "В банке нет графика ваших будущих входящих платежей от клиентов и календаря будущих налоговых списаний."
        };
        if (accounts.Count == 0)
            dataGaps.Add("У организации отсутствуют активные расчётные счета.");
        if (docs.Count == 0)
            dataGaps.Add("История прошлых платежей пуста — оценить регулярные расходы по прошлому периоду невозможно.");

        return new B2bApiResult<CashflowForecastResult>(true, 200, new CashflowForecastResult(
            ClientId: clientId,
            HorizonDays: horizonDays,
            AccountsCount: accounts.Count,
            TotalBalanceByn: totalBalance,
            PendingDocumentsCount: pendingDocs.Count,
            PendingDocumentsSumByn: pendingSum,
            BalanceAfterPendingByn: afterPending,
            AvgHistoricalOutflowByn: historicalOutflow,
            ProjectedRemainderByn: projectedRemainder,
            DeficitByn: deficit,
            IsSufficient: isSufficient,
            Facts: facts,
            Assumptions: assumptions,
            DataGaps: dataGaps));
    }

    public List<DocumentSliderItem> BuildSliderItems(IReadOnlyList<B2bDocument> docs, string actorRole)
    {
        var canSign = CanRoleSign(actorRole);
        var isSecondSigner = string.Equals(actorRole, "SecondSigner", StringComparison.OrdinalIgnoreCase);

        return docs.Select(d =>
        {
            var statusId = d.Status.Id;
            var filterBucket = statusId switch
            {
                17000 => "draft",
                17010 or 17015 => "pending_sign",
                17020 => "in_progress",
                17041 => "executed",
                17050 => "rejected",
                _ => "draft"
            };

            var actions = new List<string>();
            string? roleNote = null;

            switch (statusId)
            {
                case 17000:
                    actions.AddRange(["edit", "reject", "toggle_favorite"]);
                    break;
                case 17010:
                    if (canSign)
                        actions.AddRange(["sign_and_send", "edit", "reject", "print_form", "toggle_favorite"]);
                    else
                    {
                        actions.AddRange(["edit", "reject", "print_form", "toggle_favorite"]);
                        roleNote = "Подписание доступно только руководителю или владельцу ИП";
                    }
                    break;
                case 17015:
                    if (isSecondSigner || (canSign && !d.SignedByUsers.Contains(30700047)))
                        actions.AddRange(["sign_and_send", "sign", "reject", "print_form", "toggle_favorite"]);
                    else if (canSign)
                    {
                        actions.AddRange(["reject", "print_form", "toggle_favorite"]);
                        roleNote = "Ожидает вторую подпись финансового директора (SecondSigner)";
                    }
                    else
                    {
                        actions.AddRange(["print_form", "toggle_favorite"]);
                        roleNote = "Подписание доступно только руководителю или второму подписанту";
                    }
                    break;
                case 17020:
                    if (canSign)
                        actions.AddRange(["recall", "print_form", "toggle_favorite"]);
                    else
                        actions.AddRange(["print_form", "toggle_favorite"]);
                    break;
                case 17041:
                    actions.AddRange(["repeat", "print_form", "toggle_favorite"]);
                    break;
                case 17050:
                    actions.AddRange(["edit", "print_form", "toggle_favorite"]);
                    break;
            }

            var statusDisplayName = statusId == 17010 ? "На подпись" : d.Status.Name;
            var cpAccount = d.GetAttr("COMMON_COLUMNS_CONTRAGENT_ACCOUNT") ?? string.Empty;
            var custAccount = d.GetAttr("COMMON_COLUMNS_CUSTOMER_ACCOUNT") ?? string.Empty;

            return new DocumentSliderItem(
                DocumentId: d.Id,
                DocType: d.DocType,
                DocNumber: d.GetAttr("COMMON_COLUMNS_DOC_NUMBER") ?? d.Id.ToString(CultureInfo.InvariantCulture),
                DocDate: d.GetAttr("COMMON_COLUMNS_DOC_DATE") ?? string.Empty,
                StatusId: statusId,
                StatusName: statusDisplayName,
                FilterBucket: filterBucket,
                StatusColor: d.Status.StatusColor,
                IconName: d.Status.IconName,
                BusinessDescription: d.Status.BusinessDescription,
                Amount: d.GetAmount(),
                Currency: "BYN",
                PaymentTypeLabel: d.DocType == "PAYDOCBY" ? "Платеж юридическому лицу" : "Корпоративный перевод",
                CounterpartyName: d.GetAttr("COMMON_COLUMNS_CONTRAGENT") ?? "Контрагент",
                CounterpartyUnp: d.GetAttr("COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER") ?? string.Empty,
                CounterpartyAccountMasked: cpAccount,
                CustomerAccountMasked: custAccount,
                Purpose: d.GetAttr("PAYMENT_PURPOSE") ?? string.Empty,
                IsFavorite: d.IsFavorite,
                AllowedActions: actions,
                RoleRestrictionNote: roleNote);
        }).ToList();
    }

    public void RecordB2bAudit(B2bAuditEntry entry)
    {
        lock (_sync)
        {
            _auditLog.Add(entry);
            if (_auditLog.Count > 2_000)
                _auditLog.RemoveRange(0, _auditLog.Count - 2_000);
        }

        _auditSink?.Enqueue(new SecurityAuditEntry(
            Guid.NewGuid(),
            entry.TimestampUtc,
            entry.ClientId,
            entry.RequestId,
            $"B2B_{entry.Action.ToUpperInvariant()}",
            entry.Endpoint,
            entry.HttpStatus < 400 ? "OK" : $"HTTP_{entry.HttpStatus}",
            $"role={entry.ActorRole}; doc={entry.DocumentId}; confirm={entry.ConfirmationStatus}; err={entry.ErrorCode ?? "none"}"));
    }

    public IReadOnlyList<B2bAuditEntry> GetB2bAuditLog(long? clientId = null, int limit = 50)
    {
        lock (_sync)
        {
            IEnumerable<B2bAuditEntry> q = _auditLog;
            if (clientId.HasValue)
                q = q.Where(e => e.ClientId == clientId.Value);
            return q.TakeLast(Math.Clamp(limit, 1, 200)).Reverse().ToList();
        }
    }

    private B2bApiResult<T> FailAudit<T>(long clientId, B2bActorContext actor, string requestId, string endpoint, int httpStatus, string errorCode, string message, string action)
    {
        RecordB2bAudit(new B2bAuditEntry(
            DateTime.UtcNow, requestId, clientId, actor.Role, endpoint, httpStatus, null, action, "blocked", 1, errorCode, message));
        return new B2bApiResult<T>(false, httpStatus, default, errorCode, message);
    }

    private void OkAudit(long clientId, B2bActorContext actor, string requestId, string endpoint, int httpStatus, long? docId, string action, string confirmationStatus)
    {
        RecordB2bAudit(new B2bAuditEntry(
            DateTime.UtcNow, requestId, clientId, actor.Role, endpoint, httpStatus, docId, action, confirmationStatus, 1));
    }

    private static bool CanRoleSign(string? role) =>
        string.Equals(role, "Owner", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, "IP_Owner", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, "Director", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, "SecondSigner", StringComparison.OrdinalIgnoreCase);

    private static long? ResolveDefaultPostId(string role) => role switch
    {
        "Accountant" => 1100000026,
        "SecondSigner" => 1100000028,
        "Employee" => 1100000029,
        _ => 1100000025
    };

    private static B2bDocumentStatus CreateStatus(int statusId, string? businessDescription) => statusId switch
    {
        17000 => new B2bDocumentStatus { Id = 17000, Name = "Черновик", BusinessDescription = businessDescription, IconName = "Warning", StatusColor = "#6B7280" },
        17010 => new B2bDocumentStatus { Id = 17010, Name = "Готов к подписанию", BusinessDescription = businessDescription, IconName = "InProgress", StatusColor = "#F5A623" },
        17015 => new B2bDocumentStatus { Id = 17015, Name = "Ожидает вторую подпись", BusinessDescription = businessDescription, IconName = "InProgress", StatusColor = "#F5A623" },
        17020 => new B2bDocumentStatus { Id = 17020, Name = "Принят банком", BusinessDescription = businessDescription, IconName = "InProgress", StatusColor = "#2B7DE9" },
        17041 => new B2bDocumentStatus { Id = 17041, Name = "Исполнен", BusinessDescription = businessDescription, IconName = "Success", StatusColor = "#21A19A" },
        17050 => new B2bDocumentStatus { Id = 17050, Name = "Отклонен", BusinessDescription = businessDescription, IconName = "Error", StatusColor = "#E53935" },
        _ => new B2bDocumentStatus { Id = statusId, Name = "Черновик", BusinessDescription = businessDescription, IconName = "Warning", StatusColor = "#6B7280" }
    };

    private static string MaskIban(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length < 10) return "****";
        return $"{raw[..5]}***********{raw[^4..]}";
    }

    private static string Sha256(string input) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));

    private static string NormalizeSearchText(string? s) =>
        string.IsNullOrWhiteSpace(s)
            ? string.Empty
            : s.Replace("«", "").Replace("»", "").Replace("\"", "").Replace("'", "").Trim();

    private static bool TryParseDocDate(string? raw, out DateOnly date) =>
        DateOnly.TryParseExact(raw?.Trim(), "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static DateOnly? TryParseIsoDate(string? raw) =>
        DateOnly.TryParseExact(raw?.Trim(), ["yyyy-MM-dd", "dd.MM.yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;
}
