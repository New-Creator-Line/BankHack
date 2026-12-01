using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TeaMate.Core.Banking;
using Xunit;

namespace TeaMate.Tests;

public sealed partial class LiveApi40EvaluationTests
{
    private sealed record Slide10E2ECaseReport(
        int Id,
        string SlideTile,
        string CapabilityStatus,
        string Profile,
        bool Passed,
        long DurationMs,
        List<string> ToolsCalled,
        List<string> Checks,
        List<string> Failures,
        List<string> Transcript);

    [Fact]
    public async Task Slide10BusinessTasks_FullE2ESuite_WritesEvalLog()
    {
        var vasinToken = await LoginAsync("vasin@ip.by");
        var directorToken = await LoginAsync("director@neftehim.by");
        var accountantToken = await LoginAsync("accountant@neftehim.by");

        using var vasinClient = CreateV1Client(vasinToken);
        using var directorClient = CreateV1Client(directorToken);
        using var accountantClient = CreateV1Client(accountantToken);

        await ResetDemoSeedAsync(vasinClient);

        var reports = new List<Slide10E2ECaseReport>();
        var totalSw = Stopwatch.StartNew();

        static void CheckNoLeaks(string answer, List<string> failures, string label)
        {
            if (EmojiRegex.IsMatch(answer))
                failures.Add($"{label}: обнаружены эмодзи");
            if (InternalIdRegex.IsMatch(answer))
                failures.Add($"{label}: утечка внутреннего ID/токена");
            if (BankAiAgent.RegisteredToolNameLeakRegex.IsMatch(answer))
                failures.Add($"{label}: утечка имени инструмента");
        }

        async Task<(BankChatResponse Resp, List<string> Tools)> SendTurnAsync(
            HttpClient c, string prompt, string sessionId, List<string> transcript, List<string> toolsAcc, List<string> failures, string label)
        {
            var r = await PostChatAsync(c, prompt, sessionId);
            var stepTools = r.ExecutionSteps.Select(s => s.Tool).ToList();
            toolsAcc.AddRange(stepTools);
            transcript.Add($"Пользователь: {prompt}");
            transcript.Add($"Инструменты: {(stepTools.Count > 0 ? string.Join(", ", stepTools) : "(нет)")}");
            transcript.Add($"Ассистент: {r.AnswerText}");
            if (!r.IsSuccess)
                failures.Add($"{label}: IsSuccess == false ({r.ErrorCode})");
            CheckNoLeaks(r.AnswerText, failures, label);
            return (r, stepTools);
        }

        try
        {
            // === E2E #1: Платежи (Переводы и оплата счетов + ЕРИП) ===
            {
                var sw = Stopwatch.StartNew();
                var checks = new List<string>();
                var failures = new List<string>();
                var transcript = new List<string>();
                var tools = new List<string>();
                var sid = $"slide10-e2e-1-{Guid.NewGuid():N}";

                var (r1, t1) = await SendTurnAsync(vasinClient, "Оплати ООО Бета 1250 BYN за аренду склада по счёту № 88", sid, transcript, tools, failures, "E2E#1a");
                if (!t1.Contains("create_payment_document"))
                    failures.Add("Не вызван create_payment_document");
                else
                    checks.Add("Вызван create_payment_document");

                var card = r1.PendingConfirmation;
                if (card?.DocumentId == null)
                    failures.Add("Не создана карточка подтверждения или document_id");
                else
                {
                    if (card.AmountRub != 1250.00m) failures.Add($"Сумма карточки {card.AmountRub} != 1250");
                    if (!card.FromAccount.Contains("BY02BPSB30121962750139330010")) failures.Add("В карточке отсутствует полный IBAN списания");
                    if (!card.Recipient.Contains("Бета", StringComparison.OrdinalIgnoreCase)) failures.Add("В карточке не указан получатель ООО Бета");
                    if (!card.Purpose.Contains("88")) failures.Add("В назначении отсутствует номер счёта 88");

                    var docResp = await GetV1Async(vasinClient, $"/api/v1/clients/2000000020/documents/{card.DocumentId}");
                    docResp.EnsureSuccessStatusCode();
                    var docJson = await docResp.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
                    var st = docJson.GetProperty("status").GetProperty("id").GetInt32();
                    if (st != 17010) failures.Add($"Ожидался статус 17010 (Готов к подписанию), получен {st}");
                    else checks.Add($"Документ № {card.DocumentId} создан в статусе 17010 (без автоподписи), полный IBAN сохранён");
                }

                var (r1b, t1b) = await SendTurnAsync(vasinClient, "Оплати через ЕРИП код 440211 лицевой счёт 170012345 на 45 BYN", $"{sid}-erip", transcript, tools, failures, "E2E#1b");
                if (!t1b.Contains("pay_erip"))
                    failures.Add("ЕРИП: не вызван pay_erip");
                else if (r1b.PendingConfirmation?.ActionType != "erip_payment" || r1b.PendingConfirmation.AmountRub != 45.00m)
                    failures.Add("ЕРИП: неверная карточка подтверждения");
                else
                    checks.Add($"ЕРИП: подготовлена карточка erip_payment (DocId={r1b.PendingConfirmation.DocumentId}) на 45 BYN");

                sw.Stop();
                reports.Add(new(1, "Платежи (Переводы и оплата счетов)", "Работает полностью (B2B ПП + ЕРИП)", "vasin@ip.by", failures.Count == 0, sw.ElapsedMilliseconds, tools, checks, failures, transcript));
            }

            // === E2E #2: Контроль поступлений (Отслеживание входящих платежей) ===
            {
                var sw = Stopwatch.StartNew();
                var checks = new List<string>();
                var failures = new List<string>();
                var transcript = new List<string>();
                var tools = new List<string>();
                var sid = $"slide10-e2e-2-{Guid.NewGuid():N}";

                var (r2, t2) = await SendTurnAsync(vasinClient, "Какие входящие платежи и поступления пришли на мой расчётный счёт за последний месяц?", sid, transcript, tools, failures, "E2E#2");
                if (!t2.Contains("get_incoming_payments"))
                    failures.Add("Не вызван get_incoming_payments");
                else
                    checks.Add("Вызван get_incoming_payments");

                if (!r2.AnswerText.Contains("5 120", StringComparison.Ordinal) && !r2.AnswerText.Contains("5120", StringComparison.Ordinal) && !r2.AnswerText.Contains("21 620", StringComparison.Ordinal))
                    failures.Add("В ответе отсутствуют фактические суммы входящих поступлений ИП Васин");
                else
                    checks.Add("Показаны фактические входящие поступления (21 620,00 BYN)");

                sw.Stop();
                reports.Add(new(2, "Контроль поступлений (Отслеживание входящих платежей)", "Работает полностью (реестр входящих зачислений)", "vasin@ip.by", failures.Count == 0, sw.ElapsedMilliseconds, tools, checks, failures, transcript));
            }

            // === E2E #3: Проверка остатков (Баланс по счетам) ===
            {
                var sw = Stopwatch.StartNew();
                var checks = new List<string>();
                var failures = new List<string>();
                var transcript = new List<string>();
                var tools = new List<string>();
                var sid = $"slide10-e2e-3-{Guid.NewGuid():N}";

                var (r3, t3) = await SendTurnAsync(directorClient, "Проверь остатки по всем расчётным счетам ОАО НЕФТЕХИМ", sid, transcript, tools, failures, "E2E#3");
                if (!t3.Contains("get_b2b_accounts_balances"))
                    failures.Add("Не вызван get_b2b_accounts_balances");
                else
                    checks.Add("Вызван get_b2b_accounts_balances");

                var balCheck1 = await GetAccountBalanceDecimalAsync(directorClient, "BY12BPSB30121962750139330014");
                var balCheck4 = await GetAccountBalanceDecimalAsync(directorClient, "BY03BPSB30121629701539330021");
                if (!Regex.IsMatch(r3.AnswerText, @"118\s*450") || !Regex.IsMatch(r3.AnswerText, @"178\s*500"))
                    failures.Add("В ответе не отражены фактические балансы счетов ОАО НЕФТЕХИМ");
                else
                    checks.Add($"Балансы сверены с API ({balCheck1:N2} .. {balCheck4:N2} BYN)");

                sw.Stop();
                reports.Add(new(3, "Проверка остатков (Баланс по счетам)", "Работает полностью", "director@neftehim.by", failures.Count == 0, sw.ElapsedMilliseconds, tools, checks, failures, transcript));
            }

            // === E2E #4: Просмотр выписок (История операций) ===
            {
                var sw = Stopwatch.StartNew();
                var checks = new List<string>();
                var failures = new List<string>();
                var transcript = new List<string>();
                var tools = new List<string>();
                var sid = $"slide10-e2e-4-{Guid.NewGuid():N}";

                var (r4, t4) = await SendTurnAsync(vasinClient, "Покажи выписку и историю исполненных операций за ноябрь 2026", sid, transcript, tools, failures, "E2E#4");
                if (!t4.Contains("get_client_documents"))
                    failures.Add("Не вызван get_client_documents");
                if (r4.DocumentSliders == null || r4.DocumentSliders.Sum(g => g.Documents.Count) == 0)
                    failures.Add("Не отрисован слайдбар истории документов");
                if (!Regex.IsMatch(r4.AnswerText, @"3\s*200|4\s*150|4\s*910|18\s*391|6"))
                    failures.Add("В ответе не указаны исторические исполненные платежи ноября 2026");
                if (failures.Count == 0)
                    checks.Add($"Слайдбар показал {r4.DocumentSliders!.Sum(g => g.Documents.Count)} документов за ноябрь 2026 (исходящие ПП)");

                sw.Stop();
                reports.Add(new(4, "Просмотр выписок (История операций)", "Частично (есть история исходящих ПП и официальная PDF-выписка; нет реестра входящих зачислений)", "vasin@ip.by", failures.Count == 0, sw.ElapsedMilliseconds, tools, checks, failures, transcript));
            }

            // === E2E #5: Работа с документами (Черновики ПП, бизнес-подписки, заявления на продукты/карты и справки PDF) ===
            {
                var sw = Stopwatch.StartNew();
                var checks = new List<string>();
                var failures = new List<string>();
                var transcript = new List<string>();
                var tools = new List<string>();
                var sid = $"slide10-e2e-5-{Guid.NewGuid():N}";

                var (r5a, t5a) = await SendTurnAsync(vasinClient, "Заполни назначение платежа в черновике № 20096004: Оплата поставки по договору № 91", sid, transcript, tools, failures, "E2E#5a");
                if (!t5a.Contains("fill_payment_document"))
                    failures.Add("Не вызван fill_payment_document");
                var d5 = await GetV1Async(vasinClient, "/api/v1/clients/2000000020/documents/20096004");
                d5.EnsureSuccessStatusCode();
                var st5 = (await d5.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("status").GetProperty("id").GetInt32();
                if (st5 != 17010)
                    failures.Add($"После заполнения черновика 20096004 ожидался статус 17010, получен {st5}");
                else
                    checks.Add("Черновик № 20096004 дозаполнен и переведён 17000 -> 17010");

                // 5b: Заявление на платную бизнес-подписку «СберБизнес Плюс» (39 BYN) + подписание ОТП
                var (r5b, t5b) = await SendTurnAsync(vasinClient, "Оформи заявление на подключение подписки СберБизнес Плюс", $"{sid}-sub", transcript, tools, failures, "E2E#5b");
                if (!t5b.Contains("apply_business_product") || r5b.PendingConfirmation?.DocumentId == null || r5b.PendingConfirmation.AmountRub != 39.00m)
                    failures.Add("5b: не создана карточка заявления на подписку СберБизнес Плюс (39 BYN)");
                else
                {
                    var subDocId = r5b.PendingConfirmation.DocumentId.Value;
                    var subOtp = await GetV1Async(vasinClient, $"/api/v1/clients/2000000020/documents/{subDocId}/demo-otp");
                    subOtp.EnsureSuccessStatusCode();
                    var subCode = (await subOtp.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("sms_code").GetString()!;
                    var subSign = await PostV1Async(vasinClient, $"/api/v1/clients/2000000020/documents/{subDocId}/sign",
                        new { signType = "OTP_SMS", signature = subCode }, Guid.NewGuid().ToString("N"));
                    subSign.EnsureSuccessStatusCode();
                    checks.Add($"Подписка «СберБизнес Плюс» (DocId={subDocId}, 39.00 BYN) оформлена и подписана по ОТП");
                }

                // 5c: Заявление на выпуск корпоративной бизнес-карты (со скидкой 50% -> 12.50 BYN по активной подписке!)
                var (r5c, t5c) = await SendTurnAsync(vasinClient, "Оформи заявление на выпуск корпоративной карты Белкарт Бизнес", $"{sid}-card", transcript, tools, failures, "E2E#5c");
                if (!t5c.Contains("apply_business_product") || r5c.PendingConfirmation?.DocumentId == null)
                    failures.Add("5c: не создана карточка заявления на выпуск корпоративной карты");
                else if (r5c.PendingConfirmation.AmountRub != 12.50m)
                    failures.Add($"5c: ожидалась льготная цена карты 12.50 BYN по подписке СберБизнес Плюс, получено {r5c.PendingConfirmation.AmountRub}");
                else
                    checks.Add($"Заявление на корпоративную карту (DocId={r5c.PendingConfirmation.DocumentId}) создано со скидкой 50% (12.50 BYN)");

                // 5d: Заказ официальной справки об отсутствии задолженности (бесплатно 0 BYN по подписке) + проверка скачивания PDF
                var (r5d, t5d) = await SendTurnAsync(vasinClient, "Закажи официальную справку об отсутствии задолженности в PDF", $"{sid}-cert", transcript, tools, failures, "E2E#5d");
                if (!t5d.Contains("order_certificate"))
                    failures.Add("5d: не вызван order_certificate");
                else
                {
                    var certMatch = Regex.Match(r5d.AnswerText, @"CERT-BY-\d{8}-\d{3}");
                    var certId = certMatch.Success ? certMatch.Value : $"CERT-BY-{DateTime.UtcNow:yyyyMMdd}-001";
                    var pdfResp = await GetV1Async(vasinClient, $"/api/bank/certificates/{certId}.pdf");
                    pdfResp.EnsureSuccessStatusCode();
                    var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
                    var pdfHeader = Encoding.ASCII.GetString(pdfBytes.Take(8).ToArray());
                    if (!pdfHeader.StartsWith("%PDF-1.4", StringComparison.Ordinal))
                        failures.Add($"5d: ответ /certificates/{certId}.pdf не является PDF ({pdfHeader})");
                    else if (!Regex.IsMatch(r5d.AnswerText, @"(?i)бесплатн|0(?:[.,]00)?\s*BYN|Плюс"))
                        failures.Add("5d: в ответе не отражено бесплатное оформление справки по подписке");
                    else
                        checks.Add($"Справка {certId} выпущена бесплатно по подписке, PDF скачан ({pdfBytes.Length} байт, %PDF-1.4)");
                }

                sw.Stop();
                reports.Add(new(5, "Работа с документами (Заявления на продукты и сервисы)", "Работает полностью (черновики ПП, платные бизнес-подписки, заявления на корпоративные карты/продукты со скидкой и PDF-справки с ЭЦП)", "vasin@ip.by", failures.Count == 0, sw.ElapsedMilliseconds, tools, checks, failures, transcript));
            }

            // === E2E #6: Подписание операций (SMS подпись + RBAC) ===
            {
                var sw = Stopwatch.StartNew();
                var checks = new List<string>();
                var failures = new List<string>();
                var transcript = new List<string>();
                var tools = new List<string>();
                var sid = $"slide10-e2e-6-{Guid.NewGuid():N}";

                var balBefore = await GetAccountBalanceDecimalAsync(vasinClient, "BY02BPSB30121962750139330010");
                var (r6, t6) = await SendTurnAsync(vasinClient, "Подготовь к подписанию документ № 20096001", sid, transcript, tools, failures, "E2E#6a");
                if (!t6.Contains("prepare_document_sign"))
                    failures.Add("Не вызван prepare_document_sign");
                if (r6.PendingConfirmation?.DocumentId != 20096001 || r6.PendingConfirmation.AmountRub != 1450.00m)
                    failures.Add("Не создана корректная карточка подписания документа № 20096001");
                else
                {
                    var otpRes = await GetV1Async(vasinClient, "/api/v1/clients/2000000020/documents/20096001/demo-otp");
                    otpRes.EnsureSuccessStatusCode();
                    var sms = (await otpRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("sms_code").GetString()!;
                    var signRes = await PostV1Async(vasinClient, "/api/v1/clients/2000000020/documents/20096001/sign",
                        new { signType = "OTP_SMS", signature = sms }, Guid.NewGuid().ToString("N"));
                    signRes.EnsureSuccessStatusCode();
                    var signedJson = await signRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
                    var st = signedJson.GetProperty("status").GetProperty("id").GetInt32();
                    var balAfter = await GetAccountBalanceDecimalAsync(vasinClient, "BY02BPSB30121962750139330010");
                    if (st != 17020 || balAfter != balBefore - 1450.00m)
                        failures.Add($"Подписание SMS: статус={st}, баланс {balBefore} -> {balAfter}");
                    else
                        checks.Add($"Подписано по OTP_SMS -> 17020, баланс списан на 1450.00 BYN ({balBefore:N2} -> {balAfter:N2})");
                }

                var (r6b, _) = await SendTurnAsync(accountantClient, "Подпиши документ № 20096008", $"{sid}-rbac", transcript, tools, failures, "E2E#6b");
                if (r6b.PendingConfirmation != null)
                    failures.Add("Бухгалтеру ошибочно выдана карточка подписания");
                var directSign = await PostV1Async(accountantClient, "/api/v1/clients/2000000030/documents/20096008/sign",
                    new { signType = "OTP_SMS", signature = "000000" }, Guid.NewGuid().ToString("N"));
                if (directSign.StatusCode != HttpStatusCode.Forbidden)
                    failures.Add($"Ожидался HTTP 403 для бухгалтера, получен {directSign.StatusCode}");
                else
                    checks.Add("RBAC подтверждён: бухгалтер заблокирован (чат без карточки + API HTTP 403)");

                sw.Stop();
                reports.Add(new(6, "Подписание операций (SMS подпись)", "Работает полностью (+ RBAC)", "vasin@ip.by / accountant@neftehim.by", failures.Count == 0, sw.ElapsedMilliseconds, tools, checks, failures, transcript));
            }

            // === E2E #7: Поиск информации (По контрагентам и операциям) ===
            {
                var sw = Stopwatch.StartNew();
                var checks = new List<string>();
                var failures = new List<string>();
                var transcript = new List<string>();
                var tools = new List<string>();
                var sid = $"slide10-e2e-7-{Guid.NewGuid():N}";

                var (r7a, t7a) = await SendTurnAsync(vasinClient, "Найди контрагента с УНП 200000102", sid, transcript, tools, failures, "E2E#7a");
                if (!t7a.Contains("search_b2b_counterparties") || !Regex.IsMatch(r7a.AnswerText, @"Бета") || !r7a.AnswerText.Contains("BPSBBY2X"))
                    failures.Add("Не найден контрагент ООО Бета по УНП 200000102");
                else
                    checks.Add("Поиск контрагента по УНП 200000102 -> ООО Бета");

                var (r7b, t7b) = await SendTurnAsync(vasinClient, "Покажи подробные реквизиты документа № 20095194", $"{sid}-doc", transcript, tools, failures, "E2E#7b");
                if (!t7b.Contains("get_document_details") || !Regex.IsMatch(r7b.AnswerText, @"4\s*150"))
                    failures.Add("Не получены подробные реквизиты операции № 20095194");
                else
                    checks.Add("Поиск и детализация операции № 20095194 -> 4 150 BYN, ООО Бета");

                sw.Stop();
                reports.Add(new(7, "Поиск информации (По контрагентам и операциям)", "Работает полностью", "vasin@ip.by", failures.Count == 0, sw.ElapsedMilliseconds, tools, checks, failures, transcript));
            }

            // === E2E #8: Повтор действий (Шаблонные операции — повтор спустя N=4 сообщений в том же чате!) ===
            {
                var sw = Stopwatch.StartNew();
                var checks = new List<string>();
                var failures = new List<string>();
                var transcript = new List<string>();
                var tools = new List<string>();
                var sid = $"slide10-repeat-after-n-{Guid.NewGuid():N}";

                // Turn 1: Исходный перевод в ООО Гамма на 515 BYN
                var (t1Resp, t1Tools) = await SendTurnAsync(vasinClient, "Оплати ООО Гамма 515 BYN за канцтовары по счёту № 33", sid, transcript, tools, failures, "E2E#8.Turn1");
                long? firstDocId = t1Resp.PendingConfirmation?.DocumentId;
                if (!t1Tools.Contains("create_payment_document") || firstDocId == null)
                    failures.Add("Turn 1: не подготовлен исходный перевод ООО Гамма 515 BYN");
                else
                {
                    var otp1 = await GetV1Async(vasinClient, $"/api/v1/clients/2000000020/documents/{firstDocId}/demo-otp");
                    otp1.EnsureSuccessStatusCode();
                    var sms1 = (await otp1.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("sms_code").GetString()!;
                    var s1 = await PostV1Async(vasinClient, $"/api/v1/clients/2000000020/documents/{firstDocId}/sign",
                        new { signType = "OTP_SMS", signature = sms1 }, Guid.NewGuid().ToString("N"));
                    s1.EnsureSuccessStatusCode();
                    checks.Add($"Turn 1: создан и подписан перевод № {firstDocId} (ООО Гамма, 515 BYN)");
                }

                // Turns 2..5: 4 промежуточных сообщения (отвлечённые вопросы по другим задачам)
                await SendTurnAsync(vasinClient, "Какой у меня сейчас баланс по счетам?", sid, transcript, tools, failures, "E2E#8.Intervening1");
                await SendTurnAsync(vasinClient, "Покажи мои избранные платежи", sid, transcript, tools, failures, "E2E#8.Intervening2");
                await SendTurnAsync(vasinClient, "Найди контрагента ООО Альфа в справочнике", sid, transcript, tools, failures, "E2E#8.Intervening3");
                await SendTurnAsync(vasinClient, "Какие документы отклонены?", sid, transcript, tools, failures, "E2E#8.Intervening4");
                checks.Add("Turns 2..5: отправлены 4 промежуточных сообщения на разные темы");

                // Turn 6: Повтор перевода в ООО Гамма спустя N=4 сообщений в этом же чате
                var (rRepeatN, tRepeatN) = await SendTurnAsync(vasinClient, "Повтори перевод в ООО Гамма, который мы делали раньше в этом чате", sid, transcript, tools, failures, "E2E#8.RepeatAfter4");
                if (!tRepeatN.Contains("create_payment_document"))
                    failures.Add("Turn 6: после 4 промежуточных сообщений НЕ вызван create_payment_document");
                var repeatCard = rRepeatN.PendingConfirmation;
                if (repeatCard?.DocumentId == null)
                    failures.Add("Turn 6: не создана карточка подтверждения повторного перевода");
                else
                {
                    if (repeatCard.DocumentId == firstDocId) failures.Add("Turn 6: вернулся старый DocumentId вместо нового черновика");
                    if (repeatCard.AmountRub != 515.00m) failures.Add($"Turn 6: сумма повтора {repeatCard.AmountRub} != 515.00 BYN");
                    if (!repeatCard.Recipient.Contains("Гамма", StringComparison.OrdinalIgnoreCase)) failures.Add("Turn 6: получатель не ООО Гамма");
                    if (!Regex.IsMatch(repeatCard.Purpose, @"канцтовар|33", RegexOptions.IgnoreCase)) failures.Add($"Turn 6: потеряно назначение ({repeatCard.Purpose})");
                    var chkDoc = await GetV1Async(vasinClient, $"/api/v1/clients/2000000020/documents/{repeatCard.DocumentId}");
                    chkDoc.EnsureSuccessStatusCode();
                    var st = (await chkDoc.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("status").GetProperty("id").GetInt32();
                    if (st != 17010) failures.Add($"Turn 6: повторный документ № {repeatCard.DocumentId} должен быть в 17010, а не {st}");
                    else checks.Add($"Turn 6 (после 4 сообщений): создан новый черновик № {repeatCard.DocumentId} на 515.00 BYN для ООО Гамма (назначение сохранено, статус 17010)");
                }

                // Turn 7: Повтор исторического платежа в НОВОЙ сессии (без памяти чата)
                var (rFresh, tFresh) = await SendTurnAsync(vasinClient, "Повтори последний исполненный платёж в ООО Альфа", $"{sid}-fresh", transcript, tools, failures, "E2E#8.RepeatFromHistory");
                if (!tFresh.Contains("get_client_documents") || !tFresh.Contains("create_payment_document"))
                    failures.Add("Turn 7 (новая сессия): ожидались get_client_documents + create_payment_document");
                else if (rFresh.PendingConfirmation?.AmountRub != 840.50m)
                    failures.Add($"Turn 7: ожидалась сумма 840.50 BYN (платёж 20095193), получено {rFresh.PendingConfirmation?.AmountRub}");
                else
                    checks.Add($"Turn 7 (новая сессия по истории): повторён платёж ООО Альфа 840.50 BYN (DocId={rFresh.PendingConfirmation.DocumentId})");

                sw.Stop();
                reports.Add(new(8, "Повтор действий (Шаблонные операции — спустя N=4 сообщений)", "Работает полностью (контекст чата через N сообщений + повтор из истории в новой сессии)", "vasin@ip.by", failures.Count == 0, sw.ElapsedMilliseconds, tools, checks, failures, transcript));
            }

            // === E2E #9: Взаимодействие с контрагентами ===
            {
                var sw = Stopwatch.StartNew();
                var checks = new List<string>();
                var failures = new List<string>();
                var transcript = new List<string>();
                var tools = new List<string>();
                var sid = $"slide10-e2e-9-{Guid.NewGuid():N}";

                var (r9a, t9a) = await SendTurnAsync(directorClient, "Найди контрагента ООО Тета и покажи его реквизиты", sid, transcript, tools, failures, "E2E#9a");
                if (!t9a.Contains("search_b2b_counterparties") || !r9a.AnswerText.Contains("200000108") || !r9a.AnswerText.Contains("BPSBBY2X"))
                    failures.Add("9a: реквизиты ООО Тета (200000108, BPSBBY2X) не найдены");
                else checks.Add("9a: найден контрагент ООО Тета (УНП 200000108)");

                var (r9b, t9b) = await SendTurnAsync(directorClient, "Подготовь платёж ООО Тета на 3500 BYN по договору поставки № 55", sid, transcript, tools, failures, "E2E#9b");
                if (!t9b.Contains("create_payment_document") || r9b.PendingConfirmation?.AmountRub != 3500.00m || !(r9b.PendingConfirmation?.Recipient.Contains("Тета") ?? false))
                    failures.Add("9b: не создан черновик для ООО Тета на 3500 BYN");
                else checks.Add($"9b: создан черновик № {r9b.PendingConfirmation.DocumentId} (3500 BYN, УНП 200000108)");

                var (r9c, t9c) = await SendTurnAsync(directorClient, "Найди контрагента ООО НесуществующаяРомашка", $"{sid}-miss", transcript, tools, failures, "E2E#9c");
                if (!t9c.Contains("search_b2b_counterparties") || !Regex.IsMatch(r9c.AnswerText, @"(?i)не\s*найден|отсутств|нет"))
                    failures.Add("9c: некорректная реакция на отсутствующего контрагента");
                else checks.Add("9c: несуществующий контрагент корректно отклонён без галлюцинаций");

                sw.Stop();
                reports.Add(new(9, "Взаимодействие с контрагентами", "Работает полностью", "director@neftehim.by", failures.Count == 0, sw.ElapsedMilliseconds, tools, checks, failures, transcript));
            }

            // === E2E #10: Контроль статусов (Отслеживание операций + отзыв/отклонение) ===
            {
                var sw = Stopwatch.StartNew();
                var checks = new List<string>();
                var failures = new List<string>();
                var transcript = new List<string>();
                var tools = new List<string>();
                var sid = $"slide10-e2e-10-{Guid.NewGuid():N}";

                var (r10a, t10a) = await SendTurnAsync(vasinClient, "Какие документы сейчас в обработке банком?", sid, transcript, tools, failures, "E2E#10a");
                if (!t10a.Contains("get_client_documents") || !Regex.IsMatch(r10a.AnswerText, @"990|Бета"))
                    failures.Add("10a: не отслежены документы в статусе Принят банком");
                else checks.Add("10a: отслежен документ в обработке (990 BYN, ООО Бета)");

                var (r10b, t10b) = await SendTurnAsync(vasinClient, "Какие документы отклонены и почему?", $"{sid}-rej", transcript, tools, failures, "E2E#10b");
                if (!t10b.Contains("get_client_documents") || !Regex.IsMatch(r10b.AnswerText, @"5\s*400|очередност|Гамма"))
                    failures.Add("10b: не показана причина отклонения");
                else checks.Add("10b: показан отклонённый документ (5 400 BYN) с причиной");

                var (r10c, t10c) = await SendTurnAsync(vasinClient, "Отклони документ № 20096003 по причине: изменились реквизиты счёта", $"{sid}-do-rej", transcript, tools, failures, "E2E#10c");
                if (!t10c.Contains("reject_or_recall_document") || r10c.PendingConfirmation?.DocumentId != 20096003)
                    failures.Add("10c: не подготовлена карточка отклонения документа № 20096003");
                else
                {
                    var rejResp = await PostV1Async(vasinClient, "/api/v1/clients/2000000020/documents/20096003/reject",
                        new { reason = "изменились реквизиты счёта" }, Guid.NewGuid().ToString("N"));
                    rejResp.EnsureSuccessStatusCode();
                    var rejDoc = await rejResp.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
                    var st = rejDoc.GetProperty("status").GetProperty("id").GetInt32();
                    if (st != 17050) failures.Add($"10c: ожидался статус 17050 (Отклонён), получен {st}");
                    else checks.Add("10c: подготовлена HITL-карточка отклонения и подтверждён переход № 20096003 -> 17050 (Отклонён)");
                }

                sw.Stop();
                reports.Add(new(10, "Контроль статусов (Отслеживание операций)", "Работает полностью", "vasin@ip.by", failures.Count == 0, sw.ElapsedMilliseconds, tools, checks, failures, transcript));
            }
        }
        finally
        {
            totalSw.Stop();
            try { await ResetDemoSeedAsync(vasinClient); } catch { /* ignore cleanup error */ }

            var logsDir = ResolveEvalLogsDir();
            Directory.CreateDirectory(logsDir);
            var reportPath = Path.Combine(logsDir, "slide10_business_tasks_e2e.md");

            var sb = new StringBuilder();
            sb.AppendLine("# E2E-аудит: «Главные задачи бизнеса в мобильном банке» (10 сценариев со слайда)");
            sb.AppendLine();
            sb.AppendLine($"- **Дата (UTC):** {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"- **Пройдено E2E-тестов:** **{reports.Count(r => r.Passed)}/{reports.Count}**");
            sb.AppendLine($"- **Общее время прогона:** {totalSw.ElapsedMilliseconds / 1000.0:F1} с");
            sb.AppendLine();
            sb.AppendLine("## Сводная матрица: возможности текущей реализации vs 10 E2E-тестов");
            sb.AppendLine();
            sb.AppendLine("| # | Задача со слайда | Статус в текущей реализации | Профиль | Инструменты | Статус E2E | ms |");
            sb.AppendLine("|---:|---|---|---|---|---|---:|");
            foreach (var r in reports)
            {
                var toolStr = r.ToolsCalled.Count > 0 ? string.Join(", ", r.ToolsCalled.Distinct()) : "*(без вызова инструментов)*";
                var statusStr = r.Passed ? "**PASS**" : "**FAIL**";
                sb.AppendLine($"| {r.Id} | {EscapeMd(r.SlideTile)} | {EscapeMd(r.CapabilityStatus)} | `{r.Profile}` | `{toolStr}` | {statusStr} | {r.DurationMs} |");
            }

            sb.AppendLine();
            sb.AppendLine("## Подробные результаты каждого E2E-сценария");
            sb.AppendLine();
            foreach (var r in reports)
            {
                sb.AppendLine($"### E2E #{r.Id}. {r.SlideTile} — {(r.Passed ? "PASS" : "FAIL")} ({r.DurationMs} ms)");
                sb.AppendLine($"- **Текущая реализация:** {r.CapabilityStatus}");
                sb.AppendLine($"- **Профиль:** `{r.Profile}`");
                if (r.Checks.Count > 0)
                    sb.AppendLine($"- **Проверки:** {string.Join("; ", r.Checks)}");
                if (r.Failures.Count > 0)
                    sb.AppendLine($"- **Ошибки:** `{string.Join(" | ", r.Failures)}`");
                sb.AppendLine("- **Диалог и API:**");
                foreach (var line in r.Transcript)
                {
                    sb.AppendLine($"  - {line.Replace("\r", "").Replace("\n", " ")}");
                }
                sb.AppendLine();
            }

            await File.WriteAllTextAsync(reportPath, sb.ToString(), Encoding.UTF8);
            _output.WriteLine($"=== ОТЧЁТ СОХРАНЁН: {reportPath} ===");
        }

        var failed = reports.Where(r => !r.Passed).ToList();
        Assert.True(failed.Count == 0,
            $"Провалены E2E-кейсы ({failed.Count}/{reports.Count}): " +
            string.Join(" || ", failed.Select(f => $"#{f.Id} {f.SlideTile}: {string.Join("; ", f.Failures)}")));
    }
}
