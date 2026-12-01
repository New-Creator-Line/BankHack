using Microsoft.AspNetCore.Mvc;
using TeaMate.Core.Banking;
using TeaMate.Core.Data;
using TeaMate.Core.Security;

namespace TeaMate.AiGateway.Api.Banking;

public static partial class BankEndpoints
{
    public static void MapB2bV1Endpoints(this IEndpointRouteBuilder app)
    {
        var v1 = app.MapGroup("/api/v1");

        // 1. GET /api/v1/clients/{id}
        v1.MapGet("/clients/{id}", (
            HttpContext ctx,
            string id,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.GetClient(clientId, actor, requestId, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 2. GET /api/v1/accounts/{accountNumber}/balance
        v1.MapGet("/accounts/{accountNumber}/balance", (
            HttpContext ctx,
            string accountNumber,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.GetAccountBalance(accountNumber, actor, requestId, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 3. GET /api/v1/clients/{id}/counterparties
        v1.MapGet("/clients/{id}/counterparties", (
            HttpContext ctx,
            string id,
            [FromQuery] string? unp,
            [FromQuery] string? name,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.GetCounterparties(clientId, actor, requestId, unp, name, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 4. GET /api/v1/clients/{id}/documents
        v1.MapGet("/clients/{id}/documents", (
            HttpContext ctx,
            string id,
            [FromQuery] string? docType,
            [FromQuery] int? statusId,
            [FromQuery] string? statusGroup,
            [FromQuery] string? dateFrom,
            [FromQuery] string? dateTo,
            [FromQuery] bool? isFavorite,
            [FromQuery] string? counterparty,
            [FromQuery] int? limit,
            [FromQuery] int? offset,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.GetDocuments(
                clientId, actor, requestId, docType, statusId, statusGroup,
                dateFrom, dateTo, isFavorite, counterparty, limit ?? 20, offset ?? 0, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 4b. GET /api/v1/clients/{id}/documents/{documentId}
        v1.MapGet("/clients/{id}/documents/{documentId:long}", (
            HttpContext ctx,
            string id,
            long documentId,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.GetDocumentById(clientId, documentId, actor, requestId, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 5. POST /api/v1/clients/{id}/documents
        v1.MapPost("/clients/{id}/documents", (
            HttpContext ctx,
            string id,
            [FromBody] CreateB2bDocumentRequest req,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var idempotencyKey = ctx.Request.Headers["X-Idempotency-Key"].FirstOrDefault() ?? string.Empty;
            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.CreateDocument(clientId, req ?? new CreateB2bDocumentRequest("PAYDOCBY", "MOBILE_CLIENT"), actor, requestId, idempotencyKey, simErr);
            if (!res.IsSuccess)
                return ToB2bHttpResult(res, requestId);

            ctx.Response.Headers["X-Request-ID"] = requestId;
            ctx.Response.Headers.Location = $"/api/v1/clients/{clientId}/documents/{res.Data}";
            return Results.Json(new { id = res.Data }, statusCode: StatusCodes.Status201Created);
        });

        // 6. PATCH /api/v1/clients/{id}/documents/{documentId}
        v1.MapPatch("/clients/{id}/documents/{documentId:long}", (
            HttpContext ctx,
            string id,
            long documentId,
            [FromBody] PatchB2bDocumentRequest req,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.PatchDocument(clientId, documentId, req ?? new PatchB2bDocumentRequest(), actor, requestId, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 7. POST /api/v1/clients/{id}/documents/{documentId}/sign
        v1.MapPost("/clients/{id}/documents/{documentId:long}/sign", (
            HttpContext ctx,
            string id,
            long documentId,
            [FromBody] SignB2bDocumentRequest req,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var idempotencyKey = ctx.Request.Headers["X-Idempotency-Key"].FirstOrDefault() ?? string.Empty;
            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.SignDocument(clientId, documentId, req, actor, requestId, idempotencyKey, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 8a. POST /api/v1/clients/{id}/documents/{documentId}/reject
        v1.MapPost("/clients/{id}/documents/{documentId:long}/reject", (
            HttpContext ctx,
            string id,
            long documentId,
            [FromBody] RejectB2bDocumentRequest req,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.RejectDocument(clientId, documentId, req ?? new RejectB2bDocumentRequest(string.Empty), actor, requestId, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 8b. GET /api/v1/clients/{id}/documents/{documentId}/demo-otp
        v1.MapGet("/clients/{id}/documents/{documentId:long}/demo-otp", (
            HttpContext ctx,
            string id,
            long documentId,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var demoMode = !string.Equals(Environment.GetEnvironmentVariable("DEMO_MODE"), "false", StringComparison.OrdinalIgnoreCase);
            if (!demoMode)
                return Results.NotFound(new { ok = false, error_code = "DEMO_MODE_DISABLED", message = "Канал демо-SMS отключён." });

            var actor = BuildActor(claims);
            var res = b2b.GetDemoOtpForDocument(clientId, documentId, actor);
            if (!res.IsSuccess)
                return ToB2bHttpResult(res, Guid.NewGuid().ToString("N"));

            return Results.Ok(new { ok = true, document_id = documentId, sms_code = res.Data, channel = "demo_sms" });
        });

        // 8c. GET /api/v1/audit
        v1.MapGet("/audit", (
            HttpContext ctx,
            [FromQuery] long? clientId,
            [FromQuery] int? limit,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var ownB2bClientId = b2b.ResolveB2bClientId(claims.ClientId);
            if (clientId.HasValue && !b2b.CanAccessClient(claims.ClientId, clientId.Value))
                return Results.Json(new { ok = false, error_code = "FORBIDDEN", message = "Нет доступа к журналу другого клиента." }, statusCode: StatusCodes.Status403Forbidden);

            var targetId = clientId ?? ownB2bClientId;
            var entries = b2b.GetB2bAuditLog(targetId, limit ?? 50);
            return Results.Ok(new { client_id = targetId, count = entries.Count, entries });
        });

        // 8d. GET & POST /api/v1/admin/chaos
        v1.MapGet("/admin/chaos", (HttpContext ctx, DemoAuthService auth, IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out _))
                return UnauthorizedResult();
            return Results.Ok(b2b.GetChaosConfig());
        });

        v1.MapPost("/admin/chaos", (
            HttpContext ctx,
            [FromBody] B2bChaosConfig config,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out _))
                return UnauthorizedResult();
            var updated = b2b.SetChaosConfig(config ?? new B2bChaosConfig(false));
            return Results.Ok(updated);
        });

        // 8e. POST /api/v1/admin/reset (демо-сброс сида для повторяемых прогонов)
        v1.MapPost("/admin/reset", (
            HttpContext ctx,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out _))
                return UnauthorizedResult();
            var demoMode = !string.Equals(Environment.GetEnvironmentVariable("DEMO_MODE"), "false", StringComparison.OrdinalIgnoreCase);
            if (!demoMode)
                return Results.NotFound(new { ok = false, error_code = "DEMO_MODE_DISABLED" });
            b2b.ResetSeedData();
            return Results.Ok(new { ok = true, reset = true });
        });

        // 9. GET /api/v1/clients/{id}/incoming-payments
        v1.MapGet("/clients/{id}/incoming-payments", (
            HttpContext ctx,
            string id,
            [FromQuery] string? payer,
            [FromQuery] string? dateFrom,
            [FromQuery] string? dateTo,
            [FromQuery] string? accountNumber,
            [FromQuery] int? limit,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.GetIncomingPayments(clientId, actor, requestId, payer, dateFrom, dateTo, accountNumber, limit ?? 20, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 10. GET /api/v1/clients/{id}/counterparty-risk
        v1.MapGet("/clients/{id}/counterparty-risk", (
            HttpContext ctx,
            string id,
            [FromQuery] string? query,
            [FromQuery] string? unp,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.CheckCounterpartyRisk(clientId, actor, requestId, query, unp, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 11. GET /api/v1/clients/{id}/correspondence
        v1.MapGet("/clients/{id}/correspondence", (
            HttpContext ctx,
            string id,
            [FromQuery] string? filter,
            [FromQuery] string? topic,
            [FromQuery] int? limit,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.GetBankCorrespondence(clientId, actor, requestId, filter, topic, limit ?? 20, simErr);
            return ToB2bHttpResult(res, requestId);
        });

        // 12. POST /api/v1/clients/{id}/correspondence
        v1.MapPost("/clients/{id}/correspondence", (
            HttpContext ctx,
            string id,
            [FromBody] SendB2bBankMessageRequest req,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.SendBankMessage(clientId, req ?? new SendB2bBankMessageRequest(string.Empty, string.Empty), actor, requestId, simErr);
            if (!res.IsSuccess)
                return ToB2bHttpResult(res, requestId);

            ctx.Response.Headers["X-Request-ID"] = requestId;
            return Results.Json(res.Data, statusCode: StatusCodes.Status201Created);
        });

        // 13. GET /api/v1/clients/{id}/restrictions
        v1.MapGet("/clients/{id}/restrictions", (
            HttpContext ctx,
            string id,
            [FromQuery] string? accountNumber,
            [FromQuery] bool? includeResolved,
            DemoAuthService auth,
            IB2bBankApiService b2b) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();
            if (!TryGetRequestId(ctx, out var requestId))
                return MissingRequestIdResult();
            if (!long.TryParse(id, out var clientId))
                return Results.Json(new { ok = false, error_code = "INVALID_CLIENT_ID", message = "Идентификатор клиента должен быть числом." }, statusCode: StatusCodes.Status400BadRequest);

            var actor = BuildActor(claims);
            var simErr = b2b.CheckSimulatedError(ctx.Request.Path, ParseSimulateErrorHeader(ctx));
            var res = b2b.GetAccountRestrictions(clientId, actor, requestId, accountNumber, includeResolved ?? false, simErr);
            return ToB2bHttpResult(res, requestId);
        });
    }

    private static B2bActorContext BuildActor(AuthTokenClaims claims)
    {
        var defaultUid = claims.Role switch
        {
            "Accountant" => 30700048L,
            "SecondSigner" => 30700049L,
            "Employee" => 30700050L,
            _ => 30700047L
        };
        var defaultPid = claims.Role switch
        {
            "Accountant" => 1100000026L,
            "SecondSigner" => 1100000028L,
            "Employee" => 1100000029L,
            _ => 1100000025L
        };
        return new B2bActorContext(
            AuthClientId: claims.ClientId,
            Role: string.IsNullOrWhiteSpace(claims.Role) ? "Owner" : claims.Role,
            UserId: claims.UserId ?? defaultUid,
            PostClientId: claims.PostClientId ?? defaultPid);
    }

    private static bool TryGetRequestId(HttpContext ctx, out string requestId)
    {
        requestId = ctx.Request.Headers["X-Request-ID"].FirstOrDefault()?.Trim() ?? string.Empty;
        return !string.IsNullOrWhiteSpace(requestId);
    }

    private static int? ParseSimulateErrorHeader(HttpContext ctx)
    {
        var raw = ctx.Request.Headers["X-Simulate-Error"].FirstOrDefault();
        return int.TryParse(raw, out var code) && code is 500 or 502 or 504 ? code : null;
    }

    private static IResult MissingRequestIdResult() =>
        Results.Json(new { ok = false, error_code = "MISSING_REQUEST_ID", message = "Обязательный заголовок X-Request-ID отсутствует." },
            statusCode: StatusCodes.Status400BadRequest);

    private static IResult ToB2bHttpResult<T>(B2bApiResult<T> res, string requestId)
    {
        if (res.IsSuccess)
            return Results.Ok(res.Data);

        return Results.Json(
            new { ok = false, error_code = res.ErrorCode, message = res.ErrorMessage, request_id = requestId },
            statusCode: res.HttpStatus);
    }
}
