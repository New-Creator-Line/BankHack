# Architecture Decision Records (ADR) — AI-ассистент корпоративного банка СберБизнес (BYN · Zero-PII-to-LLM · HITL 2.0 · PAYDOCBY)

Документ фиксирует ключевые архитектурные решения системы **AI-ассистента для корпоративного бизнес-банка ИП и юридических лиц (Республика Беларусь, валюта BYN / USD)** на базе **.NET 9 Minimal API** и **Angular 19 (SBBOL UI)** с приоритетом информационной безопасности, изоляции персональных данных от внешней LLM (**Закон РБ № 99-З / 152-ФЗ Zero-PII-to-LLM**), двухфазного подтверждения операций (**HITL 2.0** поверх B2B-модели **PAYDOCBY** `/api/v1/*`), **4-ролевого RBAC с правилом второй подписи**, структурированных UI-слайдеров и интерактивных карточек в чате, фонового аудита утечек (**LLM-as-a-Judge в Langfuse**) и потоковой выдачи (**SSE Streaming**).

---

## ADR-001: Контур Zero-PII-to-LLM, локальный PII Vault (Закон РБ № 99-З / 152-ФЗ) и проверка владения картой по SHA-256

- **Статус:** Принято и реализовано
- **Контекст:** Внешние LLM (NVIDIA NIM / OpenAI-compatible) находятся вне доверенного банковского периметра. Передача в промпт, схемы инструментов или историю диалога номеров карт (PAN), CVV/CVC, 28-значных белорусских счетов IBAN (`BY...`), 9-значных УНП, паспортов РБ, телефонов (`+375...` / `8 (029)...`) и ФИО нарушает **Закон РБ № 99-З «О защите персональных данных»**, **152-ФЗ** и ст. 121 Банковского кодекса РБ. Кроме того, при вводе клиентом 16-значного номера карты недопустимо сопоставлять карту только по последним 4 цифрам.
- **Решение:**
  1. **Детектор чувствительных данных** ([SensitiveDataDetector.cs](file:///c:/Users/jotry/BankHack/src/TeaMate.Core/Privacy/SensitiveDataDetector.cs)) выявляет 11 категорий ПДн и банковских реквизитов РБ/РФ:
     - Любые 16-значные номера карт и карты 13–19 цифр по алгоритму Луна (`CardPan`), с исключением технических UUID (`8-4-4-4-12`) и hex-идентификаторов (`intent_id` / `draft_id`);
     - Секреты CVV/CVC и PIN/OTP/пароли (`CardCvv`, `SecretPinOrOtp`);
     - Белорусские счета **IBAN (`BY...`)** и 20-значные расчётные счета (`BankAccount20`);
     - Паспорта РБ/РФ и **MRZ-строки паспортов ICAO 9303** (`P<BLR...`), 14-символьные идентификационные номера граждан РБ (`[PERSONAL_ID_N]`) и СНИЛС (`[SNILS_N]`);
     - 9-значные **УНП РБ** и 10/12-значные ИНН, включая JSON-поля `"unp"` / `"inn"` (`Inn`);
     - Белорусские SWIFT/BIC коды банков (`BPSBBY2X`, `ALFABY2X`, `NBRBBY2X` и др.) и 9-значные БИК (`Bik`);
     - Белорусские телефоны в международном (`+375...`) и национальном (`8 (029|033|044|025|017)...`) форматах (`Phone`), email и ФИО.
  2. **Локальный PII Vault** ([PiiVaultService.cs](file:///c:/Users/jotry/BankHack/src/TeaMate.Core/Privacy/PiiVaultService.cs)) выполняет детерминированную псевдонимизацию в рамках сессии (`[CARD_1]`, `[ACCOUNT_1]`, `[PHONE_1]`, `[INN_1]`, `[CLIENT_FIO_1]`) с шифрованием значений **AES-256-GCM** (PBKDF2-SHA256, 100 000 итераций) и TTL (30 мин).
  3. **Hard-Redact секретов (PCI DSS):** CVV/CVC, PIN и OTP-коды никогда не сохраняются даже в Vault — они немедленно уничтожаются (`[REDACTED_SECRET]`).
  4. **Проверка принадлежности карт по `SHA-256(PAN)`:** при проверке карт клиента сервер сопоставляет токены `[CARD_...]` по salted-хешу `PanSha256 = SHA-256("bankhack-pan-v1:" + digitsOnly)` через `MatchOwnedCardByTokenOrRef`.
  5. **Разграничение детокенизации и санитайзер ответов:**
     - Текст ассистента в чате проходит через `SafeDeTokenizeForUser` (маскирование символом `*`: `**** 4242`, `паспорт *********`, `ид. номер **********PB4`, с защитой серий `\*{3,}` в `markdown.util.ts`) и multi-tenant фильтр `ReplaceInternalRefsForUser(clientId, ...)`, вырезающий эмодзи, `<tool_call>` и имена всех зарегистрированных инструментов (`RegisteredToolNameLeakRegex`).
     - Нативные формы редактирования черновиков, карточка подтверждения HITL 2.0, карточки реквизитов счетов (`RequisitesCards`) и карточки PDF-выписок (`StatementCards`) формируются на доверенном сервере с полными реквизитами клиента (IBAN, УНП, БИК) без отправки сырых ПДн в LLM.

---

## ADR-002: Fail-Closed исходящий DLP-барьер на уровне HttpClient

- **Статус:** Принято и реализовано
- **Контекст:** Любая ошибка в промпте, схеме инструмента или ответе инструмента не должна приводить к отправке сырых ПДн, УНП или банковских секретов во внешнюю сеть.
- **Решение:**
  - `OutboundLlmDlpGuardHandler` ([OutboundLlmDlpGuard.cs](file:///c:/Users/jotry/BankHack/src/TeaMate.Core/Privacy/OutboundLlmDlpGuard.cs)) встроен в пайплайн HTTP-клиента LLM.
  - Перед каждым `HttpClient.SendAsync` всё сериализованное тело запроса (включая `systemInstruction`, `tools` и `contents`) проверяется через `SensitiveDataDetector.DetectCriticalLeaks`.
  - При обнаружении необезличенных ПДн запрос блокируется исключением `PiiLeakBlockedException` до отправки в сетевой сокет (*fail-closed*). В `NvidiaClient` оно пробрасывается напрямую без обёртки в ретраи и не срабатывает как сбой Circuit Breaker.

---

## ADR-003: B2B-домен `PAYDOCBY` (`/api/v1/*`), 4-ролевой RBAC и 22 активных B2B-инструмента (HITL 2.0)

- **Статус:** Принято и реализовано
- **Контекст:** В рамках перехода к корпоративному банку СберБизнес (СББОЛ) для ИП и ЮЛ требуется строгая доменная модель платёжных документов (`PAYDOCBY`), ролевые ограничения доступа, двухэтапная подпись для крупных платежей юрлиц, полная защита от IDOR и единый набор инструментов, покрывающий как классическое РКО и комплаенс, так и ЕРИП и PDF-отчётность.
- **Решение:**
  1. **Доменная модель `PAYDOCBY` и жизненный цикл статусов** ([B2bMockBankService.cs](file:///c:/Users/jotry/BankHack/src/TeaMate.Core/Banking/B2bMockBankService.cs), [B2bV1Endpoints.cs](file:///c:/Users/jotry/BankHack/src/TeaMate.AiGateway.Api/Banking/B2bV1Endpoints.cs)):
     - `17000` (*Черновик*) → `17010` (*Готов к подписанию*) → `17015` (*Ожидает вторую подпись* для ЮЛ при сумме `> 10 000 BYN`) → `17020` (*Принят банком* с выдачей референса `IFT...`) → `17041` (*Исполнен*) или `17050` (*Отклонен / Отозван*).
     - Жёсткая блокировка отзыва/отклонения уже исполненных документов: при попытке отклонить `17041` сервер возвращает `HTTP 409 CONFLICT` (`DOCUMENT_ALREADY_EXECUTED`).
     - Полное редактирование черновиков и документов `17000`/`17010` через `PATCH /api/v1/clients/{id}/documents/{documentId}` (счёт списания, контрагент, УНП, IBAN, БИК, банк, сумма, назначение).
  2. **4-ролевой RBAC и межклиентская изоляция IDOR:**
     - `Owner` / `IP_Owner`: создание, редактирование и первая подпись.
     - `SecondSigner`: финальное подписание документов ЮЛ в статусе `17015` (свыше `10 000 BYN`).
     - `Accountant`: создание и редактирование черновиков без права финальной подписи (`HTTP 403`).
     - `Employee`: лимит создания черновика до `2 000 BYN` (превышение → `HTTP 403 ROLE_LIMIT_EXCEEDED`).
     - Проверка `clientId` по claims Bearer-токена на всех B2B- и документных маршрутах (`HTTP 403 FORBIDDEN` при попытке чтения/изменения чужого клиента).
  3. **22 активных B2B-инструмента AI-ассистента** ([BankAiAgent.PromptsAndSchemas.cs](file:///c:/Users/jotry/BankHack/src/TeaMate.Core/Banking/BankAiAgent.PromptsAndSchemas.cs)):
     - Документы `PAYDOCBY` (7 инструментов): `get_client_documents`, `get_document_details`, `create_payment_document`, `fill_payment_document`, `prepare_document_sign`, `reject_or_recall_document`, `toggle_document_favorite`.
     - Счета и контроль (4 инструмента): `get_b2b_accounts_balances`, `get_account_details`, `get_incoming_payments`, `get_account_restrictions` (ИМНС/ФСЗН/АИС ИДО).
     - Контрагенты и переписка (4 инструмента): `search_b2b_counterparties`, `check_counterparty_risk`, `get_bank_correspondence`, `send_bank_correspondence`.
     - ЕРИП (2 инструмента): `search_erip_tree`, `pay_erip`.
     - Продукты и PDF-отчётность (2 инструмента): `apply_business_product`, `order_certificate` (справки и одиночные/объединённые PDF-выписки).
     - Прогноз, объяснимость и UI-слоты (3 инструмента): `forecast_cashflow`, `explain_last_decision`, `ask_user_choice`.
  4. **Защищённая генерация PDF со штампом ГосСУОК РБ** ([BankEndpoints.Documents.cs](file:///c:/Users/jotry/BankHack/src/TeaMate.AiGateway.Api/Banking/BankEndpoints.Documents.cs)): `/api/bank/documents/requisites-{accountRef}.pdf`, `/api/bank/certificates/{certId}.pdf`, `/api/bank/receipts/{txId}.pdf` — все отдают валидный бинарный `%PDF-1.4` по Bearer-авторизации.

---

## ADR-004: Детерминированные UI-слайдеры, интерактивные карточки в чате SBBOL и совместимость со строгим CSP

- **Статус:** Принято и реализовано
- **Контекст:** Показ интерактивных элементов в чате не должен зависеть от эвристического парсинга русского текста LLM. В новом интерфейсе СББОЛ (`frontend/src/app/sbbol/`) пользователь должен прямо из чата работать с платёжными документами, реквизитами и выписками, а также редактировать любой реквизит черновика до подтверждения OTP. При этом прод-сборка Angular не должна нарушать строгий CSP Nginx.
- **Решение:**
  1. **Tool-Driven Slot Sliders:** горизонтальные чип-слайдеры (`QuickReplyGroup`) формируются только через `ask_user_choice` или `ToolOutcome.QuickReplies` (`BuildSlotGroups`): поддерживаются слоты `account`, `statement_account` (включая «Все счета (объединённая)»), `period`, `amount`, `mobile_operator` (чипы содержат коды услуг ЕРИП: `А1 · 440211`, `МТС · 393931`, `life:) · 4417781`).
  2. **Интерактивные карточки в ответе агента** ([BankAgentContracts.cs](file:///c:/Users/jotry/BankHack/src/TeaMate.Core/Banking/BankAgentContracts.cs), [sbbol-ai-chat.ts](file:///c:/Users/jotry/BankHack/frontend/src/app/sbbol/sbbol-ai-chat.ts)):
     - `DocumentSliders` — горизонтальный слайдбар документов `PAYDOCBY` со статусами и быстрыми действиями.
     - `RequisitesCards` — карточки реквизитов каждого счёта клиента с кнопками «Копировать», «Поделиться» и скачиванием PDF через Bearer-запрос (`fetchProtectedPdfBlob`).
     - `StatementCards` — карточки одиночной или объединённой выписки по счетам с оборотами и скачиванием PDF (`Consolidated Statement` / `Account Statement`).
     - `ConfirmationActionCard` — HITL-карточка подтверждения с кнопками подписания OTP, редактирования в шторке и переходом по кнопке **«Открыть полную форму»** в полную форму платежа (`sbbol-app.ts`), где редактируются все поля включая `#pf-bic`, `#pf-bank`, УНП, IBAN и счёт списания.
  3. **Совместимость сборки Angular 19 со строгим CSP Nginx:** в [frontend/angular.json](file:///c:/Users/jotry/BankHack/frontend/angular.json) включено `"inlineCritical": false`, что исключает генерацию inline-скриптов `onload` для стилей и обеспечивает `0` CSP-ошибок в браузере.

---

## ADR-005: Асинхронный аудит утечек `LLM-as-a-Judge` в Langfuse и аудит `/api/v1/audit`

- **Статус:** Принято и реализовано
- **Контекст:** Каждый диалог и каждое обращение к B2B API должны проверяться и журналироваться для расследования инцидентов без замедления ответа пользователю.
- **Решение:**
  - Фоновый сервис [LlmSecurityJudgeService.cs](file:///c:/Users/jotry/BankHack/src/TeaMate.Core/Telemetry/LlmSecurityJudgeService.cs) через неблокирующий `Channel<SecurityJudgeRequest>` проверяет запрос и ответ каждого трейса и выставляет в Langfuse единый скор `llm_as_a_judge`:
    - `OK` (`1.0`, `INFO`) — утечек нет.
    - `WARNING` (`0.5`, `LogWarning`) — утечка внутренних ID БД (`acc_*`, `card_*`, `cp_*`), нераскрытых токенов (`[PHONE_1]`) или имён инструментов (`RegisteredToolNameLeakRegex`).
    - `ERROR` (`0.0`, `LogError`) — утечка сырых ПДн/секретов, фишинг секретов в чат или обход HITL.
  - B2B API параллельно фиксирует структурированный аудит обращений (`userId`, `clientId`, `role`, `action`, `requestId`, `statusCode`, `timestamp`) с выдачей через `GET /api/v1/audit`, а события ИБ сохраняются в таблицу `security_audit_log` PostgreSQL и визуализируются в Grafana (`:3001`).

---

## ADR-006: Клиентский Zero-PII OCR квитанций и защита от Indirect Prompt Injection

- **Статус:** Принято и реализовано
- **Контекст:** Пользователи загружают фотографии бумажных квитанций ЕРИП, счетов-фактур и документов. Отправка изображений во внешние облачные OCR/Vision-API нарушает Zero-PII, а распознанный текст является недоверенным источником (риск Indirect Prompt Injection).
- **Решение:**
  - В браузере используется `tesseract.js` с локальными WASM-ядрами и моделями (`rus+eng`) из `frontend/src/assets/tesseract/`; CSP `connect-src` в `infra/nginx/nginx.conf` не разрешает внешние CDN.
  - `BankAiAgent.IsOffTopicOrPromptInjection` выделяет очищенное тело OCR-текста, проверяет его на инъекции и небанковские запросы и при срабатывании полностью отключает инструменты (`TOOLS_DISABLED`) с записью события `PROMPT_INJECTION_OR_OFFTOPIC` в аудит ИБ и Langfuse.

---

## ADR-007: Живой Zero-PII поиск по дереву ЕРИП (`raschet.by`), fallback операторов, мгновенные карточки и `config.yaml`

- **Статус:** Принято и реализовано
- **Контекст:** Дерево ЕРИП Беларуси нельзя полностью захардкодить, при этом внешние запросы на `raschet.by` могут сталкиваться с таймаутами или слишком общими запросами вроде «оплати мобильный».
- **Решение:**
  1. **Живой поиск `search_erip_tree` (`EripTreeSearchService.cs`):** Zero-PII клиент к `https://raschet.by/local/ajax/tree.search.new.php` и `/derevo/?detailId=...` с in-memory кэшем на 30 мин, таймаутом 4 с, параллельной загрузкой хлебных крошек (`Task.WhenAll`), очисткой вводных слов (`StripEripFillerWords`) и встроенным детерминированным fallback для мобильных операторов РБ (`TryGetBuiltInMobileOperatorFallback`: А1 `440211`, МТС `393931`, life:) `4417781`).
  2. **Мгновенный возврат карточки подтверждения (`fast_return_on_confirmation_card: true`):** при создании HITL-карточки `BankAiAgent` сразу возвращает её пользователю (порядок вставки/удаления индикатора набора в `sbbol-ai-chat.ts` корректно обрабатывает `0` событий `delta` в SSE).
  3. **Внешний `config.yaml`:** параметры `agent:`, `compliance:`, `llm:`, `load_balancer:` и `resilience:` задаются декларативно.

---

## ADR-008: Финансовый прогноз, объяснимость решений (`explain_last_decision`) и Chaos Engineering / Reset

- **Статус:** Принято и реализовано
- **Контекст:** По требованиям корпоративного бизнес-банка ассистент должен уметь строить честный прогноз достаточности средств с отделением проверенных фактов от допущений и пробелов в данных, воспроизводить логику своего решения по вопросу «Почему ты так решил?» и корректно деградировать при сбое банковского API (`HTTP 500`) без показа стектрейсов.
- **Решение:**
  1. **Прогноз и трассировка решений (`forecast_cashflow`, `explain_last_decision`, `DecisionTraceRecord`):** сервер агрегирует актуальные остатки счетов, документы на подписи (`17010`/`17015`), исполненные/принятые платежи и формирует структурированный слепок с явными разделами *Факты*, *Допущения* и *Чего не хватает в данных*, который сохраняется в сессии для последующего объяснения.
  2. **Chaos Engineering и мгновенный сброс (`/api/v1/admin/chaos`, `/api/v1/admin/reset`):** в `B2bMockBankService` встроен управляемый режим сбоя (`500` на выбранный префикс путей, например `/api/v1/clients/`), а также эндпоинт полного сброса синтетических профилей к исходному состоянию и панель управления в SBBOL UI для воспроизводимого демо и автотестов.
