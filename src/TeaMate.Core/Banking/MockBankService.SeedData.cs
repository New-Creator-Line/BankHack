namespace TeaMate.Core.Banking;

public sealed partial class MockBankService
{
    private void SeedDefaultData()
    {
        // 1. Владелец ИП РБ (полный доступ + право подписи 2FA / ЭЦП)
        _clients[100001] = new BankClientProfile
        {
            ClientId = 100001,
            Role = "IP_Owner",
            FullName = "Смирнов Алексей Сергеевич",
            CompanyName = "ИП Смирнов А.С. (УНП 193456789)",
            Inn = "193456789",
            TaxRegime = "УСН 6% (Налог при УСН РБ)",
            SinglePaymentLimitRub = 1_500_000m,
            DailyPaymentLimitRub = 5_000_000m,
            HasFz152Consent = true,
            Permissions = ["accounts:read", "cards:read", "cards:freeze", "payments:prepare", "payments:confirm", "taxes:read"]
        };

        // 2. Бухгалтер ИП (может готовить черновики платежей до 150 000 BYN, но НЕ может подписывать/исполнять без владельца)
        _clients[100004] = new BankClientProfile
        {
            ClientId = 100004,
            Role = "Accountant",
            FullName = "Соколова Ольга Дмитриевна",
            CompanyName = "ИП Смирнов А.С. (УНП 193456789)",
            Inn = "193456789",
            TaxRegime = "УСН 6% (Налог при УСН РБ)",
            SinglePaymentLimitRub = 150_000m,
            DailyPaymentLimitRub = 500_000m,
            HasFz152Consent = true,
            Permissions = ["accounts:read", "cards:read", "payments:prepare", "taxes:read"]
        };

        // 3. Другой независимый ИП (для демонстрации IDOR-изоляции)
        _clients[200001] = new BankClientProfile
        {
            ClientId = 200001,
            Role = "IP_Owner",
            FullName = "Петров Дмитрий Иванович",
            CompanyName = "ИП Петров Д.И. (УНП 192233445)",
            Inn = "192233445",
            TaxRegime = "УСН 6% (Налог при УСН РБ)",
            SinglePaymentLimitRub = 500_000m,
            DailyPaymentLimitRub = 1_000_000m,
            HasFz152Consent = true,
            Permissions = ["accounts:read", "cards:read", "cards:freeze", "payments:prepare", "payments:confirm", "taxes:read"]
        };

        // Счета ИП Смирнов (100001) — в BYN и USD
        _accounts.AddRange([
            new BankAccount
            {
                AccountRef = "acc_main",
                OwnerClientId = 100001,
                AccountNumber20 = "BY20ALFA30132A12345670003456",
                Title = "Основной расчётный счёт ИП",
                Currency = "BYN",
                Balance = 485_200.00m,
                AccountType = "settlement"
            },
            new BankAccount
            {
                AccountRef = "acc_tax",
                OwnerClientId = 100001,
                AccountNumber20 = "BY86BPSB30131B98765430007654",
                Title = "Налоговая копилка (УСН)",
                Currency = "BYN",
                Balance = 42_000.00m,
                AccountType = "tax_reserve"
            },
            new BankAccount
            {
                AccountRef = "acc_usd",
                OwnerClientId = 100001,
                AccountNumber20 = "BY54ALFA30132U55566670008401",
                Title = "Валютный счёт ИП (USD)",
                Currency = "USD",
                Balance = 12_500.00m,
                AccountType = "currency"
            },
            new BankAccount
            {
                AccountRef = "acc_petrov_main",
                OwnerClientId = 200001,
                AccountNumber20 = "BY11AKBB30130000007778880000",
                Title = "Основной расчётный счёт ИП Петров",
                Currency = "BYN",
                Balance = 910_000.00m,
                AccountType = "settlement"
            }
        ]);

        // Корпоративные и личные карты ИП
        _cards.AddRange([
            new BankCard
            {
                CardRef = "card_corp_1",
                OwnerClientId = 100001,
                AccountRef = "acc_main",
                Last4 = "4242",
                PanSha256 = BankCard.ComputePanHash("2202200012344242"),
                PaymentSystem = "Белкарт Бизнес",
                HolderLabel = "Основная бизнес-карта ИП",
                MonthlyLimitRub = 300_000m,
                SpentThisMonthRub = 64_500m,
                Status = "active",
                Limits = new() { ["atm"] = 15_000m, ["online"] = 50_000m, ["contactless"] = 10_000m, ["abroad"] = 20_000m }
            },
            new BankCard
            {
                CardRef = "card_corp_2",
                OwnerClientId = 100001,
                AccountRef = "acc_main",
                Last4 = "8819",
                PanSha256 = BankCard.ComputePanHash("2202200056788819"),
                PaymentSystem = "Visa Business Виртуальная",
                HolderLabel = "Карта для рекламы и личного дохода",
                MonthlyLimitRub = 150_000m,
                SpentThisMonthRub = 38_000m,
                Status = "active",
                Limits = new() { ["atm"] = 5_000m, ["online"] = 100_000m, ["contactless"] = 10_000m, ["abroad"] = 30_000m }
            }
        ]);

        // Привязанные подписки/сервисы (токены мерчантов на картах)
        _merchantTokens.AddRange([
            new MerchantSubscriptionToken { MerchantTokenId = "sub_yandex_go", CardRef = "card_corp_1", MerchantName = "Яндекс Go Бизнес (Такси)", Category = "Транспорт и такси", LastAmountByn = 28.50m, Status = "active" },
            new MerchantSubscriptionToken { MerchantTokenId = "sub_hoster_by", CardRef = "card_corp_2", MerchantName = "hoster.by Cloud", Category = "Хостинг и облака", LastAmountByn = 145.00m, Status = "active" },
            new MerchantSubscriptionToken { MerchantTokenId = "sub_a1_by", CardRef = "card_corp_1", MerchantName = "А1 Беларусь (Корпоративная связь)", Category = "Связь и интернет", LastAmountByn = 65.00m, Status = "active" }
        ]);

        // Автоплатежи ЕРИП
        _autopayments.AddRange([
            new AutopaymentRule { TemplateId = "auto_a1", OwnerClientId = 100001, ServiceCode = "440211", ServiceName = "Мобильная связь А1 (ЕРИП)", SourceAccountRef = "acc_main", ScheduleRule = "Ежемесячно, 5-го числа", MaxAmountByn = 100m, Status = "active" },
            new AutopaymentRule { TemplateId = "auto_beltelecom", OwnerClientId = 100001, ServiceCode = "432105", ServiceName = "Белтелеком (Интернет ByFly)", SourceAccountRef = "acc_main", ScheduleRule = "Ежемесячно, 10-го числа", MaxAmountByn = 120m, Status = "active" },
            new AutopaymentRule { TemplateId = "auto_fszn", OwnerClientId = 100001, ServiceCode = "03101", ServiceName = "Взносы ФСЗН ИП", SourceAccountRef = "acc_tax", ScheduleRule = "Ежеквартально, 20-го числа", MaxAmountByn = 1500m, Status = "active" }
        ]);

        // Контрагенты (включая высокорискового по комплаенсу / 115-ФЗ)
        _counterparties.AddRange([
            new Counterparty
            {
                CounterpartyRef = "cp_romashka",
                Name = "ООО «РомашкаБел»",
                Inn = "190456789",
                Bik = "ALFABY2X",
                AccountNumber20 = "BY45ALFA30122000001380112233",
                Category = "Аренда офиса",
                RiskLevel115Fz = "green",
                RiskComment = "Проверенный резидент РБ, действующая компания более 5 лет"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_yandex",
                Name = "ООО «ЯндексБел»",
                Inn = "193620754",
                Bik = "BPSBBY2X",
                AccountNumber20 = "BY77BPSB30121000005000445566",
                Category = "Маркетинг и реклама",
                RiskLevel115Fz = "green",
                RiskComment = "Крупный технологический контрагент"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_fns",
                Name = "ГУ МФ РБ по г. Минску (ИМНС / ФСЗН)",
                Inn = "100061548",
                Bik = "NBRBBY2X",
                AccountNumber20 = "BY04AKBB36029110100040000000",
                Category = "Налоги и взносы",
                RiskLevel115Fz = "green",
                RiskComment = "Бюджетный платёж в ИМНС РБ / ФСЗН, комиссия 0 BYN"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_stroy_opt",
                Name = "ООО «СтройОптСнаб»",
                Inn = "192199887",
                Bik = "ALFABY2X",
                AccountNumber20 = "BY12ALFA30122000007000334455",
                Category = "Закупка материалов",
                RiskLevel115Fz = "yellow",
                RiskComment = "Есть 1 открытое исполнительное производство, рекомендуется проверка ТТН и договоров"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_risk_shell",
                Name = "ООО «Однодневка Плюс»",
                Inn = "199900112",
                Bik = "SOMBBY2X",
                AccountNumber20 = "BY99SOMB30120000009999888777",
                Category = "Прочие услуги",
                RiskLevel115Fz = "red",
                RiskComment = "Высокий риск по финмониторингу (реестр лжепредпринимательских структур, признаки транзита)"
            }
        ]);

        // Транзакции за последние 45 дней (в BYN)
        var now = DateTime.UtcNow;
        _transactions.AddRange([
            new BankTransaction { TransactionId = "TX-9001", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "credit", Amount = 620_000m, Currency = "BYN", Category = "Выручка от клиентов", CounterpartyName = "ООО «ТехноРитейл Бел»", Purpose = "Оплата по договору разработки ПО №14", OccurredAtUtc = now.AddDays(-5) },
            new BankTransaction { TransactionId = "TX-9002", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "credit", Amount = 480_000m, Currency = "BYN", Category = "Выручка от клиентов", CounterpartyName = "ЗАО «АльфаЛогистик Минск»", Purpose = "Оплата по счёту №89 за консалтинг", OccurredAtUtc = now.AddDays(-18) },
            new BankTransaction { TransactionId = "TX-9003", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "debit", Amount = 45_000m, Currency = "BYN", Category = "Аренда офиса", CounterpartyName = "ООО «РомашкаБел»", Purpose = "Аренда офиса в Минске за прошлый месяц", OccurredAtUtc = now.AddDays(-25) },
            new BankTransaction { TransactionId = "TX-9004", OwnerClientId = 100001, AccountRef = "acc_main", CardRef = "card_corp_2", Direction = "debit", Amount = 38_000m, Currency = "BYN", Category = "Маркетинг и реклама", CounterpartyName = "ООО «ЯндексБел»", Purpose = "Пополнение рекламного кабинета Яндекс.Директ", OccurredAtUtc = now.AddDays(-7) },
            new BankTransaction { TransactionId = "TX-9005", OwnerClientId = 100001, AccountRef = "acc_main", CardRef = "card_corp_1", Direction = "debit", Amount = 14_500m, Currency = "BYN", Category = "Командировки и транспорт", CounterpartyName = "Яндекс Такси / Belavia Бизнес", Purpose = "Трансфер в аэропорт и деловая поездка (вчерашнее списание в такси, зафиксировано дублирующее удержание мерчанта)", OccurredAtUtc = now.AddDays(-1) },
            new BankTransaction { TransactionId = "TX-9006", OwnerClientId = 100001, AccountRef = "acc_main", CardRef = "card_corp_1", Direction = "debit", Amount = 50_000m, Currency = "BYN", Category = "Оборудование и ПО", CounterpartyName = "hoster.by Cloud", Purpose = "Облачные серверы РБ (Закон № 99-З)", OccurredAtUtc = now.AddDays(-12) },
            new BankTransaction { TransactionId = "TX-9007", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "debit", Amount = 24_000m, Currency = "BYN", Category = "Налоги и взносы", CounterpartyName = "ГУ МФ РБ (ИМНС г. Минска)", Purpose = "Авансовый платёж налога при УСН", OccurredAtUtc = now.AddDays(-20) }
        ]);
    }
}
