using System.Text.Json.Serialization;
using TeaMate.Core.Banking;
using TeaMate.Core.Privacy;

namespace TeaMate.AiGateway.Api.Banking;

public sealed class PiiVaultCleanupHostedService(
    IPiiVaultService vault,
    ScopedB2bBankService? b2bSandboxes = null,
    ScopedBankService? legacySandboxes = null) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            vault.PurgeExpired();
            b2bSandboxes?.PurgeExpired();
            legacySandboxes?.PurgeExpired();
        }
    }
}

public sealed record LoginRequest(
    [property: JsonPropertyName("login")] string Login,
    [property: JsonPropertyName("password")] string Password);

public sealed record BankChatRequest(
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("session_id")] string? SessionId = null);

public sealed record DirectPrepareTransferRequest(
    [property: JsonPropertyName("action_type")] string ActionType,
    [property: JsonPropertyName("from_account_ref")] string? FromAccountRef,
    [property: JsonPropertyName("recipient")] string Recipient,
    [property: JsonPropertyName("bank_name")] string? BankName,
    [property: JsonPropertyName("amount_rub")] decimal AmountRub,
    [property: JsonPropertyName("purpose")] string? Purpose = null,
    [property: JsonPropertyName("document_id")] long? DocumentId = null,
    [property: JsonPropertyName("recipient_unp")] string? RecipientUnp = null,
    [property: JsonPropertyName("recipient_account")] string? RecipientAccount = null,
    [property: JsonPropertyName("bank_bic")] string? BankBic = null);

public sealed record ConfirmPaymentRequest(
    [property: JsonPropertyName("intent_id")] Guid IntentId,
    [property: JsonPropertyName("confirmation_code")] string ConfirmationCode,
    [property: JsonPropertyName("idempotency_key")] string? IdempotencyKey = null);

public sealed record CancelPaymentRequest(
    [property: JsonPropertyName("intent_id")] Guid IntentId);

public sealed record Fz152ConsentRequest(
    [property: JsonPropertyName("granted")] bool Granted);

public sealed record DlpPreviewRequest(
    [property: JsonPropertyName("text")] string Text);
