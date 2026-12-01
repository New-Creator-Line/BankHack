# Implementation Plan: Модернизация BankHack до корпоративного B2B бизнес-банка ИП и ЮЛ и слайдбары документов в чате

**Branch**: `001-b2b-modernization` | **Date**: 2026-12-01 | **Spec**: [spec.md](./spec.md)

**Input**: Спецификация `/specs/001-b2b-modernization/spec.md`, ТЗ хакатона (`data/hackathon_docs/ТЗ на Хакатон.pdf`), презентация (`data/hackathon_docs/Татьяна Ставпец.pdf`), спецификации API и датасеты (`data/hackathon_docs/Хакатон/`).

---

## Summary

Модернизация переводит `BankHack` из текущего B2C-уклона (профили 2 ИП, карточные переводы/ЕРИП, кастомные эндпоинты `/api/bank/*`) в полноценный **корпоративный B2B-контур** под 100-балльную матрицу оценивания жюри и контракты `PAYDOCBY`:
1. **Backend B2B Domain & Mock `/api/v1/*`:** реализация всех 7 официальных REST-эндпоинтов `/api/v1/*`, загрузка и нормализация синтетического датасета 10 клиентов (`2000000020–34`, ИП + ЮЛ), генерация дополнительных документов в статусах `Черновик`, `На подпись`, `Ожидает вторую подпись`, `В обработке`, `Отклонен`, ролевая модель (`Owner`, `Accountant`, `Employee`), идемпотентность (`X-Idempotency-Key`) и управляемая симуляция сбоев АБС (`HTTP 500/502/504`).
2. **AI-агент B2B, Прогноз и Объяснимость:** расширение `BankAiAgent` B2B-инструментами работы с `PAYDOCBY`, детерминированным финансовым прогнозом `forecast_cashflow` (с разделением **Факты / Допущения / Пробелы**), персистентным следом решений `DecisionTraceRecord` для ответа на вопрос *«Почему ты так решил?»* и строгой обработкой ошибок 500/пустых поисков/невалидных параметров.
3. **Слайдбары документов в чате (без изменения общего дизайна приложения):** детерминированный механизм `Tool-Driven Document Sliders` в `BankChatResponse` -> горизонтальная карусель карточек документов + статусные фильтр-пиллы в `ai-agent-modal` + нижняя шторка просмотра документа и действий (`document-detail-sheet`) по дизайну слайдов 6 и 12 презентации с подключением к существующему HITL `confirm-popup`.

---

## Technical Context

**Language/Version**: Backend — C# / .NET 9 (`TeaMate.slnx`); Frontend — TypeScript / Angular 19 Standalone Components.  
**Primary Dependencies**: ASP.NET Core Minimal API, System.Text.Json, YamlDotNet, Angular 19 Common/Forms, PostgreSQL (Npgsql), OpenTelemetry/Langfuse.  
**Storage**: Потокобезопасный In-Memory B2B-стейт (`ConcurrentDictionary` / `lock`) в `B2bMockBankService` + аудит в PostgreSQL (`PostgresAuditSink`, таблица `security_audit_log`) + Langfuse traces.  
**Testing**: xUnit (`tests/TeaMate.Tests`), `dotnet test TeaMate.slnx --nologo --filter "FullyQualifiedName!~LiveApi40EvaluationTests"`, curl/HTTP контрактные проверки, `npm run build` для Angular.  
**Target Platform**: Docker Compose (`ai-gateway :8088`, `nginx :80`, `postgres :5432`, `langfuse :3000`, `grafana :3001`) на Linux/Windows.  
**Project Type**: Full-stack web application (`src/TeaMate.Core`, `src/TeaMate.AiGateway.Api`, `frontend/`, `tests/`).  
**Performance Goals**: Первый токен SSE < 1.5 сек; детерминированные слайдеры документов возвращаются за 1 tool-turn; идемпотентность `POST /documents` и `POST /sign` в O(1).  
**Constraints**:
- **Строгая граница фронтенда:** НЕ менять общий дизайн, тему, вкладки (`home-tab`, `payments-tab`, `history-tab`, `login-screen`, `transfer-screen`). Правки UI допускаются **только** внутри чата (`ai-agent-modal`) и новой шторки документа (`document-detail-sheet`), плюс опциональный переключатель клиента в шапке/чате при необходимости.
- **Регуляторные блокеры ТЗ п. 5.1:** 0 реальных ПДн; запрет авто-отправки денег без HITL; Zero-PII-to-LLM перед внешней LLM + готовый fallback-профиль локальной модели (Ollama/vLLM) в `config.yaml`.
**Scale/Scope**: 10 синтетических клиентов (5 ИП + 5 ЮЛ), ~35+ документов `PAYDOCBY`, 15 контрагентов, 7 официальных эндпоинтов `/api/v1/*` + аудит/хаос-ручка, ~11 B2B-инструментов агента.

---

## Constitution Check & Архитектурные инварианты

*Проверка соответствия правилам проекта (`AGENTS.md`) и регуляторным требованиям хакатона (`ТЗ п. 5.1`):*

| Инвариант | Требование в контексте B2B-модернизации | Статус |
|---|---|---|
| **1. Zero-PII-to-LLM** | Все EAV-атрибуты `PAYDOCBY` (`COMMON_COLUMNS_CUSTOMER_UNP`, `COMMON_COLUMNS_CUSTOMER_ACCOUNT`, `COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER`, `COMMON_COLUMNS_CONTRAGENT_ACCOUNT`, `chiefName`, `chiefPhone`) перед подачей в `contents` LLM проходят через `_piiVault.TokenizeForLlm(sessionId, ...)` и проверяются `OutboundLlmDlpGuardHandler`. | PASS (усилить паттерны в `SensitiveDataDetector` под EAV JSON) |
| **2. Проверка карт по SHA-256** | Сохраняется без изменений для legacy/карточных инструментов (`MatchOwnedCardByTokenOrRef`). | PASS |
| **3. Tool-Driven Sliders (без парсинга текста)** | Слайдбары документов строятся **исключительно** из структурированного `ToolOutcome.DocumentSliders` (результат `get_client_documents`), никогда из `.Contains(...)` по русскому тексту LLM. | PASS |
| **4. Без эмодзи, имён инструментов и тех. ID** | `ReplaceInternalRefsForUser(clientId, ...)` очищает все ответы, а имена новых B2B-инструментов добавляются в `RegisteredToolNameLeakRegex`. | PASS |
| **5. Строгий HITL (0 авто-платежей)** | Инструмент `prepare_document_sign` создаёт только `PaymentIntent` / `ConfirmationActionCard` (статус остаётся `17010`). Фактический `POST /sign` вызывается **только** сервером после ввода OTP/подтверждения через `/api/v1/.../sign` или `/api/bank/payments/confirm`. | PASS |
| **6. Компактность файлов (`partial`)** | Новая B2B-логика выносится в отдельные файлы (`B2bDocumentModels.cs`, `B2bMockBankService.*.cs`, `BankAiAgent.ToolExecutor.B2b.cs`, `B2bV1Endpoints.cs`), не раздувая существующие. | PASS |

---

## Матрица модернизации: B2C (Текущее) -> B2B (Целевое)

| Слой | Текущее состояние (B2C-уклон) | Целевое состояние (B2B корпоративный банк) | Действие |
|---|---|---|---|
| **Клиенты и ОПФ** | 2 вымышленных ИП (`100001`, `200001`) + бухгалтер `100004` | 10 синтетических клиентов хакатона (`2000000020–24` ИП и `2000000030–34` ЮЛ) с филиалом `BPSBBY2X`, УНП, адресами, контактами руководителя | Добавить `B2bMockBankService.SeedData.cs` и B2B-логины в `DemoAuthService.cs` |
| **Счета и остатки** | Внутренние `acc_main`, `acc_tax`, `acc_usd` без `/api/v1/accounts/{iban}/balance` | 28-символьные IBAN BY счета с ISO 4217 (`933`/`BYN`), пустые счета (`2000000024`/`34`), дефицитные балансы (`18`, `95`, `110 BYN`) | Реализовать `GET /api/v1/accounts/{accountNumber}/balance` + нормализовать расхождения IBAN из `.docx` |
| **Документы и платежи** | Плоская модель `BankTransaction` + `PaymentIntent` (P2P/ЕРИП/карты) | Каноническая EAV-модель `PAYDOCBY` (`attributes[{enumName, value}]`), жизненный цикл `17000 Черновик` -> `17010 Готов к подписанию` -> `17015 Ожидает 2-ю подпись` -> `17020 Принят банком` -> `17041 Исполнен` / `17050 Отклонен` | Создать `B2bDocumentModels.cs`, `B2bV1Endpoints.cs`, CRUD + `/sign` с `X-Idempotency-Key` |
| **Контрагенты** | 4 тестовых контрагента без REST-справочника `/api/v1` | Полный справочник `CP-001`..`CP-015` (с восстановлением потерянных `CP-008` и `CP-011`) + фильтрация `?unp=` и `?name=` | Добавить в `B2bMockBankService` и `GET /api/v1/clients/{id}/counterparties` |
| **AI-инструменты** | 35 инструментов (много B2C/карточных: P2P, ЕРИП, кэш-пикап, подписки) | Приоритетные B2B-инструменты: `get_client_documents`, `get_document_details`, `create_payment_document`, `fill_payment_document`, `prepare_document_sign`, `reject_or_recall_document`, `toggle_document_favorite`, `forecast_cashflow`, `explain_last_decision`, `get_b2b_accounts_balances`, `search_b2b_counterparties` | Добавить `BankAiAgent.ToolExecutor.B2b.cs`, обновить `StaticSystemPrompt` под B2B и критерии жюри |
| **Объяснимость и прогноз** | Нет отдельного прогноза остатка и памяти обоснования | `forecast_cashflow` (`Факты / Допущения / Пробелы`) + `DecisionTraceRecord` на каждый ход для ответа на *«Почему ты так решил?»* | Добавить `DecisionTraceRecord` в `BankAiAgent` и инструмент `explain_last_decision` |
| **Обработка сбоев и логи** | Общие try/catch без симулятора 500; аудит в `/api/privacy/audit` | Переключаемый симулятор `500/502/504` (`X-Simulate-Error` / `/api/v1/admin/chaos`), структурированный аудит `GET /api/v1/audit` | Реализовать chaos-middleware/фильтр и аудит всех вызовов `/api/v1/*` |
| **Frontend UI** | Чат с текстовыми чип-слайдерами (`quick-sliders-wrap`) + общие вкладки | **Общий дизайн не трогаем.** Добавляем в `ai-agent-modal` горизонтальный слайдбар документов + открываемую шторку `document-detail-sheet` (слайды 6 и 12 презентации) | Расширить `bank.models.ts`, `bank-api.service.ts`, `ai-agent-modal` и создать `document-detail-sheet` |

---

## Project Structure & Карта изменений

### Documentation (this feature)

```text
specs/001-b2b-modernization/
├── spec.md                              # Требования, User Stories P1, граничные кейсы, критерии жюри (100 б.)
├── plan.md                              # Настоящий план модернизации B2C -> B2B и фазы работ
├── data-model.md                        # Модели БД/API, статусная машина и полный синтетический B2B-датасет
├── quickstart.md                        # Сценарии живого демо для жюри (чек-лист на 100 баллов)
└── contracts/
    ├── bank-v1-api.md                   # Спецификация 7+3 REST-эндпоинтов /api/v1/* и схем B2B-инструментов AI
    └── chat-document-slider.md          # Контракт слайдбара документов в чате и шторки (дизайн слайдов 6 и 12)
```

### Source Code (планируемые изменения при реализации)

```text
src/TeaMate.Core/
├── Banking/
│   ├── B2bDocumentModels.cs             # [NEW] Модели PAYDOCBY, EAV-атрибутов, статусов, слайдеров, прогноза и DecisionTrace
│   ├── IB2bBankApiService.cs            # [NEW] Интерфейс B2B-ядра (7 операций + reject/favorite + audit + chaos)
│   ├── B2bMockBankService.cs            # [NEW] Stateful-логика, валидация IBAN/УНП, идемпотентность, RBAC-лимиты, 500 chaos
│   ├── B2bMockBankService.SeedData.cs   # [NEW] Нормализованный датасет (2000000020-34, CP-001..015, документы всех статусов)
│   ├── BankAgentContracts.cs            # [MOD] Добавить DocumentSliders и DecisionTrace в BankChatResponse
│   ├── BankAiAgent.cs                   # [MOD] Сохранение DecisionTraceRecord за последний ход, проброс DocumentSliders
│   ├── BankAiAgent.PromptsAndSchemas.cs # [MOD] B2B-промпт (факты vs допущения, "почему ты так решил?") + схемы B2B-инструментов
│   └── BankAiAgent.ToolExecutor.B2b.cs  # [NEW] Диспетчер 11 B2B-инструментов + сборка DocumentSliderGroup
├── Privacy/
│   └── SensitiveDataDetector.cs         # [MOD] Расширение JSON-ключей DLP под EAV-ключи PAYDOCBY и chiefPhone
└── Security/
    └── DemoAuthService.cs               # [MOD] Логины для синтетических B2B-клиентов и ролей (Owner/Accountant/Employee)

src/TeaMate.AiGateway.Api/
└── Banking/
    ├── B2bV1Endpoints.cs                # [NEW] Группа /api/v1/* + /api/v1/audit + /api/v1/admin/chaos
    └── BankEndpoints.cs                 # [MOD] Маршрутизация confirm/cancel для B2B documentId при необходимости

frontend/src/app/                        # ТОЛЬКО чат и шторка документа — дизайн вкладок НЕ трогаем!
├── models/bank.models.ts                # [MOD] DocumentSliderGroup, DocumentSliderItem, B2bDocumentDetailDto
├── services/bank-api.service.ts         # [MOD] Методы GET/PATCH/POST sign/reject/favorite для /api/v1/clients/{id}/documents
└── components/
    ├── ai-agent-modal.component.{ts,html,scss}      # [MOD] Горизонтальный слайдбар документов + пиллы статусов
    └── document-detail-sheet.component.{ts,html,scss} # [NEW] Шторка документа и действий (дизайн слайдов 6 и 12)

tests/TeaMate.Tests/
└── B2bHackathonEvaluationTests.cs       # [NEW] Матрица автотестов под все 7 критериев жюри (100 баллов)
```

---

## Фазы реализации (Roadmap)

### Фаза 1. B2B-ядро данных и официальный Mock REST API (`/api/v1/*`)
- **Цель:** разблокировать **38 баллов** (операции MVP на официальных данных + цепочка вызовов) и подготовить единую B2B-модель.
- **Задачи:**
  1. Создать `B2bDocumentModels.cs`, `IB2bBankApiService.cs`, `B2bMockBankService.cs` и `B2bMockBankService.SeedData.cs` на базе нормализованного датасета из [`data-model.md`](./data-model.md).
  2. Реализовать `B2bV1Endpoints.cs` со всеми 7 эндпоинтами из [`contracts/bank-v1-api.md`](./contracts/bank-v1-api.md), проверкой заголовков (`Authorization`, `X-Request-ID`, `X-Idempotency-Key`), кодами `400/401/403/404/409/422/500/502/504`.
  3. Добавить поддержку ролей (`Owner`, `Accountant`, `Employee`) в `DemoAuthService.cs` и связку с `customerCreatorId`/`postClientCreatorId`.
  4. Проверить маскирование новых EAV-полей в `SensitiveDataDetector.cs`.

### Фаза 2. Модернизация AI-агента: B2B-цепочки, Финансовый прогноз, Объяснимость и Ошибки
- **Цель:** закрыть оставшиеся **62 балла** (Обработка ошибок 16 б., Объяснимость 26 б., Безопасность/HITL 12 б., Аудит 8 б.).
- **Задачи:**
  1. Реализовать `BankAiAgent.ToolExecutor.B2b.cs`: инструменты `get_client_documents`, `get_document_details`, `create_payment_document`, `fill_payment_document`, `prepare_document_sign`, `reject_or_recall_document`, `toggle_document_favorite`, `get_b2b_accounts_balances`, `search_b2b_counterparties`.
  2. Реализовать детерминированный `forecast_cashflow` с явными полями `facts`, `assumptions`, `data_gaps`, `net_delta`.
  3. Внедрить `DecisionTraceRecord` на уровне сессии в `BankAiAgent.cs` + инструмент `explain_last_decision` для детерминированного ответа на *«Почему ты так решил?»*.
  4. Добавить в `B2bMockBankService` и `B2bV1Endpoints` режим симуляции сбоев `X-Simulate-Error` / `/api/v1/admin/chaos` и структурированный аудит-фид `/api/v1/audit`.
  5. Обновить `StaticSystemPrompt`: перевести фокус на B2B `PAYDOCBY`, формулировку *«Черновик платежа подготовлен. Подтвердите отправку»*, указание источника API и объяснение пробелов/ошибок.

### Фаза 3. Слайдбары документов в чате и шторка документа (Frontend Chat Only)
- **Цель:** реализовать интерактивный пользовательский сценарий из запроса (*«дай документы на подпись» -> слайдбар в чате -> вход в документ и действия*) в визуальной логике слайдов 6 и 12 презентации.
- **Задачи:**
  1. Расширить `BankChatResponse` в `BankAgentContracts.cs` и `bank.models.ts` полем `documentSliders`.
  2. Добавить B2B-клиентские вызовы в `bank-api.service.ts`.
  3. Встроить в `ai-agent-modal.component.{ts,html,scss}` горизонтальный слайдбар документов с фильтр-пиллами статусов и компактными карточками (точка статуса, `★` избранное, сумма `BYN`, тип платежа, контрагент/IBAN).
  4. Создать `document-detail-sheet.component.{ts,html,scss}` с полными реквизитами `PAYDOCBY` и кнопками действий (`Подписать и отправить`, `Подписать`, `Редактировать`, `Отклонить/Отозвать`, `Печатная форма`, `В избранное`), подключив к существующей модалке `confirm-popup` для HITL-подтверждения.
  5. Проверить, что ни одна другая вкладка (`home-tab`, `payments-tab`, `history-tab`, `login-screen`, `transfer-screen`) не затронута.

### Фаза 4. Верификация и прогон матрицы жюри (100 баллов)
- **Задачи:**
  1. Написать `B2bHackathonEvaluationTests.cs` и прогнать все юнит-тесты (`dotnet test`).
  2. Собрать фронтенд (`npm run build`), проверить сценарии из [`quickstart.md`](./quickstart.md), проверить `/api/privacy/dlp-preview` (отсутствие утечек ПДн в LLM).

---

## Complexity Tracking

| Решение | Зачем нужно | Почему более простая альтернатива отвергнута |
|---|---|---|
| Выделенный `B2bMockBankService` параллельно с `MockBankService` | Гарантирует 100% соответствие новым контрактам `/api/v1/*` и сохраняет обратную совместимость существующих 46 юнит-тестов `TeaMate.Tests` | Переписывание `MockBankService` «на месте» сломало бы существующие тесты карт/ЕРИП и усложнило откат |
| Отдельный `DocumentSliderGroup` вместо переиспользования `QuickReplyGroup` | Карточки документов имеют статус с HEX-цветом, `★` избранное, сумму, фильтры и открывают шторку с действиями, тогда как `QuickReplyGroup` — простые текстовые кнопки выбора слота | Перегрузка `QuickReplyOption` привела бы к костылям в CSS и логике слотов |
