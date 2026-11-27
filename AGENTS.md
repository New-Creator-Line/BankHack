# AGENTS.md — Навигационная карта проекта BankHack для AI-агентов

Этот файл предназначен для кодовых AI-агентов (Antigravity, Cursor, Claude Code, Copilot и др.), чтобы мгновенно ориентироваться в архитектуре, модулях, контрактах и правилах сборки репозитория **BankHack**.

---

## 1. Обзор системы

- **Назначение:** Мобильный бизнес-банк ИП в стиле СберБизнес с защищённым Multi-Step AI-ассистентом (**152-ФЗ Zero-PII-to-LLM**, комплаенс **115-ФЗ**, двухфазное подтверждение платежей **HITL 2.0** и потоковая выдача **SSE**).
- **Стек:**
  - **Backend:** .NET 9 Minimal API (`TeaMate.slnx`: проекты `TeaMate.Core`, `TeaMate.AiGateway.Api`, `TeaMate.Tests`).
  - **Frontend:** Angular 19 Standalone Components (`frontend/`), стилизация под `sber.ru` (`#21a038`).
  - **Инфраструктура:** Docker Compose (`Nginx :80`, `AiGateway :8088`, `PostgreSQL 16 :5432`, `Langfuse :3000`, `Grafana :3001` + `Loki` + `ClickHouse`).

---

## 2. Где что лежит (Карта файлов)

### Backend — `src/TeaMate.Core/` (Ядро, логика агента, 152-ФЗ, LLM)

#### `Banking/` — Банковский домен и AI-агент (декомпозирован на `partial`-файлы)
| Файл | Что внутри |
|---|---|
| `BankingModels.cs` | Доменные модели: `BankClientProfile`, `BankAccount`, `BankCard`, `Counterparty`, `BankTransaction`, `PaymentIntent`, `TaxCalculationResult`, `SecurityAuditEntry`, `IAuditSink`, `ExecutionStepDto`, `GroundingReport`, `ConfirmationActionCard`, `UiNavigationAction`. |
| `BankAgentContracts.cs` | Контракты агента: интерфейс `IBankAiAgent`, `BankChatResponse`, `BankStreamEvent` (`step` \| `delta` \| `reset` \| `done`). |
| `BankAiAgent.cs` | Основной цикл `ProcessMessageAsync`: проверка согласия 152-ФЗ, токенизация входа, Multi-Step ReAct (до 6 шагов; `enable_thinking` только на 1-м шаге), память сессии (`_sessionHistory` с TTL 30 мин), отправка трейсов в Langfuse. |
| `BankAiAgent.PromptsAndSchemas.cs` | Системный промпт `StaticSystemPrompt`, фильтр Prompt Injection и нецелевых запросов `IsOffTopicOrPromptInjection` (отключает `tools` при попытке попросить код/HTML/JS/джейлбрейк) и декларации 11 банковских инструментов `GetBankingToolDeclarations()`. |
| `BankAiAgent.ToolExecutor.cs` | Выполнение инструментов `ExecuteBankingTool`: `get_accounts`, `get_cards`, `get_transactions`, `get_spending_analytics`, `find_counterparty`, `calculate_tax_usn`, `prepare_payment`, `prepare_card_transfer`, `prepare_phone_transfer`, `prepare_erip_payment`, `open_operation_screen`, `prepare_internal_transfer`, `prepare_card_freeze` + сборка `ConfirmationActionCard`. |
| `BankAiAgent.GroundingAndStreaming.cs` | Сверка денежных сумм в ответе с фактами инструментов (`VerifyAnswerGrounding`), потоковый детокенизатор `DetokenizingStreamer` и парсеры аргументов `JsonElement`. |
| `IBankService.cs` | Интерфейс банковского ядра `IBankService` и обёртка `BankOperationResult<T>`. |
| `MockBankService.cs` | Чтение счетов/карт/транзакций, расчёт УСН 6% и подготовка `PaymentIntent` (`PreparePayment`, `PrepareInternalTransfer`, `PrepareCardFreeze`, `PrepareCustomTransfer`). |
| `MockBankService.ConfirmAndAudit.cs` | Двухфазное подтверждение `ConfirmIntent` (RBAC, IDOR, TTL 5 мин, SHA-256 `ParametersHash`, constant-time OTP с блокировкой после 3 ошибок, `Idempotency-Key`), отмена `CancelIntent`, проверка 115-ФЗ и журнал аудита ИБ. |
| `MockBankService.SeedData.cs` | Демо-профили (`100001` Владелец ИП Смирнов, `100004` Бухгалтер, `200001` ИП Петров), счета, карты, контрагенты и транзакции. |

#### `Privacy/` — Контур 152-ФЗ, DLP и PII Vault
| Файл | Что внутри |
|---|---|
| `SensitiveDataDetector.cs` | Детектор 11 категорий ПДн: карты (алгоритм Луна + 16-значные номера с префиксами `2..6`), CVV/CVC, PIN/OTP, 20-значные счета, паспорта РФ, СНИЛС, ИНН, БИК, телефоны, email, ФИО. |
| `PiiVaultService.cs` | Сессионное хранилище `IPiiVaultService` с шифрованием **AES-256-GCM**: `TokenizeForLlm` (замена на `[CARD_1]`, `[PHONE_1]`, удаление секретов в `[REDACTED_SECRET]`), `SafeDeTokenizeForUser` (для текста чата — маскирует карты и паспорта), `DeTokenizeForEditableForm` (для полей ввода формы перевода и окна подтверждения — возвращает полный номер или `""` для выдуманных моделью токенов). |
| `OutboundLlmDlpGuard.cs` | `OutboundLlmDlpGuardHandler` (`DelegatingHandler` на `HttpClient`): fail-closed проверка перед отправкой запроса во внешнюю LLM, бросает `PiiLeakBlockedException` при обнаружении сырых ПДн. |

#### `Llm/` — Клиент LLM (OpenAI / NVIDIA NIM)
| Файл | Что внутри |
|---|---|
| `LlmContracts.cs` | Интерфейсы `ILlmClient`, `INvidiaClient`, `IGeminiClient`, типизированные модели `ChatMessage`, `ChatToolCall`, `ChatToolCallFunction`, `GeminiTurnResponse`, `GeminiFunctionCall`, `GeminiCallStats`. |
| `GeminiClient.cs` | Класс `NvidiaClient`: отправка запросов, ротация API-ключей, Circuit Breaker на 3 мин при сбое основной модели, TTFB-таймаут 15 с на каждой попытке, учёт RPM. |
| `NvidiaClient.Serialization.cs` | Сборка тела запроса `BuildNvidiaRequestBody`, кэш схем инструментов `NormalizedToolsCache` и потоковый SSE-парсер `ParseNvidiaStreamResponseAsync` (никогда не выводит внутренний `reasoning_content` пользователю). |

#### `Resilience/`, `Security/`, `Telemetry/`, `Configuration/`, `Data/`
| Файл | Что внутри |
|---|---|
| `Resilience/LlmLoadBalancer.cs` | Ограничитель параллельных запросов и RPM-очередь (ожидание RPM выполняется до захвата слота параллелизма). |
| `Resilience/RollbackSystem.cs` | `RollbackManager`: политика повторов только для транзиентных ошибок (`408`, `429`, `>= 500`, сетевые ошибки). |
| `Security/DemoAuthService.cs` | Вход по логину/паролю, выпуск и проверка HMAC-SHA256 Bearer-токенов, защита от перебора пароля. |
| `Security/PerimeterDefenseMiddleware.cs` | Блокировка бот-сканеров (`sqlmap`, `nmap`, `nikto`) и зондирования закрытых путей (`.env`, `.git`, `phpmyadmin`). |
| `Telemetry/LangfuseContracts.cs` | Интерфейс `ILangfuseClient` и `LangfuseOptions`. |
| `Telemetry/LangfuseClient.cs` | Формирование событий `trace-create`, `span-create`, `generation-create`, `event-create`, `score-create`. |
| `Telemetry/LangfuseIngestionQueue.cs` | Неблокирующая очередь `Channel<JsonElement>` (`DropOldest`, 10 000 элементов) и фоновый воркер `LangfuseIngestionWorker` (отправка пачками до 50 событий раз в 1 с). |
| `Configuration/TeaMateConfig.cs` | Загрузчик и POCO-модели для `config.yaml`. |
| `Data/PostgresAuditSink.cs` | Асинхронная запись событий ИБ в таблицу `security_audit_log` PostgreSQL. |

---

### Backend API — `src/TeaMate.AiGateway.Api/`
| Файл | Что внутри |
|---|---|
| `Program.cs` | Точка входа, регистрация DI, настройка `NvidiaHttpClient` с `OutboundLlmDlpGuardHandler`, `LangfuseIngestionWorker`, `/health`. |
| `Banking/BankApiContracts.cs` | DTO запросов (`LoginRequest`, `BankChatRequest`, `DirectPrepareTransferRequest`, `ConfirmPaymentRequest`, `CancelPaymentRequest`, `Fz152ConsentRequest`, `DlpPreviewRequest`) и `PiiVaultCleanupHostedService`. |
| `Banking/BankEndpoints.cs` | Эндпоинты `/api/auth/login` и `/api/bank/*` (`/chat`, `/chat/stream` SSE, `/payments/prepare-direct`, `/demo-sms/{intentId}`, `/payments/confirm`, `/payments/cancel`, `/accounts`, `/cards`, `/transactions`, `/intents`). |
| `Banking/BankEndpoints.Privacy.cs` | Эндпоинты `/api/privacy/*` (`/consent`, `/audit`, `DELETE /me/tokens`, `/dlp-preview`). |

---

### Frontend — `frontend/src/app/` (Angular 19, каждый компонент разделён на `.ts`, `.html`, `.scss`)
| Файл / Компонент | Что внутри |
|---|---|
| `models/bank.models.ts` | Все TypeScript-интерфейсы и DTO (`BankAccountDto`, `BankCardDto`, `BankTransactionDto`, `ConfirmationActionCard`, `UiNavigationAction`, `BankChatResponse`, `IntentResolutionEvent` и др.). |
| `services/bank-api.service.ts` | Сервис `BankApiService`: авторизация, REST-запросы, SSE-клиент `sendChatStream` (с fallback на `/api/bank/chat` при 404) и реактивная синхронизация статусов операций `intentResolved$` по `intentId` и `flowId`. |
| `utils/markdown.util.ts` | Функция `renderChatMarkdown`: безопасный парсер Markdown → HTML для ответов AI-ассистента. |
| `app.component.{ts,html,scss}` | Корневой компонент: 4 вкладки нижнего меню (`Главная`, `Продукты`, `Платежи`, `История`), модалка чата (`[hidden]="!aiModalOpen"` — открывается только по кнопке чата сверху), экран формы перевода и попап подтверждения OTP. |
| `components/ai-agent-modal.component.{ts,html,scss}` | Экран чата с AI-ассистентом: потоковый рендеринг Markdown и компактные карточки операций (зелёная рамка `✓ Операция выполнена` при подтверждении, красная рамка `✕ Операция отменена` + кнопка `Повторить операцию` при отмене). |
| `components/transfer-screen.component.{ts,html,scss}` | Нативная форма перевода (на карту / по номеру телефона / ЕРИП) с предзаполнением полных реквизитов. |
| `components/confirm-popup.component.{ts,html,scss}` | Всплывающая шторка подтверждения операции одноразовым SMS-кодом (OTP). |
| `components/home-tab.component.{ts,html,scss}` | Главный экран: баланс, карусель счетов и карт, быстрые переводы, избранное. |
| `components/payments-tab.component.{ts,html,scss}` | Экран платежей и переводов. |
| `components/history-tab.component.{ts,html,scss}` | Экран истории операций с фильтрацией и динамическим расчётом дат периода. |
| `components/login-screen.component.{ts,html,scss}` | Экран входа с быстрым выбором демо-профиля (Владелец ИП / Бухгалтер). |
| `../styles.scss` | Глобальная палитра в стиле `sber.ru` (`--sber-green: #21a038`, градиенты, скругления). |

---

## 3. Команды сборки, проверки и деплоя

1. **Прогон всех тестов бэкенда (.NET 9):**
   ```powershell
   dotnet test TeaMate.slnx --nologo
   ```
2. **Сборка фронтенда (Angular 19):**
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

- **Zero-PII-to-LLM:** любые данные пользователя и ответы банковских инструментов перед добавлением в `contents` LLM обязаны проходить через `_piiVault.TokenizeForLlm(sessionId, ...)`.
- **Полные номера в формах, маскированные в тексте:** для текста чата используется `SafeDeTokenizeForUser`, а для редактируемых полей формы перевода и карточки подтверждения — `DeTokenizeForEditableForm`.
- **Никаких технических бейджей `152-ФЗ` / `115-ФЗ: green` в UI:** пользовательский интерфейс должен оставаться чистым банковским приложением в стиле Сбера.
- **Размер файлов:** поддерживайте модули компактными (до ~400–450 строк), вынося новые контракты в `*Contracts.cs` / `bank.models.ts`, а крупные классы разделяя на логические `partial`-файлы.
