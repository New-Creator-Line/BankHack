namespace TeaMate.Core.Banking;

public sealed partial class MockBankService
{
    private void SeedDefaultData()
    {
        // 1. Владелец ИП (полный доступ + право подписи)
        _clients[100001] = new BankClientProfile
        {
            ClientId = 100001,
            Role = "IP_Owner",
            FullName = "Смирнов Алексей Сергеевич",
            CompanyName = "ИП Смирнов А.С.",
            Inn = "770123456789",
            TaxRegime = "УСН 6% (Доходы)",
            SinglePaymentLimitRub = 1_500_000m,
            DailyPaymentLimitRub = 5_000_000m,
            HasFz152Consent = true,
            Permissions = ["accounts:read", "cards:read", "cards:freeze", "payments:prepare", "payments:confirm", "taxes:read"]
        };

        // 2. Бухгалтер ИП (может готовить черновики платежей до 150 000 ₽, но НЕ может подписывать/исполнять без владельца)
        _clients[100004] = new BankClientProfile
        {
            ClientId = 100004,
            Role = "Accountant",
            FullName = "Соколова Ольга Дмитриевна",
            CompanyName = "ИП Смирнов А.С.",
            Inn = "770123456789",
            TaxRegime = "УСН 6% (Доходы)",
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
            CompanyName = "ИП Петров Д.И.",
            Inn = "781234567890",
            TaxRegime = "УСН 6% (Доходы)",
            SinglePaymentLimitRub = 500_000m,
            DailyPaymentLimitRub = 1_000_000m,
            HasFz152Consent = true,
            Permissions = ["accounts:read", "cards:read", "cards:freeze", "payments:prepare", "payments:confirm", "taxes:read"]
        };

        // Счета ИП Смирнов (100001)
        _accounts.AddRange([
            new BankAccount
            {
                AccountRef = "acc_main",
                OwnerClientId = 100001,
                AccountNumber20 = "40802810400000123456",
                Title = "Основной расчётный счёт ИП",
                Balance = 485_200.00m,
                AccountType = "settlement"
            },
            new BankAccount
            {
                AccountRef = "acc_tax",
                OwnerClientId = 100001,
                AccountNumber20 = "40802810900000987654",
                Title = "Налоговая копилка (УСН)",
                Balance = 42_000.00m,
                AccountType = "tax_reserve"
            },
            new BankAccount
            {
                AccountRef = "acc_petrov_main",
                OwnerClientId = 200001,
                AccountNumber20 = "40802810100000777888",
                Title = "Основной расчётный счёт ИП Петров",
                Balance = 910_000.00m,
                AccountType = "settlement"
            }
        ]);

        // Корпоративные карты (строго без PAN/CVV!)
        _cards.AddRange([
            new BankCard
            {
                CardRef = "card_corp_1",
                OwnerClientId = 100001,
                AccountRef = "acc_main",
                Last4 = "4242",
                PaymentSystem = "МИР Бизнес",
                HolderLabel = "Основная бизнес-карта ИП",
                MonthlyLimitRub = 300_000m,
                SpentThisMonthRub = 64_500m,
                Status = "active"
            },
            new BankCard
            {
                CardRef = "card_corp_2",
                OwnerClientId = 100001,
                AccountRef = "acc_main",
                Last4 = "8819",
                PaymentSystem = "МИР Бизнес Виртуальная",
                HolderLabel = "Карта для рекламы и сервисов",
                MonthlyLimitRub = 150_000m,
                SpentThisMonthRub = 38_000m,
                Status = "active"
            }
        ]);

        // Контрагенты (включая высокорискового по 115-ФЗ)
        _counterparties.AddRange([
            new Counterparty
            {
                CounterpartyRef = "cp_romashka",
                Name = "ООО «Ромашка»",
                Inn = "7704567890",
                Bik = "044525225",
                AccountNumber20 = "40702810138000112233",
                Category = "Аренда офиса",
                RiskLevel115Fz = "green",
                RiskComment = "Проверенный контрагент, действующая компания более 5 лет"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_yandex",
                Name = "ООО «Яндекс»",
                Inn = "7736207543",
                Bik = "044525974",
                AccountNumber20 = "40702810500000445566",
                Category = "Маркетинг и реклама",
                RiskLevel115Fz = "green",
                RiskComment = "Крупный технологический контрагент"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_fns",
                Name = "Единый налоговый счёт (ФНС России)",
                Inn = "7727406020",
                Bik = "017003983",
                AccountNumber20 = "40102810445370000059",
                Category = "Налоги и взносы",
                RiskLevel115Fz = "green",
                RiskComment = "Бюджетный платёж ЕНС, комиссия 0%"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_stroy_opt",
                Name = "ООО «СтройОптСнаб»",
                Inn = "7721998877",
                Bik = "044525225",
                AccountNumber20 = "40702810700000334455",
                Category = "Закупка материалов",
                RiskLevel115Fz = "yellow",
                RiskComment = "Есть 1 открытое исполнительное производство, рекомендуется проверка закрывающих документов"
            },
            new Counterparty
            {
                CounterpartyRef = "cp_risk_shell",
                Name = "ООО «Однодневка Плюс»",
                Inn = "7799001122",
                Bik = "044525593",
                AccountNumber20 = "40702810999999888777",
                Category = "Прочие услуги",
                RiskLevel115Fz = "red",
                RiskComment = "Высокий риск по 115-ФЗ (массовый адрес, нулевая отчётность, признаки транзита)"
            }
        ]);

        // Транзакции за последние 45 дней
        var now = DateTime.UtcNow;
        _transactions.AddRange([
            new BankTransaction { TransactionId = "TX-9001", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "credit", Amount = 620_000m, Category = "Выручка от клиентов", CounterpartyName = "ООО «ТехноРитейл»", Purpose = "Оплата по договору разработки ПО №14", OccurredAtUtc = now.AddDays(-5) },
            new BankTransaction { TransactionId = "TX-9002", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "credit", Amount = 480_000m, Category = "Выручка от клиентов", CounterpartyName = "АО «АльфаЛогистик»", Purpose = "Оплата по счёту №89 за консалтинг", OccurredAtUtc = now.AddDays(-18) },
            new BankTransaction { TransactionId = "TX-9003", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "debit", Amount = 45_000m, Category = "Аренда офиса", CounterpartyName = "ООО «Ромашка»", Purpose = "Аренда офиса за прошлый месяц", OccurredAtUtc = now.AddDays(-25) },
            new BankTransaction { TransactionId = "TX-9004", OwnerClientId = 100001, AccountRef = "acc_main", CardRef = "card_corp_2", Direction = "debit", Amount = 38_000m, Category = "Маркетинг и реклама", CounterpartyName = "ООО «Яндекс»", Purpose = "Пополнение рекламного кабинета Яндекс.Директ", OccurredAtUtc = now.AddDays(-7) },
            new BankTransaction { TransactionId = "TX-9005", OwnerClientId = 100001, AccountRef = "acc_main", CardRef = "card_corp_1", Direction = "debit", Amount = 14_500m, Category = "Командировки и транспорт", CounterpartyName = "Авиасейлс Бизнес", Purpose = "Билет на деловую поездку", OccurredAtUtc = now.AddHours(-6) },
            new BankTransaction { TransactionId = "TX-9006", OwnerClientId = 100001, AccountRef = "acc_main", CardRef = "card_corp_1", Direction = "debit", Amount = 50_000m, Category = "Оборудование и ПО", CounterpartyName = "Selectel Cloud", Purpose = "Облачные серверы РФ (152-ФЗ)", OccurredAtUtc = now.AddDays(-12) },
            new BankTransaction { TransactionId = "TX-9007", OwnerClientId = 100001, AccountRef = "acc_main", Direction = "debit", Amount = 24_000m, Category = "Налоги и взносы", CounterpartyName = "ФНС России (ЕНС)", Purpose = "Авансовый платёж УСН", OccurredAtUtc = now.AddDays(-20) }
        ]);
    }
}
