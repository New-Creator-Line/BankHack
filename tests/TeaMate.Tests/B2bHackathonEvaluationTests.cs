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
}
