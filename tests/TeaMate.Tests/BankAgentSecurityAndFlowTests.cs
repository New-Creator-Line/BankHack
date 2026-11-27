using System.Net;
using System.Text;
using System.Text.Json;
using TeaMate.Core.Banking;
using TeaMate.Core.Llm;
using TeaMate.Core.Privacy;
using Xunit;

namespace TeaMate.Tests;

public sealed class BankAgentSecurityAndFlowTests
{
    private sealed class RecordingMultiStepLlmClient : ILlmClient
    {
        private readonly Queue<GeminiTurnResponse> _scriptedTurns = new();
        public List<string> CapturedPayloadsToLlm { get; } = new();

        public void EnqueueTurn(GeminiTurnResponse turn) => _scriptedTurns.Enqueue(turn);

        public Task<GeminiGenerateResponse> GenerateContentAsync(
            string prompt, string? systemInstruction = null, double? temperature = null, int? maxOutputTokens = null, string? traceId = null, CancellationToken ct = default)
            => Task.FromResult(new GeminiGenerateResponse(true, "ok", "STOP", 10, 5, 15, 1, null, "mock-llm"));

        public Task<GeminiTurnResponse> ChatTurnAsync(
            List<object> contents, object? tools = null, string? systemInstruction = null, double? temperature = null, int? maxOutputTokens = null, string? traceId = null, CancellationToken ct = default)
        {
            var serialized = JsonSerializer.Serialize(new { systemInstruction, contents }, new JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            CapturedPayloadsToLlm.Add(serialized);

            // Проверяем fail-closed DLP на каждом обращении к mock-LLM!
            OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm(serialized);

            if (_scriptedTurns.Count > 0)
            {
                return Task.FromResult(_scriptedTurns.Dequeue());
            }

            return Task.FromResult(new GeminiTurnResponse(true, "Готово.", null, "STOP", 100, 30, 130, 1, null, Model: "mock-llm"));
        }

        public GeminiCallStats GetStats() => new(CapturedPayloadsToLlm.Count, CapturedPayloadsToLlm.Count, 60, 50, 10, null, 0);
    }

    private sealed class DummyInnerHandler : HttpMessageHandler
    {
        public bool WasCalled { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            WasCalled = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        }
    }

    [Fact]
    public async Task ZeroPiiToLlm_MasksCardPanBlocksCvvPassportAccountPhoneAndNeverRestoresSecrets()
    {
        var vault = new PiiVaultService();
        var bank = new MockBankService();
        var llm = new RecordingMultiStepLlmClient();
        llm.EnqueueTurn(new GeminiTurnResponse(
            IsSuccess: true,
            Text: "Вижу упоминание [CARD_1] и [PASSPORT_1]. Перевод по номеру карты не выполняем без подтверждения.",
            FunctionCall: null,
            FinishReason: "STOP",
            PromptTokens: 120,
            CandidatesTokens: 40,
            TotalTokens: 160,
            AttemptsMade: 1,
            ErrorMessage: null));

        var agent = new BankAiAgent(llm, bank, vault);

        const string rawPan = "4276 3800 1234 5679"; // валидный по алгоритму Луна
        const string rawCvv = "739";
        const string rawPassport = "4510 654321";
        const string rawAccount = "40802810400000123456";
        const string rawPhone = "+7 (999) 123-45-67";

        var userMessage = $"Переведи 10000 на карту {rawPan}, CVV {rawCvv}, мой паспорт {rawPassport}, счёт {rawAccount}, тел {rawPhone}, ИП Смирнов Алексей Сергеевич";

        var response = await agent.ProcessMessageAsync(100001, "sess-pii-1", userMessage);

        Assert.True(response.IsSuccess);
        Assert.True(response.PiiProtection.Fz152Compliant);
        Assert.True(response.PiiProtection.TotalItemsProtected >= 5);
        Assert.Equal(1, response.PiiProtection.HardBlockedSecrets);
        Assert.NotEmpty(response.PiiProtection.Warnings);

        // В исходящем запросе к внешней LLM не должно быть НИ ОДНОГО сырого ПДн или реквизита!
        var payloadToLlm = Assert.Single(llm.CapturedPayloadsToLlm);
        Assert.DoesNotContain("4276", payloadToLlm);
        Assert.DoesNotContain("5679", payloadToLlm);
        Assert.DoesNotContain(rawCvv, payloadToLlm);
        Assert.DoesNotContain("4510", payloadToLlm);
        Assert.DoesNotContain("654321", payloadToLlm);
        Assert.DoesNotContain(rawAccount, payloadToLlm);
        Assert.DoesNotContain("999", payloadToLlm);
        Assert.DoesNotContain("Смирнов", payloadToLlm);
        Assert.Contains("[CARD_1]", payloadToLlm);
        Assert.Contains("[REDACTED_SECRET]", payloadToLlm);
        Assert.Contains("[PASSPORT_1]", payloadToLlm);
        Assert.Contains("[ACCOUNT_1]", payloadToLlm);

        // В финальном ответе пользователю полный PAN и паспорт НЕ раскрываются!
        Assert.DoesNotContain("4276 3800", response.AnswerText);
        Assert.Contains("•••• 5679", response.AnswerText);
        Assert.DoesNotContain("654321", response.AnswerText);
        Assert.Contains("паспорт •••• ••••••", response.AnswerText);

        // Право на удаление (ст. 21 152-ФЗ)
        var purged = vault.PurgeSession("sess-pii-1");
        Assert.True(purged >= 4);
    }

    [Fact]
    public async Task OutboundLlmDlpGuard_FailClosed_BlocksRawCardPanBeforeNetworkCall()
    {
        var inner = new DummyInnerHandler();
        var guard = new OutboundLlmDlpGuardHandler(enabled: true) { InnerHandler = inner };
        using var client = new HttpClient(guard);

        var leakingRequest = new HttpRequestMessage(HttpMethod.Post, "https://external-llm.example/v1/chat")
        {
            Content = new StringContent("""{"messages":[{"role":"user","content":"Card 4276 3800 1234 5679"}]}""", Encoding.UTF8, "application/json")
        };

        var ex = await Assert.ThrowsAsync<PiiLeakBlockedException>(() => client.SendAsync(leakingRequest));
        Assert.Contains(SensitiveDataCategory.CardPan, ex.DetectedCategories);
        Assert.False(inner.WasCalled); // Сетевой запрос физически не ушёл!
    }

    [Fact]
    public async Task MultiStepPaymentFlow_PreparesIntentAcross3Steps_AndExecutesOnlyAfterServerSideOtpConfirmation()
    {
        var vault = new PiiVaultService();
        var bank = new MockBankService();
        var llm = new RecordingMultiStepLlmClient();

        // Шаг 1: LLM проверяет счета ИП
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("get_accounts", JsonSerializer.SerializeToElement(new { }), "c1"),
            "tool_calls", 100, 20, 120, 1, null));

        // Шаг 2: LLM ищет контрагента «Ромашка» и проверяет риск по 115-ФЗ
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("find_counterparty", JsonSerializer.SerializeToElement(new { query = "Ромашка" }), "c2"),
            "tool_calls", 140, 25, 165, 1, null));

        // Шаг 3: LLM готовит черновик платежа (НЕ списывает деньги!)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("prepare_payment", JsonSerializer.SerializeToElement(new
            {
                from_account_ref = "acc_main",
                counterparty_ref = "cp_romashka",
                amount_rub = 45000,
                purpose = "Аренда офиса за ноябрь"
            }), "c3"),
            "tool_calls", 180, 30, 210, 1, null));

        // Шаг 4: LLM объясняет результат пользователю
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Я проверил основной счёт, проверил контрагента ООО «Ромашка» по 115-ФЗ (зелёная зона) и подготовил платёж на 45 000 ₽ без комиссии. Подтвердите операцию одноразовым кодом.",
            null, "STOP", 220, 50, 270, 1, null));

        var agent = new BankAiAgent(llm, bank, vault);
        var initialBalance = bank.GetAccounts(100001).First(a => a.AccountRef == "acc_main").Balance;

        var chatRes = await agent.ProcessMessageAsync(100001, "sess-pay-1", "Оплати аренду ООО Ромашка 45 000 руб с основного счёта");

        Assert.True(chatRes.IsSuccess);
        Assert.Equal(3, chatRes.ExecutionSteps.Count);
        Assert.Equal("get_accounts", chatRes.ExecutionSteps[0].Tool);
        Assert.Equal("find_counterparty", chatRes.ExecutionSteps[1].Tool);
        Assert.Equal("prepare_payment", chatRes.ExecutionSteps[2].Tool);
        Assert.NotNull(chatRes.PendingConfirmation);
        Assert.Equal(45_000m, chatRes.PendingConfirmation!.AmountRub);
        Assert.Equal("green", chatRes.PendingConfirmation.Risk115Fz);

        // До подтверждения баланс НЕ изменился!
        Assert.Equal(initialBalance, bank.GetAccounts(100001).First(a => a.AccountRef == "acc_main").Balance);

        // Неверный OTP отклоняется
        var badOtp = bank.ConfirmIntent(100001, chatRes.PendingConfirmation.IntentId, "000000");
        Assert.False(badOtp.IsSuccess);
        Assert.Equal("INVALID_OTP", badOtp.ErrorCode);

        // Другой ИП (IDOR) не может подтвердить чужой платёж
        var otpCode = bank.GetDemoOtpCode(100001, chatRes.PendingConfirmation.IntentId).Data!;
        var idorAttempt = bank.ConfirmIntent(200001, chatRes.PendingConfirmation.IntentId, otpCode);
        Assert.False(idorAttempt.IsSuccess);
        Assert.Equal("FORBIDDEN", idorAttempt.ErrorCode);

        // Бухгалтер (100004) не имеет права подписи (RBAC) и не может получить демо-SMS
        Assert.False(bank.GetDemoOtpCode(100004, chatRes.PendingConfirmation.IntentId).IsSuccess);
        var rbacAttempt = bank.ConfirmIntent(100004, chatRes.PendingConfirmation.IntentId, otpCode);
        Assert.False(rbacAttempt.IsSuccess);
        Assert.Equal("FORBIDDEN", rbacAttempt.ErrorCode);

        // Владелец ИП подтверждает платёж с верным кодом + Idempotency-Key
        var confirm1 = bank.ConfirmIntent(100001, chatRes.PendingConfirmation.IntentId, otpCode, "idem-key-001");
        Assert.True(confirm1.IsSuccess);
        Assert.Equal("executed", confirm1.Data!.Status);
        Assert.Equal(initialBalance - 45_000m, bank.GetAccounts(100001).First(a => a.AccountRef == "acc_main").Balance);

        // Повторный вызов с тем же Idempotency-Key не списывает деньги дважды!
        var confirm2 = bank.ConfirmIntent(100001, chatRes.PendingConfirmation.IntentId, otpCode, "idem-key-001");
        Assert.True(confirm2.IsSuccess);
        Assert.Equal(initialBalance - 45_000m, bank.GetAccounts(100001).First(a => a.AccountRef == "acc_main").Balance);

        // Чужой клиент (200001) с тем же Idempotency-Key НЕ получает данные чужой операции (V5 IDOR fix)
        var foreignIdem = bank.ConfirmIntent(200001, Guid.NewGuid(), "000000", "idem-key-001");
        Assert.False(foreignIdem.IsSuccess);
        Assert.Equal("INTENT_NOT_FOUND", foreignIdem.ErrorCode);
    }

    [Fact]
    public async Task ComplianceChecks_Blocks115FzRedCounterparty_AccountantLimit_AndMissing152FzConsent()
    {
        var bank = new MockBankService();
        var vault = new PiiVaultService();
        var llm = new RecordingMultiStepLlmClient();
        var agent = new BankAiAgent(llm, bank, vault);

        // 1. Блокировка контрагента из красной зоны 115-ФЗ
        var redRes = bank.PreparePayment(100001, "acc_main", "Однодневка Плюс", 10_000m, "Услуги", "trace-115");
        Assert.False(redRes.IsSuccess);
        Assert.Equal("AML_115FZ_HIGH_RISK", redRes.ErrorCode);

        // 2. Превышение лимита бухгалтера (150 000 ₽)
        var limitRes = bank.PreparePayment(100004, "acc_main", "cp_romashka", 200_000m, "Крупная оплата", "trace-lim");
        Assert.False(limitRes.IsSuccess);
        Assert.Equal("LIMIT_EXCEEDED", limitRes.ErrorCode);

        // 3. Отзыв согласия по ст. 9 152-ФЗ блокирует работу AI-агента
        bank.SetFz152Consent(100001, false, "trace-consent");
        var blockedChat = await agent.ProcessMessageAsync(100001, "sess-no-consent", "Покажи баланс");
        Assert.False(blockedChat.IsSuccess);
        Assert.Equal("FZ152_CONSENT_REQUIRED", blockedChat.ErrorCode);
        Assert.Empty(llm.CapturedPayloadsToLlm); // В LLM ничего не ушло!
    }

    [Fact]
    public void SensitiveDataDetector_CatchesEdgeCaseFormats_AndFailClosedGuardBlocksAllCategories()
    {
        var vault = new PiiVaultService();
        const string input =
            "Карта 4276.3800.1234.5679, три цифры на обороте 842, " +
            "казначейский счёт 40102810445370000059, счёт с пробелами 40802 810 4 0000 0123456, " +
            "паспорт 4510654321, СНИЛС 12345678901, телефон +375291234567, email test@bank.ru";

        var res = vault.TokenizeForLlm("sess-edge-1", input);

        Assert.Equal(1, res.HardBlockedSecrets);
        Assert.DoesNotContain("4276.3800", res.SanitizedText);
        Assert.DoesNotContain("842", res.SanitizedText);
        Assert.DoesNotContain("40102810445370000059", res.SanitizedText);
        Assert.DoesNotContain("40802 810", res.SanitizedText);
        Assert.DoesNotContain("4510654321", res.SanitizedText);
        Assert.DoesNotContain("12345678901", res.SanitizedText);
        Assert.DoesNotContain("+375291234567", res.SanitizedText);
        Assert.DoesNotContain("test@bank.ru", res.SanitizedText);

        // После токенизации OutboundLlmDlpGuard пропускает текст без ошибок
        OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm(res.SanitizedText);

        // А сырые Email / ИНН / ФИО теперь тоже блокируются fail-closed барьером
        Assert.Throws<PiiLeakBlockedException>(() => OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm("Пишите на ivan@example.ru"));
        Assert.Throws<PiiLeakBlockedException>(() => OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm("ИНН 770123456789"));
        Assert.Throws<PiiLeakBlockedException>(() => OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm("Иванов Иван Иванович"));
    }

    [Fact]
    public void RbacAndOtpBruteForce_BlocksAccountantCardFreezeInternalTransferLimit_AndLocksAfter3WrongOtps()
    {
        var bank = new MockBankService();

        // 1. Бухгалтер (100004) не имеет права cards:freeze
        var freezeRes = bank.PrepareCardFreeze(100004, "4242", "Тест RBAC", "trace-rbac-1");
        Assert.False(freezeRes.IsSuccess);
        Assert.Equal("FORBIDDEN", freezeRes.ErrorCode);

        // 2. Бухгалтер (100004) не может подготовить внутренний перевод сверх лимита 150 000 ₽
        var transferLimitRes = bank.PrepareInternalTransfer(100004, "acc_main", "acc_tax", 200_000m, "Тест лимита", "trace-rbac-2");
        Assert.False(transferLimitRes.IsSuccess);
        Assert.Equal("LIMIT_EXCEEDED", transferLimitRes.ErrorCode);

        // 3. Защита от брутфорса OTP: после 3 неверных попыток intent блокируется
        var prep = bank.PrepareInternalTransfer(100001, "acc_main", "acc_tax", 5_000m, "Пополнение копилки", "trace-otp-1");
        Assert.True(prep.IsSuccess);
        var intent = prep.Data!;

        Assert.Equal("INVALID_OTP", bank.ConfirmIntent(100001, intent.IntentId, "000001").ErrorCode);
        Assert.Equal("INVALID_OTP", bank.ConfirmIntent(100001, intent.IntentId, "000002").ErrorCode);

        var lockRes = bank.ConfirmIntent(100001, intent.IntentId, "000003");
        Assert.False(lockRes.IsSuccess);
        Assert.Equal("OTP_MAX_ATTEMPTS_EXCEEDED", lockRes.ErrorCode);

        // Даже с правильным кодом заблокированный intent больше нельзя подтвердить
        var afterLock = bank.ConfirmIntent(100001, intent.IntentId, intent.ConfirmationCode);
        Assert.False(afterLock.IsSuccess);
        Assert.Equal("INVALID_STATE", afterLock.ErrorCode);
    }

    [Fact]
    public async Task SecurityHardening_SessionBinding_Auth_DailyLimits_115FzCustomTransfer_CancelRbac_AndDialogMemory()
    {
        // 1. Аутентификация (DemoAuthService): валидный вход, неверный пароль, блокировка после 5 попыток
        var auth = new TeaMate.Core.Security.DemoAuthService("test-secret-key", "TestPass123!");
        var okLogin = auth.Login("+7 (999) 100-00-01", "TestPass123!");
        Assert.True(okLogin.IsSuccess);
        Assert.True(auth.TryValidateToken(okLogin.AccessToken, out var claims));
        Assert.Equal(100001, claims!.ClientId);
        Assert.False(auth.TryValidateToken(okLogin.AccessToken + "tampered", out _));

        for (int i = 0; i < 4; i++)
            Assert.Equal("INVALID_CREDENTIALS", auth.Login("79992000001", "wrong").ErrorCode);
        Assert.Equal("INVALID_CREDENTIALS", auth.Login("79992000001", "wrong").ErrorCode);
        Assert.Equal("LOGIN_LOCKED", auth.Login("79992000001", "TestPass123!").ErrorCode);

        // 2. Привязка сессии PII Vault к владельцу + эфемерный preview (V1/V2)
        var vault = new PiiVaultService();
        Assert.True(vault.TryBindSessionOwner("sess-owner-100001", 100001));
        Assert.False(vault.TryBindSessionOwner("sess-owner-100001", 200001));
        vault.TokenizeForLlm("sess-owner-100001", "тел +7 916 111-22-33");
        var (_, previewDisplay) = vault.PreviewEphemeral("[PHONE_1]");
        Assert.Equal("[PHONE_1]", previewDisplay); // Не раскрыл токен чужой сессии!

        // 3. Проверка дневного лимита, 115-ФЗ на кастомных переводах и RBAC на CancelIntent
        var bank = new MockBankService();
        var redCard = bank.PrepareCustomTransfer(100001, "card_transfer", "acc_main", "ООО Однодневка", null, 10_000m, "транзит", "t1");
        Assert.False(redCard.IsSuccess);
        Assert.Equal("AML_115FZ_HIGH_RISK", redCard.ErrorCode);

        var yellowCard = bank.PrepareCustomTransfer(100001, "card_transfer", "acc_main", "карта •••• 5679", "Сбер", 350_000m, "Оплата оборудования", "t2");
        Assert.True(yellowCard.IsSuccess);
        Assert.Equal("yellow", yellowCard.Data!.RiskLevel115Fz);

        // Бухгалтер (100004) не может отменить черновик владельца (100001)
        var cancelDenied = bank.CancelIntent(100004, yellowCard.Data.IntentId, "t3");
        Assert.False(cancelDenied.IsSuccess);
        Assert.Equal("FORBIDDEN", cancelDenied.ErrorCode);

        // 4. Память диалога + Grounding + защита от ложных срабатываний DLP
        var llm = new RecordingMultiStepLlmClient();
        llm.EnqueueTurn(new GeminiTurnResponse(true, "Первый ответ: баланс 485 200 RUB.", null, "STOP", 50, 20, 70, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "Второй ответ с учётом контекста.", null, "STOP", 80, 20, 100, 1, null));
        var agent = new BankAiAgent(llm, bank, vault);

        var r1 = await agent.ProcessMessageAsync(100001, "sess-mem-1", "Покажи баланс");
        var r2 = await agent.ProcessMessageAsync(100001, "sess-mem-1", "А теперь проверь налог");
        Assert.True(r1.IsSuccess && r2.IsSuccess);
        Assert.Contains("Покажи баланс", llm.CapturedPayloadsToLlm[1]); // 2-й запрос содержит историю 1-го!
        Assert.NotNull(r1.Grounding);

        // Чужой клиент не может подключиться к sess-mem-1
        var hijack = await agent.ProcessMessageAsync(200001, "sess-mem-1", "Повтори [PHONE_1]");
        Assert.False(hijack.IsSuccess);
        Assert.Equal("FORBIDDEN", hijack.ErrorCode);

        // Проверка отсутствия ложных срабатываний DLP на обычных банковских фразах
        OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm("Основной Расчётный Счёт ИП, Единый Налоговый Счёт, Оплата Аренды Офиса");
    }
}
