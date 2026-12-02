# BankHack — AI-ассистент корпоративного банка СберБизнес (Беларусь BYN · Zero-PII-to-LLM · HITL 2.0 · PAYDOCBY)

Веб-приложение и API белорусского корпоративного/бизнес-банка для ИП и юридических лиц в стиле **СберБизнес (СББОЛ)** (**Angular 19** + **.NET 9 Minimal API**) со встроенным **Multi-Step AI-ассистентом (22 активных B2B-инструмента)**, доменной моделью платёжных документов **PAYDOCBY** (`/api/v1/*`), живым поиском по официальному дереву ЕРИП (`raschet.by` + встроенный fallback операторов связи), интерактивными слайдбарами и карточками прямо в чате, полным редактированием черновиков, локальным **Zero-PII OCR** (`tesseract.js`), контуром защиты ПДн (**Закон РБ № 99-З / 152-ФЗ Zero-PII-to-LLM**), **4-ролевым RBAC с правилом второй подписи ЮЛ**, фоновым аудитом утечек **LLM-as-a-Judge в Langfuse** и дашбордами **Grafana**.

---

## Ключевые возможности

### 1. 22 активных B2B-инструмента AI-ассистента (Беларусь, BYN / USD)

- **Платёжные документы `PAYDOCBY` и жизненный цикл (HITL 2.0):**
  - `get_client_documents` — поиск по фильтрам (`all`, `pending_sign`, `draft`, `in_progress`, `executed`, `rejected`, `favorites`), контрагенту и датам с отрисовкой интерактивного слайдбара карточек в чате (`DocumentSliders`).
  - `get_document_details` — получение полных реквизитов платёжного поручения (`document_id`).
  - `create_payment_document` — создание и заполнение черновика платёжного поручения контрагенту (`ООО`, `ОАО`, `РУП`, `ИП`) с проверкой суммы (`> 0`) и карточкой подтверждения без автоматического списания.
  - `fill_payment_document` — дозаполнение или редактирование черновика (переход `17000` → `17010`).
  - `prepare_document_sign` — проверка ролевых прав, баланса и подготовка карточки подтверждения подписания.
  - `reject_or_recall_document` — подготовка отзыва/отклонения документа в обработке (`17020 → 17050`) с серверной защитой исполненных документов (`17041` → HTTP `409 DOCUMENT_ALREADY_EXECUTED`).
  - `toggle_document_favorite` — добавление/удаление документа из избранного.
- **Счета, реквизиты, поступления и ограничения:**
  - `get_b2b_accounts_balances` — расчётные счета организации/ИП и актуальные остатки.
  - `get_account_details` — полные банковские реквизиты (наименование, УНП, IBAN, БИК, банк, адрес) с интерактивными карточками (`RequisitesCards`: кнопки «Копировать», «Поделиться», «PDF»).
  - `get_incoming_payments` — контроль входящих зачислений на расчётные счета с фильтрацией по плательщику, IBAN и периоду.
  - `get_account_restrictions` — проверка ограничений по счетам: требования **АИС ИДО**, приостановления операций **ИМНС / ФСЗН**, аресты и картотека.
- **Контрагенты, комплаенс-светофор и переписка с банком:**
  - `search_b2b_counterparties` — поиск контрагента в справочнике организации по названию или 9-значному УНП.
  - `check_counterparty_risk` — комплаенс-скоринг контрагента («Светофор»): статус в ЕГР (включая ликвидацию), долги перед ИМНС/ФСЗН, исполнительные производства, АИС ИДО и рейтинг надёжности.
  - `get_bank_correspondence` / `send_bank_correspondence` — входящие письма/комплаенс-запросы со сроками ответа и подготовка черновика ответа с HITL-подтверждением.
- **Платежи ЕРИП (АИС «Расчёт»):**
  - `search_erip_tree` — живой Zero-PII поиск по официальному дереву ЕРИП (`raschet.by/derevo`) с кэшем 30 мин, таймаутом 4 с, параллельной подгрузкой веток и встроенным fallback для мобильных операторов РБ (**А1** `440211`, **МТС** `393931`, **life:)** `4417781`).
  - `pay_erip` — подготовка оплаты ЕРИП с валидацией идентификатора (`IsValidEripPayerIdentifier`), авто-чипами выбора оператора (`mobile_operator`) и автоподтягиванием счёта-требования (`ResolveEripAutoInvoice`) при `amount = 0`.
- **Бизнес-продукты, справки и PDF-выписки (ГосСУОК РБ):**
  - `apply_business_product` — каталог и оформление заявок на подписки («СберБизнес Плюс» 39 BYN, «СберБизнес Прайм» 79 BYN), корпоративные карты («Белкарт Бизнес» / «Visa Business»), эквайринг, овердрафт, зарплатный проект и смену тарифа.
  - `order_certificate` — выпуск справок (`no_debt`, `balance`) и официальных PDF-выписок (`statement`) по одному счёту или **объединённой выписки по нескольким/всем счетам** с карточками в чате (`StatementCards`: «Сохранить PDF», «Поделиться», «Копировать») и защищёнными PDF-эндпоинтами со штампом ГосСУОК (`%PDF-1.4`).
- **Финансовый прогноз, объяснимость и UI-слоты:**
  - `forecast_cashflow` — прогноз достаточности средств на основе текущих остатков, документов на подписи и списаний со строгим разделением на **Факты**, **Допущения** и **Чего не хватает в данных**.
  - `explain_last_decision` — воспроизведение цепочки рассуждений, источников и цифр для ответа на вопрос «Почему ты так решил?».
  - `ask_user_choice` — детерминированный вывод горизонтальных чип-слайдеров (`account`, `statement_account`, `period`, `amount`, `mobile_operator`).

### 2. Обновлённый интерфейс СберБизнес / СББОЛ (`frontend/src/app/sbbol/`)

- **Интерактивные слайдбары и карточки в чате AI (`sbbol-ai-chat.ts`):**
  - Горизонтальный слайдбар платёжных документов (`DocumentSliders`) с открытием детальной шторки, быстрым редактированием, подписанием по OTP или переходом в полную форму платежа.
  - Карточки реквизитов счетов (`RequisitesCards`) и карточки одиночных/объединённых PDF-выписок (`StatementCards`) с оборотами (`+`/`-`), количеством операций, скачиванием PDF через Bearer-запрос и функцией «Поделиться» (`navigator.share` с fallback на копирование).
  - Карточки HITL-подтверждения (`ConfirmationActionCard`) с мгновенным возвратом (`fast_return_on_confirmation_card`), редактированием в шторке и переходом по кнопке **«Открыть полную форму»**.
  - Горизонтальные чип-слайдеры (`Tool-Driven Slot Sliders`), включая операторов связи с кодами услуг ЕРИП (`А1 · ЕРИП 440211`, `МТС · ЕРИП 393931`, `life:) · ЕРИП 4417781`), выбор счёта/периода для PDF-выписки и быстрые суммы.
- **Полная форма платежа и редактирование черновиков (`sbbol-app.ts`):**
  - Единая форма создания и редактирования ПП с выбором счёта списания с IBAN (`#pf-acc-from`), контрагентом, УНП, IBAN получателя, БИК (`#pf-bic`), банком (`#pf-bank`), суммой и назначением платежа.
  - Обновление существующих черновиков/документов `17000`/`17010` через `PATCH /api/v1/clients/{id}/documents/{documentId}` с выбором **«Сохранить и подписать»** или **«Сохранить без подписания»**.
- **Локальный Zero-PII OCR, Chaos Panel и совместимость со строгим CSP:**
  - Локальное распознавание квитанций и счетов в браузере (`tesseract.js` из `frontend/src/assets/tesseract/`, `rus+eng`) без передачи изображений в сеть.
  - Встроенный переключатель Chaos Engineering (`500` на `/api/v1/clients/*` через `/api/v1/admin/chaos`) для проверки деградации агента без стектрейсов и кнопка сброса демо-данных (`/api/v1/admin/reset`).
  - Конфигурация `inlineCritical: false` в [frontend/angular.json](file:///c:/Users/jotry/BankHack/frontend/angular.json) для корректной загрузки стилей при строгом CSP в Nginx.

### 3. Корпоративный RBAC, Zero-PII-to-LLM, LLM-as-a-Judge и Grafana

- **4-ролевой RBAC и 2-я подпись ЮЛ:** `Owner` / `IP_Owner` (полный доступ), `SecondSigner` (вторая подпись для платёжных документов юридических лиц **> 10 000 BYN**, переход `17015 → 17020`), `Accountant` (подготовка/редактирование черновиков без права финальной подписи — `403`), `Employee` (черновики до **2 000 BYN**, свыше — `403 ROLE_LIMIT_EXCEEDED`), а также межклиентская изоляция **IDOR** (`403 FORBIDDEN`).
- **Детектор 11 категорий ПДн (`SensitiveDataDetector`) + `PiiVaultService` (`AES-256-GCM`) + `OutboundLlmDlpGuardHandler` (Fail-Closed):** карты (Луна + 16-значные номера), CVV/PIN/OTP (`[REDACTED_SECRET]`), белорусские `IBAN` (`BY...`), 20-значные счета, паспорта РБ/РФ и **MRZ ICAO 9303**, 14-символьные ид. номера РБ (`[PERSONAL_ID_N]`), СНИЛС, 9-значные **УНП РБ** и ИНН, SWIFT/BIC (`BPSBBY2X` и др.), телефоны (`+375...` / `8 (029)...`), email и ФИО. Сверка принадлежности карт — строго по `SHA-256(PAN)`.
- **Асинхронный `LlmSecurityJudgeService` (LLM-as-a-Judge) + Grafana (`:3001`):** проверяет каждый трейс на утечки и пишет скор `llm_as_a_judge` (`1.0` = `OK`, `0.5` = `WARNING`, `0.0` = `ERROR`) в Langfuse и журнал `security_audit_log` PostgreSQL (см. [infra/grafana/RUNBOOK.md](file:///c:/Users/jotry/BankHack/infra/grafana/RUNBOOK.md)).

---

## Архитектура

```mermaid
flowchart LR
    UI["Angular 19 SBBOL SPA (:80, BYN/USD)"] -->|"SSE /api/bank/chat/stream"| Nginx["Nginx (:80, строгий CSP)"]
    UI -->|"REST /api/v1/* (PAYDOCBY + PDF)"| Nginx
    Nginx --> GW["AiGateway.Api (.NET 9 :8088)"]
    subgraph Trusted["Доверенный контур банка"]
        GW --> Vault["PiiVaultService (AES-256-GCM)"]
        Vault --> Agent["BankAiAgent (22 B2B Tools + Slot Sliders)"]
        Agent --> B2B["B2bMockBankService (PAYDOCBY v1, 4-Role RBAC, Chaos/Reset)"]
        Agent --> Core["MockBankService + PDF ГосСУОК (%PDF-1.4)"]
        Agent --> Erip["EripTreeSearchService (raschet.by Zero-PII + fallback)"]
        Agent --> DLP["OutboundLlmDlpGuardHandler (Fail-Closed)"]
        Agent -.-> Judge["LlmSecurityJudgeService (OK / WARNING / ERROR)"]
    end
    DLP -->|"Только токены [CARD_1], [PHONE_1], [INN_1]"| LLM["Внешняя LLM (NVIDIA NIM)"]
    Judge -.->|"Scores & Events"| LF["Langfuse (:3000) + ClickHouse"]
    GW -.->|"Аудит ИБ"| PG["PostgreSQL 16 (:5432)"]
```

---

## Структура репозитория

```text
BankHack/
├── TeaMate.slnx                              # Решение .NET 9 (TeaMate.Core, TeaMate.AiGateway.Api, TeaMate.Tests)
├── ADR.md                                    # Архитектурные решения (ADR-001..ADR-008)
├── RFC.md                                    # Спецификация v3.0: 22 B2B-инструмента, PAYDOCBY v1 API, RBAC, SBBOL UI
├── AGENTS.md                                 # Навигационная карта репозитория для AI-агентов
├── README.md                                 # Документация проекта
├── config.yaml                               # Единая конфигурация LLM, агента (thinking, fast_return), DLP и ретраев
├── docker-compose.yml                        # Полный стек: Nginx, AI Gateway, PostgreSQL 16, Langfuse, Grafana/Loki/ClickHouse
├── specs/001-b2b-modernization/              # Spec-Kit артефакты (spec, plan, data-model, contracts, quickstart)
├── data/live_demo_testcases_report.md        # Живой отчёт тестирования MVP и B2B-функций (29/29 PASS)
├── infra/grafana/                            # Дашборды Grafana (observability, errors) и RUNBOOK.md
├── frontend/
│   ├── angular.json                          # Конфигурация Angular 19 (inlineCritical: false для CSP)
│   └── src/app/sbbol/                        # Обновлённый интерфейс СББОЛ (sbbol-app.ts, sbbol-ai-chat.ts, sbbol-api.ts, sbbol-types.ts)
├── src/
│   ├── TeaMate.Core/
│   │   ├── Banking/                          # BankAiAgent (B2B/ERIP/Grounding partial-файлы), B2bMockBankService*, MockBankService*, EripTreeSearchService
│   │   ├── Privacy/                          # SensitiveDataDetector (11 категорий + MRZ), PiiVaultService, OutboundLlmDlpGuard
│   │   ├── Llm/                              # NvidiaClient (стриминг, ротация ключей, Circuit Breaker)
│   │   ├── Resilience/                       # LlmLoadBalancer, RollbackManager
│   │   ├── Security/                         # DemoAuthService (HMAC-SHA256 Bearer, 4-Role RBAC), PerimeterDefenseMiddleware
│   │   ├── Telemetry/                        # LangfuseClient, LangfuseIngestionQueue, LlmSecurityJudgeService
│   │   └── Data/                             # PostgresAuditSink (security_audit_log)
│   └── TeaMate.AiGateway.Api/Banking/        # B2bV1Endpoints (/api/v1/*), BankEndpoints (/api/bank/*), BankEndpoints.Documents (PDF), BankEndpoints.Privacy
└── tests/TeaMate.Tests/                      # 62 оффлайн-теста (вкл. B2bHackathonEvaluationTests) + Live Evaluation матрицы
```

---

## Быстрый старт

```powershell
# 0. Подготовка переменных окружения (локальный .env исключён в .gitignore)
Copy-Item .env.example .env

# 1. Запуск всех сервисов в Docker Compose
docker compose up -d --build

# 2. Прогон всех оффлайн юнит- и интеграционных тестов бэкенда (.NET 9 — 62 теста)
dotnet test TeaMate.slnx --nologo --filter "FullyQualifiedName!~LiveApi40EvaluationTests"

# (Опционально) Прогон live-сценариев против http://localhost:8088
dotnet test TeaMate.slnx --nologo --filter "FullyQualifiedName~LiveApi40EvaluationTests"

# 3. Сборка фронтенда Angular 19 и обновление статики в Nginx
cd frontend
npm run build
cd ..
docker restart bankhack-nginx
```

После запуска доступны:
- **Веб-приложение СберБизнес (Angular SPA + API через Nginx):** `http://localhost` (порт `80`)
- **AI Gateway напрямую:** `http://localhost:8088/health`
- **Langfuse (трейсы LLM и скоры `LLM-as-a-Judge`):** `http://localhost:3000`
- **Grafana (дашборды и логи):** `http://localhost:3001`

---

## Демо-профили для входа в UI

На экране входа доступен быстрый выбор из 10 синтетических B2B-клиентов (5 ИП и 5 ЮЛ, единый пароль по умолчанию: `Demo2026!`):

- **ИП (индивидуальные предприниматели):**
  - `vasin@ip.by` (`client_id: 2000000020`, `Owner`) — ИП Васин А.С. (УНП `791006979`), основной и дополнительный счета, документы в статусах `17000`/`17010`/`17020`/`17041`, входящие платежи и переписка с банком.
  - `vasin-acc@ip.by` (`client_id: 2000000020`, `Accountant`) — бухгалтер ИП Васина (подготовка черновиков без права финальной подписи).
  - `petrov@ip.by` (`2000000021`), `bely@ip.by` (`2000000022`), `hmury@ip.by` (`2000000023`).
  - `krasnov@ip.by` (`2000000024`, `Owner`) — ИП Краснов С.И. без открытых расчётных счетов (edge case с нулевым балансом).
- **Юридические лица (корпоративные клиенты и 4-ролевой RBAC):**
  - **ОАО НЕФТЕХИМ (`client_id: 2000000030`, УНП `776504749`):** `director@neftehim.by` (`Owner`), `cfo@neftehim.by` (`SecondSigner`, подтверждает документы > 10 000 BYN в статусе `17015`), `accountant@neftehim.by` (`Accountant`), `employee@neftehim.by` (`Employee`, лимит черновика до 2 000 BYN).
  - **РУП Минскэнерго (`client_id: 2000000032`):** `minskenergo@ul.by` — демонстрация приостановления расходных операций по счёту ИМНС.
  - **Другие ЮЛ:** `motodetal@ul.by` (`2000000031`), `pozhsnab@ul.by` (`2000000033`), `bmz@ul.by` (`2000000034`).

Актуальный отчёт по живому тестированию всех 10 критериев MVP и 19 расширенных сценариев (итого **29/29 PASS**) зафиксирован в [data/live_demo_testcases_report.md](file:///c:/Users/jotry/BankHack/data/live_demo_testcases_report.md).
