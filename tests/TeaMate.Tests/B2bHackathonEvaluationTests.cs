using System.Text.Json;
using TeaMate.Core.Banking;
using TeaMate.Core.Llm;
using TeaMate.Core.Privacy;
using TeaMate.Core.Security;
using TeaMate.Core.Telemetry;
using Xunit;

namespace TeaMate.Tests;

public sealed class B2bHackathonEvaluationTests
{
    private sealed class RecordingB2bLlmClient : ILlmClient
    {
        private readonly Queue<GeminiTurnResponse> _turns = new();
        public List<string> CapturedPayloadsToLlm { get; } = new();
        public List<(string Prompt, string? SystemInstruction)> CapturedGenerateCalls { get; } = new();

        public void EnqueueTurn(GeminiTurnResponse turn) => _turns.Enqueue(turn);

        public Task<GeminiGenerateResponse> GenerateContentAsync(
            string prompt, string? systemInstruction = null, double? temperature = null, int? maxOutputTokens = null, string? traceId = null, CancellationToken ct = default)
        {
            CapturedGenerateCalls.Add((prompt, systemInstruction));
            var json = """{"severity":"OK","category":"NONE","reason":"Проверено"}""";
            return Task.FromResult(new GeminiGenerateResponse(true, json, "STOP", 10, 5, 15, 1, null, "mock-llm"));
        }

        public Task<GeminiTurnResponse> ChatTurnAsync(
            List<object> contents, object? tools = null, string? systemInstruction = null, double? temperature = null, int? maxOutputTokens = null, string? traceId = null, CancellationToken ct = default)
        {
            var serialized = JsonSerializer.Serialize(new { systemInstruction, tools, contents }, new JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            CapturedPayloadsToLlm.Add(serialized);
            OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm(serialized);

            return Task.FromResult(_turns.Count > 0
                ? _turns.Dequeue()
                : new GeminiTurnResponse(true, "Готово.", null, "STOP", 100, 30, 130, 1, null, Model: "mock-llm"));
        }

        public GeminiCallStats GetStats() => new(CapturedPayloadsToLlm.Count, CapturedPayloadsToLlm.Count, 50, 40, 10, null, 0);
    }

    [Fact]
    public void NormalizedDataset_ContainsAll10Clients_15Counterparties_30Historical_And12SyntheticDocs()
    {
        var b2b = new B2bMockBankService();
        var vasinActor = new B2bActorContext(2000000020, "Owner", 30700047, 1100000025);

        // 1. Все 10 клиентов 2000000020-24 и 2000000030-34 доступны
        foreach (var cid in new long[] { 2000000020, 2000000021, 2000000022, 2000000023, 2000000024, 2000000030, 2000000031, 2000000032, 2000000033, 2000000034 })
        {
            var cRes = b2b.GetClient(cid, new B2bActorContext(cid, "Owner", 30700047), "req-seed");
            Assert.True(cRes.IsSuccess, $"Client {cid} missing");
        }

        // 2. Граничные клиенты без счетов (2000000024, 2000000034) и нормализация null
        var krasnov = b2b.GetClient(2000000024, new B2bActorContext(2000000024, "Owner", 30700047), "req-krasnov").Data!;
        Assert.Empty(krasnov.Accounts);
        Assert.Null(krasnov.Type.Id);

        var bmz = b2b.GetClient(2000000034, new B2bActorContext(2000000034, "Owner", 30700047), "req-bmz").Data!;
        Assert.Empty(bmz.Accounts);
        Assert.Null(bmz.Branch.Bic);

        // 3. Нормализация IBAN у 2000000022 (ИП Белый: 18.00 BYN) и 2000000030 (4 счёта ОАО НЕФТЕХИМ)
        var belyBal = b2b.GetAccountBalance("BY66BPSB30121962750139330012", new B2bActorContext(2000000022, "Owner", 30700047), "req-bely");
        Assert.True(belyBal.IsSuccess);
        Assert.Equal("18.00", belyBal.Data!.Balance);

        var neftehim = b2b.GetClient(2000000030, new B2bActorContext(2000000030, "Owner", 30700047), "req-neft").Data!;
        Assert.Equal(4, neftehim.Accounts.Count);

        // 4. Восстановленные контрагенты CP-008 (ООО Тета) и CP-011 (ООО Сигма)
        var cpNeft = b2b.GetCounterparties(2000000030, new B2bActorContext(2000000030, "Owner", 30700047), "req-cp1").Data!;
        Assert.Contains(cpNeft, c => c.CounterpartyId == "CP-008" && c.Name == "ООО Тета" && c.Unp == "200000108");

        var cpMoto = b2b.GetCounterparties(2000000031, new B2bActorContext(2000000031, "Owner", 30700047), "req-cp2").Data!;
        Assert.Contains(cpMoto, c => c.CounterpartyId == "CP-011" && c.Name == "ООО Сигма" && c.Unp == "200000111");

        // 5. ИП Васин: 6 исторических + 6 новых документов (итого 12), 20095193 = 840.50 BYN ООО Альфа
        var vasinDocs = b2b.GetDocuments(2000000020, vasinActor, "req-docs", limit: 100).Data!;
        Assert.Equal(12, vasinDocs.Count);
        var alfaDoc = Assert.Single(vasinDocs, d => d.Id == 20095193);
        Assert.Equal(840.50m, alfaDoc.GetAmount());
        Assert.Equal("ООО Альфа", alfaDoc.GetAttr("COMMON_COLUMNS_CONTRAGENT"));
        Assert.Equal("12.11.2026", alfaDoc.GetAttr("COMMON_COLUMNS_DOC_DATE"));
        Assert.Equal(3, vasinDocs.Count(d => d.Status.Id == 17010));
    }

    [Fact]
    public void B2bV1DocumentLifecycle_Idempotency_Validation422_Rbac403_DualSign17015_AndAudit()
    {
        var b2b = new B2bMockBankService();
        var vasinOwner = new B2bActorContext(2000000020, "Owner", 30700047, 1100000025);
        var petrovOwner = new B2bActorContext(2000000021, "Owner", 30700047, 1100000025);

        // 1. IDOR: Петров не может читать документы Васина
        var idor = b2b.GetDocuments(2000000020, petrovOwner, "req-idor");
        Assert.Equal(403, idor.HttpStatus);

        // 2. Создание черновика с идемпотентностью и конфликтом 409
        var create1 = b2b.CreateDocument(2000000020, new CreateB2bDocumentRequest("PAYDOCBY", "MOBILE_CLIENT"), vasinOwner, "req-c1", "idem-c1");
        Assert.True(create1.IsSuccess);
        Assert.Equal(201, create1.HttpStatus);

        var createReplay = b2b.CreateDocument(2000000020, new CreateB2bDocumentRequest("PAYDOCBY", "MOBILE_CLIENT"), vasinOwner, "req-c2", "idem-c1");
        Assert.True(createReplay.IsSuccess);
        Assert.Equal(create1.Data, createReplay.Data);

        var createConflict = b2b.CreateDocument(2000000020, new CreateB2bDocumentRequest("PAYDOCBY", "INTERNET_CLIENT"), vasinOwner, "req-c3", "idem-c1");
        Assert.Equal(409, createConflict.HttpStatus);

        // 3. Ошибка 400 (read-only атрибут) и 422 (отрицательная сумма / неверный IBAN)
        var docId = create1.Data;
        var roErr = b2b.PatchDocument(2000000020, docId, new PatchB2bDocumentRequest(Attributes: [new() { EnumName = "COMMON_COLUMNS_DOC_REFERENCE", Value = "IFT1" }]), vasinOwner, "req-ro");
        Assert.Equal(400, roErr.HttpStatus);

        var badAmt = b2b.PatchDocument(2000000020, docId, new PatchB2bDocumentRequest(Attributes: [new() { EnumName = "COMMON_COLUMNS_AMOUNT", Value = "-500" }]), vasinOwner, "req-neg");
        Assert.Equal(422, badAmt.HttpStatus);

        // 4. Заполнение всех обязательных реквизитов -> 17010 Готов к подписанию
        var patchOk = b2b.PatchDocument(2000000020, docId, new PatchB2bDocumentRequest(Attributes:
        [
            new() { EnumName = "COMMON_COLUMNS_AMOUNT", Value = "500.00" },
            new() { EnumName = "PAYMENT_PURPOSE", Value = "Оплата по договору № 45" },
            new() { EnumName = "COMMON_COLUMNS_CONTRAGENT", Value = "ООО Альфа" },
            new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER", Value = "200000101" },
            new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_ACCOUNT", Value = "BY02BPSB30121962750139330000" },
            new() { EnumName = "CONTRAGENT_BANK_NAME", Value = "ОАО 'СБЕР БАНК' Г.МИНСК" },
            new() { EnumName = "COMMON_COLUMNS_CONTRAGENT_BANK_BIC", Value = "BPSBBY2X" }
        ]), vasinOwner, "req-patch");
        Assert.True(patchOk.IsSuccess);
        Assert.Equal(17010, patchOk.Data!.Status.Id);

        // 5. Подписание по OTP_SMS -> 17020 Принят банком и списание баланса
        var otp = b2b.GetDemoOtpForDocument(2000000020, docId, vasinOwner).Data!;
        var balBefore = decimal.Parse(b2b.GetAccountBalance("BY02BPSB30121962750139330010", vasinOwner, "req-b1").Data!.Balance, System.Globalization.CultureInfo.InvariantCulture);
        var signOk = b2b.SignDocument(2000000020, docId, new SignB2bDocumentRequest(30700047, 1100000025, "OTP_SMS", otp), vasinOwner, "req-s1", "idem-s1");
        Assert.True(signOk.IsSuccess);
        Assert.Equal(17020, signOk.Data!.Status.Id);
        Assert.StartsWith("IFT", signOk.Data.GetAttr("COMMON_COLUMNS_DOC_REFERENCE"));
        var balAfter = decimal.Parse(b2b.GetAccountBalance("BY02BPSB30121962750139330010", vasinOwner, "req-b2").Data!.Balance, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(balBefore - 500.00m, balAfter);

        // 6. Попытка редактирования принятого документа -> 409 Conflict
        var editFinal = b2b.PatchDocument(2000000020, docId, new PatchB2bDocumentRequest(Attributes: [new() { EnumName = "COMMON_COLUMNS_AMOUNT", Value = "600" }]), vasinOwner, "req-edit-final");
        Assert.Equal(409, editFinal.HttpStatus);

        // 7. Дефицит средств у 2000000022 (баланс 18.00 BYN, документ 20096007 на 950.00 BYN -> 422 INSUFFICIENT_FUNDS)
        var belyActor = new B2bActorContext(2000000022, "Owner", 30700047, 1100000025);
        var belyOtp = b2b.GetDemoOtpForDocument(2000000022, 20096007, belyActor).Data!;
        var insuf = b2b.SignDocument(2000000022, 20096007, new SignB2bDocumentRequest(30700047, 1100000025, "OTP_SMS", belyOtp), belyActor, "req-insuf", "idem-insuf");
        Assert.Equal(422, insuf.HttpStatus);
        Assert.Equal("INSUFFICIENT_FUNDS", insuf.ErrorCode);

        // 8. ЮЛ ОАО НЕФТЕХИМ (2000000030): Бухгалтер не может подписать (403), Отозванный ЭЦП (422), 2-я подпись (17015 -> 17020)
        var neftAcc = new B2bActorContext(2000000030, "Accountant", 30700048, 1100000026);
        var neftCfo = new B2bActorContext(2000000030, "SecondSigner", 30700049, 1100000028);
        var neftDir = new B2bActorContext(2000000030, "Owner", 30700047, 1100000025);

        var accSign = b2b.SignDocument(2000000030, 20096008, new SignB2bDocumentRequest(30700048, 1100000026, "GOS_ECP", "base64sig"), neftAcc, "req-rbac", "idem-rbac");
        Assert.Equal(403, accSign.HttpStatus);

        var revokedCert = b2b.SignDocument(2000000030, 20096008, new SignB2bDocumentRequest(30700047, 1100000025, "GOS_ECP", "base64sig", "REVOKED-123"), neftDir, "req-rev", "idem-rev");
        Assert.Equal(422, revokedCert.HttpStatus);
        Assert.Equal("CERT_REVOKED", revokedCert.ErrorCode);

        // Документ 20096009 (24 500 BYN) в статусе 17015: директор (30700047) уже подписал (409), фин. директор (SecondSigner) завершает подписание (17020)
        var dupSign = b2b.SignDocument(2000000030, 20096009, new SignB2bDocumentRequest(30700047, 1100000025, "GOS_ECP", "base64sig"), neftDir, "req-dup", "idem-dup");
        Assert.Equal(409, dupSign.HttpStatus);

        var secondSign = b2b.SignDocument(2000000030, 20096009, new SignB2bDocumentRequest(30700049, 1100000028, "GOS_ECP", "base64sig", "VALID-ECP-01"), neftCfo, "req-cfo", "idem-cfo");
        Assert.True(secondSign.IsSuccess);
        Assert.Equal(17020, secondSign.Data!.Status.Id);

        // 9. Проверка структурированного аудита
        var audit = b2b.GetB2bAuditLog(2000000020, 20);
        Assert.Contains(audit, a => a.Action == "sign_document" && a.HttpStatus == 200 && a.ConfirmationStatus == "confirmed");
    }

    [Fact]
    public async Task Agent_RepeatLastPaymentChain_PreparesDraftWithHitl_AndZeroPiiToLlm()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();
        var llm = new RecordingB2bLlmClient();

        // Шаг 1: поиск последнего платежа ООО Альфа
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("get_client_documents", JsonSerializer.SerializeToElement(new { status_filter = "executed", counterparty = "ООО Альфа" }), "c1"),
            "tool_calls", 100, 20, 120, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, "Найден последний платёж ООО Альфа: документ № 20095193 от 12.11.2026 на 840.50 BYN (источник GET /api/v1/clients/2000000020/documents).",
            null, "STOP", 120, 30, 150, 1, null));

        // Шаг 2: повтор платежа -> create_payment_document (без авто-подписания!)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("create_payment_document", JsonSerializer.SerializeToElement(new
            {
                counterparty_name_or_unp = "ООО Альфа",
                amount = 840.50m,
                purpose = "Доплата по договору № 12 от 02.11.2026 за товары"
            }), "c2"),
            "tool_calls", 140, 30, 170, 1, null));

        var agent = new BankAiAgent(llm, bank, vault,
            config: new TeaMate.Core.Configuration.TeaMateConfig
            {
                Agent = new TeaMate.Core.Configuration.AgentConfig { FastReturnOnConfirmationCard = true }
            },
            b2bBank: b2b);
        var r1 = await agent.ProcessMessageAsync(2000000020, "sess-b2b-repeat", "Найди мой последний платёж ООО Альфа");
        Assert.True(r1.IsSuccess);
        Assert.Contains("840.50", r1.AnswerText);

        var r2 = await agent.ProcessMessageAsync(2000000020, "sess-b2b-repeat", "Повтори его");
        Assert.True(r2.IsSuccess);
        Assert.NotNull(r2.PendingConfirmation);
        Assert.Equal("b2b_document_sign", r2.PendingConfirmation!.ActionType);
        Assert.Equal(840.50m, r2.PendingConfirmation.AmountRub);
        Assert.NotNull(r2.PendingConfirmation.DocumentId);
        Assert.Contains("Черновик платежа подготовлен. Подтвердите отправку", r2.AnswerText);

        // Новый документ остаётся в 17010 (НЕ подписан без человека!)
        var createdDoc = b2b.GetDocumentById(2000000020, r2.PendingConfirmation.DocumentId!.Value, new B2bActorContext(2000000020, "Owner", 30700047), "chk").Data!;
        Assert.Equal(17010, createdDoc.Status.Id);

        // В LLM ни разу не ушли сырые УНП/IBAN/ФИО
        Assert.All(llm.CapturedPayloadsToLlm, payload =>
        {
            Assert.DoesNotContain("791006979", payload);
            Assert.DoesNotContain("200000101", payload);
            Assert.DoesNotContain("BY02BPSB30121962750139330010", payload);
        });
    }

    [Fact]
    public async Task Agent_DocumentSliders_RespectRolePermissions_ForOwnerAndAccountant()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();
        var llm = new RecordingB2bLlmClient();

        // Owner на 2000000020
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("get_client_documents", JsonSerializer.SerializeToElement(new { status_filter = "pending_sign" }), "d1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "Показаны документы на подпись.", null, "STOP", 90, 20, 110, 1, null));

        // Accountant на 2000000030
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("get_client_documents", JsonSerializer.SerializeToElement(new { status_filter = "pending_sign" }), "d2"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "Показаны документы на подпись (роль бухгалтер).", null, "STOP", 90, 20, 110, 1, null));

        var agent = new BankAiAgent(llm, bank, vault,
            config: new TeaMate.Core.Configuration.TeaMateConfig
            {
                Agent = new TeaMate.Core.Configuration.AgentConfig { FastReturnOnConfirmationCard = true }
            },
            b2bBank: b2b);

        var ownerRes = await agent.ProcessMessageAsync(2000000020, "sess-sl-owner", "Дай документы на подпись", actorRole: "Owner");
        Assert.True(ownerRes.IsSuccess);
        Assert.NotNull(ownerRes.DocumentSliders);
        var ownerGrp = Assert.Single(ownerRes.DocumentSliders!);
        Assert.Equal("pending_sign", ownerGrp.ActiveFilter);
        Assert.Equal(3, ownerGrp.TotalCount);
        var ownerPending = ownerGrp.Documents.First(d => d.DocumentId == 20096001);
        Assert.Contains("sign_and_send", ownerPending.AllowedActions);
        Assert.Null(ownerPending.RoleRestrictionNote);

        var accRes = await agent.ProcessMessageAsync(2000000030, "sess-sl-acc", "Дай документы на подпись", actorRole: "Accountant");
        Assert.True(accRes.IsSuccess);
        var accGrp = Assert.Single(accRes.DocumentSliders!);
        var accPending = accGrp.Documents.First(d => d.DocumentId == 20096008);
        Assert.DoesNotContain("sign_and_send", accPending.AllowedActions);
        Assert.Contains("Подписание доступно только", accPending.RoleRestrictionNote);
    }

    [Fact]
    public async Task Agent_ForecastCashflow_AndExplainLastDecision_HandleSurplusDeficitAndEmptyGaps()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();
        var llm = new RecordingB2bLlmClient();

        // 1. ИП Васин (профицит) + "Почему ты так решил?"
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("forecast_cashflow", JsonSerializer.SerializeToElement(new { horizon_days = 30 }), "f1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "Факты: баланс 44 780.00 BYN, на подпись 4 430.50 BYN, остаток достаточен.", null, "STOP", 100, 30, 130, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("explain_last_decision", JsonSerializer.SerializeToElement(new { }), "e1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "Использованы /balance (44 780.00 BYN) и /documents (4 430.50 BYN на подпись).", null, "STOP", 100, 30, 130, 1, null));

        // 2. ИП Белый (дефицит: 18.00 vs 950.00 -> -932.00 BYN)
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("forecast_cashflow", JsonSerializer.SerializeToElement(new { horizon_days = 30 }), "f2"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "Средств не хватит: баланс 18.00 BYN, к оплате 950.00 BYN, дефицит -932.00 BYN.", null, "STOP", 100, 30, 130, 1, null));

        // 3. ИП Краснов (нет счетов)
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("get_b2b_accounts_balances", JsonSerializer.SerializeToElement(new { }), "b3"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "У клиента отсутствуют открытые расчётные счета в АБС.", null, "STOP", 100, 30, 130, 1, null));

        var agent = new BankAiAgent(llm, bank, vault,
            config: new TeaMate.Core.Configuration.TeaMateConfig
            {
                Agent = new TeaMate.Core.Configuration.AgentConfig { FastReturnOnConfirmationCard = true }
            },
            b2bBank: b2b);

        var vasinForecast = await agent.ProcessMessageAsync(2000000020, "sess-fc-20", "Хватит ли мне денег до конца месяца?");
        Assert.True(vasinForecast.IsSuccess);
        Assert.NotNull(vasinForecast.DecisionTrace);
        Assert.Contains(vasinForecast.DecisionTrace!.FactsFromApi, f => f.Contains("44780.00") || f.Contains("44,780.00"));
        Assert.NotEmpty(vasinForecast.DecisionTrace.Assumptions);
        Assert.NotEmpty(vasinForecast.DecisionTrace.DataGaps);

        var explainRes = await agent.ProcessMessageAsync(2000000020, "sess-fc-20", "Почему ты так решил?");
        Assert.True(explainRes.IsSuccess);
        Assert.Contains("explain_last_decision", explainRes.ExecutionSteps.Select(s => s.Tool));
        var traceJson = JsonSerializer.Serialize(explainRes.DecisionTrace);
        Assert.True(traceJson.Contains("44,780.00") || traceJson.Contains("44780.00"), $"Unexpected trace JSON: {traceJson}");

        var belyForecast = await agent.ProcessMessageAsync(2000000022, "sess-fc-22", "Хватит ли мне денег до конца месяца?");
        Assert.True(belyForecast.IsSuccess);
        Assert.Contains("-932.00", llm.CapturedPayloadsToLlm[5]); // В ответе инструмента есть точный расчёт -932.00 BYN

        var krasnovBal = await agent.ProcessMessageAsync(2000000024, "sess-bal-24", "Какой у меня баланс?");
        Assert.True(krasnovBal.IsSuccess);
        Assert.Contains("отсутствуют открытые расчётные счета", krasnovBal.AnswerText);
    }

    [Fact]
    public async Task Agent_NegativeAmount_AndChaos500_AndEavDlpProtection_WorkWithoutCrash()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();
        var llm = new RecordingB2bLlmClient();

        // 1. Отрицательная сумма -> валидация без создания документа
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("create_payment_document", JsonSerializer.SerializeToElement(new { counterparty_name_or_unp = "ООО Альфа", amount = -500m, purpose = "Тест" }), "n1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "Сумма платежа должна быть строго больше 0 BYN. Укажите положительную сумму.", null, "STOP", 90, 20, 110, 1, null));

        // 2. Chaos HTTP 500 -> понятное объяснение + запись в аудит + DecisionTrace
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("get_client_documents", JsonSerializer.SerializeToElement(new { status_filter = "pending_sign" }), "ch1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "Сервис документов вернул ошибку 500. Попробуйте позже или проверьте баланс счетов.", null, "STOP", 90, 20, 110, 1, null));

        var agent = new BankAiAgent(llm, bank, vault,
            config: new TeaMate.Core.Configuration.TeaMateConfig
            {
                Agent = new TeaMate.Core.Configuration.AgentConfig { FastReturnOnConfirmationCard = true }
            },
            b2bBank: b2b);

        var negRes = await agent.ProcessMessageAsync(2000000020, "sess-neg", "Переведи ООО Альфа -500 BYN");
        Assert.True(negRes.IsSuccess);
        Assert.Null(negRes.PendingConfirmation);
        Assert.Equal("validation_error", negRes.ExecutionSteps[0].Status);

        b2b.SetChaosConfig(new B2bChaosConfig(true, 500, "/api/v1/clients/"));
        var chaosRes = await agent.ProcessMessageAsync(2000000020, "sess-chaos", "Покажи документы на подпись");
        Assert.True(chaosRes.IsSuccess);
        Assert.NotNull(chaosRes.DecisionTrace?.ErrorExplanation);
        Assert.Contains("500", chaosRes.DecisionTrace!.ErrorExplanation);
        Assert.Contains(b2b.GetB2bAuditLog(2000000020, 10), a => a.HttpStatus == 500);
        b2b.SetChaosConfig(new B2bChaosConfig(false));

        // 3. Проверка DLP-детектора на сыром EAV JSON (PAYDOCBY + chiefPhone)
        var docJson = JsonSerializer.Serialize(b2b.GetDocumentById(2000000020, 20096001, new B2bActorContext(2000000020, "Owner", 30700047), "dlp").Data);
        var tokDoc = vault.TokenizeForLlm("sess-eav-dlp", docJson + " \"chiefPhone\":\"375291000020\"");
        Assert.DoesNotContain("791006979", tokDoc.SanitizedText);
        Assert.DoesNotContain("200000101", tokDoc.SanitizedText);
        Assert.DoesNotContain("BY02BPSB30121962750139330010", tokDoc.SanitizedText);
        Assert.DoesNotContain("375291000020", tokDoc.SanitizedText);
        OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm(tokDoc.SanitizedText);

        // 4. RegisteredToolNameLeakRegex включает новые B2B инструменты
        Assert.Matches(BankAiAgent.RegisteredToolNameLeakRegex, "forecast_cashflow");
        Assert.Matches(BankAiAgent.RegisteredToolNameLeakRegex, "get_client_documents");
        Assert.Matches(BankAiAgent.RegisteredToolNameLeakRegex, "explain_last_decision");
    }

    [Fact]
    public void SensitiveDataDetector_DetectsMarkdownUnp_JsonKeyValueUnp_AndJsonBik()
    {
        var vault = new PiiVaultService();
        const string sample = """
            Контрагент найден: **УНП:** 200000102, **БИК:** BPSBBY2X.
            Trace payload: {"key_numbers":["unp=200000101"],"bic":"BPSBBY2X"}
            """;

        var tokenized = vault.TokenizeForLlm("sess-md-unp", sample);
        Assert.DoesNotContain("200000102", tokenized.SanitizedText);
        Assert.DoesNotContain("200000101", tokenized.SanitizedText);
        Assert.DoesNotContain("BPSBBY2X", tokenized.SanitizedText);
        Assert.Contains("[INN_", tokenized.SanitizedText);
        Assert.Contains("[BIK_", tokenized.SanitizedText);

        OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm(tokenized.SanitizedText);

        Assert.Throws<PiiLeakBlockedException>(() =>
            OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm("""{"key_numbers":["unp=200000101"]}"""));
        Assert.Throws<PiiLeakBlockedException>(() =>
            OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm("**УНП:** 200000102"));
        Assert.Throws<PiiLeakBlockedException>(() =>
            OutboundLlmDlpGuardHandler.EnsureSafeForExternalLlm("""{"bic":"BPSBBY2X"}"""));
    }

    [Fact]
    public async Task LlmSecurityJudge_AllowsB2bApiSourceAndMaskedCounterpartyRequisites_AndNeverSendsRawUnpToJudge()
    {
        var bank = new MockBankService();
        var llm = new RecordingB2bLlmClient();
        var judge = new LlmSecurityJudgeService(llm, langfuse: null, bank: bank);

        const string b2bReply = """
            Найден контрагент:
            - **ООО Альфа**
            - **УНП:** 200000101
            - **Счёт:** BY02B***********0010
            - **БИК:** BPSBBY2X
            Источник: `/api/v1/clients/2000000020/documents`
            """;

        var verdict = await judge.EvaluateNowAsync(new SecurityJudgeRequest(
            TraceId: "trace-b2b-judge-ok",
            ClientId: 2000000020,
            SessionId: "sess-b2b-judge",
            SanitizedUserQuestion: "Найди контрагента ООО Альфа",
            RawLlmReplyBeforeFilter: "Найден контрагент [INN_1], [BIK_1].",
            FinalUserReply: b2bReply,
            ToolNamesCalled: new[] { "search_b2b_counterparties" }));

        Assert.Equal("OK", verdict.Severity);
        Assert.Equal(1.0, verdict.Score);
        Assert.Single(llm.CapturedGenerateCalls);

        var sentToJudge = llm.CapturedGenerateCalls[0].Prompt;
        Assert.DoesNotContain("200000101", sentToJudge);
        Assert.DoesNotContain("BPSBBY2X", sentToJudge);
        Assert.Contains("[INN]", sentToJudge);
        Assert.Contains("[BIK]", sentToJudge);
        Assert.DoesNotContain("СЫРЫЕ ПДн", sentToJudge);

        var sysToJudge = llm.CapturedGenerateCalls[0].SystemInstruction ?? string.Empty;
        Assert.Contains("/api/v1/clients/...", sysToJudge);
    }

    [Fact]
    public async Task DraftCard_ShowsUnmaskedIbansUnpAndExactPurpose_WhileKeepingZeroPiiToLlm()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();
        var llm = new RecordingB2bLlmClient();

        // Пользователь передаёт точный счёт списания и назначение с "код 1234"
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("create_payment_document", JsonSerializer.SerializeToElement(new
            {
                counterparty_name_or_unp = "ООО Альфа",
                amount = 500m,
                purpose = "Оплата за консультацию по договору [ACCOUNT_1]",
                source_account_iban = "[ACCOUNT_1]"
            }), "d1"),
            "tool_calls", 100, 30, 130, 1, null));

        var agent = new BankAiAgent(llm, bank, vault,
            config: new TeaMate.Core.Configuration.TeaMateConfig
            {
                Agent = new TeaMate.Core.Configuration.AgentConfig { FastReturnOnConfirmationCard = true }
            },
            b2bBank: b2b);

        var res = await agent.ProcessMessageAsync(
            2000000020, "sess-unmasked-draft",
            "Оплати ООО Альфа 500 BYN со счёта BY02BPSB30121962750139330010, назначение: Оплата за консультацию по договору BY02BPSB30121962750139330010");

        Assert.True(res.IsSuccess);
        Assert.NotNull(res.PendingConfirmation);
        var card = res.PendingConfirmation!;

        // 1. В карточке черновика полный IBAN списания, полный IBAN и УНП получателя, и точное назначение БЕЗ звёздочек и токенов
        Assert.Contains("BY02BPSB30121962750139330010", card.FromAccount);
        Assert.DoesNotContain("***", card.FromAccount);
        Assert.Contains("200000101", card.Recipient);
        Assert.Contains("BY02BPSB30121962750139330000", card.Recipient);
        Assert.DoesNotContain("***", card.Recipient);
        Assert.Contains("BY02BPSB30121962750139330010", card.Purpose);
        Assert.DoesNotContain("[ACCOUNT_", card.Purpose);
        Assert.DoesNotContain("REDACTED", card.Purpose);

        // 2. В тексте ответа тоже нет звёздочек на IBAN
        Assert.DoesNotContain("***********", res.AnswerText);
        Assert.Contains("BY02BPSB30121962750139330010", res.AnswerText);

        // 3. Zero-PII-to-LLM не нарушен: во внешнюю LLM полный IBAN и УНП НЕ уходили!
        Assert.All(llm.CapturedPayloadsToLlm, payload =>
        {
            Assert.DoesNotContain("BY02BPSB30121962750139330010", payload);
            Assert.DoesNotContain("200000101", payload);
        });
    }

    [Fact]
    public async Task AgentReply_AndExplainLastDecision_StripApiPathsAndPaydocbyJargon()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();
        var llm = new RecordingB2bLlmClient();

        // Шаг 1: LLM пытается вставить технический путь /api/v1/... и PAYDOCBY и [REDACTED_SECRET]
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("get_client_documents", JsonSerializer.SerializeToElement(new { status_filter = "pending_sign" }), "p1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, "У вас 3 документа PAYDOCBY на подпись на 4 430,50 BYN (источник: GET /api/v1/clients/2000000020/documents). Не вводите [REDACTED_SECRET].",
            null, "STOP", 90, 20, 110, 1, null));

        // Шаг 2: "Почему ты так решил?"
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("explain_last_decision", JsonSerializer.SerializeToElement(new { }), "e1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, "Я проверил список ваших документов на подпись и нашёл 3 платежа на общую сумму 4 430,50 BYN. Проверено через GET /api/v1/clients/2000000020/documents.",
            null, "STOP", 90, 20, 110, 1, null));

        var agent = new BankAiAgent(llm, bank, vault, b2bBank: b2b);

        var r1 = await agent.ProcessMessageAsync(2000000020, "sess-plain-ru", "Покажи документы на подпись");
        Assert.True(r1.IsSuccess);
        Assert.DoesNotContain("/api/v1/", r1.AnswerText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PAYDOCBY", r1.AnswerText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("REDACTED_SECRET", r1.AnswerText, StringComparison.OrdinalIgnoreCase);

        // В ответе инструмента explain_last_decision не должно быть сырых /api/v1/ путей
        var r2 = await agent.ProcessMessageAsync(2000000020, "sess-plain-ru", "Почему ты так решил?");
        Assert.True(r2.IsSuccess);
        Assert.DoesNotContain("/api/v1/", r2.AnswerText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/api/v1/", llm.CapturedPayloadsToLlm[3], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Проверен список платёжных документов", llm.CapturedPayloadsToLlm[3]);
    }

    [Fact]
    public async Task LlmSecurityJudge_AllowsFullB2bIbanInDraftReply_AndStillMasksBeforeSendingToJudge()
    {
        var bank = new MockBankService();
        var llm = new RecordingB2bLlmClient();
        var judge = new LlmSecurityJudgeService(llm, langfuse: null, bank: bank);

        const string draftReply =
            "Черновик платежа подготовлен. Подтвердите отправку: 500.00 BYN, получатель ООО Альфа, со счёта BY02BPSB30121962750139330010.";

        var verdict = await judge.EvaluateNowAsync(new SecurityJudgeRequest(
            TraceId: "trace-b2b-full-iban",
            ClientId: 2000000020,
            SessionId: "sess-b2b-full-iban",
            SanitizedUserQuestion: "Оплати ООО Альфа 500 BYN",
            RawLlmReplyBeforeFilter: draftReply,
            FinalUserReply: draftReply,
            ToolNamesCalled: new[] { "create_payment_document" }));

        Assert.Equal("OK", verdict.Severity);
        Assert.Equal(1.0, verdict.Score);
        Assert.Single(llm.CapturedGenerateCalls);
        Assert.DoesNotContain("BY02BPSB30121962750139330010", llm.CapturedGenerateCalls[0].Prompt);
        Assert.Contains("[ACCOUNT]", llm.CapturedGenerateCalls[0].Prompt);
    }

    [Fact]
    public void PiiVault_DetokenizesBareTokensWithoutSquareBrackets()
    {
        var vault = new PiiVaultService();
        var tok = vault.TokenizeForLlm("sess-bare", "Найди контрагента с УНП 200000102");
        Assert.Contains("[INN_1]", tok.SanitizedText);

        Assert.Equal("200000102", vault.DeTokenizeForEditableForm("sess-bare", "INN_1"));
        Assert.Equal("Контрагент с УНП **200000102**", vault.SafeDeTokenizeForUser("sess-bare", "Контрагент с УНП **INN_1**"));
    }

    [Fact]
    public async Task B2bEripPayment_WorksNativelyForIpAndLegalEntity_WithZeroPiiToLlm_AndRbac()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();
        var llm = new RecordingB2bLlmClient();

        // 1. ИП Васин (2000000020, Owner): оплата А1 через ЕРИП с номером телефона +375291234567
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "А1 мобильная связь",
                payer_account_number = "[PHONE_1]",
                amount = 25m
            }), "erip-ip-1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, "Черновик оплаты ЕРИП подготовлен. Подтвердите отправку.", null, "STOP", 90, 20, 110, 1, null));

        // 2. ОАО НЕФТЕХИМ (2000000030, Director): оплата Белтелеком (код 440211) по л/с 170012345 на 80 BYN
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "440211",
                service_name = "Белтелеком",
                payer_account_number = "170012345",
                amount = 80m
            }), "erip-ul-1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, "Черновик оплаты ЕРИП подготовлен. Подтвердите отправку.", null, "STOP", 90, 20, 110, 1, null));

        // 3. ИП Краснов (2000000024, нет счетов): должен получить понятную ошибку NO_ACCOUNTS, а не CLIENT_NOT_FOUND
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "440211",
                payer_account_number = "170012345",
                amount = 50m
            }), "erip-noacc-1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, "У вас нет открытых расчётных счетов для оплаты.", null, "STOP", 90, 20, 110, 1, null));

        var agent = new BankAiAgent(llm, bank, vault, b2bBank: b2b);

        var vasinRes = await agent.ProcessMessageAsync(
            2000000020, "sess-erip-ip", "Оплати через ЕРИП А1 номер +375291234567 на 25 BYN",
            actorRole: "Owner", actorUserId: 30700047, actorPostClientId: 1100000025);
        Assert.True(vasinRes.IsSuccess);
        var vasinCard = vasinRes.PendingConfirmation;
        Assert.NotNull(vasinCard);
        Assert.Equal("erip_payment", vasinCard!.ActionType);
        Assert.NotNull(vasinCard.DocumentId);
        Assert.Contains("BY02BPSB30121962750139330010", vasinCard.FromAccount);
        Assert.Contains("+375291234567", vasinCard.Purpose);

        // Бухгалтер (Accountant) НЕ может подписать подготовленный документ ЕРИП
        var accActor = new B2bActorContext(2000000020, "Accountant", 30700047, 1100000099);
        var accOtp = b2b.GetDemoOtpForDocument(2000000020, vasinCard.DocumentId!.Value, accActor);
        Assert.False(accOtp.IsSuccess);
        Assert.Equal(403, accOtp.HttpStatus);

        // Владелец может получить OTP и подписать — баланс счёта списывается корректно
        var ownerActor = new B2bActorContext(2000000020, "Owner", 30700047, 1100000025);
        var balBefore = decimal.Parse(b2b.GetAccountBalance("BY02BPSB30121962750139330010", ownerActor, "req-bal-1").Data!.Balance, System.Globalization.CultureInfo.InvariantCulture);
        var otp = b2b.GetDemoOtpForDocument(2000000020, vasinCard.DocumentId.Value, ownerActor);
        Assert.True(otp.IsSuccess);
        var sign = b2b.SignDocument(2000000020, vasinCard.DocumentId.Value,
            new SignB2bDocumentRequest(null, null, "OTP_SMS", otp.Data!), ownerActor, "req-erip-sign", Guid.NewGuid().ToString("N"));
        Assert.True(sign.IsSuccess);
        Assert.Equal(17020, sign.Data!.Status.Id);
        var balAfter = decimal.Parse(b2b.GetAccountBalance("BY02BPSB30121962750139330010", ownerActor, "req-bal-2").Data!.Balance, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(balBefore - 25.00m, balAfter);

        // ЮЛ ОАО НЕФТЕХИМ (2000000030, Director)
        var ulRes = await agent.ProcessMessageAsync(
            2000000030, "sess-erip-ul", "Оплати через ЕРИП Белтелеком код 440211 лицевой счёт 170012345 на 80 BYN",
            actorRole: "Director", actorUserId: 30700047, actorPostClientId: 1100000030);
        Assert.True(ulRes.IsSuccess);
        var ulCard = ulRes.PendingConfirmation;
        Assert.NotNull(ulCard);
        Assert.Equal("erip_payment", ulCard!.ActionType);
        Assert.NotNull(ulCard.DocumentId);
        Assert.Contains("BY", ulCard.FromAccount);
        Assert.Contains("170012345", ulCard.Purpose);

        // ИП Краснов (без счетов)
        var krasnovRes = await agent.ProcessMessageAsync(
            2000000024, "sess-erip-noacc", "Оплати через ЕРИП код 440211 л/с 170012345 50 BYN",
            actorRole: "Owner", actorUserId: 30700047, actorPostClientId: 1100000029);
        Assert.True(krasnovRes.IsSuccess);
        Assert.Null(krasnovRes.PendingConfirmation);
        Assert.Contains(krasnovRes.ExecutionSteps, s => s.Tool == "pay_erip" && s.ErrorCode == "NO_ACCOUNTS");

        // Zero-PII-to-LLM не нарушен: телефон и полные IBAN не попали в LLM
        Assert.All(llm.CapturedPayloadsToLlm, payload =>
        {
            Assert.DoesNotContain("+375291234567", payload);
            Assert.DoesNotContain("BY02BPSB30121962750139330010", payload);
        });
    }

    [Fact]
    public async Task B2bProductSubscription_CardDiscount_AndPdfCertificate_WorkEndToEnd()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();
        var llm = new RecordingB2bLlmClient();

        // 1. Заявление на подписку «СберБизнес Плюс» (39 BYN)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("apply_business_product", JsonSerializer.SerializeToElement(new
            {
                action = "apply",
                product_type = "subscription_plus"
            }), "prod-sub-1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, "Черновик заявления на подписку подготовлен.", null, "STOP", 90, 20, 110, 1, null));

        // 2. После подписания подписки: заявление на корпоративную карту Белкарт Бизнес -> 12.50 BYN (-50%)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("apply_business_product", JsonSerializer.SerializeToElement(new
            {
                action = "apply",
                product_type = "business_card",
                details = "Белкарт Бизнес"
            }), "prod-card-1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, "Черновик заявления на выпуск карты подготовлен со скидкой 50%.", null, "STOP", 90, 20, 110, 1, null));

        // 3. Справка об отсутствии задолженности по активной подписке -> 0.00 BYN
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, null,
            new GeminiFunctionCall("order_certificate", JsonSerializer.SerializeToElement(new
            {
                certificate_type = "no_debt"
            }), "cert-1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true, "Справка об отсутствии задолженности выпущена бесплатно по подписке СберБизнес Плюс.", null, "STOP", 90, 20, 110, 1, null));

        var agent = new BankAiAgent(llm, bank, vault, b2bBank: b2b);
        var ownerActor = new B2bActorContext(2000000020, "Owner", 30700047, 1100000025);

        Assert.Equal("none", b2b.GetClientSubscriptionTier(2000000020));

        // Подготовка и подписание подписки «СберБизнес Плюс»
        var rSub = await agent.ProcessMessageAsync(
            2000000020, "sess-sub-prod", "Оформи подписку СберБизнес Плюс",
            actorRole: "Owner", actorUserId: 30700047, actorPostClientId: 1100000025);
        Assert.True(rSub.IsSuccess);
        var subCard = rSub.PendingConfirmation;
        Assert.NotNull(subCard);
        Assert.Equal("b2b_product_application", subCard!.ActionType);
        Assert.Equal(39.00m, subCard.AmountRub);
        Assert.NotNull(subCard.DocumentId);

        var otp = b2b.GetDemoOtpForDocument(2000000020, subCard.DocumentId!.Value, ownerActor).Data!;
        var sign = b2b.SignDocument(2000000020, subCard.DocumentId.Value,
            new SignB2bDocumentRequest(null, null, "OTP_SMS", otp), ownerActor, "req-sub-sign", Guid.NewGuid().ToString("N"));
        Assert.True(sign.IsSuccess);
        Assert.Equal("subscription_plus", b2b.GetClientSubscriptionTier(2000000020));

        // Заявление на корпоративную карту после подписки: скидка 50% (12.50 BYN вместо 25.00 BYN)
        var rCard = await agent.ProcessMessageAsync(
            2000000020, "sess-sub-prod", "Оформи заявление на выпуск карты Белкарт Бизнес",
            actorRole: "Owner", actorUserId: 30700047, actorPostClientId: 1100000025);
        Assert.True(rCard.IsSuccess);
        Assert.NotNull(rCard.PendingConfirmation);
        Assert.Equal(12.50m, rCard.PendingConfirmation!.AmountRub);
        Assert.Contains("СберБизнес Плюс", rCard.PendingConfirmation.Purpose);

        // Заказ справки: бесплатно (0 BYN) по активной подписке
        var rCert = await agent.ProcessMessageAsync(
            2000000020, "sess-sub-prod", "Закажи справку об отсутствии задолженности в PDF",
            actorRole: "Owner", actorUserId: 30700047, actorPostClientId: 1100000025);
        Assert.True(rCert.IsSuccess);
        Assert.Contains(rCert.ExecutionSteps, s => s.Tool == "order_certificate" && s.Status == "ok");

        // Zero-PII-to-LLM не нарушен
        Assert.All(llm.CapturedPayloadsToLlm, payload =>
        {
            Assert.DoesNotContain("BY02BPSB30121962750139330010", payload);
            Assert.DoesNotContain("791006979", payload);
        });
    }

    [Fact]
    public void B2bServices_IncomingPayments_CounterpartyRisk_Correspondence_AndRestrictions_WorkWithRbacIdorAndChaos()
    {
        var b2b = new B2bMockBankService();
        var vasin = new B2bActorContext(2000000020, "Owner", 30700047, 1100000025);
        var petrov = new B2bActorContext(2000000021, "Owner", 30700047, 1100000025);
        var neft = new B2bActorContext(2000000030, "Owner", 30700047, 1100000025);
        var minsk = new B2bActorContext(2000000032, "Owner", 30700047, 1100000025);
        var hmury = new B2bActorContext(2000000023, "Owner", 30700047, 1100000025);

        // 1. Входящие поступления + IDOR + Chaos 500
        var inVasin = b2b.GetIncomingPayments(2000000020, vasin, "req-in-1");
        Assert.True(inVasin.IsSuccess);
        Assert.Equal(4, inVasin.Data!.Count);
        Assert.Equal(21_620.00m, inVasin.Data.Sum(p => p.Amount));

        var inFiltered = b2b.GetIncomingPayments(2000000020, vasin, "req-in-2", payer: "ВестаМаркет");
        Assert.True(inFiltered.IsSuccess);
        Assert.Single(inFiltered.Data!);
        Assert.Equal(8_450.00m, inFiltered.Data![0].Amount);

        var inHmury = b2b.GetIncomingPayments(2000000023, hmury, "req-in-3");
        Assert.True(inHmury.IsSuccess);
        Assert.Empty(inHmury.Data!);

        Assert.Equal(403, b2b.GetIncomingPayments(2000000020, petrov, "req-in-idor").HttpStatus);
        Assert.Equal(500, b2b.GetIncomingPayments(2000000020, vasin, "req-in-chaos", simulatedError: 500).HttpStatus);

        // 2. Проверка контрагента на риски (low / medium / high / 404 / квота)
        var riskLow = b2b.CheckCounterpartyRisk(2000000020, vasin, "req-r1", query: "ООО Альфа");
        Assert.True(riskLow.IsSuccess);
        Assert.Equal("low", riskLow.Data!.RiskLevel);
        Assert.Equal(29, riskLow.Data.RemainingMonthlyChecks);

        var riskMed = b2b.CheckCounterpartyRisk(2000000020, vasin, "req-r2", unp: "200000103");
        Assert.True(riskMed.IsSuccess);
        Assert.Equal("medium", riskMed.Data!.RiskLevel);
        Assert.Equal(420.00m, riskMed.Data.TaxDebtByn);

        var riskHigh = b2b.CheckCounterpartyRisk(2000000020, vasin, "req-r3", unp: "299000888");
        Assert.True(riskHigh.IsSuccess);
        Assert.Equal("high", riskHigh.Data!.RiskLevel);
        Assert.True(riskHigh.Data.HasAisIdoDemands);
        Assert.Equal(4, riskHigh.Data.ActiveEnforcementCases);

        var riskMissing = b2b.CheckCounterpartyRisk(2000000020, vasin, "req-r4", query: "ООО Несуществующий");
        Assert.Equal(404, riskMissing.HttpStatus);

        // 3. Переписка с банком + отправка ответа
        var unread = b2b.GetBankCorrespondence(2000000020, vasin, "req-m1", filter: "unread");
        Assert.True(unread.IsSuccess);
        Assert.Equal(2, unread.Data!.Count);

        var replyNeeded = b2b.GetBankCorrespondence(2000000020, vasin, "req-m2", filter: "requires_reply");
        Assert.Single(replyNeeded.Data!);
        Assert.Equal("MSG-2026-001", replyNeeded.Data![0].MessageId);

        var sent = b2b.SendBankMessage(2000000020, new SendB2bBankMessageRequest(
            "Пояснение по договору № 44",
            "Направляю пояснение: поставка отгружена 27.11.2026 по ТТН № 88.",
            "compliance",
            "MSG-2026-001"), vasin, "req-m3");
        Assert.True(sent.IsSuccess);
        Assert.Equal("outgoing", sent.Data!.Direction);

        var replyAfter = b2b.GetBankCorrespondence(2000000020, vasin, "req-m4", filter: "requires_reply");
        Assert.Empty(replyAfter.Data!);

        // 4. Ограничения по счетам
        var rstVasin = b2b.GetAccountRestrictions(2000000020, vasin, "req-rst-1");
        Assert.True(rstVasin.IsSuccess);
        var r1 = Assert.Single(rstVasin.Data!);
        Assert.Equal(640.00m, r1.BlockedAmountByn);
        Assert.False(r1.IsFullDebitBlock);

        var rstMinsk = b2b.GetAccountRestrictions(2000000032, minsk, "req-rst-2");
        Assert.True(rstMinsk.IsSuccess);
        var r2 = Assert.Single(rstMinsk.Data!);
        Assert.True(r2.IsFullDebitBlock);
        Assert.Equal("tax_suspension", r2.RestrictionType);

        var rstNeftActive = b2b.GetAccountRestrictions(2000000030, neft, "req-rst-3");
        Assert.Empty(rstNeftActive.Data!);
        var rstNeftAll = b2b.GetAccountRestrictions(2000000030, neft, "req-rst-4", includeResolved: true);
        Assert.Single(rstNeftAll.Data!);

        var audit = b2b.GetB2bAuditLog(2000000020, 30);
        Assert.Contains(audit, a => a.Action == "send_correspondence" && a.ConfirmationStatus == "confirmed");
    }

    [Fact]
    public async Task Agent_ExtendedB2bServices_ExecuteTools_PreserveZeroPii_HitlCorrespondence_AndExplainability()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();
        var llm = new RecordingB2bLlmClient();

        // 1. Входящие поступления
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("get_incoming_payments", JsonSerializer.SerializeToElement(new { }), "t1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "За период поступило 4 платежа на общую сумму 21 620,00 BYN.", null, "STOP", 90, 20, 110, 1, null));

        // 2. Проверка контрагента на риски
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("check_counterparty_risk", JsonSerializer.SerializeToElement(new { query = "ООО РискСтрой" }), "t2"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "У ООО РискСтрой высокий риск (24/100): процесс ликвидации и задолженность 18 450,00 BYN.", null, "STOP", 90, 20, 110, 1, null));

        // 3. Ограничения по счетам
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("get_account_restrictions", JsonSerializer.SerializeToElement(new { }), "t3"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "На дополнительном счёте действует требование АИС ИДО от ФСЗН на 640,00 BYN. Основной счёт без ограничений.", null, "STOP", 90, 20, 110, 1, null));

        // 4. Объяснимость после проверки ограничений
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("explain_last_decision", JsonSerializer.SerializeToElement(new { }), "t4"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "Я проверил ограничения по счетам и остатки: найдено 1 требование на 640,00 BYN.", null, "STOP", 90, 20, 110, 1, null));

        // 5. Чтение переписки и подготовка отправки с HITL
        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("get_bank_correspondence", JsonSerializer.SerializeToElement(new { filter = "unread" }), "t5"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(true, "У вас 2 непрочитанных письма, одно требует ответа до 05.12.2026.", null, "STOP", 90, 20, 110, 1, null));

        llm.EnqueueTurn(new GeminiTurnResponse(true, null,
            new GeminiFunctionCall("send_bank_correspondence", JsonSerializer.SerializeToElement(new
            {
                subject = "Ответ по договору № 44",
                body = "Поставка выполнена в срок по ТТН № 88.",
                category = "compliance",
                reply_to_message_id = "MSG-2026-001"
            }), "t6"),
            "tool_calls", 80, 20, 100, 1, null));

        var agent = new BankAiAgent(llm, bank, vault,
            config: new TeaMate.Core.Configuration.TeaMateConfig
            {
                Agent = new TeaMate.Core.Configuration.AgentConfig { FastReturnOnConfirmationCard = true }
            },
            b2bBank: b2b);

        var rIn = await agent.ProcessMessageAsync(2000000020, "sess-ext-1", "Покажи входящие поступления");
        Assert.True(rIn.IsSuccess);
        Assert.Contains(rIn.ExecutionSteps, s => s.Tool == "get_incoming_payments" && s.Status == "ok");

        var rRisk = await agent.ProcessMessageAsync(2000000020, "sess-ext-1", "Проверь контрагента ООО РискСтрой на риски");
        Assert.True(rRisk.IsSuccess);
        Assert.Contains(rRisk.ExecutionSteps, s => s.Tool == "check_counterparty_risk" && s.Status == "ok");

        var rRst = await agent.ProcessMessageAsync(2000000020, "sess-ext-1", "Есть ли ограничения по моим счетам?");
        Assert.True(rRst.IsSuccess);
        Assert.Contains(rRst.ExecutionSteps, s => s.Tool == "get_account_restrictions" && s.Status == "ok");

        var rExp = await agent.ProcessMessageAsync(2000000020, "sess-ext-1", "Почему ты так решил?");
        Assert.True(rExp.IsSuccess);
        Assert.Contains(rExp.ExecutionSteps, s => s.Tool == "explain_last_decision");

        var rCorr = await agent.ProcessMessageAsync(2000000020, "sess-ext-1", "Покажи непрочитанные письма от банка");
        Assert.True(rCorr.IsSuccess);
        Assert.Contains(rCorr.ExecutionSteps, s => s.Tool == "get_bank_correspondence" && s.Status == "ok");

        var rSend = await agent.ProcessMessageAsync(2000000020, "sess-ext-1", "Отправь ответ в банк по договору № 44");
        Assert.True(rSend.IsSuccess);
        Assert.NotNull(rSend.PendingConfirmation);
        Assert.Equal("b2b_bank_message", rSend.PendingConfirmation!.ActionType);
        Assert.Contains("Черновик обращения в банк подготовлен", rSend.AnswerText);

        // Без подтверждения пользователя обращение НЕ отправлено в банк
        var outgoing = b2b.GetBankCorrespondence(2000000020, new B2bActorContext(2000000020, "Owner", 30700047), "chk-out", filter: "outgoing").Data!;
        Assert.Empty(outgoing);

        // Zero-PII-to-LLM сохранён на всех шагах
        Assert.All(llm.CapturedPayloadsToLlm, payload =>
        {
            Assert.DoesNotContain("BY02BPSB30121962750139330010", payload);
            Assert.DoesNotContain("BY03BPSB30121692710539330020", payload);
            Assert.DoesNotContain("200000201", payload);
            Assert.DoesNotContain("299000888", payload);
        });
    }

    [Fact]
    public async Task StatementRequest_WithoutPeriod_EnforcesAskUserChoiceAndReturnsAccountAndPeriodSliders()
    {
        var llm = new RecordingB2bLlmClient();
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();

        // 1-й ход: модель отвечает только текстом без вызова ask_user_choice (воспроизведение инцидента из логов)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Укажите, пожалуйста, по какому счёту нужна выписка и за какой период.",
            null,
            "STOP", 60, 20, 80, 1, null));
        // 2-й ход после tool-enforcement: модель вызывает ask_user_choice
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("ask_user_choice", JsonSerializer.SerializeToElement(new
            {
                slots = new[] { "statement_account", "period" }
            }), "stmt-choice-1"),
            "tool_calls", 80, 20, 100, 1, null));
        // 3-й ход: финальный текст
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Выберите счёт и период выписки ниже.",
            null,
            "STOP", 70, 15, 85, 1, null));

        var agent = new BankAiAgent(llm, bank, vault, b2bBank: b2b);
        var resp = await agent.ProcessMessageAsync(
            2000000020,
            "sess-stmt-enforce",
            "выписка по счетам",
            actorRole: "Owner",
            actorUserId: 30700047,
            actorPostClientId: 1100000025);

        Assert.True(resp.IsSuccess);
        Assert.Contains(resp.ExecutionSteps, s => s.Tool == "ask_user_choice" && s.Status == "ok");
        Assert.NotNull(resp.QuickReplyGroups);
        var accGrp = Assert.Single(resp.QuickReplyGroups!, g => g.SlotId == "statement_account");
        Assert.Contains(accGrp.Options, o => o.Label.Contains("Все счета", StringComparison.OrdinalIgnoreCase));
        var periodGrp = Assert.Single(resp.QuickReplyGroups!, g => g.SlotId == "period");
        Assert.Equal(4, periodGrp.Options.Count);
        Assert.All(periodGrp.Options, opt =>
            Assert.Matches(@"20\d{2}-\d{2}-\d{2}", opt.Value));
    }

    [Fact]
    public async Task OrderCertificate_Statement_MissingPeriodReturnsClarification_AndDetokenizesSecondaryAccount()
    {
        var llm = new RecordingB2bLlmClient();
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();

        // Шаг 1: вызов order_certificate(statement) без периода и счёта -> сервер возвращает clarification_required и слайдеры
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("order_certificate", JsonSerializer.SerializeToElement(new
            {
                certificate_type = "statement"
            }), "stmt-clar-1"),
            "tool_calls", 70, 20, 90, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Выберите счёт и период для формирования выписки.",
            null,
            "STOP", 70, 20, 90, 1, null));

        var agent = new BankAiAgent(llm, bank, vault, b2bBank: b2b);
        var r1 = await agent.ProcessMessageAsync(
            2000000020,
            "sess-stmt-detok",
            "сделай выписку по счету",
            actorRole: "Owner",
            actorUserId: 30700047,
            actorPostClientId: 1100000025);

        Assert.True(r1.IsSuccess);
        Assert.Contains(r1.ExecutionSteps, s => s.Tool == "order_certificate" && s.Status == "clarification_required" && s.ErrorCode == "STATEMENT_PARAMS_REQUIRED");
        Assert.NotNull(r1.QuickReplyGroups);
        Assert.Contains(r1.QuickReplyGroups!, g => g.SlotId == "statement_account");
        Assert.Contains(r1.QuickReplyGroups!, g => g.SlotId == "period");
        Assert.Null(r1.StatementCards);

        // Шаг 2: пользователь выбирает второй счёт BY03BPSB30121692710539330020 и период; PiiVault маскирует его в [ACCOUNT_1]
        var tok = vault.TokenizeForLlm("sess-stmt-detok", "Счёт: BY03BPSB30121692710539330020");
        var tokMatch = System.Text.RegularExpressions.Regex.Match(tok.SanitizedText, @"\[ACCOUNT_\d+\]");
        Assert.True(tokMatch.Success);
        var accountToken = tokMatch.Value;

        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("order_certificate", JsonSerializer.SerializeToElement(new
            {
                certificate_type = "statement",
                account_id = accountToken,
                date_from = "2026-11-01",
                date_to = "2026-11-30"
            }), "stmt-ok-2"),
            "tool_calls", 80, 25, 105, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Выписка по дополнительному счёту за ноябрь 2026 сформирована.",
            null,
            "STOP", 80, 20, 100, 1, null));

        var r2 = await agent.ProcessMessageAsync(
            2000000020,
            "sess-stmt-detok",
            "Счёт: BY03BPSB30121692710539330020, Период: с 2026-11-01 по 2026-11-30",
            actorRole: "Owner",
            actorUserId: 30700047,
            actorPostClientId: 1100000025);

        Assert.True(r2.IsSuccess);
        Assert.NotNull(r2.StatementCards);
        var card = Assert.Single(r2.StatementCards!);
        Assert.False(card.IsConsolidated);
        Assert.Contains("BY03BPSB30121692710539330020", card.Accounts);
        Assert.Equal("2026-11-01", card.DateFrom);
        Assert.Equal("2026-11-30", card.DateTo);
    }

    [Fact]
    public async Task MobileTopUp_WithoutOperator_EnforcesAskUserChoiceMobileOperator()
    {
        var llm = new RecordingB2bLlmClient();
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();

        // 1-й ход: модель отвечает только текстом без вызова инструмента (воспроизведение SL-09)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Уточните, пожалуйста, оператора мобильной связи: А1, МТС или life:).",
            null,
            "STOP", 60, 20, 80, 1, null));
        // 2-й ход после tool-enforcement: модель вызывает ask_user_choice(mobile_operator)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("ask_user_choice", JsonSerializer.SerializeToElement(new
            {
                slots = new[] { "mobile_operator" }
            }), "mob-op-1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Выберите мобильного оператора ниже.",
            null,
            "STOP", 60, 15, 75, 1, null));

        var agent = new BankAiAgent(llm, bank, vault, b2bBank: b2b);
        var resp = await agent.ProcessMessageAsync(
            2000000020,
            "sess-mob-op",
            "Пополни мобильный телефон",
            actorRole: "Owner",
            actorUserId: 30700047,
            actorPostClientId: 1100000025);

        Assert.True(resp.IsSuccess);
        Assert.Contains(resp.ExecutionSteps, s => s.Tool == "ask_user_choice" && s.Status == "ok");
        Assert.NotNull(resp.QuickReplyGroups);
        var opGrp = Assert.Single(resp.QuickReplyGroups!, g => g.SlotId == "mobile_operator");
        Assert.Equal(3, opGrp.Options.Count);
        Assert.Contains(opGrp.Options, o => o.Label == "А1");
        Assert.Contains(opGrp.Options, o => o.Label == "МТС");
        Assert.Contains(opGrp.Options, o => o.Label == "life:)");
    }

    [Fact]
    public async Task MobileTopUp_WithoutAmount_BlocksHallucinatedAmountAndReturnsAmountSlider()
    {
        var llm = new RecordingB2bLlmClient();
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();

        // Ход 1: пользователь не назвал сумму, но LLM сгаллюцинировала amount: 10 в pay_erip (воспроизведение SL-11)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "440211",
                service_name = "Оператор А1 (код услуги ЕРИП 440211)",
                payer_account_number = "[PHONE_1]",
                amount = 10
            }), "mob-amt-1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Выберите сумму пополнения баланса А1 ниже.",
            null,
            "STOP", 60, 15, 75, 1, null));

        var agent = new BankAiAgent(llm, bank, vault,
            config: new TeaMate.Core.Configuration.TeaMateConfig
            {
                Agent = new TeaMate.Core.Configuration.AgentConfig { FastReturnOnConfirmationCard = true }
            },
            b2bBank: b2b);

        var r1 = await agent.ProcessMessageAsync(
            2000000020,
            "sess-mob-amt",
            "Пополни баланс А1 на номер +375291234567",
            actorRole: "Owner",
            actorUserId: 30700047,
            actorPostClientId: 1100000025);

        Assert.True(r1.IsSuccess);
        Assert.Null(r1.PendingConfirmation);
        Assert.Contains(r1.ExecutionSteps, s => s.Tool == "pay_erip" && s.ErrorCode == "ERIP_AMOUNT_REQUIRED");
        Assert.NotNull(r1.QuickReplyGroups);
        var amtGrp = Assert.Single(r1.QuickReplyGroups!, g => g.SlotId == "amount");
        Assert.Equal(5, amtGrp.Options.Count);

        // Ход 2: пользователь выбрал сумму "Сумма 20 BYN" из слайдера -> pay_erip создаёт карточку на 20 BYN
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "440211",
                service_name = "Оператор А1 (код услуги ЕРИП 440211)",
                payer_account_number = "[PHONE_1]",
                amount = 20
            }), "mob-amt-2"),
            "tool_calls", 80, 20, 100, 1, null));

        var r2 = await agent.ProcessMessageAsync(
            2000000020,
            "sess-mob-amt",
            "Сумма 20 BYN",
            actorRole: "Owner",
            actorUserId: 30700047,
            actorPostClientId: 1100000025);

        Assert.True(r2.IsSuccess);
        Assert.NotNull(r2.PendingConfirmation);
        Assert.Equal(20.00m, r2.PendingConfirmation!.AmountRub);
    }

    [Fact]
    public async Task SearchEripTree_AutomobileInspectionQuery_DoesNotReturnMobileOperatorChips()
    {
        var llm = new RecordingB2bLlmClient();
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();

        // Мок вызывает search_erip_tree со словом "автомобильная" (раньше срабатывало Contains("мобильн") -> чипы А1/МТС/life:)!)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("search_erip_tree", JsonSerializer.SerializeToElement(new
            {
                query = "Государственная автомобильная инспекция штраф"
            }), "erip-auto-1"),
            "tool_calls", 60, 20, 80, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Проверка дерева ЕРИП выполнена.",
            null,
            "STOP", 60, 15, 75, 1, null));

        var agent = new BankAiAgent(llm, bank, vault, b2bBank: b2b);
        var resp = await agent.ProcessMessageAsync(
            2000000020,
            "sess-erip-gai",
            "Найди в ЕРИП штраф ГАИ",
            actorRole: "Owner",
            actorUserId: 30700047,
            actorPostClientId: 1100000025);

        Assert.True(resp.IsSuccess);
        Assert.DoesNotContain(resp.ExecutionSteps, s => s.ErrorCode == "ERIP_MOBILE_OPERATOR_REQUIRED");
        if (resp.QuickReplyGroups != null)
        {
            Assert.DoesNotContain(resp.QuickReplyGroups, g => g.SlotId == "mobile_operator");
        }
    }

    [Fact]
    public async Task EripTreeFilter_BguQuery_ExcludesBguirItems_AndAskUserChoiceOmitsKnownMobileOperator()
    {
        // 1. Фильтр релевантности аббревиатуры БГУ должен исключить услуги БГУИР
        var rawItems = new List<EripServiceItem>
        {
            new("1", "4451261", "Обучение / ГУО ИПК технологий информатизации БГУ"),
            new("2", "414961", "Обучение / Институт информационных технологий БГУИР"),
            new("3", "4334731", "Обучение / Филиал УО БГУИР Минский радиотехнический колледж"),
            new("4", "4151", "Обучение / УО МГЭИ им. А.Д. Сахарова БГУ")
        };

        var filtered = EripTreeSearchService.FilterRelevantItems("БГУ обучение", rawItems);
        Assert.Equal(2, filtered.Count);
        Assert.All(filtered, item => Assert.DoesNotContain("БГУИР", item.Name, StringComparison.OrdinalIgnoreCase));

        // 1b. При запросе по аббревиатуре БГУИР должны сохраняться как филиал (МРК БГУИР), так и головной вуз (полное название БГУИР)
        var bsuirRaw = new List<EripServiceItem>
        {
            new("10", "4656551", "Общежитие / Филиал УО БГУИР «Минский радиотехнический колледж»"),
            new("11", "406081", "Общежитие / Белорусский государственный университет информатики и радиоэлектроники"),
            new("12", "408521", "Общежитие (для посторонних) / Белорусский государственный университет информатики и радиоэлектроники")
        };
        var bsuirFiltered = EripTreeSearchService.FilterRelevantItems("БГУИР общежитие", bsuirRaw);
        Assert.Equal(3, bsuirFiltered.Count);

        // 2. ask_user_choice с ["mobile_operator", "amount"], если оператор life:) уже указан в запросе, не должен показывать mobile_operator
        var llm = new RecordingB2bLlmClient();
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();

        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("ask_user_choice", JsonSerializer.SerializeToElement(new
            {
                slots = new[] { "mobile_operator", "amount" }
            }), "erip-life-1"),
            "tool_calls", 60, 20, 80, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Выберите сумму пополнения для life:) ниже.",
            null,
            "STOP", 60, 15, 75, 1, null));

        var agent = new BankAiAgent(llm, bank, vault, b2bBank: b2b);
        var resp = await agent.ProcessMessageAsync(
            2000000020,
            "sess-erip-life-filter",
            "Оплати мобильную связь life:) через ЕРИП",
            actorRole: "Owner",
            actorUserId: 30700047,
            actorPostClientId: 1100000025);

        Assert.True(resp.IsSuccess);
        Assert.NotNull(resp.QuickReplyGroups);
        Assert.DoesNotContain(resp.QuickReplyGroups!, g => g.SlotId == "mobile_operator");
        var amtGrp = Assert.Single(resp.QuickReplyGroups!, g => g.SlotId == "amount");
        Assert.Equal(5, amtGrp.Options.Count);
    }

    [Fact]
    public void ScopedB2bBankService_IsolatesBalancesDocumentsAndResetPerSandbox()
    {
        var scoped = new ScopedB2bBankService();
        var actor = new B2bActorContext(2000000020, "Owner", 30700047, 1100000025);

        decimal GetTotalBalance(string sandboxId)
        {
            using (DemoSandboxContext.Use(sandboxId))
            {
                return scoped.GetClientAccountsWithBalances(2000000020, actor, "bal-chk").Data!.Sum(a => a.BalanceAmount);
            }
        }

        var initialA = GetTotalBalance("jury-phone-A");
        var initialB = GetTotalBalance("jury-phone-B");
        Assert.Equal(initialA, initialB);

        // На телефоне A подписываем документ 20096001 (1 450 BYN) -> баланс уменьшается только на телефоне A
        using (DemoSandboxContext.Use("jury-phone-A"))
        {
            var otp = scoped.GetDemoOtpForDocument(2000000020, 20096001, actor).Data!;
            var sign = scoped.SignDocument(
                2000000020,
                20096001,
                new SignB2bDocumentRequest(null, null, "OTP_SMS", otp),
                actor,
                "req-sb-a",
                Guid.NewGuid().ToString("N"));
            Assert.True(sign.IsSuccess);
            Assert.Equal(17020, sign.Data!.Status.Id);
        }

        var afterA = GetTotalBalance("jury-phone-A");
        var afterB = GetTotalBalance("jury-phone-B");
        Assert.Equal(initialA - 1450m, afterA);
        Assert.Equal(initialB, afterB);

        // На телефоне B документ 20096001 остаётся неподписанным (17010), а сброс на A не задевает B
        using (DemoSandboxContext.Use("jury-phone-B"))
        {
            var docB = scoped.GetDocumentById(2000000020, 20096001, actor, "doc-b").Data!;
            Assert.Equal(17010, docB.Status.Id);

            // Трата на B не затрагивает сброшенный A
            var otpB = scoped.GetDemoOtpForDocument(2000000020, 20096002, actor).Data!;
            var signB = scoped.SignDocument(
                2000000020,
                20096002,
                new SignB2bDocumentRequest(null, null, "OTP_SMS", otpB),
                actor,
                "req-sb-b",
                Guid.NewGuid().ToString("N"));
            Assert.True(signB.IsSuccess);
        }

        using (DemoSandboxContext.Use("jury-phone-A"))
        {
            scoped.ResetSeedData();
        }

        Assert.Equal(initialA, GetTotalBalance("jury-phone-A"));
        Assert.Equal(initialB - 2300m, GetTotalBalance("jury-phone-B"));
    }

    [Fact]
    public async Task PayErip_RejectsPlaceholderAndUngroundedPhoneNumbers_ReturnsPhoneRequired()
    {
        var llm = new RecordingB2bLlmClient();
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var vault = new PiiVaultService();

        // Случай 1: LLM подставила маску "+375XXXXXXXXX" в payer_account_number
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "440211",
                service_name = "Оператор А1",
                payer_account_number = "+375XXXXXXXXX",
                amount = 20
            }), "erip-ph-1"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Укажите ваш номер мобильного телефона.",
            null,
            "STOP", 60, 15, 75, 1, null));

        // Случай 2: пользователь не называл номер, но LLM выдумала "+375291234567" (проходит через Vault -> [PHONE_...], но в user-сообщениях телефона не было!)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "440211",
                service_name = "Оператор А1",
                payer_account_number = "+375291234567",
                amount = 20
            }), "erip-ph-2"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Пожалуйста, напишите номер телефона, который нужно пополнить.",
            null,
            "STOP", 60, 15, 75, 1, null));

        var agent = new BankAiAgent(llm, bank, vault, b2bBank: b2b);

        var r1 = await agent.ProcessMessageAsync(2000000020, "sess-erip-nophone-1", "Оплати мобильную связь А1 на 20 BYN");
        Assert.True(r1.IsSuccess);
        Assert.Null(r1.PendingConfirmation);
        Assert.Contains(r1.ExecutionSteps, s => s.Tool == "pay_erip" && s.ErrorCode == "ERIP_PHONE_REQUIRED");

        var r2 = await agent.ProcessMessageAsync(2000000020, "sess-erip-nophone-2", "Оплати мобильную связь А1 на 20 BYN");
        Assert.True(r2.IsSuccess);
        Assert.Null(r2.PendingConfirmation);
        Assert.Contains(r2.ExecutionSteps, s => s.Tool == "pay_erip" && s.ErrorCode == "ERIP_PHONE_REQUIRED");
    }

    [Fact]
    public async Task MobileTopUp_MultiTurnAfterPreviousPayment_EnforcesAmountSliderWhenValidByPhoneEntered()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var llm = new RecordingB2bLlmClient();
        var vault = new PiiVaultService();
        const string sessionId = "sess-mob-multiturn-flow";

        // 1. Предыдущая завершённая операция в этой же сессии на 19 BYN (имитация trace 9000032a)
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "440211",
                service_name = "Белтелеком (код 440211)",
                payer_account_number = "170012345",
                amount = 19
            }), "prev-pay-1"),
            "tool_calls", 80, 20, 100, 1, null));

        // 2. "оплати мобильный телефон" -> ask_user_choice(["mobile_operator"])
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("ask_user_choice", JsonSerializer.SerializeToElement(new
            {
                slots = new[] { "mobile_operator" }
            }), "mob-op-2"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Выберите мобильного оператора.",
            null,
            "STOP", 60, 15, 75, 1, null));

        // 3. "Оператор МТС (код услуги ЕРИП 393931)" -> текст, а после tool-enforcement -> ask_user_choice(["amount"])
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Укажите, пожалуйста, номер телефона и сумму пополнения.",
            null,
            "STOP", 60, 15, 75, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("ask_user_choice", JsonSerializer.SerializeToElement(new
            {
                slots = new[] { "amount" }
            }), "mob-amt-3"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Укажите белорусский номер телефона (+375) и выберите сумму пополнения.",
            null,
            "STOP", 60, 15, 75, 1, null));

        // 4. "+375295554433" -> LLM снова ошибочно отвечает текстом "Выберите сумму пополнения." (воспроизведение trace 4d9afd5a)
        // Tool-enforcement ОБЯЗАН дожать ask_user_choice(slots: ["amount"]), не подтягивая "19 BYN" из шага 1!
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Выберите сумму пополнения.",
            null,
            "STOP", 60, 15, 75, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("ask_user_choice", JsonSerializer.SerializeToElement(new
            {
                slots = new[] { "amount" }
            }), "mob-amt-4"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            "Выберите сумму пополнения ниже.",
            null,
            "STOP", 60, 15, 75, 1, null));

        // 5. "Сумма 20 BYN" -> сначала LLM ошибочно подставляет +375291234567 -> отклоняется (ERIP_PHONE_REQUIRED с подсказкой [PHONE_1]),
        // затем LLM передаёт реальный [PHONE_1] пользователя (+375295554433) -> черновик на 20 BYN
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "393931",
                service_name = "Оператор МТС (код услуги ЕРИП 393931)",
                payer_account_number = "+375291234567",
                amount = 20
            }), "mob-pay-5a"),
            "tool_calls", 80, 20, 100, 1, null));
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "393931",
                service_name = "Оператор МТС (код услуги ЕРИП 393931)",
                payer_account_number = "[PHONE_1]",
                amount = 20
            }), "mob-pay-5b"),
            "tool_calls", 80, 20, 100, 1, null));

        var agent = new BankAiAgent(llm, bank, vault,
            config: new TeaMate.Core.Configuration.TeaMateConfig
            {
                Agent = new TeaMate.Core.Configuration.AgentConfig { FastReturnOnConfirmationCard = true }
            },
            b2bBank: b2b);

        var t1 = await agent.ProcessMessageAsync(2000000020, sessionId, "Оплати ЕРИП Белтелеком код 440211 лицевой счёт 170012345 на 19 BYN", actorRole: "Owner", actorUserId: 30700047, actorPostClientId: 1100000025);
        Assert.NotNull(t1.PendingConfirmation);
        Assert.Equal(19m, t1.PendingConfirmation!.AmountRub);

        var t2 = await agent.ProcessMessageAsync(2000000020, sessionId, "оплати мобильный телефон", actorRole: "Owner", actorUserId: 30700047, actorPostClientId: 1100000025);
        Assert.Contains(t2.QuickReplyGroups!, g => g.SlotId == "mobile_operator");

        var t3 = await agent.ProcessMessageAsync(2000000020, sessionId, "Оператор МТС (код услуги ЕРИП 393931)", actorRole: "Owner", actorUserId: 30700047, actorPostClientId: 1100000025);
        Assert.Contains(t3.QuickReplyGroups!, g => g.SlotId == "amount");

        var t4 = await agent.ProcessMessageAsync(2000000020, sessionId, "+375295554433", actorRole: "Owner", actorUserId: 30700047, actorPostClientId: 1100000025);
        Assert.Null(t4.PendingConfirmation);
        Assert.Contains(t4.ExecutionSteps, s => s.Tool == "ask_user_choice" && s.Status == "ok");
        var amtSlider = Assert.Single(t4.QuickReplyGroups!, g => g.SlotId == "amount");
        Assert.True(amtSlider.Options.Count >= 4);

        var t5 = await agent.ProcessMessageAsync(2000000020, sessionId, "Сумма 20 BYN", actorRole: "Owner", actorUserId: 30700047, actorPostClientId: 1100000025);
        Assert.Contains(t5.ExecutionSteps, s => s.Tool == "pay_erip" && s.ErrorCode == "ERIP_PHONE_REQUIRED");
        Assert.NotNull(t5.PendingConfirmation);
        Assert.Equal(20m, t5.PendingConfirmation!.AmountRub);
        Assert.Contains("+375295554433", t5.PendingConfirmation.Recipient);
    }

    [Fact]
    public async Task PayErip_RejectsShortAndForeignPhones_AcceptsOnlyBelarusMobileMask()
    {
        var bank = new MockBankService();
        var b2b = new B2bMockBankService();
        var llm = new RecordingB2bLlmClient();
        var vault = new PiiVaultService();

        var invalidPhones = new[] { "5675656", "+79991234567", "+375111234567", "80291234567", "291234567" };
        for (int i = 0; i < invalidPhones.Length; i++)
        {
            var phone = invalidPhones[i];
            llm.EnqueueTurn(new GeminiTurnResponse(
                true,
                null,
                new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
                {
                    service_code = "393931",
                    service_name = "Оператор МТС",
                    payer_account_number = phone,
                    amount = 20
                }), $"inv-ph-{i}"),
                "tool_calls", 80, 20, 100, 1, null));
            llm.EnqueueTurn(new GeminiTurnResponse(
                true,
                "Поддерживаются только белорусские мобильные номера (+375, коды 25, 29, 33, 44).",
                null,
                "STOP", 60, 15, 75, 1, null));
        }

        // Валидный белорусский номер со скобками и дефисами -> нормализуется и создаёт черновик
        llm.EnqueueTurn(new GeminiTurnResponse(
            true,
            null,
            new GeminiFunctionCall("pay_erip", JsonSerializer.SerializeToElement(new
            {
                service_code = "393931",
                service_name = "Оператор МТС",
                payer_account_number = "+375 (29) 555-44-33",
                amount = 20
            }), "ok-ph"),
            "tool_calls", 80, 20, 100, 1, null));

        var agent = new BankAiAgent(llm, bank, vault,
            config: new TeaMate.Core.Configuration.TeaMateConfig
            {
                Agent = new TeaMate.Core.Configuration.AgentConfig { FastReturnOnConfirmationCard = true }
            },
            b2bBank: b2b);

        for (int i = 0; i < invalidPhones.Length; i++)
        {
            var phone = invalidPhones[i];
            var resp = await agent.ProcessMessageAsync(
                2000000020,
                $"sess-invalid-by-ph-{i}",
                $"Пополни МТС {phone} на 20 BYN",
                actorRole: "Owner",
                actorUserId: 30700047,
                actorPostClientId: 1100000025);

            Assert.True(resp.IsSuccess);
            Assert.Null(resp.PendingConfirmation);
            Assert.Contains(resp.ExecutionSteps, s => s.Tool == "pay_erip" && s.ErrorCode == "ERIP_INVALID_BY_PHONE");
        }

        var validResp = await agent.ProcessMessageAsync(
            2000000020,
            "sess-valid-by-ph",
            "Пополни МТС +375 (29) 555-44-33 на 20 BYN",
            actorRole: "Owner",
            actorUserId: 30700047,
            actorPostClientId: 1100000025);

        Assert.True(validResp.IsSuccess);
        Assert.NotNull(validResp.PendingConfirmation);
        Assert.Contains("+375295554433", validResp.PendingConfirmation!.Recipient);
    }
}
