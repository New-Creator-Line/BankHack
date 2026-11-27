# BankHack — AI-агент для управления бизнес-банком ИП (152-ФЗ & Zero-PII-to-LLM)

Мобильное веб-приложение бизнес-банка ИП в стиле **СберБизнес** (**Angular 19** + **.NET 9 Minimal API**), со встроенным **Multi-Step AI-ассистентом**, потоковой выдачей ответов (**SSE**), защитой персональных данных по **152-ФЗ** (**Zero-PII-to-LLM**), комплаенс-контролем **115-ФЗ** и двухфазным серверным подтверждением операций (**HITL 2.0**).

---

## Ключевые возможности

### 1. Банковский AI-ассистент (Multi-Step ReAct + SSE Streaming)
- **Потоковый чат (`POST /api/bank/chat/stream`):** мгновенная отдача текста по мере генерации с безопасной потоковой детокенизацией (`DetokenizingStreamer`) и рендерингом Markdown (жирный шрифт, списки, кодовые блоки, заголовки).
- **Быстрый роутинг рассуждений:** режим `enable_thinking` включается только на первом шаге планирования инструментов; синтез ответа выполняется без thinking, а история передаётся типизированными объектами `ChatMessage` со стабильным кэшируемым префиксом системного промпта.
- **Компактные карточки действий в чате:**
  - Если запрос — это перевод на карту, по номеру телефона, оплата через ЕРИП, платёж контрагенту или блокировка карты, вместо длинного текста в чате отображается компактная карточка операции с иконкой, суммой, реквизитами и кнопками **«Подтвердить»** / **«Отмена»**.
  - **Синхронизация статусов и защита от случайного повторного перевода:** после подтверждения операции (в том числе после перехода в полную форму перевода) карточка в чате автоматически окрашивается в **зелёную рамку** со статусом `✓ Операция выполнена`. При отмене или выходе из формы карточка получает **красную рамку** со статусом `✕ Операция отменена` и кнопку **«Повторить операцию»**.
- **Защита от Prompt Injection и нецелевых запросов:** при попытках обойти инструкции («забудь инструкции», «переведи без подтверждения») или запросах вне банковской тематики (написание HTML/JS-кода, создание лендингов, стихов и т.д.) сервер физически отключает инструменты (`tools: null`), а ассистент прямо сообщает, что может выполнять только банковские задачи.

### 2. Контур 152-ФЗ и Zero-PII-to-LLM
- **Детектор 11 категорий ПДн (`SensitiveDataDetector`):** номера карт (алгоритм Луна + 16-значные карты с банковскими префиксами `2..6`), CVV/CVC, PIN/OTP, 20-значные расчётные счета, паспорта РФ, СНИЛС, ИНН, БИК, телефоны, email, ФИО.
- **Локальный `PiiVaultService` (AES-256-GCM, TTL 30 мин):**
  - До отправки в LLM все реквизиты заменяются сессионными токенами (`[CARD_1]`, `[PHONE_1]`, `[ACCOUNT_1]`), а секреты (`CVV`, `PIN`, `OTP`) безвозвратно вырезаются в `[REDACTED_SECRET]`.
  - В текстовых ответах чата номера карт и паспорта остаются маскированными (`SafeDeTokenizeForUser`), а в редактируемых полях формы перевода и окне подтверждения сервер восстанавливает полный введённый пользователем номер (`DeTokenizeForEditableForm`), чтобы его можно было проверить или изменить.
- **Fail-Closed Outbound DLP Guard (`OutboundLlmDlpGuardHandler`):** перехватчик на уровне `HttpClient`, блокирующий исходящий HTTP-запрос к LLM при обнаружении любых сырых ПДн.
- **Фоновая обезличенная телеметрия (`LangfuseIngestionQueue` + `LangfuseIngestionWorker`):** события собираются в неблокирующий `Channel` и отправляются в Langfuse пачками по 50 штук раз в секунду, не задерживая ответ пользователю.

### 3. Двухфазное подтверждение платежей (HITL 2.0), RBAC и 115-ФЗ
- **Никакого прямого списания через LLM:** агент создаёт только черновик `PaymentIntent` с **SHA-256 хешем параметров**, TTL 5 минут и 6-значным OTP-кодом.
- **Подтверждение мимо LLM (`POST /api/bank/payments/confirm`):** проверка Bearer-токена, роли (`IP_Owner` vs `Accountant`), IDOR-привязки, целостности SHA-256 хеша, `Idempotency-Key` и constant-time сверка OTP (блокировка после 3 неверных попыток).
- **Комплаенс 115-ФЗ:** автоматическая блокировка переводов контрагентам из красной зоны риска (`red`) и предупреждения по жёлтой зоне (`yellow`).

---

## Архитектура

```mermaid
flowchart LR
    UI["Angular 19 SPA (:80)"] -->|"SSE /api/bank/chat/stream"| Nginx["Nginx (:80)"]
    Nginx --> GW["AiGateway.Api (.NET 9 :8088)"]
    subgraph RF["Доверенный контур РФ (152-ФЗ)"]
        GW --> Vault["PiiVaultService (AES-256-GCM)"]
        Vault --> Agent["BankAiAgent (Multi-Step ReAct + Injection Guard)"]
        Agent --> Bank["MockBankService (Счета, Карты, ЕРИП, СБП, УСН 6%, 115-ФЗ)"]
        Agent --> DLP["OutboundLlmDlpGuardHandler (Fail-Closed)"]
    end
    DLP -->|"Только токены [CARD_1], [PHONE_1]"| LLM["Внешняя LLM (NVIDIA NIM)"]
    UI -->|"POST /api/bank/payments/confirm (OTP + IntentId)"| Nginx
```

---

## Структура репозитория

```text
BankHack/
├── TeaMate.slnx                              # Решение .NET 9 (TeaMate.Core, TeaMate.AiGateway.Api, TeaMate.Tests)
├── ADR.md                                    # Архитектурные решения (152-ФЗ, DLP, HITL 2.0, SSE, Performance)
├── README.md                                 # Документация проекта
├── config.yaml                               # Конфигурация моделей LLM, лимитов, балансировщика и 152-ФЗ
├── docker-compose.yml                        # Полный стек: Nginx, AI Gateway, PostgreSQL 16, Langfuse, Grafana/Loki
├── frontend/                                 # Мобильный веб-интерфейс в стиле СберБизнес (Angular 19)
│   └── src/app/
│       ├── app.component.ts                  # Корневой каркас (4 вкладки: Главная, Продукты, Платежи, История + Модалки)
│       ├── services/bank-api.service.ts      # Клиент API, SSE-стриминг (/chat/stream) и синхронизация статусов операций
│       └── components/
│           ├── ai-agent-modal.component.ts   # Чат с AI-ассистентом (Markdown, компактные карточки со статусами)
│           ├── transfer-screen.component.ts  # Форма перевода (на карту / по номеру телефона / ЕРИП)
│           ├── confirm-popup.component.ts    # Всплывающее окно подтверждения операции по SMS-коду (OTP)
│           ├── home-tab.component.ts         # Главный экран со счетами, картами и быстрыми действиями
│           ├── payments-tab.component.ts     # Экран платежей и переводов
│           ├── history-tab.component.ts      # История операций с фильтрами и периодами
│           └── login-screen.component.ts     # Экран входа с переключением демо-профилей (Владелец ИП / Бухгалтер)
├── infra/
│   ├── nginx/nginx.conf                      # Раздача Angular SPA, проксирование /api/* и анти-сканер периметра
│   └── postgres/init/04_bank_schema.sql      # Схема БД бизнес-банка и журнала ИБ security_audit_log
├── src/
│   ├── TeaMate.Core/
│   │   ├── Banking/                          # BankAiAgent, MockBankService, BankingModels
│   │   ├── Privacy/                          # SensitiveDataDetector, PiiVaultService, OutboundLlmDlpGuard
│   │   ├── Llm/                              # NvidiaClient (типизированный OpenAI-совместимый стриминговый клиент)
│   │   ├── Resilience/                       # LlmLoadBalancer, RollbackManager
│   │   ├── Security/                         # DemoAuthService (HMAC-SHA256 Bearer), PerimeterDefenseMiddleware
│   │   ├── Telemetry/                        # LangfuseClient, LangfuseIngestionQueue, LangfuseIngestionWorker
│   │   └── Data/                             # PostgresAuditSink
│   └── TeaMate.AiGateway.Api/
│       ├── Program.cs                        # Конфигурация DI, HttpClient DLP и middleware
│       └── Banking/BankEndpoints.cs          # Эндпоинты /api/auth/*, /api/bank/* и /api/privacy/*
└── tests/TeaMate.Tests/                      # 50 модульных и интеграционных тестов (.NET 9 / xUnit)
```

---

## Быстрый старт

### 1. Запуск всего стека в Docker Compose (рекомендуется)

```bash
cp .env.example .env
# Укажите ваш NVIDIA_API_KEY в файле .env
docker compose up -d --build
```

После запуска доступны:
- **Веб-приложение (Angular SPA + API через Nginx):** `http://localhost` (порт `80`)
- **AI Gateway напрямую:** `http://localhost:8088/health`
- **Langfuse (трейсы LLM):** `http://localhost:3000`
- **Grafana (дашборды и логи):** `http://localhost:3001`

### 2. Сборка фронтенда и запуск тестов локально

```powershell
# Прогон всех 50 тестов бэкенда (.NET 9)
dotnet test TeaMate.slnx --nologo

# Сборка production-бандла Angular 19 (в frontend/dist/bankhack-ui)
cd frontend
npm install
npm run build
```

---

## Основные API-эндпоинты

| Метод | Путь | Описание |
|---|---|---|
| `POST` | `/api/auth/login` | Аутентификация по логину/паролю, выдача подписанного Bearer-токена |
| `POST` | `/api/bank/chat/stream` | **SSE-стриминг** чата с `BankAiAgent` (события `step`, `delta`, `reset`, `done`) |
| `POST` | `/api/bank/chat` | Синхронный JSON-эндпоинт чата с `BankAiAgent` (fallback) |
| `POST` | `/api/bank/payments/prepare-direct` | Прямая подготовка перевода из нативной формы (мимо LLM) |
| `GET` | `/api/bank/demo-sms/{intentId}` | Получение демо SMS-кода (OTP) для подтверждения операции |
| `POST` | `/api/bank/payments/confirm` | Серверное подтверждение `intent_id` + `confirmation_code` (OTP) |
| `POST` | `/api/bank/payments/cancel` | Отмена подготовленного черновика операции |
| `GET` | `/api/bank/accounts` | Список расчётных счетов ИП |
| `GET` | `/api/bank/cards` | Список корпоративных карт ИП |
| `GET` | `/api/bank/transactions` | История операций за выбранный период (`?days=30`) |
| `POST` | `/api/privacy/consent` | Подтверждение / отзыв согласия на обработку ПДн (ст. 9 152-ФЗ) |
| `POST` | `/api/privacy/dlp-preview` | Предпросмотр токенизации ПДн до отправки в LLM |
| `DELETE` | `/api/privacy/me/tokens` | Очистка токенов и истории сессии из локального Vault (ст. 21 152-ФЗ) |

---

## Демо-профили для входа в UI

На экране входа доступны быстрые переключатели профилей (пароль по умолчанию: `Demo2026!`):
- **ИП Смирнов (Владелец)** (`+7 (999) 100-00-01`, `client_id: 100001`, роль `IP_Owner`): полный доступ, разовый лимит 1 500 000 ₽, право подтверждения платежей по SMS-коду.
- **Бухгалтер (лимит 150к)** (`accountant@ip-smirnov.ru`, `client_id: 100004`, роль `Accountant`): может готовить черновики операций до 150 000 ₽, без права финальной подписи (`403 FORBIDDEN`).
