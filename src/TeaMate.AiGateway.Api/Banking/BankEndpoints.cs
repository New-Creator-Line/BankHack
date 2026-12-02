using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using TeaMate.Core.Banking;
using TeaMate.Core.Data;
using TeaMate.Core.Privacy;
using TeaMate.Core.Security;

namespace TeaMate.AiGateway.Api.Banking;

public static partial class BankEndpoints
{
    public static IServiceCollection AddBusinessBankServices(
        this IServiceCollection services,
        int vaultTtlMinutes = 30,
        string? postgresConnectionString = null)
    {
        services.AddSingleton<DemoAuthService>();
        services.AddSingleton<IPiiVaultService>(_ => new PiiVaultService(ttl: TimeSpan.FromMinutes(Math.Max(5, vaultTtlMinutes))));
        if (!string.IsNullOrWhiteSpace(postgresConnectionString))
        {
            services.AddSingleton<IAuditSink>(sp => new PostgresAuditSink(
                postgresConnectionString,
                sp.GetService<ILogger<PostgresAuditSink>>()));
        }
        services.AddSingleton<ScopedBankService>(sp => new ScopedBankService(sp.GetService<IAuditSink>()));
        services.AddSingleton<IBankService>(sp => sp.GetRequiredService<ScopedBankService>());
        services.AddSingleton<ScopedB2bBankService>(sp => new ScopedB2bBankService(sp.GetService<IAuditSink>()));
        services.AddSingleton<IB2bBankApiService>(sp => sp.GetRequiredService<ScopedB2bBankService>());
        services.AddSingleton<TeaMate.Core.Telemetry.LlmSecurityJudgeService>();
        services.AddSingleton<TeaMate.Core.Telemetry.ISecurityJudgeQueue>(sp => sp.GetRequiredService<TeaMate.Core.Telemetry.LlmSecurityJudgeService>());
        services.AddHostedService(sp => sp.GetRequiredService<TeaMate.Core.Telemetry.LlmSecurityJudgeService>());
        services.AddSingleton<IBankAiAgent, BankAiAgent>();
        services.AddHostedService<PiiVaultCleanupHostedService>();
        return services;
    }

    public static IEndpointRouteBuilder MapBankEndpoints(this IEndpointRouteBuilder app)
    {
        // 0. Аутентификация (демо-вход по логину/паролю -> подписанный HMAC-SHA256 Bearer-токен)
        app.MapPost("/api/auth/login", ([FromBody] LoginRequest req, DemoAuthService auth) =>
        {
            var res = auth.Login(req?.Login, req?.Password);
            if (!res.IsSuccess || res.User == null)
            {
                var status = res.ErrorCode == "LOGIN_LOCKED"
                    ? StatusCodes.Status429TooManyRequests
                    : StatusCodes.Status401Unauthorized;
                return Results.Json(new { ok = false, error_code = res.ErrorCode, message = res.ErrorMessage }, statusCode: status);
            }

            return Results.Ok(new
            {
                ok = true,
                access_token = res.AccessToken,
                expires_at_utc = res.ExpiresAtUtc,
                user = new
                {
                    client_id = res.User.ClientId,
                    display_name = res.User.DisplayName,
                    role = res.User.Role
                }
            });
        });

        var bank = app.MapGroup("/api/bank");

        // 1. Основной Multi-Step чат с защищённым AI-агентом бизнес-банка ИП (Zero-PII-to-LLM)
        bank.MapPost("/chat", async (
            HttpContext httpContext,
            [FromBody] BankChatRequest req,
            DemoAuthService auth,
            IBankAiAgent agent,
            CancellationToken ct) =>
        {
            if (!TryAuthenticate(httpContext, auth, out var claims))
                return UnauthorizedResult();

            if (req == null || string.IsNullOrWhiteSpace(req.Message))
                return Results.BadRequest(new { ok = false, error = "Поле 'message' обязательно." });

            var clientId = claims.ClientId;
            var sessionId = string.IsNullOrWhiteSpace(req.SessionId)
                ? $"bank-sess-{clientId}-{Guid.NewGuid():N}"
                : req.SessionId.Trim();
            var traceId = httpContext.Request.Headers["X-Trace-Id"].FirstOrDefault();

            var response = await agent.ProcessMessageAsync(
                clientId, sessionId, req.Message, traceId, ct,
                actorRole: claims.Role, actorUserId: claims.UserId, actorPostClientId: claims.PostClientId);
            if (!response.IsSuccess && response.ErrorCode == "UNAUTHORIZED")
                return Results.Json(response, statusCode: StatusCodes.Status401Unauthorized);
            if (!response.IsSuccess && response.ErrorCode == "FORBIDDEN")
                return Results.Json(response, statusCode: StatusCodes.Status403Forbidden);
            if (!response.IsSuccess && response.ErrorCode == "FZ152_CONSENT_REQUIRED")
                return Results.Json(response, statusCode: StatusCodes.Status451UnavailableForLegalReasons);

            return Results.Ok(response);
        });

        // 1b. Потоковый чат (SSE): события step (шаг инструмента), delta (фрагмент ответа), reset, done (полный BankChatResponse)
        bank.MapPost("/chat/stream", async (
            HttpContext httpContext,
            [FromBody] BankChatRequest req,
            DemoAuthService auth,
            IBankAiAgent agent,
            CancellationToken ct) =>
        {
            if (!TryAuthenticate(httpContext, auth, out var claims))
            {
                httpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            if (req == null || string.IsNullOrWhiteSpace(req.Message))
            {
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            var clientId = claims.ClientId;
            var sessionId = string.IsNullOrWhiteSpace(req.SessionId)
                ? $"bank-sess-{clientId}-{Guid.NewGuid():N}"
                : req.SessionId.Trim();
            var traceId = httpContext.Request.Headers["X-Trace-Id"].FirstOrDefault();

            httpContext.Response.ContentType = "text/event-stream; charset=utf-8";
            httpContext.Response.Headers.CacheControl = "no-cache";
            httpContext.Response.Headers["X-Accel-Buffering"] = "no"; // отключает буферизацию nginx
            var jsonOpts = httpContext.RequestServices
                .GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
            var writeLock = new SemaphoreSlim(1, 1);

            async ValueTask WriteEvent(string type, object? data)
            {
                var json = System.Text.Json.JsonSerializer.Serialize(data, jsonOpts);
                await writeLock.WaitAsync(ct);
                try
                {
                    await httpContext.Response.WriteAsync($"event: {type}\ndata: {json}\n\n", ct);
                    await httpContext.Response.Body.FlushAsync(ct);
                }
                finally { writeLock.Release(); }
            }

            var response = await agent.ProcessMessageAsync(clientId, sessionId, req.Message, traceId, ct,
                onEvent: e => WriteEvent(e.Type, e.Data),
                actorRole: claims.Role, actorUserId: claims.UserId, actorPostClientId: claims.PostClientId);
            await WriteEvent("done", response);
        });

        // 2a. Прямая подготовка перевода из нативной формы (Перевод на карту / по телефону / ЕРИП / B2B ПП — мимо LLM!)
        bank.MapPost("/payments/prepare-direct", (
            HttpContext httpContext,
            [FromBody] DirectPrepareTransferRequest req,
            DemoAuthService auth,
            IBankService bankService,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(httpContext, auth, out var claims))
                return UnauthorizedResult();

            if (req == null || string.IsNullOrWhiteSpace(req.Recipient) || req.AmountRub <= 0)
                return Results.BadRequest(new { ok = false, error = "Укажите получателя и сумму больше 0." });

            var clientId = claims.ClientId;
            var traceId = httpContext.Request.Headers["X-Trace-Id"].FirstOrDefault() ?? Guid.NewGuid().ToString("N");
            var actionType = string.IsNullOrWhiteSpace(req.ActionType) ? "card_transfer" : req.ActionType.Trim();
            var safeRecipient = req.Recipient.Trim();

            if (req.DocumentId.HasValue
                || string.Equals(actionType, "b2b_document_sign", StringComparison.OrdinalIgnoreCase)
                || bankService.GetClientProfile(clientId) == null
                || b2b.GetClient(b2b.ResolveB2bClientId(clientId), BuildActor(claims), traceId).IsSuccess)
            {
                return PrepareB2bDirectTransfer(claims, b2b, req, actionType, safeRecipient, traceId);
            }

            var prep = bankService.PrepareCustomTransfer(
                clientId,
                actionType,
                req.FromAccountRef ?? "acc_main",
                safeRecipient,
                req.BankName,
                req.AmountRub,
                req.Purpose ?? $"Перевод: {safeRecipient}",
                traceId);

            if (!prep.IsSuccess || prep.Data == null)
            {
                var st = prep.ErrorCode == "FORBIDDEN" ? StatusCodes.Status403Forbidden : StatusCodes.Status400BadRequest;
                return Results.Json(new { ok = false, error_code = prep.ErrorCode, message = prep.ErrorMessage }, statusCode: st);
            }

            var intent = prep.Data;
            var acc = bankService.GetAccounts(clientId).First(a => a.AccountRef == intent.FromAccountRef);
            var title = actionType switch
            {
                "phone_transfer" => $"Перевод по номеру ({req.BankName ?? "СБП"})",
                "erip_payment" => $"Оплата ЕРИП: {safeRecipient}",
                _ => "Перевод на карту другого банка"
            };

            var card = new ConfirmationActionCard(
                IntentId: intent.IntentId,
                ActionType: actionType,
                Title: title,
                FromAccount: $"{acc.Title} ({acc.AccountNumber20})",
                Recipient: safeRecipient,
                AmountRub: intent.Amount,
                CommissionRub: intent.Commission,
                TotalDebitRub: intent.Amount + intent.Commission,
                Purpose: intent.Purpose,
                Risk115Fz: intent.RiskLevel115Fz,
                ExpiresAtUtc: intent.ExpiresAtUtc,
                ConfirmEndpoint: "/api/bank/payments/confirm",
                BankName: req.BankName,
                Channel: actionType,
                RiskComment: intent.RiskComment);

            return Results.Ok(new { ok = true, confirmation_card = card });
        });

        // 2b. Выделенный out-of-band канал доставки демо-SMS (активен только при DEMO_MODE != false и праве payments:confirm)
        bank.MapGet("/demo-sms/{intentId:guid}", (
            HttpContext httpContext,
            Guid intentId,
            DemoAuthService auth,
            IBankService bankService) =>
        {
            if (!TryAuthenticate(httpContext, auth, out var claims))
                return UnauthorizedResult();

            var demoMode = !string.Equals(Environment.GetEnvironmentVariable("DEMO_MODE"), "false", StringComparison.OrdinalIgnoreCase);
            if (!demoMode)
                return Results.NotFound(new { ok = false, error_code = "DEMO_MODE_DISABLED", message = "Канал демо-SMS отключён." });

            var res = bankService.GetDemoOtpCode(claims.ClientId, intentId);
            if (!res.IsSuccess)
            {
                var status = res.ErrorCode == "FORBIDDEN" ? StatusCodes.Status403Forbidden
                    : res.ErrorCode == "INTENT_NOT_FOUND" ? StatusCodes.Status404NotFound
                    : StatusCodes.Status400BadRequest;
                return Results.Json(new { ok = false, error_code = res.ErrorCode, message = res.ErrorMessage }, statusCode: status);
            }

            return Results.Ok(new { ok = true, intent_id = intentId, sms_code = res.Data, channel = "demo_sms" });
        });

        // 2. Двухфазное подтверждение платежа / перевода / блокировки карты (МИМО LLM!)
        bank.MapPost("/payments/confirm", (
            HttpContext httpContext,
            [FromBody] ConfirmPaymentRequest req,
            DemoAuthService auth,
            IBankService bankService) =>
        {
            if (!TryAuthenticate(httpContext, auth, out var claims))
                return UnauthorizedResult();

            if (req == null || req.IntentId == Guid.Empty || string.IsNullOrWhiteSpace(req.ConfirmationCode))
                return Results.BadRequest(new { ok = false, error = "Обязательны поля intent_id и confirmation_code." });

            var clientId = claims.ClientId;
            var idempotencyKey = req.IdempotencyKey ?? httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var traceId = httpContext.Request.Headers["X-Trace-Id"].FirstOrDefault();

            var res = bankService.ConfirmIntent(clientId, req.IntentId, req.ConfirmationCode, idempotencyKey, traceId);
            if (!res.IsSuccess)
            {
                var status = res.ErrorCode is "FORBIDDEN" ? StatusCodes.Status403Forbidden
                    : res.ErrorCode is "INTENT_NOT_FOUND" ? StatusCodes.Status404NotFound
                    : StatusCodes.Status400BadRequest;
                return Results.Json(new { ok = false, error_code = res.ErrorCode, message = res.ErrorMessage }, statusCode: status);
            }

            return Results.Ok(new
            {
                ok = true,
                status = res.Data!.Status,
                intent_id = res.Data.IntentId,
                action_type = res.Data.ActionType,
                transaction_id = res.Data.ExecutedTransactionId,
                amount_rub = res.Data.Amount,
                commission_rub = res.Data.Commission,
                executed_at_utc = res.Data.ExecutedAtUtc
            });
        });

        // 3. Отмена ожидающего подтверждения платежа (с проверкой RBAC)
        bank.MapPost("/payments/cancel", (
            HttpContext httpContext,
            [FromBody] CancelPaymentRequest req,
            DemoAuthService auth,
            IBankService bankService) =>
        {
            if (!TryAuthenticate(httpContext, auth, out var claims))
                return UnauthorizedResult();

            var traceId = httpContext.Request.Headers["X-Trace-Id"].FirstOrDefault();
            var res = bankService.CancelIntent(claims.ClientId, req.IntentId, traceId);
            if (!res.IsSuccess)
            {
                var status = res.ErrorCode == "FORBIDDEN" ? StatusCodes.Status403Forbidden
                    : res.ErrorCode == "INTENT_NOT_FOUND" ? StatusCodes.Status404NotFound
                    : StatusCodes.Status400BadRequest;
                return Results.Json(new { ok = false, error_code = res.ErrorCode, message = res.ErrorMessage }, statusCode: status);
            }

            return Results.Ok(new { ok = true, intent_id = res.Data!.IntentId, status = res.Data.Status });
        });

        // 4. Read-only эндпоинты имитации банковского API (строго по clientId из токена)
        bank.MapGet("/accounts", (HttpContext ctx, DemoAuthService auth, IBankService bankService, IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var clientId = claims.ClientId;
            var b2bClientId = b2b.ResolveB2bClientId(clientId);
            var b2bRes = b2b.GetClientAccountsWithBalances(b2bClientId, BuildActor(claims), Guid.NewGuid().ToString("N"));
            if (b2bRes.IsSuccess && b2bRes.Data != null)
            {
                var b2bAccounts = b2bRes.Data.Select(a => new
                {
                    account_ref = a.AccountNumber,
                    title = a.Title,
                    masked_number = a.AccountNumber,
                    balance_rub = a.BalanceAmount,
                    currency = a.Currency.AlphaCode,
                    type = "settlement",
                    status = "active"
                });
                return Results.Ok(new { client_id = clientId, accounts = b2bAccounts });
            }

            var accounts = bankService.GetAccounts(clientId).Select(a => new
            {
                account_ref = a.AccountRef,
                title = a.Title,
                masked_number = a.AccountNumber20,
                balance_rub = a.Balance,
                currency = a.Currency,
                type = a.AccountType,
                status = a.Status
            });
            return Results.Ok(new { client_id = clientId, accounts });
        });

        bank.MapGet("/cards", (HttpContext ctx, DemoAuthService auth, IBankService bankService) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var clientId = claims.ClientId;
            var cards = bankService.GetCards(clientId).Select(c => new
            {
                card_ref = c.CardRef,
                account_ref = c.AccountRef,
                masked_pan = c.MaskedPan,
                payment_system = c.PaymentSystem,
                holder_label = c.HolderLabel,
                monthly_limit_rub = c.MonthlyLimitRub,
                spent_this_month_rub = c.SpentThisMonthRub,
                status = c.Status
            });
            return Results.Ok(new { client_id = clientId, cards });
        });

        bank.MapGet("/transactions", (HttpContext ctx, [FromQuery] int? days, [FromQuery] string? category, DemoAuthService auth, IBankService bankService, IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var clientId = claims.ClientId;
            var b2bClientId = b2b.ResolveB2bClientId(clientId);
            var actor = BuildActor(claims);
            var reqId = Guid.NewGuid().ToString("N");
            if (b2b.GetClient(b2bClientId, actor, reqId).IsSuccess)
            {
                var docs = b2b.GetDocuments(b2bClientId, actor, reqId, limit: 50).Data ?? [];
                var incoming = b2b.GetIncomingPayments(b2bClientId, actor, reqId, limit: 50).Data ?? [];

                var items = new List<(DateTime Date, string Category, object Payload)>();
                foreach (var d in docs.Where(d => d.Status.Id is 17041 or 17020))
                {
                    var dateStr = d.GetAttr("COMMON_COLUMNS_DOC_DATE") ?? "01.12.2026";
                    var dt = DateTime.TryParseExact(dateStr, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                        ? parsed
                        : DateTime.UtcNow;
                    items.Add((dt, d.Status.Name, new
                    {
                        transaction_id = $"DOC-{d.Id}",
                        account_ref = d.GetAttr("COMMON_COLUMNS_CUSTOMER_ACCOUNT") ?? string.Empty,
                        direction = "debit",
                        amount = d.GetAmount(),
                        currency = "BYN",
                        category = d.Status.Name,
                        counterparty_name = d.GetAttr("COMMON_COLUMNS_CONTRAGENT") ?? "Контрагент",
                        purpose = d.GetAttr("PAYMENT_PURPOSE") ?? string.Empty,
                        occurred_at_utc = dt.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
                    }));
                }
                foreach (var p in incoming)
                {
                    var dt = DateTime.TryParseExact(p.CreditDate, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                        ? parsed
                        : DateTime.UtcNow;
                    items.Add((dt, "Входящее поступление", new
                    {
                        transaction_id = p.PaymentId,
                        account_ref = p.AccountNumber,
                        direction = "credit",
                        amount = p.Amount,
                        currency = p.Currency,
                        category = "Входящее поступление",
                        counterparty_name = p.PayerName,
                        purpose = p.Purpose,
                        occurred_at_utc = dt.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
                    }));
                }

                IEnumerable<(DateTime Date, string Category, object Payload)> query = items;
                if (!string.IsNullOrWhiteSpace(category))
                    query = query.Where(x => x.Category.Contains(category, StringComparison.OrdinalIgnoreCase));

                var ordered = query.OrderByDescending(x => x.Date).Select(x => x.Payload).ToList();
                return Results.Ok(new { client_id = clientId, count = ordered.Count, transactions = ordered });
            }

            var txs = bankService.GetTransactions(clientId, category: category, days: days ?? 30);
            return Results.Ok(new { client_id = clientId, count = txs.Count, transactions = txs });
        });

        bank.MapGet("/intents", (HttpContext ctx, DemoAuthService auth, IBankService bankService) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var clientId = claims.ClientId;
            var intents = bankService.GetClientIntents(clientId).Select(i => new
            {
                intent_id = i.IntentId,
                action_type = i.ActionType,
                from_account_ref = i.FromAccountRef,
                recipient = i.CounterpartyName,
                amount_rub = i.Amount,
                commission_rub = i.Commission,
                status = i.Status,
                risk_115fz = i.RiskLevel115Fz,
                expires_at_utc = i.ExpiresAtUtc,
                executed_transaction_id = i.ExecutedTransactionId
            });
            return Results.Ok(new { client_id = clientId, intents });
        });

        // 4b. PDF-документы (реквизиты, справки, квитанции со штампом ГосСУОК)
        bank.MapDocumentEndpoints();

        // 4c. Корпоративные B2B эндпоинты (/api/v1/*)
        app.MapB2bV1Endpoints();

        // 5. Контур соответствия 152-ФЗ (согласия, аудит, право на удаление, эфемерный DLP-превью)
        app.MapPrivacyEndpoints();

        return app;
    }

    private static bool TryAuthenticate(HttpContext ctx, DemoAuthService auth, out AuthTokenClaims claims)
    {
        claims = null!;
        var header = ctx.Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return false;

        var token = header["Bearer ".Length..].Trim();
        return auth.TryValidateToken(token, out claims!) && claims != null;
    }

    private static IResult UnauthorizedResult() =>
        Results.Json(new { ok = false, error_code = "UNAUTHORIZED", message = "Требуется авторизация (Bearer token). Выполните POST /api/auth/login." },
            statusCode: StatusCodes.Status401Unauthorized);

    private static IResult PrepareB2bDirectTransfer(
        AuthTokenClaims claims,
        IB2bBankApiService b2b,
        DirectPrepareTransferRequest req,
        string actionType,
        string safeRecipient,
        string traceId)
    {
        var b2bClientId = b2b.ResolveB2bClientId(claims.ClientId);
        var actor = BuildActor(claims);

        var clientRes = b2b.GetClient(b2bClientId, actor, traceId);
        if (!clientRes.IsSuccess || clientRes.Data == null)
        {
            return Results.Json(new { ok = false, error_code = clientRes.ErrorCode ?? "CLIENT_NOT_FOUND", message = clientRes.ErrorMessage ?? "Клиент не найден." },
                statusCode: StatusCodes.Status404NotFound);
        }

        var accRes = b2b.GetClientAccountsWithBalances(b2bClientId, actor, traceId);
        var accounts = accRes.IsSuccess && accRes.Data != null ? accRes.Data : [];
        if (accounts.Count == 0)
        {
            return Results.Json(new { ok = false, error_code = "NO_ACCOUNTS", message = "У организации нет открытых расчётных счетов для списания." },
                statusCode: StatusCodes.Status400BadRequest);
        }

        var sourceAcc = (!string.IsNullOrWhiteSpace(req.FromAccountRef)
            ? accounts.FirstOrDefault(a => string.Equals(a.AccountNumber, req.FromAccountRef.Trim(), StringComparison.OrdinalIgnoreCase))
            : null) ?? accounts[0];

        var cpNameClean = Regex.Replace(safeRecipient, @"\s*\([^)]*\)\s*$", "").Trim();
        if (string.IsNullOrWhiteSpace(cpNameClean)) cpNameClean = safeRecipient;
        var unpMatch = Regex.Match(safeRecipient, @"\b(\d{9})\b");
        var extractedUnp = !string.IsNullOrWhiteSpace(req.RecipientUnp)
            ? req.RecipientUnp.Trim()
            : (unpMatch.Success ? unpMatch.Groups[1].Value : null);

        var counterparties = b2b.GetCounterparties(b2bClientId, actor, traceId).Data ?? [];
        var cp = (!string.IsNullOrWhiteSpace(extractedUnp)
                ? counterparties.FirstOrDefault(c => string.Equals(c.Unp, extractedUnp, StringComparison.Ordinal))
                : null)
            ?? counterparties.FirstOrDefault(c =>
                c.Name.Contains(cpNameClean, StringComparison.OrdinalIgnoreCase) ||
                cpNameClean.Contains(c.Name, StringComparison.OrdinalIgnoreCase));

        B2bDocument? existingDoc = null;
        if (req.DocumentId.HasValue && req.DocumentId.Value > 0)
        {
            var existingRes = b2b.GetDocumentById(b2bClientId, req.DocumentId.Value, actor, traceId);
            if (existingRes.IsSuccess && existingRes.Data != null)
            {
                existingDoc = existingRes.Data;
            }
        }

        var finalRecipient = cpNameClean;
        var finalUnp = !string.IsNullOrWhiteSpace(req.RecipientUnp)
            ? req.RecipientUnp.Trim()
            : (cp?.Unp ?? existingDoc?.GetAttr("COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER") ?? "100000000");
        var finalCpAccount = !string.IsNullOrWhiteSpace(req.RecipientAccount)
            ? req.RecipientAccount.Trim()
            : (cp?.Account ?? existingDoc?.GetAttr("COMMON_COLUMNS_CONTRAGENT_ACCOUNT") ?? "BY04AKBB36009000000010000000");
        var finalBankName = !string.IsNullOrWhiteSpace(req.BankName)
            ? req.BankName.Trim()
            : (cp?.Bank ?? existingDoc?.GetAttr("CONTRAGENT_BANK_NAME") ?? "ОАО 'СБЕР БАНК' Г.МИНСК");
        var finalBic = !string.IsNullOrWhiteSpace(req.BankBic)
            ? req.BankBic.Trim()
            : (cp?.Bic ?? existingDoc?.GetAttr("COMMON_COLUMNS_CONTRAGENT_BANK_BIC") ?? "BPSBBY2X");
        var finalPurpose = !string.IsNullOrWhiteSpace(req.Purpose)
            ? req.Purpose.Trim()
            : $"Перевод: {finalRecipient}";

        B2bDocument? doc = null;
        if (existingDoc != null)
        {
            if (existingDoc.Status.Id == 17015)
            {
                var sameAmount = existingDoc.GetAmount() == req.AmountRub;
                var sameSrc = string.Equals(existingDoc.GetAttr("COMMON_COLUMNS_CUSTOMER_ACCOUNT"), sourceAcc.AccountNumber, StringComparison.OrdinalIgnoreCase);
                var sameCp = string.Equals(existingDoc.GetAttr("COMMON_COLUMNS_CONTRAGENT"), finalRecipient, StringComparison.OrdinalIgnoreCase);
                var samePurpose = string.Equals(existingDoc.GetAttr("PAYMENT_PURPOSE"), finalPurpose, StringComparison.Ordinal);
                if (sameAmount && sameSrc && sameCp && samePurpose)
                {
                    doc = existingDoc;
                }
            }
            else if (existingDoc.Status.Id is 17000 or 17010)
            {
                var patchAttrs = new List<B2bDocumentAttribute>
                {
                    new() { EnumName = "COMMON_COLUMNS_CUSTOMER_ACCOUNT", Value = sourceAcc.AccountNumber },
                    new() { EnumName = "COMMON_COLUMNS_AMOUNT", Value = req.AmountRub.ToString("0.00", CultureInfo.InvariantCulture) },
                    new() { EnumName = "PAYMENT_PURPOSE", Value = finalPurpose },
                    new() { EnumName = "COMMON_COLUMNS_CONTRAGENT", Value = finalRecipient },
                    new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER", Value = finalUnp },
                    new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_ACCOUNT", Value = finalCpAccount },
                    new() { EnumName = "CONTRAGENT_BANK_NAME", Value = finalBankName },
                    new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_BIC", Value = finalBic }
                };
                var patchRes = b2b.PatchDocument(b2bClientId, existingDoc.Id, new PatchB2bDocumentRequest(Attributes: patchAttrs), actor, traceId);
                if (!patchRes.IsSuccess || patchRes.Data == null)
                {
                    return Results.Json(new { ok = false, error_code = patchRes.ErrorCode ?? "PATCH_FAILED", message = patchRes.ErrorMessage ?? "Ошибка обновления документа." },
                        statusCode: patchRes.HttpStatus);
                }
                doc = patchRes.Data;
            }
        }

        if (doc == null)
        {
            var createRes = b2b.CreateDocument(b2bClientId, new CreateB2bDocumentRequest("PAYDOCBY", "MOBILE_CLIENT", actor.UserId), actor, traceId, Guid.NewGuid().ToString("N"));
            if (!createRes.IsSuccess)
            {
                return Results.Json(new { ok = false, error_code = createRes.ErrorCode ?? "CREATE_FAILED", message = createRes.ErrorMessage ?? "Не удалось создать документ." },
                    statusCode: createRes.HttpStatus);
            }

            var attrs = new List<B2bDocumentAttribute>
            {
                new() { EnumName = "COMMON_COLUMNS_CUSTOMER_UNP", Value = clientRes.Data.Unp },
                new() { EnumName = "COMMON_COLUMNS_CUSTOMER_ACCOUNT", Value = sourceAcc.AccountNumber },
                new() { EnumName = "COMMON_COLUMNS_AMOUNT", Value = req.AmountRub.ToString("0.00", CultureInfo.InvariantCulture) },
                new() { EnumName = "PAYMENT_PURPOSE", Value = finalPurpose },
                new() { EnumName = "COMMON_COLUMNS_CONTRAGENT", Value = finalRecipient },
                new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER", Value = finalUnp },
                new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_ACCOUNT", Value = finalCpAccount },
                new() { EnumName = "CONTRAGENT_BANK_NAME", Value = finalBankName },
                new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_BIC", Value = finalBic },
                new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_COUNTRY_CODE", Value = "112" }
            };
            var patchRes = b2b.PatchDocument(b2bClientId, createRes.Data, new PatchB2bDocumentRequest(Attributes: attrs), actor, traceId);
            if (!patchRes.IsSuccess || patchRes.Data == null)
            {
                return Results.Json(new { ok = false, error_code = patchRes.ErrorCode ?? "PATCH_FAILED", message = patchRes.ErrorMessage ?? "Ошибка заполнения реквизитов." },
                    statusCode: patchRes.HttpStatus);
            }
            doc = patchRes.Data;
        }

        var amount = doc.GetAmount();
        var docNum = doc.GetAttr("COMMON_COLUMNS_DOC_NUMBER") ?? doc.Id.ToString(CultureInfo.InvariantCulture);
        var cpDisp = doc.GetAttr("COMMON_COLUMNS_CONTRAGENT") ?? finalRecipient;
        var cpUnpDisp = doc.GetAttr("COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER");
        var cpIbanDisp = doc.GetAttr("COMMON_COLUMNS_CONTRAGENT_ACCOUNT");
        var cpDetails = new List<string>();
        if (!string.IsNullOrWhiteSpace(cpUnpDisp)) cpDetails.Add($"УНП {cpUnpDisp}");
        if (!string.IsNullOrWhiteSpace(cpIbanDisp)) cpDetails.Add($"счёт {cpIbanDisp}");

        var card = new ConfirmationActionCard(
            IntentId: Guid.NewGuid(),
            ActionType: actionType == "erip_payment" ? "erip_payment" : "b2b_document_sign",
            Title: actionType == "erip_payment" ? $"Оплата ЕРИП: {cpDisp}" : $"Платёжное поручение № {docNum}",
            FromAccount: $"{sourceAcc.Title} ({sourceAcc.AccountNumber})",
            Recipient: cpDetails.Count > 0 ? $"{cpDisp} ({string.Join(", ", cpDetails)})" : cpDisp,
            AmountRub: amount,
            CommissionRub: 0m,
            TotalDebitRub: amount,
            Purpose: doc.GetAttr("PAYMENT_PURPOSE") ?? finalPurpose,
            Risk115Fz: sourceAcc.BalanceAmount < amount ? "yellow" : "green",
            ExpiresAtUtc: DateTime.UtcNow.AddMinutes(15),
            ConfirmEndpoint: $"/api/v1/clients/{b2bClientId}/documents/{doc.Id}/sign",
            BankName: doc.GetAttr("CONTRAGENT_BANK_NAME"),
            Channel: "OTP_SMS / ЭЦП",
            RiskComment: sourceAcc.BalanceAmount < amount
                ? $"Недостаточно средств на счёте ({sourceAcc.Balance} BYN < {amount:N2} BYN)"
                : null,
            Currency: "BYN",
            DocumentId: doc.Id);

        return Results.Ok(new { ok = true, confirmation_card = card });
    }
}
