# Architecture Decision Records (ADR) — AI-агент для управления бизнес-банком ИП (152-ФЗ & Zero-PII-to-LLM)

Документ фиксирует ключевые архитектурные решения прототипа **AI-агента для управления бизнес-банком ИП** с приоритетом информационной безопасности, изоляции персональных данных и платёжных реквизитов от внешней LLM, а также соответствия **152-ФЗ** и комплаенсу **115-ФЗ**.

---

## ADR-001: Контур Zero-PII-to-LLM и локальный PII Vault (152-ФЗ)

- **Статус:** Принято и реализовано
- **Контекст:** Внешние LLM (NVIDIA NIM / Gemini / OpenAI) находятся вне доверенного банковского периметра РФ. Передача в промпт или историю диалога номеров банковских карт (PAN), CVV/CVC, 20-значных расчётных счетов, паспортов РФ, СНИЛС, телефонов и ФИО нарушает **152-ФЗ** (ст. 18 ч. 5 — локализация ПДн в РФ, ст. 19 — защита ПДн) и банковскую тайну.
- **Решение:**
  1. **Детектор чувствительных данных** (`src/TeaMate.Core/Privacy/SensitiveDataDetector.cs`) выявляет PAN (с проверкой контрольной суммы по алгоритму Луна), CVV/CVC, PIN/OTP/пароли, 20-значные счета РФ (`407/408/301/302/423...`), паспорта РФ, СНИЛС, ИНН, БИК, телефоны, email и ФИО.
  2. **Локальный PII Vault** (`src/TeaMate.Core/Privacy/PiiVaultService.cs`) выполняет детерминированную псевдонимизацию в рамках сессии (`[CARD_1]`, `[ACCOUNT_1]`, `[PASSPORT_1]` и т.д.) с шифрованием значений **AES-256-GCM** и ограниченным TTL (30 мин).
  3. **Hard-Redact секретов:** CVV/CVC, PIN и OTP-коды **никогда не сохраняются даже в Vault** — они немедленно уничтожаются (`[REDACTED_SECRET]`), а пользователю возвращается предупреждение ИБ.
  4. **Безопасная детокенизация (`SafeDeTokenizeForUser`):** на выходе пользователю никогда не восстанавливаются полные номера карт, паспорта и СНИЛС — отображаются только маскированные формы (`карта •••• 5679`, `паспорт •••• ••••••`, `40802•••••••••••3456`).
  5. **Право на удаление (ст. 21 152-ФЗ):** реализован эндпоинт `DELETE /api/privacy/me/tokens` для немедленной очистки Vault-сессии.
- **Последствия:**
  - Внешняя LLM получает строго обезличенные данные, по которым невозможно идентифицировать субъекта ПДн.
  - Прозрачность подтверждается полем `pii_protection` в каждом ответе агента и live-инспектором `POST /api/privacy/dlp-preview`.

---

## ADR-002: Fail-Closed исходящий DLP-барьер на уровне HttpClient

- **Статус:** Принято и реализовано
- **Контекст:** Ошибки в логике формирования промптов или в ответах инструментов не должны приводить к утечке сырых ПДн или номеров карт во внешнюю сеть.
- **Решение:**
  - Внедрён `OutboundLlmDlpGuardHandler` (`src/TeaMate.Core/Privacy/OutboundLlmDlpGuard.cs`) в качестве `DelegatingHandler` для `NvidiaHttpClient` в `src/TeaMate.AiGateway.Api/Program.cs`.
  - Перед каждым `HttpClient.SendAsync` в сторону внешней LLM тело запроса сканируется на критичные утечки (PAN по Луну, CVV, PIN/OTP, 20-значный счёт, паспорт РФ, СНИЛС, телефон).
  - При обнаружении совпадения запрос **жёстко прерывается исключением `PiiLeakBlockedException`** до отправки по сети (принцип *fail-closed*).
- **Последствия:** Гарантированная архитектурная страховка второго эшелона даже при ошибках в верхних слоях приложения.

---

## ADR-003: Криптографическое двухфазное подтверждение платежей (HITL 2.0)

- **Статус:** Принято и реализовано
- **Контекст:** Подтверждение финансовых операций текстовым сообщением в чате («Да, подтверждаю») уязвимо для **Prompt Injection** и подмены параметров платежа между шагами агента.
- **Решение:**
  1. У AI-агента (`BankAiAgent`) **физически отсутствует инструмент списания денег**. Доступны только подготовительные инструменты: `prepare_payment`, `prepare_internal_transfer`, `prepare_card_freeze`.
  2. Подготовка создаёт серверную запись `PaymentIntent` со статусом `pending_confirmation`, **SHA-256 хешем неизменяемых параметров** (`ParametersHash`), одноразовым 6-значным кодом подтверждения (`ConfirmationCode`) и коротким сроком жизни (**TTL = 5 минут**).
  3. Подтверждение и фактическое списание выполняются **строго мимо LLM** через REST-эндпоинт `POST /api/bank/payments/confirm` с проверкой владельца (IDOR), роли (`payments:confirm`), срока действия, целостности SHA-256 хеша, constant-time сверкой OTP и защитой от двойного списания через `Idempotency-Key`.
- **Последствия:** Даже при полной компрометации промпта или попытке prompt injection злоумышленник не может провести платёж или изменить его сумму/получателя.

---

## ADR-004: Прямой контур Nginx -> AiGateway -> BankAiAgent -> MockBankService + Angular SPA

- **Статус:** Принято и реализовано
- **Контекст:** Промежуточный оркестратор `n8n`, внешние Telegram-вебхуки и облачные аудиодвижки создают лишние точки хранения и утечки ПДн, а также увеличивают latency и вес Docker-образов.
- **Решение:**
  - Полностью удалены `n8n`, Telegram-интеграция и облачные аудиодвижки; Angular 19 SPA раздаётся напрямую через `Nginx` (`:80`) с заголовками безопасности (CSP, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`).
  - Запрос чата идёт по кратчайшему защищённому пути: `Nginx (anti-scanner + rate-limit + security headers) -> AiGateway.Api (Bearer Auth) -> BankAiAgent -> MockBankService`.
  - В `BankAiAgent` включён полноценный **Multi-Step ReAct цикл** (до 6 шагов), обезличенная память диалога по сессии, проверка сумм по фактам (`grounding`), подробные `execution_steps[]` (аргументы, источник, код причины, длительность) и трейсинг каждого шага (`CreateGenerationAsync` / `CreateSpanAsync`) в Langfuse.
  - Журнал аудита ИБ (`security_audit_log`) асинхронно сохраняется в PostgreSQL через `PostgresAuditSink`.
- **Последствия:** Снижение latency, минимизация поверхности атаки по 152-ФЗ, полная прозрачность цепочек и аутентификация всех API-вызовов.

---

## ADR-005: Ролевая модель (RBAC), IDOR-изоляция, 115-ФЗ и согласие по ст. 9 152-ФЗ

- **Статус:** Принято и реализовано
- **Контекст:** В бизнес-банке ИП с финансами могут работать разные роли (владелец ИП, бухгалтер), а также несколько независимых клиентов ИП. Кроме того, необходимо контролировать благонадёжность контрагентов и наличие согласия субъекта ПДн.
- **Решение:**
  - **RBAC + лимиты подписи:** роль `IP_Owner` имеет право подготовки и подписи платежей (`payments:prepare`, `payments:confirm`, `cards:freeze`), роль `Accountant` ограничена разовым лимитом 150 000 ₽ на платежи и внутренние переводы, не имеет права блокировки карт (`cards:freeze`) и **не имеет права подписи** (`confirm_intent` возвращает `403 FORBIDDEN`).
  - **IDOR-изоляция:** все счета, карты, транзакции и `PaymentIntent` жёстко привязаны к `OwnerClientId`; попытка доступа или подтверждения чужого `intent_id` блокируется и пишется в `security_audit_log`.
  - **Защита OTP от брутфорса:** после 3 неверных попыток ввода одноразового кода `PaymentIntent` переводится в статус `locked` (`OTP_MAX_ATTEMPTS_EXCEEDED`).
  - **Светофор 115-ФЗ:** справочник контрагентов содержит уровень риска (`green`/`yellow`/`red`); платежи контрагентам в красной зоне (`AML_115FZ_HIGH_RISK`) автоматически блокируются на этапе `prepare_payment`.
  - **Согласие 152-ФЗ (ст. 9):** без активного согласия (`POST /api/privacy/consent`) агент отклоняет запросы с кодом `451 Unavailable For Legal Reasons` (`FZ152_CONSENT_REQUIRED`) без обращения к LLM.
  - **Обезличенная телеметрия:** в `Langfuse` и `security_audit_log` пишутся только обезличенные тексты и метаданные событий.

---

## Архитектурные диаграммы

### Диаграмма компонентов

```mermaid
flowchart TB
    User["Пользователь ИП / Бухгалтер"] --> SPA["Angular 19 SPA (Frontend)"]

    subgraph Perimeter["Периметр безопасности (Docker)"]
        Nginx["Nginx (:80) — Anti-Scanner 444 · Rate Limit · SPA & API Proxy"]
    end

    SPA -->|"HTTP /api/* и статика"| Nginx

    subgraph RF["Доверенный контур РФ (AiGateway.Api · .NET 9)"]
        MW["PerimeterDefenseMiddleware"]
        API["BankEndpoints — /api/bank/* · /api/privacy/*"]
        Agent["BankAiAgent — Multi-Step ReAct (до 6 шагов)"]
        Detector["SensitiveDataDetector — Luhn · 11 категорий ПДн · Hard-Redact"]
        Vault["PiiVaultService — AES-256-GCM · TTL 30 мин"]
        Bank["MockBankService — Счета · Карты · УСН 6% · 115-ФЗ · RBAC/IDOR · HITL 2.0"]
        LB["LlmLoadBalancer + NvidiaClient"]
        DLP["OutboundLlmDlpGuardHandler — Fail-Closed HttpClient DLP (все 11 категорий)"]

        MW --> API
        API -->|"Чат /api/bank/chat"| Agent
        API -->|"Подтверждение /payments/confirm (мимо LLM)"| Bank
        API -->|"152-ФЗ /api/privacy/*"| Vault
        API -->|"Согласия и аудит"| Bank
        Agent --> Vault
        Vault --> Detector
        Agent --> Bank
        Agent --> LB
        LB --> DLP
        DLP --> Detector
    end

    Nginx --> MW

    subgraph Storage["Локальное хранение и наблюдаемость (РФ)"]
        PG[("PostgreSQL 16 + pgvector — БД банка · Vault · Аудит")]
        LF["Langfuse Web & Worker + ClickHouse · Redis · MinIO"]
        Obs["Grafana + Loki + Alloy — Логи и дашборды"]
    end

    subgraph External["Внешний контур (вне РФ)"]
        LLM["Внешняя LLM — NVIDIA NIM / Gemini"]
    end

    API --> PG
    Agent -.->|"Строго обезличенные трейсы"| LF
    LF --> Obs
    DLP -->|"Только токены [CARD_1], [ACCOUNT_1]"| LLM
```

### Диаграмма последовательности (Multi-Step ReAct + Zero-PII + HITL 2.0)

```mermaid
sequenceDiagram
    autonumber
    actor User as Владелец ИП / UI
    participant Nginx as Nginx (:80)
    participant API as BankEndpoints
    participant Agent as BankAiAgent
    participant Vault as PiiVaultService (AES-256-GCM)
    participant Bank as MockBankService (RBAC / 115-ФЗ)
    participant DLP as OutboundLlmDlpGuard (Fail-Closed)
    participant LLM as Внешняя LLM
    participant LF as Langfuse (ClickHouse)

    rect rgb(235, 245, 255)
        Note over User,LF: Фаза 1 — Запрос в чат, обезличивание (152-ФЗ) и Multi-Step подготовка операции
        User->>Nginx: POST /api/bank/chat (текст с ПДн / платёжным поручением)
        Nginx->>API: Проверка периметра, rate-limit, сброс внутренних заголовков
        API->>Agent: ProcessMessageAsync(clientId, sessionId, message)
        Agent->>Bank: GetClientProfile(clientId) — проверка роли и согласия (ст. 9 152-ФЗ)
        alt Согласие 152-ФЗ отсутствует
            Agent-->>User: 451 FZ152_CONSENT_REQUIRED (без обращения к LLM)
        end

        Agent->>Vault: TokenizeForLlm(sessionId, message)
        Vault-->>Agent: Обезличенный текст ([CARD_1], [ACCOUNT_1], [REDACTED_SECRET])

        loop Multi-Step ReAct (до 6 шагов)
            Agent->>DLP: ChatTurnAsync(sanitizedContents, tools)
            DLP->>DLP: EnsureSafeForExternalLlm (11 категорий ПДн)
            alt Обнаружены сырые ПДн
                DLP-->>Agent: PiiLeakBlockedException (сетевой вызов прерван)
            end
            DLP->>LLM: HTTPS POST (только токены, 0 сырых ПДн)
            LLM-->>Agent: tool_calls (find_counterparty / prepare_payment / prepare_card_freeze)
            Agent->>Bank: ExecuteBankingTool (проверка RBAC, лимита, IDOR, 115-ФЗ)
            Bank-->>Agent: Результат / PaymentIntent (SHA-256 hash, OTP, TTL 5 мин)
            Agent->>Vault: TokenizeForLlm(sessionId, toolResultJson)
            Vault-->>Agent: Обезличенный JSON результата инструмента
        end

        LLM-->>Agent: Финальный ответ с токенами
        Agent->>Vault: SafeDeTokenizeForUser(sessionId, llmOutput)
        Vault-->>Agent: Безопасный ответ (PAN, паспорт и СНИЛС остаются маскированными)
        Agent--)LF: CreateTraceAsync (строго обезличенные input/output и метаданные)
        Agent-->>User: 200 OK (AnswerText + ExecutionSteps + PiiProtection + ConfirmationActionCard)
    end

    rect rgb(235, 255, 240)
        Note over User,Bank: Фаза 2 — Серверное подтверждение HITL 2.0 (строго мимо LLM)
        User->>Nginx: POST /api/bank/payments/confirm (intent_id, OTP, Idempotency-Key)
        Nginx->>API: Проксирование запроса подтверждения
        API->>Bank: ConfirmIntent(clientId, intentId, otp, idempotencyKey)
        Bank->>Bank: Проверка RBAC (payments:confirm), IDOR, TTL, SHA-256 hash, Idempotency
        Bank->>Bank: Constant-time сверка OTP (после 3 ошибок -> статус locked)
        alt Все проверки пройдены
            Bank->>Bank: Списание средств + запись в security_audit_log
            Bank-->>User: 200 OK (status: executed, transaction_id)
        else Ошибка доступа / неверный OTP / превышен лимит попыток
            Bank-->>User: 400 / 403 (INVALID_OTP / OTP_MAX_ATTEMPTS_EXCEEDED / FORBIDDEN)
        end
    end
```
