using Microsoft.AspNetCore.Mvc;
using TeaMate.Core.Banking;
using TeaMate.Core.Privacy;
using TeaMate.Core.Security;

namespace TeaMate.AiGateway.Api.Banking;

public static partial class BankEndpoints
{
    private static void MapPrivacyEndpoints(this IEndpointRouteBuilder app)
    {
        var privacy = app.MapGroup("/api/privacy");

        privacy.MapPost("/consent", (
            HttpContext ctx,
            [FromBody] Fz152ConsentRequest req,
            DemoAuthService auth,
            IBankService bankService) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var traceId = ctx.Request.Headers["X-Trace-Id"].FirstOrDefault() ?? Guid.NewGuid().ToString("N");
            var ok = bankService.SetFz152Consent(claims.ClientId, req.Granted, traceId);
            return ok
                ? Results.Ok(new { ok = true, client_id = claims.ClientId, fz152_consent = req.Granted })
                : Results.NotFound(new { ok = false, error = "Клиент не найден." });
        });

        privacy.MapGet("/audit", (HttpContext ctx, [FromQuery] int? limit, DemoAuthService auth, IBankService bankService) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var entries = bankService.GetAuditLog(claims.ClientId, limit ?? 50);
            return Results.Ok(new { client_id = claims.ClientId, count = entries.Count, entries });
        });

        privacy.MapDelete("/me/tokens", (HttpContext ctx, [FromQuery] string? session_id, DemoAuthService auth, IPiiVaultService vault, IBankService bankService, IBankAiAgent agent) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            if (string.IsNullOrWhiteSpace(session_id))
                return Results.BadRequest(new { ok = false, error = "Укажите session_id для очистки." });

            var sessionId = session_id.Trim();
            if (!vault.TryBindSessionOwner(sessionId, claims.ClientId))
                return Results.Json(new { ok = false, error_code = "FORBIDDEN", message = "Нельзя удалить токены чужой сессии." }, statusCode: StatusCodes.Status403Forbidden);

            var removed = vault.PurgeSession(sessionId);
            (agent as BankAiAgent)?.PurgeSessionHistory(sessionId);
            bankService.RecordAudit(claims.ClientId, Guid.NewGuid().ToString("N"), "FZ152_ERASURE", "purge_vault_tokens", "OK",
                $"Удалено токенов ПДн из локального Vault по ст. 21 152-ФЗ: {removed}.");
            return Results.Ok(new { ok = true, session_id = sessionId, purged_tokens = removed });
        });

        privacy.MapPost("/dlp-preview", (HttpContext ctx, [FromBody] DlpPreviewRequest req, DemoAuthService auth, IPiiVaultService vault) =>
        {
            if (!TryAuthenticate(ctx, auth, out _))
                return UnauthorizedResult();

            var (tokenized, safeRestored) = vault.PreviewEphemeral(req?.Text ?? string.Empty);
            return Results.Ok(new
            {
                fz152_compliant = true,
                sent_to_llm = tokenized.SanitizedText,
                safe_user_display = safeRestored,
                total_redacted = tokenized.TotalRedacted,
                hard_blocked_secrets = tokenized.HardBlockedSecrets,
                categories = tokenized.CategoriesCount,
                warnings = tokenized.SecurityWarnings
            });
        });
    }
}
