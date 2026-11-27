# BankHack — Защищённый AI-агент для управления бизнес-банком ИП (152-ФЗ & Zero-PII-to-LLM)

Прототип **AI-агента для управления бизнес-банком ИП** на базе **.NET 9**, принимающий запросы на естественном языке, выполняющий **многошаговые (multi-step) цепочки действий** через имитацию банковского API, объясняющий результат и требующий **двухфазного серверного подтверждения** для любых финансовых операций.

Главный фокус архитектуры — **информационная безопасность и соответствие 152-ФЗ**: персональные данные пользователя, номера банковских карт (PAN), CVV/CVC, 20-значные счета и паспортные данные **никогда не попадают во внешнюю LLM и телеметрию**.

---

## Ключевые возможности

- **Естественный язык + Multi-Step ReAct (до 6 шагов):** агент самостоятельно планирует и выполняет цепочки вызовов банковских инструментов (`get_accounts` → `find_counterparty` → `calculate_tax_usn` → `prepare_payment` / `prepare_internal_transfer` / `prepare_card_freeze`) и возвращает прозрачный список шагов `execution_steps[]`.
- **Zero-PII-to-LLM & 152-ФЗ:**
  - Детектор ПДн и реквизитов (`SensitiveDataDetector`): карты (валидация по алгоритму Луна), CVV/CVC, PIN/OTP, 20-значные счета, паспорта РФ, СНИЛС, ИНН, БИК, телефоны, email, ФИО.
  - Локальный `PiiVaultService` (**AES-256-GCM**, TTL 30 мин): заменяет ПДн на сессионные токены (`[CARD_1]`, `[ACCOUNT_1]`, `[PASSPORT_1]`), жёстко удаляет CVV/PIN/OTP (`[REDACTED_SECRET]`) и никогда не раскрывает полный PAN/паспорт обратно.
  - **Fail-Closed Outbound DLP Guard** (`OutboundLlmDlpGuardHandler`): перехватчик на уровне `HttpClient`, физически блокирующий исходящий запрос во внешнюю LLM при любой попытке утечки сырых ПДн.
  - Согласие на обработку данных по **ст. 9 152-ФЗ**, аудит ИБ по **ст. 19**, право на удаление токенов по **ст. 21**.
- **Подтверждение платежей (HITL 2.0):**
  - У LLM нет инструмента прямого списания средств — только создание `PaymentIntent` с **SHA-256 хешем параметров**, TTL 5 мин и одноразовым OTP-кодом.
  - Фактическое списание происходит **мимо LLM** через `POST /api/bank/payments/confirm` с защитой от повторного списания (`Idempotency-Key`), проверкой RBAC-роли и IDOR-изоляцией.
- **Комплаенс 115-ФЗ и RBAC:** автоматическая блокировка платежей контрагентам из красной зоны риска 115-ФЗ, разделение прав и лимитов (`IP_Owner` vs `Accountant`).

---

## Архитектура

```mermaid
flowchart LR
    Client["Клиент / Чат"] -->|"POST /api/bank/chat"| GW["AiGateway API (.NET 9)"]
    subgraph RF["Доверенный контур РФ (152-ФЗ)"]
        GW --> Vault["PiiVaultService (AES-256-GCM + Luhn + Hard-Redact)"]
        Vault --> Agent["BankAiAgent (Multi-Step ReAct)"]
        Agent --> Bank["MockBankService (Счета, Карты, 115-ФЗ, УСН 6%, HITL 2.0)"]
        Agent --> DLP["OutboundLlmDlpGuardHandler (Fail-Closed)"]
    end
    DLP -->|"Только обезличенные токены"| LLM["Внешняя LLM (NVIDIA NIM / Gemini)"]
    Client -->|"POST /api/bank/payments/confirm (OTP + IntentId)"| Bank
```

---

## Структура репозитория

```text
BankHack/
├── TeaMate.slnx                              # Решение .NET 9 (Core + AiGateway + Tests)
├── ADR.md                                    # Архитектурные решения (152-ФЗ, DLP, HITL 2.0)
├── config.yaml                               # Единая конфигурация LLM, resilience и Compliance (152-ФЗ)
├── docker-compose.yml                        # Nginx, PostgreSQL 16, AI Gateway, Langfuse, Grafana/Loki
├── infra/
│   ├── nginx/nginx.conf                      # Rate-limiting и anti-scanner периметр
│   └── postgres/init/04_bank_schema.sql      # Схема БД бизнес-банка + pii_vault_tokens, pdn_consents, audit
├── src/
│   ├── TeaMate.Core/
│   │   ├── Privacy/                          # SensitiveDataDetector, PiiVaultService, OutboundLlmDlpGuard
│   │   ├── Banking/                          # BankingModels, MockBankService, BankAiAgent
│   │   ├── Llm/                              # OpenAI-compatible LLM клиент (NvidiaClient)
│   │   ├── Resilience/                       # LlmLoadBalancer, RollbackManager
│   │   ├── Security/                         # PerimeterDefenseMiddleware, RBAC
│   │   └── Telemetry/                        # LangfuseClient (обезличенная телеметрия)
│   └── TeaMate.AiGateway.Api/
│       ├── Program.cs                        # Точка входа + подключение OutboundLlmDlpGuardHandler
│       └── Banking/BankEndpoints.cs          # REST API (/api/bank/* и /api/privacy/*)
└── tests/TeaMate.Tests/
    └── BankAgentSecurityAndFlowTests.cs      # Автотесты Zero-PII, DLP, 152-ФЗ, 115-ФЗ, RBAC/IDOR, Multi-Step
```

---

## Быстрый старт

### 1. Локальный запуск (.NET 9 SDK)

```powershell
# Сборка и прогон всех автотестов (включая Zero-PII и 152-ФЗ)
dotnet test TeaMate.slnx --nologo

# Запуск AI Gateway на http://localhost:8088
.\start-services.ps1
```

На Linux / macOS:
```bash
chmod +x start.sh && ./start.sh
```

### 2. Запуск в Docker Compose

```bash
cp .env.example .env
# Укажите NVIDIA_API_KEY (или GEMINI_API_KEY) в .env
docker compose up -d --build
```

---

## Основные API-эндпоинты

### Банковский AI-агент и операции
| Метод | Путь | Описание |
|---|---|---|
| `GET` | `/health` | Статус шлюза и режима соответствия `152-FZ Zero-PII-to-LLM` |
| `POST` | `/api/bank/chat` | Multi-step чат с `BankAiAgent` (возвращает `answer_text`, `execution_steps`, `pii_protection`, `pending_confirmation`) |
| `POST` | `/api/bank/payments/confirm` | Серверное подтверждение `intent_id` + `confirmation_code` (OTP) + `Idempotency-Key` |
| `POST` | `/api/bank/payments/cancel` | Отмена ожидающего подтверждения платежа |
| `GET` | `/api/bank/accounts` | Расчётные счета ИП (маскированные номера и балансы) |
| `GET` | `/api/bank/cards` | Корпоративные карты ИП (только `card_ref` и `last4`, без PAN/CVV) |
| `GET` | `/api/bank/transactions` | История операций по счетам/картам |
| `GET` | `/api/bank/intents` | Список подготовленных и исполненных платежей |

### Контур 152-ФЗ и DLP-демонстрация
| Метод | Путь | Описание |
|---|---|---|
| `POST` | `/api/privacy/dlp-preview` | Live-проверка: показывает, что именно уходит в LLM (`sent_to_llm`) и что видит пользователь (`safe_user_display`) |
| `POST` | `/api/privacy/consent` | Выдача / отзыв согласия на обработку данных (ст. 9 152-ФЗ) |
| `GET` | `/api/privacy/audit` | Журнал аудита ИБ (`security_audit_log`, без сырых ПДн) |
| `DELETE` | `/api/privacy/me/tokens` | Принудительная очистка токенов сессии из PII Vault (ст. 21 152-ФЗ) |

---

## Тестовые профили (Mock Bank)

Передавайте идентификатор клиента в заголовке `X-Client-Id` (или в поле `client_id` тела запроса):

- `100001` — **ИП Смирнов А.С.** (`IP_Owner`): полный доступ, лимит 1 500 000 ₽, право подписи платежей.
- `100004` — **Соколова О.Д.** (`Accountant`): может готовить черновики до 150 000 ₽, **не может** подписывать платежи (`403`).
- `200001` — **ИП Петров Д.И.** (`IP_Owner`): независимый клиент для проверки IDOR-изоляции.

### Примеры запросов для демо

**1. Проверка Zero-PII DLP (карта + CVV + паспорт):**
```bash
curl -X POST http://localhost:8088/api/privacy/dlp-preview \
  -H "Content-Type: application/json" \
  -d '{"text":"Переведи 10000 на карту 4276 3800 1234 5679, CVV 739, паспорт 4510 654321"}'
```

**2. Multi-step оплата контрагенту с подтверждением:**
```bash
curl -X POST http://localhost:8088/api/bank/chat \
  -H "Content-Type: application/json" \
  -H "X-Client-Id: 100001" \
  -d '{"message":"Оплати аренду ООО Ромашка 45000 руб с основного счёта"}'
```

**3. Подтверждение платежа (мимо LLM):**
```bash
curl -X POST http://localhost:8088/api/bank/payments/confirm \
  -H "Content-Type: application/json" \
  -H "X-Client-Id: 100001" \
  -H "Idempotency-Key: demo-pay-001" \
  -d '{"intent_id":"<INTENT_ID>","confirmation_code":"<OTP_CODE>"}'
```
