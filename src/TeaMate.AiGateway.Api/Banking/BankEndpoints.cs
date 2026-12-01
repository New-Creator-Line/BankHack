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
        services.AddSingleton<IBankService>(sp => new MockBankService(sp.GetService<IAuditSink>()));
        services.AddSingleton<IB2bBankApiService>(sp => new B2bMockBankService(sp.GetService<IAuditSink>()));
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

        // 2a. Прямая подготовка перевода из нативной формы (Перевод на карту / по телефону / ЕРИП — мимо LLM!)
        bank.MapPost("/payments/prepare-direct", (
            HttpContext httpContext,
            [FromBody] DirectPrepareTransferRequest req,
            DemoAuthService auth,
            IBankService bankService) =>
        {
            if (!TryAuthenticate(httpContext, auth, out var claims))
                return UnauthorizedResult();

            if (req == null || string.IsNullOrWhiteSpace(req.Recipient) || req.AmountRub <= 0)
                return Results.BadRequest(new { ok = false, error = "Укажите получателя и сумму больше 0." });

            var clientId = claims.ClientId;
            var traceId = httpContext.Request.Headers["X-Trace-Id"].FirstOrDefault() ?? Guid.NewGuid().ToString("N");
            var actionType = string.IsNullOrWhiteSpace(req.ActionType) ? "card_transfer" : req.ActionType.Trim();
            var safeRecipient = req.Recipient.Trim();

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
                FromAccount: $"{acc.Title} ({acc.MaskedNumber})",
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
        bank.MapGet("/accounts", (HttpContext ctx, DemoAuthService auth, IBankService bankService) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var clientId = claims.ClientId;
            var accounts = bankService.GetAccounts(clientId).Select(a => new
            {
                account_ref = a.AccountRef,
                title = a.Title,
                masked_number = a.MaskedNumber,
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

        bank.MapGet("/transactions", (HttpContext ctx, [FromQuery] int? days, [FromQuery] string? category, DemoAuthService auth, IBankService bankService) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var clientId = claims.ClientId;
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
}
