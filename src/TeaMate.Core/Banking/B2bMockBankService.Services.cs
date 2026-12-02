using System.Globalization;

namespace TeaMate.Core.Banking;

public sealed partial class B2bMockBankService
{
    private const int MonthlyRiskChecksQuota = 30;

    private readonly List<B2bIncomingPayment> _incomingPayments = new();
    private readonly List<B2bCounterpartyRiskReport> _riskRegistry = new();
    private readonly Dictionary<long, int> _monthlyRiskChecksUsed = new();
    private readonly List<B2bBankMessage> _bankMessages = new();
    private readonly List<B2bAccountRestriction> _accountRestrictions = new();
    private int _nextMessageSeq = 100;

    private void ClearExtendedServicesData()
    {
        _incomingPayments.Clear();
        _riskRegistry.Clear();
        _monthlyRiskChecksUsed.Clear();
        _bankMessages.Clear();
        _accountRestrictions.Clear();
        _nextMessageSeq = 100;
    }

    private void SeedExtendedServicesData()
    {
        SeedIncomingPayments();
        SeedRiskRegistry();
        SeedBankMessages();
        SeedAccountRestrictions();
    }

    private void SeedIncomingPayments()
    {
        _incomingPayments.AddRange([
            // 2000000020 ИП Васин (4 поступления = 21 620.00 BYN)
            new B2bIncomingPayment
            {
                PaymentId = "IN-20261201-001",
                ClientId = 2000000020,
                AccountNumber = "BY02BPSB30121962750139330010",
                CreditDate = "01.12.2026",
                Amount = 5120.00m,
                Currency = "BYN",
                PayerName = "ООО СеверЛогистик",
                PayerUnp = "200000203",
                PayerAccount = "BY71BPSB30121962750139530000",
                PayerBank = "ОАО 'СБЕР БАНК' Г.МИНСК",
                Purpose = "Предоплата по договору № 51 за поставку продукции",
                DocReference = "INC202612010001",
                Status = "Зачислен"
            },
            new B2bIncomingPayment
            {
                PaymentId = "IN-20261128-002",
                ClientId = 2000000020,
                AccountNumber = "BY02BPSB30121962750139330010",
                CreditDate = "28.11.2026",
                Amount = 8450.00m,
                Currency = "BYN",
                PayerName = "ООО ВестаМаркет",
                PayerUnp = "200000201",
                PayerAccount = "BY49BPSB30121962750139510000",
                PayerBank = "ОАО 'СБЕР БАНК' Г.МИНСК",
                Purpose = "Оплата по договору поставки № 44 от 20.11.2026",
                DocReference = "INC202611280002",
                Status = "Зачислен"
            },
            new B2bIncomingPayment
            {
                PaymentId = "IN-20261122-003",
                ClientId = 2000000020,
                AccountNumber = "BY03BPSB30121692710539330020",
                CreditDate = "22.11.2026",
                Amount = 6200.00m,
                Currency = "BYN",
                PayerName = "ОАО БелРозница",
                PayerUnp = "200000202",
                PayerAccount = "BY60BPSB30121962750139520000",
                PayerBank = "ОАО 'АСБ Беларусбанк'",
                Purpose = "Оплата за партию товаров по счёту № 105",
                DocReference = "INC202611220003",
                Status = "Зачислен"
            },
            new B2bIncomingPayment
            {
                PaymentId = "IN-20261114-004",
                ClientId = 2000000020,
                AccountNumber = "BY02BPSB30121962750139330010",
                CreditDate = "14.11.2026",
                Amount = 1850.00m,
                Currency = "BYN",
                PayerName = "ООО Альфа",
                PayerUnp = "200000101",
                PayerAccount = "BY02BPSB30121962750139330000",
                PayerBank = "ОАО 'СБЕР БАНК' Г.МИНСК",
                Purpose = "Возврат переплаты по акту сверки № 12",
                DocReference = "INC202611140004",
                Status = "Зачислен"
            },

            // 2000000021 ИП Петров (2 поступления)
            new B2bIncomingPayment
            {
                PaymentId = "IN-20261126-005",
                ClientId = 2000000021,
                AccountNumber = "BY02BPSB30121962750139330011",
                CreditDate = "26.11.2026",
                Amount = 9400.00m,
                Currency = "BYN",
                PayerName = "ООО ВестаМаркет",
                PayerUnp = "200000201",
                PayerAccount = "BY49BPSB30121962750139510000",
                PayerBank = "ОАО 'СБЕР БАНК' Г.МИНСК",
                Purpose = "Оплата за поставку комплектующих по счёту № 78",
                DocReference = "INC202611260005",
                Status = "Зачислен"
            },
            new B2bIncomingPayment
            {
                PaymentId = "IN-20261119-006",
                ClientId = 2000000021,
                AccountNumber = "BY02BPSB30121962750139330011",
                CreditDate = "19.11.2026",
                Amount = 4100.00m,
                Currency = "BYN",
                PayerName = "ООО Альфа",
                PayerUnp = "200000101",
                PayerAccount = "BY02BPSB30121962750139330000",
                PayerBank = "ОАО 'СБЕР БАНК' Г.МИНСК",
                Purpose = "Оплата логистических услуг по договору № 15",
                DocReference = "INC202611190006",
                Status = "Зачислен"
            },

            // 2000000022 ИП Белый (1 поступление)
            new B2bIncomingPayment
            {
                PaymentId = "IN-20261115-007",
                ClientId = 2000000022,
                AccountNumber = "BY66BPSB30121962750139330012",
                CreditDate = "15.11.2026",
                Amount = 1250.00m,
                Currency = "BYN",
                PayerName = "ООО Эпсилон",
                PayerUnp = "200000105",
                PayerAccount = "BY53BPSB30121962750139370000",
                PayerBank = "ОАО 'СБЕР БАНК' Г.МИНСК",
                Purpose = "Оплата по счёту № 34 за доставку",
                DocReference = "INC202611150007",
                Status = "Зачислен"
            },

            // 2000000030 ОАО НЕФТЕХИМ (3 поступления)
            new B2bIncomingPayment
            {
                PaymentId = "IN-20261130-008",
                ClientId = 2000000030,
                AccountNumber = "BY12BPSB30121962750139330014",
                CreditDate = "30.11.2026",
                Amount = 48500.00m,
                Currency = "BYN",
                PayerName = "ОАО БелРозница",
                PayerUnp = "200000202",
                PayerAccount = "BY60BPSB30121962750139520000",
                PayerBank = "ОАО 'АСБ Беларусбанк'",
                Purpose = "Оплата за партию нефтехимии по контракту № 402",
                DocReference = "INC202611300008",
                Status = "Зачислен"
            },
            new B2bIncomingPayment
            {
                PaymentId = "IN-20261125-009",
                ClientId = 2000000030,
                AccountNumber = "BY97BPSB30121692710539330022",
                CreditDate = "25.11.2026",
                Amount = 31200.00m,
                Currency = "BYN",
                PayerName = "ООО СеверЛогистик",
                PayerUnp = "200000203",
                PayerAccount = "BY71BPSB30121962750139530000",
                PayerBank = "ОАО 'СБЕР БАНК' Г.МИНСК",
                Purpose = "Расчёты за промышленное сырьё по счёту № 189",
                DocReference = "INC202611250009",
                Status = "Зачислен"
            },
            new B2bIncomingPayment
            {
                PaymentId = "IN-20261118-010",
                ClientId = 2000000030,
                AccountNumber = "BY12BPSB30121962750139330014",
                CreditDate = "18.11.2026",
                Amount = 19750.00m,
                Currency = "BYN",
                PayerName = "ООО АСТРА",
                PayerUnp = "200000107",
                PayerAccount = "BY79BPSB30121962750139390000",
                PayerBank = "ОАО 'СБЕР БАНК' Г.МИНСК",
                Purpose = "Оплата по договору № 90 за химические компоненты",
                DocReference = "INC202611180010",
                Status = "Зачислен"
            }
        ]);
    }

    private void SeedRiskRegistry()
    {
        _riskRegistry.AddRange([
            RiskEntry("ООО Альфа", "200000101", "Действующее", "14.03.2018", "low", 94, 0m, 0, false,
                [], ["Более 8 лет в ЕГР РБ", "Отсутствует задолженность перед ИМНС и ФСЗН", "Исполнительные производства отсутствуют"],
                "Надёжный контрагент. Ограничений для оплаты и предоплаты не выявлено."),
            RiskEntry("ООО Бета", "200000102", "Действующее", "22.06.2019", "low", 89, 0m, 0, false,
                [], ["Более 7 лет работы", "Отсутствуют налоговые долги и требования АИС ИДО"],
                "Надёжный контрагент. Можно проводить расчёты в стандартном режиме."),
            RiskEntry("ООО Гамма", "200000103", "Действующее", "11.02.2023", "medium", 62, 420.00m, 1, false,
                ["Текущая задолженность перед ФСЗН 420,00 BYN", "1 активное приказное производство на небольшую сумму"],
                ["Действующий статус в ЕГР", "Находится по юридическому адресу"],
                "Средний уровень риска. Перед крупной предоплатой рекомендуется запросить акт сверки и подтверждение погашения долга."),
            RiskEntry("ООО Дельта", "200000104", "Действующее", "05.09.2020", "low", 86, 0m, 0, false,
                [], ["Стабильная история расчётов", "Задолженностей перед бюджетом нет"],
                "Надёжный контрагент."),
            RiskEntry("ООО Эпсилон", "200000105", "Действующее", "19.04.2024", "medium", 64, 0m, 1, false,
                ["Молодая компания (менее 3 лет)", "Зафиксировано 1 исполнительное производство по хозяйственному спору"],
                ["Действующий статус в ЕГР", "Нет задолженности перед ИМНС"],
                "Средний уровень риска. Рекомендуется оплата по факту поставки или поэтапная предоплата."),
            RiskEntry("ООО Дзета", "200000106", "Действующее", "08.08.2023", "medium", 60, 180.00m, 0, true,
                ["Имеется активное требование АИС ИДО на 180,00 BYN"],
                ["Действующий статус в ЕГР"],
                "Средний уровень риска. Уточните у поставщика статус расчётов до перечисления аванса."),
            RiskEntry("ООО АСТРА", "200000107", "Действующее", "12.01.2017", "low", 95, 0m, 0, false,
                [], ["Почти 10 лет на рынке", "Нулевая задолженность перед бюджетом", "Нет судебных претензий"],
                "Высокий уровень благонадёжности. Контрагент надёжен."),
            RiskEntry("ООО Тета", "200000108", "Действующее", "03.05.2016", "low", 92, 0m, 0, false,
                [], ["Устойчивая деятельность свыше 10 лет", "Долги и блокировки отсутствуют"],
                "Надёжный контрагент для расчётов любой суммы."),
            RiskEntry("ООО Каппа", "200000109", "Действующее", "29.10.2019", "low", 88, 0m, 0, false,
                [], ["Действующее предприятие без налоговых претензий"],
                "Надёжный контрагент."),
            RiskEntry("ООО Омикрон", "200000110", "Действующее", "17.07.2018", "low", 91, 0m, 0, false,
                [], ["Более 8 лет на рынке", "Нет исполнительных производств"],
                "Надёжный контрагент."),
            RiskEntry("ООО Сигма", "200000111", "Действующее", "04.04.2020", "low", 87, 0m, 0, false,
                [], ["Отсутствуют долги и требования АИС ИДО"],
                "Надёжный контрагент."),
            RiskEntry("ООО Лямбда", "200000112", "Действующее", "15.11.2021", "low", 85, 0m, 0, false,
                [], ["Действующее юридическое лицо без нарушений"],
                "Надёжный контрагент."),
            RiskEntry("УП БелТехСнаб", "200000113", "Действующее", "20.02.2015", "low", 93, 0m, 0, false,
                [], ["Устойчивое предприятие с 2015 года", "Долгов и арестов нет"],
                "Надёжный контрагент."),
            RiskEntry("ООО ЭнергоСбыт", "200000114", "Действующее", "10.06.2014", "low", 96, 0m, 0, false,
                [], ["Крупный стабильный поставщик", "Нулевой уровень риска"],
                "Надёжный контрагент."),
            RiskEntry("ООО ВестаМаркет", "200000201", "Действующее", "18.03.2020", "low", 88, 0m, 0, false,
                [], ["Регулярные расчёты", "Отсутствуют долги перед ИМНС и ФСЗН"],
                "Надёжный контрагент."),
            RiskEntry("ОАО БелРозница", "200000202", "Действующее", "09.09.2012", "low", 95, 0m, 0, false,
                [], ["Крупная торговая сеть, работает более 14 лет", "Долгов нет"],
                "Надёжный контрагент."),
            RiskEntry("ООО СеверЛогистик", "200000203", "Действующее", "25.05.2021", "low", 84, 0m, 0, false,
                [], ["Действующий перевозчик без задолженностей"],
                "Надёжный контрагент."),
            RiskEntry("ООО РискСтрой", "299000888", "В процессе ликвидации", "14.08.2022", "high", 24, 18450.00m, 4, true,
                [
                    "Находится в процессе ликвидации (запись в ЕГР)",
                    "Задолженность перед ИМНС: 18 450,00 BYN",
                    "4 активных исполнительных производства",
                    "Выставлены требования в АИС ИДО — риск принудительного списания"
                ],
                [],
                "Высокий риск. Настоятельно рекомендуется воздержаться от предоплаты и не перечислять средства до урегулирования задолженности."),
            RiskEntry("ООО ОднодневкаТрейд", "299000999", "Признаки рисковой активности", "01.10.2026", "high", 18, 9700.00m, 2, true,
                [
                    "Компания зарегистрирована менее 3 месяцев назад",
                    "Отсутствует по заявленному юридическому адресу",
                    "Транзитный характер операций по расчётному счёту",
                    "Задолженность перед бюджетом 9 700,00 BYN и активные требования АИС ИДО"
                ],
                [],
                "Критический риск. Платёж может быть приостановлен банком по линии финансового мониторинга.")
        ]);
    }

    private void SeedBankMessages()
    {
        _bankMessages.AddRange([
            // 2000000020 ИП Васин
            new B2bBankMessage
            {
                MessageId = "MSG-2026-001",
                ClientId = 2000000020,
                Direction = "incoming",
                Category = "compliance",
                Subject = "Запрос пояснений по поступлению от ООО ВестаМаркет",
                Body = "Просим до 05.12.2026 направить пояснение или скан договора № 44 от 20.11.2026 по входящему платежу на сумму 8 450,00 BYN.",
                SentDate = "29.11.2026",
                IsRead = false,
                RequiresReply = true,
                ReplyDeadline = "05.12.2026",
                SenderName = "Служба комплаенс ОАО «Сбер Банк»"
            },
            new B2bBankMessage
            {
                MessageId = "MSG-2026-002",
                ClientId = 2000000020,
                Direction = "incoming",
                Category = "tariff",
                Subject = "Специальные условия подписки «СберБизнес Плюс»",
                Body = "С подпиской «СберБизнес Плюс» официальные справки в PDF предоставляются бесплатно, а на выпуск корпоративных карт действует скидка 50%.",
                SentDate = "27.11.2026",
                IsRead = false,
                RequiresReply = false,
                SenderName = "Персональный менеджер бизнеса"
            },
            new B2bBankMessage
            {
                MessageId = "MSG-2026-003",
                ClientId = 2000000020,
                Direction = "incoming",
                Category = "notification",
                Subject = "Исполнение платёжного поручения № 2026106",
                Body = "Платёж контрагенту ООО Гамма на сумму 2 400,00 BYN успешно исполнен банком 25.11.2026.",
                SentDate = "25.11.2026",
                IsRead = true,
                RequiresReply = false,
                SenderName = "Операционный центр банка"
            },

            // 2000000022 ИП Белый
            new B2bBankMessage
            {
                MessageId = "MSG-2026-004",
                ClientId = 2000000022,
                Direction = "incoming",
                Category = "compliance",
                Subject = "Уведомление о требовании АИС ИДО от ИМНС",
                Body = "На ваш расчётный счёт поступило платёжное требование ИМНС по г. Бресту на сумму 350,00 BYN. Пополните счёт для своевременного погашения.",
                SentDate = "30.11.2026",
                IsRead = false,
                RequiresReply = false,
                SenderName = "Отдел расчётного обслуживания"
            },

            // 2000000030 ОАО НЕФТЕХИМ
            new B2bBankMessage
            {
                MessageId = "MSG-2026-005",
                ClientId = 2000000030,
                Direction = "incoming",
                Category = "request",
                Subject = "Плановое обновление анкеты бенефициарного владельца",
                Body = "В рамках ежегодного обновления сведений просим до 10.12.2026 подтвердить актуальность данных руководителя и бенефициарных владельцев ОАО НЕФТЕХИМ.",
                SentDate = "28.11.2026",
                IsRead = false,
                RequiresReply = true,
                ReplyDeadline = "10.12.2026",
                SenderName = "Управление корпоративного бизнеса"
            },
            new B2bBankMessage
            {
                MessageId = "MSG-2026-006",
                ClientId = 2000000030,
                Direction = "incoming",
                Category = "notification",
                Subject = "Напоминание о правиле второй подписи",
                Body = "Для платёжных поручений свыше 10 000,00 BYN по счетам ОАО НЕФТЕХИМ требуется подтверждение финансового директора (вторая подпись).",
                SentDate = "20.11.2026",
                IsRead = true,
                RequiresReply = false,
                SenderName = "Операционный центр банка"
            },

            // 2000000032 РУП Минскэнерго
            new B2bBankMessage
            {
                MessageId = "MSG-2026-007",
                ClientId = 2000000032,
                Direction = "incoming",
                Category = "compliance",
                Subject = "Уведомление о приостановлении операций по операционному счёту",
                Body = "По решению ИМНС по г. Минску от 27.11.2026 расходные операции по операционному счёту временно приостановлены до отзыва решения налоговым органом.",
                SentDate = "27.11.2026",
                IsRead = false,
                RequiresReply = true,
                ReplyDeadline = "04.12.2026",
                SenderName = "Отдел исполнения решений госорганов"
            }
        ]);
    }

    private void SeedAccountRestrictions()
    {
        _accountRestrictions.AddRange([
            // 2000000020 ИП Васин: частичное ограничение (требование АИС ИДО 640 BYN) на дополнительном счёте; основной счёт чист
            new B2bAccountRestriction
            {
                RestrictionId = "RST-2026-001",
                ClientId = 2000000020,
                AccountNumber = "BY03BPSB30121692710539330020",
                RestrictionType = "ais_ido_demand",
                RestrictionTypeLabel = "Платёжное требование АИС ИДО",
                Authority = "ФСЗН г. Минска",
                DocumentNumber = "ИДО-2026/4412",
                IssuedDate = "29.11.2026",
                BlockedAmountByn = 640.00m,
                IsFullDebitBlock = false,
                Status = "active",
                Reason = "Неоплаченный страховой взнос за III квартал 2026 года",
                ResolutionHint = "Сумма 640,00 BYN зарезервирована на дополнительном счёте; основной расчётный счёт работает без ограничений."
            },

            // 2000000022 ИП Белый: требование АИС ИДО / картотека 350 BYN при остатке 18 BYN
            new B2bAccountRestriction
            {
                RestrictionId = "RST-2026-002",
                ClientId = 2000000022,
                AccountNumber = "BY66BPSB30121962750139330012",
                RestrictionType = "ais_ido_demand",
                RestrictionTypeLabel = "Требование АИС ИДО (картотека)",
                Authority = "ИМНС по г. Бресту",
                DocumentNumber = "ИДО-2026/3190",
                IssuedDate = "30.11.2026",
                BlockedAmountByn = 350.00m,
                IsFullDebitBlock = false,
                Status = "active",
                Reason = "Задолженность по подоходному налогу (ожидает пополнения счёта)",
                ResolutionHint = "Пополните расчётный счёт на сумму от 332,00 BYN для погашения требования в АИС ИДО."
            },

            // 2000000030 ОАО НЕФТЕХИМ: только снятое историческое ограничение (активных нет)
            new B2bAccountRestriction
            {
                RestrictionId = "RST-2026-003",
                ClientId = 2000000030,
                AccountNumber = "BY12BPSB30121962750139330014",
                RestrictionType = "ais_ido_demand",
                RestrictionTypeLabel = "Платёжное требование АИС ИДО",
                Authority = "ИМНС по Витебской области",
                DocumentNumber = "ИДО-2026/1904",
                IssuedDate = "10.11.2026",
                BlockedAmountByn = 1200.00m,
                IsFullDebitBlock = false,
                Status = "resolved",
                Reason = "Уточнение авансового платежа по налогу (погашено 12.11.2026)",
                ResolutionHint = "Ограничение полностью снято."
            },

            // 2000000032 РУП Минскэнерго: полное приостановление расходных операций по операционному счёту
            new B2bAccountRestriction
            {
                RestrictionId = "RST-2026-004",
                ClientId = 2000000032,
                AccountNumber = "BY02BPSB30121865434563352010",
                RestrictionType = "tax_suspension",
                RestrictionTypeLabel = "Приостановление расходных операций ИМНС",
                Authority = "ИМНС по г. Минску",
                DocumentNumber = "РП-2026/884",
                IssuedDate = "27.11.2026",
                BlockedAmountByn = null,
                IsFullDebitBlock = true,
                Status = "active",
                Reason = "Непредставление уточнённой налоговой декларации по НДС",
                ResolutionHint = "Подайте уточнённую декларацию в ИМНС; после поступления электронного отзыва решения расходные операции будут разблокированы."
            }
        ]);
    }

    public B2bApiResult<IReadOnlyList<B2bIncomingPayment>> GetIncomingPayments(
        long clientId,
        B2bActorContext actor,
        string requestId,
        string? payer = null,
        string? dateFrom = null,
        string? dateTo = null,
        string? accountNumber = null,
        int limit = 20,
        int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/incoming-payments";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<IReadOnlyList<B2bIncomingPayment>>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Сервис входящих зачислений временно недоступен.", "get_incoming_payments");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<IReadOnlyList<B2bIncomingPayment>>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к поступлениям другого клиента.", "get_incoming_payments");

        var fromDate = TryParseIsoDate(dateFrom);
        var toDate = TryParseIsoDate(dateTo);

        lock (_sync)
        {
            if (!_clients.ContainsKey(clientId))
                return FailAudit<IReadOnlyList<B2bIncomingPayment>>(clientId, actor, requestId, path, 404, "CLIENT_NOT_FOUND", "Клиент не найден.", "get_incoming_payments");

            IEnumerable<B2bIncomingPayment> q = _incomingPayments.Where(p => p.ClientId == clientId);

            if (!string.IsNullOrWhiteSpace(accountNumber))
            {
                var accTrim = accountNumber.Trim();
                q = q.Where(p => string.Equals(p.AccountNumber, accTrim, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(payer))
            {
                var norm = NormalizeSearchText(payer);
                q = q.Where(p =>
                    NormalizeSearchText(p.PayerName).Contains(norm, StringComparison.OrdinalIgnoreCase) ||
                    p.PayerUnp.Contains(norm, StringComparison.OrdinalIgnoreCase));
            }

            if (fromDate.HasValue || toDate.HasValue)
            {
                q = q.Where(p =>
                {
                    if (!TryParseDocDate(p.CreditDate, out var dt)) return false;
                    if (fromDate.HasValue && dt < fromDate.Value) return false;
                    if (toDate.HasValue && dt > toDate.Value) return false;
                    return true;
                });
            }

            var list = q
                .OrderByDescending(p => TryParseDocDate(p.CreditDate, out var dt) ? dt : DateOnly.MinValue)
                .ThenByDescending(p => p.PaymentId, StringComparer.Ordinal)
                .Take(Math.Clamp(limit, 1, 100))
                .ToList();

            OkAudit(clientId, actor, requestId, path, 200, null, "get_incoming_payments", "n/a");
            return new B2bApiResult<IReadOnlyList<B2bIncomingPayment>>(true, 200, list);
        }
    }

    public B2bApiResult<B2bCounterpartyRiskReport> CheckCounterpartyRisk(
        long clientId,
        B2bActorContext actor,
        string requestId,
        string? query = null,
        string? unp = null,
        int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/counterparty-risk";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<B2bCounterpartyRiskReport>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Сервис проверки контрагентов временно недоступен.", "check_counterparty_risk");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<B2bCounterpartyRiskReport>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к проверкам другого клиента.", "check_counterparty_risk");

        lock (_sync)
        {
            if (!_clients.ContainsKey(clientId))
                return FailAudit<B2bCounterpartyRiskReport>(clientId, actor, requestId, path, 404, "CLIENT_NOT_FOUND", "Клиент не найден.", "check_counterparty_risk");

            var cleanUnp = unp?.Trim();
            var cleanQuery = NormalizeSearchText(query);

            B2bCounterpartyRiskReport? found = null;
            if (!string.IsNullOrWhiteSpace(cleanUnp))
            {
                found = _riskRegistry.FirstOrDefault(r => string.Equals(r.Unp, cleanUnp, StringComparison.OrdinalIgnoreCase));
            }
            if (found == null && !string.IsNullOrWhiteSpace(cleanQuery))
            {
                found = _riskRegistry.FirstOrDefault(r =>
                    string.Equals(r.Unp, cleanQuery, StringComparison.OrdinalIgnoreCase) ||
                    NormalizeSearchText(r.CounterpartyName).Contains(cleanQuery, StringComparison.OrdinalIgnoreCase));
            }

            if (found == null)
            {
                return FailAudit<B2bCounterpartyRiskReport>(clientId, actor, requestId, path, 404, "COUNTERPARTY_RISK_NOT_FOUND",
                    "Сведения о рисках по указанному контрагенту в реестре не найдены. Проверьте название или 9-значный УНП.", "check_counterparty_risk");
            }

            var used = _monthlyRiskChecksUsed.TryGetValue(clientId, out var u) ? u : 0;
            if (used >= MonthlyRiskChecksQuota)
            {
                return FailAudit<B2bCounterpartyRiskReport>(clientId, actor, requestId, path, 429, "RISK_QUOTA_EXCEEDED",
                    "Месячный лимит проверок контрагентов (30 запросов) исчерпан.", "check_counterparty_risk");
            }

            used++;
            _monthlyRiskChecksUsed[clientId] = used;
            var result = found with
            {
                Query = !string.IsNullOrWhiteSpace(cleanUnp) ? cleanUnp : (query ?? found.CounterpartyName),
                RemainingMonthlyChecks = MonthlyRiskChecksQuota - used
            };

            OkAudit(clientId, actor, requestId, path, 200, null, "check_counterparty_risk", "n/a");
            return new B2bApiResult<B2bCounterpartyRiskReport>(true, 200, result);
        }
    }

    public B2bApiResult<IReadOnlyList<B2bBankMessage>> GetBankCorrespondence(
        long clientId,
        B2bActorContext actor,
        string requestId,
        string? filter = null,
        string? topic = null,
        int limit = 20,
        int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/correspondence";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<IReadOnlyList<B2bBankMessage>>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Сервис переписки с банком временно недоступен.", "get_correspondence");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<IReadOnlyList<B2bBankMessage>>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к переписке другого клиента.", "get_correspondence");

        lock (_sync)
        {
            if (!_clients.ContainsKey(clientId))
                return FailAudit<IReadOnlyList<B2bBankMessage>>(clientId, actor, requestId, path, 404, "CLIENT_NOT_FOUND", "Клиент не найден.", "get_correspondence");

            IEnumerable<B2bBankMessage> q = _bankMessages.Where(m => m.ClientId == clientId);

            var normFilter = filter?.Trim().ToLowerInvariant();
            q = normFilter switch
            {
                "unread" => q.Where(m => !m.IsRead),
                "requires_reply" => q.Where(m => m.RequiresReply),
                "incoming" => q.Where(m => string.Equals(m.Direction, "incoming", StringComparison.OrdinalIgnoreCase)),
                "outgoing" => q.Where(m => string.Equals(m.Direction, "outgoing", StringComparison.OrdinalIgnoreCase)),
                _ => q
            };

            if (!string.IsNullOrWhiteSpace(topic))
            {
                var t = NormalizeSearchText(topic);
                q = q.Where(m =>
                    NormalizeSearchText(m.Subject).Contains(t, StringComparison.OrdinalIgnoreCase) ||
                    NormalizeSearchText(m.Body).Contains(t, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(m.Category, t, StringComparison.OrdinalIgnoreCase));
            }

            var list = q
                .OrderByDescending(m => TryParseDocDate(m.SentDate, out var dt) ? dt : DateOnly.MinValue)
                .ThenByDescending(m => m.MessageId, StringComparer.Ordinal)
                .Take(Math.Clamp(limit, 1, 100))
                .Select(m => m.Clone())
                .ToList();

            OkAudit(clientId, actor, requestId, path, 200, null, "get_correspondence", "n/a");
            return new B2bApiResult<IReadOnlyList<B2bBankMessage>>(true, 200, list);
        }
    }

    public B2bApiResult<B2bBankMessage> SendBankMessage(
        long clientId,
        SendB2bBankMessageRequest request,
        B2bActorContext actor,
        string requestId,
        int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/correspondence";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<B2bBankMessage>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Сервис отправки обращений в банк временно недоступен.", "send_correspondence");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<B2bBankMessage>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к переписке другого клиента.", "send_correspondence");

        if (string.IsNullOrWhiteSpace(request.Subject) || string.IsNullOrWhiteSpace(request.Body))
            return FailAudit<B2bBankMessage>(clientId, actor, requestId, path, 400, "SUBJECT_AND_BODY_REQUIRED", "Укажите тему и текст обращения в банк.", "send_correspondence");

        lock (_sync)
        {
            if (!_clients.TryGetValue(clientId, out var client))
                return FailAudit<B2bBankMessage>(clientId, actor, requestId, path, 404, "CLIENT_NOT_FOUND", "Клиент не найден.", "send_correspondence");

            if (!string.IsNullOrWhiteSpace(request.ReplyToMessageId))
            {
                var orig = _bankMessages.FirstOrDefault(m =>
                    m.ClientId == clientId &&
                    string.Equals(m.MessageId, request.ReplyToMessageId.Trim(), StringComparison.OrdinalIgnoreCase));
                if (orig != null)
                {
                    orig.IsRead = true;
                    orig.RequiresReply = false;
                }
            }

            var seq = ++_nextMessageSeq;
            var msg = new B2bBankMessage
            {
                MessageId = $"MSG-2026-{seq:D3}",
                ClientId = clientId,
                Direction = "outgoing",
                Category = string.IsNullOrWhiteSpace(request.Category) ? "inquiry" : request.Category.Trim().ToLowerInvariant(),
                Subject = request.Subject.Trim(),
                Body = request.Body.Trim(),
                SentDate = DateTime.UtcNow.AddHours(3).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                IsRead = true,
                RequiresReply = false,
                SenderName = $"{client.Name} ({actor.Role})"
            };

            _bankMessages.Add(msg);
            OkAudit(clientId, actor, requestId, path, 201, null, "send_correspondence", "confirmed");
            return new B2bApiResult<B2bBankMessage>(true, 201, msg.Clone());
        }
    }

    public B2bApiResult<IReadOnlyList<B2bAccountRestriction>> GetAccountRestrictions(
        long clientId,
        B2bActorContext actor,
        string requestId,
        string? accountNumber = null,
        bool includeResolved = false,
        int? simulatedError = null)
    {
        var path = $"/api/v1/clients/{clientId}/restrictions";
        if (simulatedError is 500 or 502 or 504)
            return FailAudit<IReadOnlyList<B2bAccountRestriction>>(clientId, actor, requestId, path, simulatedError.Value, "SIMULATED_ERROR", "Сервис проверки ограничений по счетам временно недоступен.", "get_restrictions");

        if (!CanAccessClient(actor.AuthClientId, clientId))
            return FailAudit<IReadOnlyList<B2bAccountRestriction>>(clientId, actor, requestId, path, 403, "FORBIDDEN", "Нет доступа к ограничениям другого клиента.", "get_restrictions");

        lock (_sync)
        {
            if (!_clients.ContainsKey(clientId))
                return FailAudit<IReadOnlyList<B2bAccountRestriction>>(clientId, actor, requestId, path, 404, "CLIENT_NOT_FOUND", "Клиент не найден.", "get_restrictions");

            IEnumerable<B2bAccountRestriction> q = _accountRestrictions.Where(r => r.ClientId == clientId);
            if (!includeResolved)
            {
                q = q.Where(r => string.Equals(r.Status, "active", StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(accountNumber))
            {
                var accTrim = accountNumber.Trim();
                q = q.Where(r => string.Equals(r.AccountNumber, accTrim, StringComparison.OrdinalIgnoreCase));
            }

            var list = q
                .OrderByDescending(r => string.Equals(r.Status, "active", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(r => TryParseDocDate(r.IssuedDate, out var dt) ? dt : DateOnly.MinValue)
                .ToList();

            OkAudit(clientId, actor, requestId, path, 200, null, "get_restrictions", "n/a");
            return new B2bApiResult<IReadOnlyList<B2bAccountRestriction>>(true, 200, list);
        }
    }

    private static B2bCounterpartyRiskReport RiskEntry(
        string name,
        string unp,
        string registryStatus,
        string regDate,
        string riskLevel,
        int score,
        decimal taxDebt,
        int cases,
        bool hasAisIdo,
        List<string> riskFactors,
        List<string> positiveFactors,
        string recommendation) =>
        new(
            Query: name,
            CounterpartyName: name,
            Unp: unp,
            RegistryStatus: registryStatus,
            RegistrationDate: regDate,
            RiskLevel: riskLevel,
            RiskLevelLabel: riskLevel switch
            {
                "high" => "Высокий риск",
                "medium" => "Средний риск",
                _ => "Низкий риск"
            },
            ReliabilityScore: score,
            TaxDebtByn: taxDebt,
            ActiveEnforcementCases: cases,
            HasAisIdoDemands: hasAisIdo,
            RiskFactors: riskFactors,
            PositiveFactors: positiveFactors,
            Recommendation: recommendation,
            RemainingMonthlyChecks: MonthlyRiskChecksQuota);
}
