# AGENTS.md — Навигационная карта проекта BankHack для AI-агентов

Этот файл предназначен для кодовых AI-агентов (Antigravity, Cursor, Claude Code, Copilot и др.), чтобы мгновенно ориентироваться в архитектуре, модулях, контрактах и правилах сборки репозитория **BankHack**.

---

## 1. Обзор системы

- **Назначение:** Белорусский мобильный бизнес-банк ИП в стиле СберБизнес (основная валюта **BYN**, также счета в **USD**, реквизиты **IBAN BY**, **УНП**, **ЕРИП / АИС «Расчёт»** с живым поиском по `raschet.by`, **ИМНС / ФСЗН**) с защищённым Multi-Step AI-ассистентом (**Закон РБ № 99-З / 152-ФЗ Zero-PII-to-LLM**, проверка владения картами по **SHA-256(PAN)**, **28 банковских инструментов**, двухфазное подтверждение **HITL 2.0: 2FA / Биометрия / ЭЦП / Confirm** с мгновенным возвратом карточки, детерминированные чип-слайдеры **Tool-Driven Slot Sliders**, фоновый аудит утечек **LLM-as-a-Judge в Langfuse** и потоковая выдача **SSE**).
- **Стек:**
  - **Backend:** .NET 9 Minimal API (`TeaMate.slnx`: проекты `TeaMate.Core`, `TeaMate.AiGateway.Api`, `TeaMate.Tests`), единый конфиг [config.yaml](file:///c:/Users/jotry/BankHack/config.yaml).
  - **Frontend:** Angular 19 Standalone Components (`frontend/`), стилизация под `sber.ru` (`#21a038`).
  - **Инфраструктура:** Docker Compose (`Nginx :80`, `AiGateway :8088`, `PostgreSQL 16 :5432`, `Langfuse :3000`, `Grafana :3001` + `Loki` + `ClickHouse`).
- **Архитектурная документация:** [ADR.md](file:///c:/Users/jotry/BankHack/ADR.md), [RFC.md](file:///c:/Users/jotry/BankHack/RFC.md), [README.md](file:///c:/Users/jotry/BankHack/README.md), [infra/grafana/RUNBOOK.md](file:///c:/Users/jotry/BankHack/infra/grafana/RUNBOOK.md), продуктовый roadmap — [feature/README.md](file:///c:/Users/jotry/BankHack/feature/README.md).

---

## 2. Где что лежит (Карта файлов)

### Backend — `src/TeaMate.Core/` (Ядро, логика агента, Zero-PII, LLM, Телеметрия)

#### `Banking/` — Банковский домен и AI-агент (декомпозирован на `partial`-файлы)
| Файл | Что внутри |
|---|---|
| `BankingModels.cs` | Доменные модели: `BankClientProfile` (включая тариф, страховку, самозапрет, счёт по умолчанию), `BankAccount` (`BYN`/`USD`, маскированный IBAN, `IsHidden`), `BankCard` (с `PanSha256` и `ComputePanHash`, `Limits`), `Counterparty` (с УНП и BIC), `BankTransaction`, `MerchantSubscriptionToken`, `AutopaymentRule`, `PaymentIntent` (с `Currency` и `ActionMetadata`), `TaxCalculationResult`, `SecurityAuditEntry`, `IAuditSink`, `ExecutionStepDto`, `GroundingReport`, `ConfirmationActionCard` (с `Currency`), `UiNavigationAction`, `QuickReplyGroup`, `QuickReplyOption`. |
| `BankAgentContracts.cs` | Контракты агента: интерфейс `IBankAiAgent`, `BankChatResponse` (включая `QuickReplyGroups`), `BankStreamEvent` (`step` \| `delta` \| `reset` \| `done`). |
| `BankAiAgent.cs` | Основной цикл `ProcessMessageAsync`: проверка согласия субъекта ПДн, токенизация входа, аргументов `tool_calls` и выходов всех инструментов, Multi-Step ReAct (параметры `enable_thinking`, `max_turns`, `max_history_messages`, `history_ttl_minutes`, `fast_return_on_confirmation_card` читаются из `config.yaml`), нативная история `assistant(tool_calls) -> tool`, страховка от галлюцинации карточек, отправка трейсов в Langfuse и постановка в очередь `ISecurityJudgeQueue` (`LLM-as-a-Judge`). |
| `BankAiAgent.PromptsAndSchemas.cs` | Системный промпт `StaticSystemPrompt` (строгая лаконичность, правила РБ BYN, ЕРИП, двухшагового выбора по номеру телефона, запрет эмодзи, технических кодов и имён инструментов), фильтр Prompt Injection `IsOffTopicOrPromptInjection` и декларации **28 инструментов** `GetBankingToolDeclarations()`. |
| `BankAiAgent.ToolExecutor.cs` | Диспетчер `ExecuteBankingTool`, проверка владения картой по `SHA-256(PAN)` (`MatchOwnedCardByTokenOrRef`), базовые переводы (`transfer_own_accounts`, `transfer_p2p` с проверкой `P2P_RECIPIENT_BANK_REQUIRED`, `transfer_counterparty`), живой поиск по дереву ЕРИП (`search_erip_tree` → `EripTreeSearchService`), оплата ЕРИП (`pay_erip` с валидацией `IsValidEripPayerIdentifier`, проверкой оператора `ERIP_MOBILE_OPERATOR_REQUIRED` и автоподтягиванием счёта-требования `ResolveEripAutoInvoice`), `open_operation_screen` и сборка `BuildDraftOutcome` (`draft_id` + `deep_link`). |
| `EripTreeSearchService.cs` | Лёгкий Zero-PII клиент живого поиска по официальному дереву ЕРИП (`raschet.by/derevo`) с кэшем 30 мин, таймаутом 4 с, параллельной подгрузкой хлебных крошек (`Task.WhenAll`) и определением требуемого поля `ResolveRequiredIdentifier`. |
| `BankAiAgent.ToolExecutor.Extended.cs` | Исполнители остальных инструментов спецификации: UI-слоты `ExecuteAskUserChoice`, резолверы `ExecuteResolveUserProducts` и `ExecuteResolveTransaction` (окно >= 60 дней), `exchange_currency`, `manage_autopayment`, `get_account_details`, `order_certificate`, `get_transaction_receipt` (со штампом ГосСУОК РБ), `search_transactions`, `manage_card_tokens`, `set_card_limits`, `manage_card_security`, `toggle_online_loan_ban`, `change_notification_channel`, `manage_tariff_plan`, `set_default_incoming_account`, `initiate_chargeback` (заявка на диспут `DSP-BY-...`), `order_cash_pickup`, `toggle_account_visibility`, `pay_budget_tax`, `recall_payment_order`, `transfer_ie_personal_income`, `submit_currency_control_docs`. |
| `BankAiAgent.GroundingAndStreaming.cs` | Детерминированная фабрика чип-слайдеров `BuildSlotGroups`, multi-tenant санитайзер `ReplaceInternalRefsForUser` (динамическая карта продуктов для `clientId`, вырезание эмодзи, `<tool_call>` и всех имён из `RegisteredToolNameLeakRegex`), мгновенная сводка карточки `BuildInstantCardSummary`, сверка сумм `VerifyAnswerGrounding` и потоковый детокенизатор `DetokenizingStreamer`. |
| `IBankService.cs` | Интерфейс банковского ядра `IBankService` и обёртка `BankOperationResult<T>`. |
| `MockBankService.cs` | Чтение счетов/карт/транзакций/подписок/автоплатежей, расчёт УСН 6% и подготовка `PaymentIntent` (`PreparePayment`, `PrepareInternalTransfer`, `PrepareCardFreeze`, `PrepareCustomTransfer`, универсальный `PrepareActionIntent`). |
| `MockBankService.ConfirmAndAudit.cs` | Двухфазное подтверждение `ConfirmIntent` (RBAC, IDOR, TTL 5 мин, SHA-256 `ParametersHash`, constant-time OTP с блокировкой после 3 ошибок, `Idempotency-Key`, реальная мутация состояния всех сервисных операций через `ActionMetadata` и двусторонний FX `BYN <-> USD`), отмена `CancelIntent`, комплаенс-контроль и журнал аудита ИБ. |
| `MockBankService.SeedData.cs` | Белорусские демо-профили (`100001` Владелец ИП Смирнов, УНП `193456789`; `100004` Бухгалтер; `200001` ИП Петров), счета IBAN (`BY...`) в `BYN` и `USD`, карты (`Белкарт Бизнес •••• 4242`, `Visa Business •••• 8819` с `PanSha256`), подписки мерчантов, автоплатежи ЕРИП, контрагенты РБ (`ООО «РомашкаБел»`, `ООО «ЯндексБел»`, `ГУ МФ РБ (ИМНС / ФСЗН)`) и транзакции в `BYN`. |

#### `Privacy/` — Контур Закона РБ № 99-З / 152-ФЗ, DLP и PII Vault
| Файл | Что внутри |
|---|---|
| `SensitiveDataDetector.cs` | Детектор 11 категорий ПДн: любые 16-значные номера карт + карты 13–19 цифр по Луну (с исключением технических UUID `8-4-4-4-12` и hex-идентификаторов), CVV/CVC, PIN/OTP, белорусские IBAN (`BY...`) и 20-значные счета, паспорта РБ и РФ + **MRZ-строки ICAO 9303** (`P<BLR...`), 14-символьные идентификационные номера РБ (`[PERSONAL_ID_N]`) и СНИЛС (`[SNILS_N]`), 9-значные УНП и 10/12-значные ИНН (в т.ч. в JSON-полях `"unp"`/`"inn"`), SWIFT/BIC (`...BY...`) и БИК, телефоны (`+375...`, национальный формат `8 (029|033|044|025)...`, `+7...`), email, полные и сокращённые ФИО ИП (`ИП Смирнов А.С.`). Маскирование выполняется символом `*` (`**** 4242`, `паспорт *********`, `ид. номер **********PB4`). |
| `PiiVaultService.cs` | Сессионное хранилище `IPiiVaultService` с шифрованием **AES-256-GCM**: `TokenizeForLlm`, `SafeDeTokenizeForUser` (для текста чата), `DeTokenizeForEditableForm` (для полей ввода формы перевода и окна подтверждения). |
| `OutboundLlmDlpGuard.cs` | `OutboundLlmDlpGuardHandler` (`DelegatingHandler` на `HttpClient`): fail-closed проверка перед отправкой запроса во внешнюю LLM, бросает `PiiLeakBlockedException` при обнаружении сырых ПДн. |

#### `Llm/`, `Resilience/`, `Security/`, `Telemetry/`, `Configuration/`, `Data/`
| Файл | Что внутри |
|---|---|
| `Llm/LlmContracts.cs` | Интерфейсы `ILlmClient`, `INvidiaClient`, `IGeminiClient`, типизированные модели `ChatMessage`, `ChatToolCall`, `GeminiTurnResponse`, `GeminiFunctionCall`. |
| `Llm/GeminiClient.cs` & `NvidiaClient.Serialization.cs` | Класс `NvidiaClient`: отправка запросов, ротация API-ключей, Circuit Breaker (не срабатывает на `PiiLeakBlockedException`), TTFB-таймаут 15 с, кэш схем инструментов и потоковый SSE-парсер. |
| `Resilience/LlmLoadBalancer.cs` & `RollbackSystem.cs` | Ограничитель параллельных запросов, RPM-очередь и политика повторов транзиентных ошибок. |
| `Security/DemoAuthService.cs` & `PerimeterDefenseMiddleware.cs` | Вход по логину/паролю (`+375 (29) 100-00-01`, `accountant@ip-smirnov.by`), выпуск HMAC-SHA256 Bearer-токенов и блокировка бот-сканеров. |
| `Telemetry/LangfuseContracts.cs`, `LangfuseClient.cs`, `LangfuseIngestionQueue.cs` | Неблокирующая отправка трейсов, спанов, событий и метрик в Langfuse пачками по 50 элементов раз в 1 с. |
| `Telemetry/LlmSecurityJudgeService.cs` | Фоновый воркер `LLM-as-a-Judge` (`ISecurityJudgeQueue`): проверяет вопрос и ответ каждого трейса на утечки ПДн/секретов/внутренних ID/имён инструментов (`RegisteredToolNameLeakRegex`), классифицирует в `OK` (`1.0`), `WARNING` (`0.5`, `LogWarning`) или `ERROR` (`0.0`, `LogError`) и пишет единый скор `llm_as_a_judge` + спан в Langfuse и журнал ИБ. |
| `Data/PostgresAuditSink.cs` | Асинхронная запись событий ИБ в таблицу `security_audit_log` PostgreSQL. |

### Backend API — `src/TeaMate.AiGateway.Api/Banking/`
| Файл | Что внутри |
|---|---|
| `BankEndpoints.cs` | Основные эндпоинты `/api/auth/login`, `/api/bank/chat`, `/api/bank/chat/stream` (SSE), `/api/bank/payments/*`, `/api/bank/demo-sms/*`, `/api/bank/accounts`, `/cards`, `/transactions`, `/intents`. |
| `BankEndpoints.Documents.cs` | Bearer-защищённые PDF-эндпоинты (`/api/bank/documents/requisites-{accountRef}.pdf`, `/api/bank/certificates/{certId}.pdf`, `/api/bank/receipts/{txId}.pdf`) со встроенным генератором `%PDF-1.4`. |
| `BankEndpoints.Privacy.cs` | Эндпоинты соответствия Закону № 99-З / 152-ФЗ (`/api/privacy/consent`, `/audit`, `/purge`, `/dlp-preview`). |

---

### Frontend — `frontend/src/app/` (Angular 19, каждый компонент разделён на `.ts`, `.html`, `.scss`)
| Файл / Компонент | Что внутри |
|---|---|
| `models/bank.models.ts` | Все TypeScript-интерфейсы и DTO (`BankAccountDto`, `BankCardDto`, `BankTransactionDto`, `ConfirmationActionCard`, `UiNavigationAction`, `QuickReplyGroup`, `QuickReplyOption`, `BankChatResponse`, `IntentResolutionEvent`). |
| `services/bank-api.service.ts` | Сервис `BankApiService`: авторизация, REST-запросы, SSE-клиент `sendChatStream` и реактивная синхронизация статусов операций `intentResolved$` по `intentId` и `flowId`. |
| `utils/markdown.util.ts` | Функция `renderChatMarkdown`: безопасный парсер Markdown → HTML (с защитой масок из 3+ звёздочек `\*{3,}` от интерпретации как `**bold**`). |
| `app.component.{ts,html,scss}` | Корневой компонент: 4 вкладки нижнего меню (`Главная`, `Продукты`, `Платежи`, `История`), модалка чата, экран формы перевода и попап подтверждения OTP. |
| `components/ai-agent-modal.component.{ts,html,scss}` | Экран чата с AI-ассистентом: автопрокрутка вниз (`scrollToBottom`), потоковый рендеринг Markdown, **локальный Zero-PII OCR квитанций (`tesseract.js` из `frontend/src/assets/tesseract/`)**, **горизонтальные чип-слайдеры (`quick-sliders-wrap`)** для выбора слотов в 1 тап и компактные карточки операций с динамической валютой `BYN`/`USD` (зелёная рамка при подтверждении, красная рамка + `Повторить операцию` при отмене). |
| `components/transfer-screen.component.{ts,html,scss}` | Нативная форма перевода / оплаты ЕРИП с **горизонтальными чип-слайдерами** выбора оператора/услуги ЕРИП, банка получателя в РБ, счёта списания и быстрой суммы в `BYN`/`USD`. |
| `components/confirm-popup.component.{ts,html,scss}` | Всплывающая шторка подтверждения операции одноразовым SMS-кодом (OTP). |
| `components/home-tab.component.{ts,html,scss}` | Главный экран: баланс в `BYN`, карусель счетов и карт, быстрые переводы, избранное (`РомашкаБел`, `ИМНС (УСН)`, `hoster.by`). |
| `components/payments-tab.component.{ts,html,scss}` | Экран платежей ЕРИП, налогов ИМНС/ФСЗН и переводов по УНП / IBAN / карте / номеру телефона. |
| `components/history-tab.component.{ts,html,scss}` | Экран истории операций в `BYN` с фильтрацией и периодами. |
| `components/login-screen.component.{ts,html,scss}` | Экран входа «Бизнес-Банк Беларусь» с быстрым выбором демо-профиля. |

---

## 3. Команды сборки, проверки и деплоя

1. **Прогон всех юнит-тестов бэкенда (.NET 9 — 46 юнит-тестов, без live-матрицы):**
   ```powershell
   dotnet test TeaMate.slnx --nologo --filter "FullyQualifiedName!~LiveApi40EvaluationTests"
   ```
   *(Для прогона 50 живых сценариев — 40 банковских + 10 живого поиска ЕРИП — против `http://localhost:8088` с записью истории в `tests/TeaMate.Tests/eval_logs/eval_history.md`: `dotnet test TeaMate.slnx --nologo --filter "FullyQualifiedName~LiveApi40EvaluationTests"`)*
2. **Сборка фронтенда (Angular 19) и обновление Nginx:**
   > Важно: контейнер `bankhack-nginx` монтирует статику из `./frontend/dist/bankhack-ui/browser`, поэтому после любых правок в `frontend/src` обязательно выполняйте `npm run build` и перезапускайте `bankhack-nginx`.
   ```powershell
   cd frontend
   npm run build
   cd ..
   docker restart bankhack-nginx
   ```
3. **Обновление контейнера бэкенда после правок в `src/`:**
   ```powershell
   docker compose up -d --build ai-gateway
   ```

---

## 4. Ключевые архитектурные инварианты (не нарушать при правках)

- **Zero-PII-to-LLM:** любые данные пользователя, аргументы `tool_calls` и JSON-ответы всех 28 банковских инструментов перед добавлением в `contents` LLM обязаны проходить через `_piiVault.TokenizeForLlm(sessionId, ...)`, а схемы инструментов не должны содержать сырых примеров УНП/PAN/IBAN.
- **Проверка принадлежности карт строго по `SHA-256(PAN)`:** никогда не сопоставляйте полный 16-значный номер карты с картами клиента по последним 4 цифрам (`Last4`) — используйте только `MatchOwnedCardByTokenOrRef` (`BankCard.ComputePanHash`).
- **Детерминированные слайдеры (`Tool-Driven Slot Sliders`):** никогда не парсите русский текст ответа LLM через `.Contains(...)` для показа UI-слайдеров — используйте только `ToolOutcome.QuickReplies` (`BuildSlotGroups`) и инструмент `ask_user_choice`.
- **Никаких эмодзи, имён инструментов и технических ID в ответах пользователю:** multi-tenant фильтр `ReplaceInternalRefsForUser(clientId, ...)` вырезает любые эмодзи, `<tool_call>`, имена всех инструментов из `RegisteredToolNameLeakRegex` и динамически заменяет `acc_*`/`card_*`/`cp_*` по продуктам текущего `clientId`.
- **Размер файлов:** поддерживайте модули компактными, разделяя крупные классы на логические `partial`-файлы.

---

## 5. Командная разработка через Spec-Kit (Spec-Driven Development)

В репозитории настроен общий **Spec-Kit** (`.specify/`, `.agents/skills/speckit-*`, `specs/`), чтобы все контрибьюторы и AI-агенты работали по единым архитектурным ограничениям и процессу планирования:

- **Единая Конституция проекта (обязательна к прочтению):** [.specify/memory/constitution.md](file:///c:/projects/BankHack/.specify/memory/constitution.md) — фиксирует жёсткие инварианты (`Zero-PII-to-LLM`, строгий `HITL`, объяснимость, `Tool-Driven Sliders`, идемпотентность и Quality Gates).
- **Актуальный план модернизации (B2B + слайдбары документов в чате):**
  - Спецификация: [specs/001-b2b-modernization/spec.md](file:///c:/projects/BankHack/specs/001-b2b-modernization/spec.md)
  - План реализации: [specs/001-b2b-modernization/plan.md](file:///c:/projects/BankHack/specs/001-b2b-modernization/plan.md)
  - Модели и синтетический датасет: [specs/001-b2b-modernization/data-model.md](file:///c:/projects/BankHack/specs/001-b2b-modernization/data-model.md)
  - Контракты API и слайдбаров: [bank-v1-api.md](file:///c:/projects/BankHack/specs/001-b2b-modernization/contracts/bank-v1-api.md), [chat-document-slider.md](file:///c:/projects/BankHack/specs/001-b2b-modernization/contracts/chat-document-slider.md)
  - Сценарии приёмки: [specs/001-b2b-modernization/quickstart.md](file:///c:/projects/BankHack/specs/001-b2b-modernization/quickstart.md)
- **Стандартный цикл работы контрибьютора (скиллы в `.agents/skills/`):**
  1. `/speckit-specify` — описать новую фичу в `specs/<NNN-name>/spec.md`.
  2. `/speckit-clarify` — снять неясности и граничные случаи.
  3. `/speckit-plan` — создать `plan.md`, `data-model.md`, `contracts/*`, `quickstart.md` с проверкой `Constitution Check`.
  4. `/speckit-tasks` — разбить план на конкретные задачи в `tasks.md`.
  5. `/speckit-analyze` и `/speckit-implement` — проверить согласованность артефактов и выполнить задачи.
- Локальное состояние переключения фич (`.specify/feature.json`) игнорируется через `.specify/.gitignore` и не коммитится в репозиторий.
