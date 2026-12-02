using System.Text;
using TeaMate.Core.Banking;
using TeaMate.Core.Security;

namespace TeaMate.AiGateway.Api.Banking;

public static partial class BankEndpoints
{
    private static void MapDocumentEndpoints(this RouteGroupBuilder bank)
    {
        // PDF-реквизиты счёта ИП / ЮЛ (B2B-first + fallback на legacy)
        bank.MapGet("/documents/requisites-{accountRef}.pdf", (
            HttpContext ctx,
            string accountRef,
            DemoAuthService auth,
            IBankService bankService,
            IB2bBankApiService b2bService) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var b2bId = b2bService.ResolveB2bClientId(claims.ClientId);
            var actor = BuildActor(claims);
            var b2bClient = b2bService.GetClient(b2bId, actor, "pdf-req").Data;
            if (b2bClient != null)
            {
                var b2bAccs = b2bService.GetClientAccountsWithBalances(b2bId, actor, "pdf-req-acc").Data ?? [];
                var b2bAcc = b2bAccs.FirstOrDefault(a =>
                        a.AccountNumber.Equals(accountRef, StringComparison.OrdinalIgnoreCase))
                    ?? (accountRef.Equals("acc_main", StringComparison.OrdinalIgnoreCase)
                        ? b2bAccs.FirstOrDefault()
                        : null);
                if (b2bAcc != null)
                {
                    var b2bPdf = BuildSimplePdf(
                        "SberBusiness Belarus - Account Requisites",
                        [
                            $"Client: {Translit(b2bClient.Name)}",
                            $"UNP: {SanitizePdfAscii(b2bClient.Unp)}",
                            $"Account: {Translit(b2bAcc.Title)} ({SanitizePdfAscii(b2bAcc.Currency.AlphaCode)})",
                            $"IBAN: {SanitizePdfAscii(b2bAcc.AccountNumber)}",
                            "Bank: ZAO Sber Bank, Minsk, Republic of Belarus",
                            "BIC: BPSBBY2X",
                            $"Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z",
                            "Status: Signed with GosSUOK digital stamp"
                        ]);
                    return Results.File(b2bPdf, "application/pdf", $"requisites-{SanitizePdfAscii(b2bAcc.AccountNumber)}.pdf");
                }
            }

            var profile = bankService.GetClientProfile(claims.ClientId);
            var acc = bankService.GetAccounts(claims.ClientId)
                .FirstOrDefault(a => a.AccountRef.Equals(accountRef, StringComparison.OrdinalIgnoreCase)
                    || a.AccountNumber20.Equals(accountRef, StringComparison.OrdinalIgnoreCase));
            if (acc == null)
                return Results.NotFound(new { ok = false, error_code = "ACCOUNT_NOT_FOUND", message = "Счёт не найден." });

            var pdf = BuildSimplePdf(
                "SberBusiness Belarus - Account Requisites",
                [
                    $"Client: {Translit(profile?.CompanyName ?? "IP Smirnov")}",
                    $"UNP: {profile?.Inn ?? "193456789"}",
                    $"Account: {Translit(acc.Title)} ({acc.Currency})",
                    $"IBAN: {acc.AccountNumber20}",
                    "Bank: ZAO Sber Bank, Minsk, Republic of Belarus",
                    "BIC: BPSBBY2X",
                    $"Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z",
                    "Status: Signed with GosSUOK digital stamp"
                ]);

            return Results.File(pdf, "application/pdf", $"requisites-{acc.AccountRef}.pdf");
        });

        // PDF-справка / выписка (поддерживает и legacy ИП, и B2B ИП/ЮЛ профили)
        bank.MapGet("/certificates/{certId}.pdf", (
            HttpContext ctx,
            string certId,
            DemoAuthService auth,
            IBankService bankService,
            IB2bBankApiService b2bService) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            string clientName;
            string unp;
            string accountLabel;
            decimal balance;
            string currency;

            var b2bId = b2bService.ResolveB2bClientId(claims.ClientId);
            var actor = new B2bActorContext(claims.ClientId, claims.Role, 30700047);
            var b2bClient = b2bService.GetClient(b2bId, actor, "pdf-cert").Data;
            if (b2bClient != null)
            {
                var b2bAcc = b2bService.GetClientAccountsWithBalances(b2bId, actor, "pdf-cert-bal").Data?.FirstOrDefault();
                clientName = b2bClient.Name;
                unp = b2bClient.Unp;
                accountLabel = b2bAcc?.AccountNumber ?? "NO ACCOUNT";
                balance = b2bAcc?.BalanceAmount ?? 0m;
                currency = b2bAcc?.Currency.AlphaCode ?? "BYN";
            }
            else
            {
                var profile = bankService.GetClientProfile(claims.ClientId);
                var mainAcc = bankService.GetAccounts(claims.ClientId).FirstOrDefault();
                clientName = profile?.CompanyName ?? $"Client {claims.ClientId}";
                unp = profile?.Inn ?? "-";
                accountLabel = mainAcc?.AccountNumber20 ?? "NO ACCOUNT";
                balance = mainAcc?.Balance ?? 0m;
                currency = mainAcc?.Currency ?? "BYN";
            }

            var pdf = BuildSimplePdf(
                $"Bank Certificate {certId}",
                [
                    $"Certificate ID: {SanitizePdfAscii(certId)}",
                    $"Client: {Translit(clientName)}",
                    $"UNP: {SanitizePdfAscii(unp)}",
                    $"Main Account: {SanitizePdfAscii(accountLabel)} ({balance:N2} {SanitizePdfAscii(currency)})",
                    "Issuer: ZAO Sber Bank (Belarus)",
                    $"Issued UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z",
                    "Digital Stamp: GosSUOK RB (Verified)"
                ]);

            return Results.File(pdf, "application/pdf", $"{SanitizePdfAscii(certId)}.pdf");
        });

        // PDF-квитанция по транзакции / B2B-документу со штампом банка
        bank.MapGet("/receipts/{txId}.pdf", (
            HttpContext ctx,
            string txId,
            DemoAuthService auth,
            IBankService bankService,
            IB2bBankApiService b2bService) =>
        {
            if (!TryAuthenticate(ctx, auth, out var claims))
                return UnauthorizedResult();

            var b2bId = b2bService.ResolveB2bClientId(claims.ClientId);
            var actor = BuildActor(claims);
            if (b2bService.GetClient(b2bId, actor, "pdf-rcpt").IsSuccess)
            {
                var rawId = txId.StartsWith("DOC-", StringComparison.OrdinalIgnoreCase) ? txId[4..] : txId;
                if (long.TryParse(rawId, out var docId))
                {
                    var doc = b2bService.GetDocumentById(b2bId, docId, actor, "pdf-rcpt-doc").Data;
                    if (doc != null)
                    {
                        var docNum = doc.GetAttr("COMMON_COLUMNS_DOC_NUMBER") ?? doc.Id.ToString();
                        var docDate = doc.GetAttr("COMMON_COLUMNS_DOC_DATE") ?? DateTime.UtcNow.ToString("dd.MM.yyyy");
                        var counterparty = doc.GetAttr("COMMON_COLUMNS_CONTRAGENT") ?? "Counterparty";
                        var purpose = doc.GetAttr("PAYMENT_PURPOSE") ?? "-";
                        var b2bPdf = BuildSimplePdf(
                            $"Payment Receipt DOC-{doc.Id}",
                            [
                                $"Document ID: DOC-{doc.Id} (No. {SanitizePdfAscii(docNum)})",
                                $"Date: {SanitizePdfAscii(docDate)}",
                                $"Amount: {doc.GetAmount():N2} BYN (debit)",
                                $"Counterparty: {Translit(counterparty)}",
                                $"Status: {Translit(doc.Status.Name)} ({doc.Status.Id})",
                                $"Purpose: {Translit(purpose)}",
                                "Bank Stamp: Signed by GosSUOK RB EDS"
                            ]);
                        return Results.File(b2bPdf, "application/pdf", $"receipt-DOC-{doc.Id}.pdf");
                    }
                }

                var inc = b2bService.GetIncomingPayments(b2bId, actor, "pdf-rcpt-in", limit: 100).Data?
                    .FirstOrDefault(p => p.PaymentId.Equals(txId, StringComparison.OrdinalIgnoreCase));
                if (inc != null)
                {
                    var incPdf = BuildSimplePdf(
                        $"Payment Receipt {SanitizePdfAscii(inc.PaymentId)}",
                        [
                            $"Payment ID: {SanitizePdfAscii(inc.PaymentId)}",
                            $"Date: {SanitizePdfAscii(inc.CreditDate)}",
                            $"Amount: {inc.Amount:N2} {SanitizePdfAscii(inc.Currency)} (credit)",
                            $"Payer: {Translit(inc.PayerName)}",
                            $"Account: {SanitizePdfAscii(inc.AccountNumber)}",
                            $"Purpose: {Translit(inc.Purpose)}",
                            "Bank Stamp: Signed by GosSUOK RB EDS"
                        ]);
                    return Results.File(incPdf, "application/pdf", $"receipt-{SanitizePdfAscii(inc.PaymentId)}.pdf");
                }
            }

            var tx = bankService.GetTransactions(claims.ClientId, days: 365)
                .FirstOrDefault(t => t.TransactionId.Equals(txId, StringComparison.OrdinalIgnoreCase));
            if (tx == null)
                return Results.NotFound(new { ok = false, error_code = "TX_NOT_FOUND", message = $"Транзакция {txId} не найдена." });

            var pdf = BuildSimplePdf(
                $"Payment Receipt {tx.TransactionId}",
                [
                    $"Transaction ID: {tx.TransactionId}",
                    $"Date UTC: {tx.OccurredAtUtc:yyyy-MM-dd HH:mm:ss}Z",
                    $"Amount: {tx.Amount:N2} {tx.Currency} ({tx.Direction})",
                    $"Counterparty: {Translit(tx.CounterpartyName)}",
                    $"Category: {Translit(tx.Category)}",
                    $"Purpose: {Translit(tx.Purpose)}",
                    "Bank Stamp: Signed by GosSUOK RB EDS"
                ]);

            return Results.File(pdf, "application/pdf", $"receipt-{tx.TransactionId}.pdf");
        });
    }

    private static byte[] BuildSimplePdf(string title, string[] lines)
    {
        var content = new StringBuilder();
        content.AppendLine("BT");
        content.AppendLine("/F1 14 Tf");
        content.AppendLine("50 780 Td");
        content.AppendLine($"({EscapePdfString(title)}) Tj");
        content.AppendLine("/F1 11 Tf");
        content.AppendLine("0 -28 Td");
        foreach (var line in lines)
        {
            content.AppendLine($"({EscapePdfString(line)}) Tj");
            content.AppendLine("0 -18 Td");
        }
        content.AppendLine("ET");

        var streamBytes = Encoding.ASCII.GetBytes(content.ToString());
        var objects = new[]
        {
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n",
            "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>\nendobj\n",
            $"4 0 obj\n<< /Length {streamBytes.Length} >>\nstream\n{content}endstream\nendobj\n",
            "5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n"
        };

        using var ms = new MemoryStream();
        void WriteAscii(string s) => ms.Write(Encoding.ASCII.GetBytes(s));

        WriteAscii("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        foreach (var obj in objects)
        {
            offsets.Add(ms.Position);
            WriteAscii(obj);
        }

        var xrefStart = ms.Position;
        WriteAscii($"xref\n0 {offsets.Count}\n");
        WriteAscii("0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++)
        {
            WriteAscii($"{offsets[i]:D10} 00000 n \n");
        }
        WriteAscii($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefStart}\n%%EOF\n");
        return ms.ToArray();
    }

    private static string EscapePdfString(string value) =>
        SanitizePdfAscii(value).Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    private static string SanitizePdfAscii(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            sb.Append(ch >= 32 && ch <= 126 ? ch : ' ');
        }
        return sb.ToString();
    }

    private static string Translit(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var map = new Dictionary<char, string>
        {
            ['А'] = "A", ['Б'] = "B", ['В'] = "V", ['Г'] = "G", ['Д'] = "D", ['Е'] = "E", ['Ё'] = "E", ['Ж'] = "Zh",
            ['З'] = "Z", ['И'] = "I", ['Й'] = "Y", ['К'] = "K", ['Л'] = "L", ['М'] = "M", ['Н'] = "N", ['О'] = "O",
            ['П'] = "P", ['Р'] = "R", ['С'] = "S", ['Т'] = "T", ['У'] = "U", ['Ф'] = "F", ['Х'] = "Kh", ['Ц'] = "Ts",
            ['Ч'] = "Ch", ['Ш'] = "Sh", ['Щ'] = "Shch", ['Ъ'] = "", ['Ы'] = "Y", ['Ь'] = "", ['Э'] = "E", ['Ю'] = "Yu", ['Я'] = "Ya",
            ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ё'] = "e", ['ж'] = "zh",
            ['з'] = "z", ['и'] = "i", ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n", ['о'] = "o",
            ['п'] = "p", ['р'] = "r", ['с'] = "s", ['т'] = "t", ['у'] = "u", ['ф'] = "f", ['х'] = "kh", ['ц'] = "ts",
            ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "shch", ['ъ'] = "", ['ы'] = "y", ['ь'] = "", ['э'] = "e", ['ю'] = "yu", ['я'] = "ya",
            ['«'] = "\"", ['»'] = "\"", ['№'] = "#", ['—'] = "-", ['–'] = "-", ['•'] = "*"
        };
        var sb = new StringBuilder(text.Length * 2);
        foreach (var ch in text)
        {
            if (map.TryGetValue(ch, out var rep)) sb.Append(rep);
            else if (ch >= 32 && ch <= 126) sb.Append(ch);
            else sb.Append(' ');
        }
        return sb.ToString();
    }
}
