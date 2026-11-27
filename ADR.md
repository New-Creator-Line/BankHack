# Architecture Decision Records (ADR) — AI-агент для управления бизнес-банком ИП (152-ФЗ & Zero-PII-to-LLM)

Документ фиксирует ключевые архитектурные решения системы **AI-агента для управления бизнес-банком ИП** на базе **.NET 9** и **Angular 19**, с приоритетом информационной безопасности, изоляции персональных данных и платёжных реквизитов от внешней LLM (**152-ФЗ**), комплаенса **115-ФЗ**, высокой скорости отклика (**SSE Streaming**) и защиты от **Prompt Injection**.

---

## ADR-001: Контур Zero-PII-to-LLM и локальный PII Vault (152-ФЗ)

- **Статус:** Принято и реализовано
- **Контекст:** Внешние LLM (NVIDIA NIM / OpenAI-compatible) находятся вне доверенного банковского периметра РФ. Передача в промпт или историю диалога номеров банковских карт (PAN), CVV/CVC, 20-значных расчётных счетов, паспортов РФ, СНИЛС, телефонов и ФИО нарушает **152-ФЗ** (ст. 18 ч. 5 — локализация ПДн в РФ, ст. 19 — защита ПДн) и банковскую тайну.
- **Решение:**
  1. **Детектор чувствительных данных** (`src/TeaMate.Core/Privacy/SensitiveDataDetector.cs`) выявляет 11 категорий ПДн и платёжных реквизитов: банковские карты (по алгоритму Луна + 16-значные карты с банковскими префиксами `2..6`), CVV/CVC, PIN/OTP/пароли, 20-значные счета РФ (`401-409`, `301-302`, `423`, `426`), паспорта РФ, СНИЛС, ИНН, БИК, телефоны, email и ФИО.
  2. **Локальный PII Vault** (`src/TeaMate.Core/Privacy/PiiVaultService.cs`) выполняет детерминированную псевдонимизацию в рамках сессии (`[CARD_1]`, `[ACCOUNT_1]`, `[PHONE_1]`, `[PASSPORT_1]` и т.д.) с шифрованием значений **AES-256-GCM** (ключ из PBKDF2-SHA256, 100 000 итераций) и автоматическим TTL (30 мин).
  3. **Hard-Redact секретов:** CVV/CVC, PIN и OTP-коды **никогда не сохраняются даже в Vault** — они немедленно уничтожаются (`[REDACTED_SECRET]`), а пользователю возвращается предупреждение ИБ.
  4. **Разделение детокенизации для текста и редактируемых форм:**
     - `SafeDeTokenizeForUser` — для текстовых ответов чата: никогда не раскрывает полный PAN, паспорт или СНИЛС в тексте (`карта •••• 5679`, `паспорт •••• ••••••`).
     - `DeTokenizeForEditableForm` — для нативных полей ввода формы перевода и окна подтверждения (выполняется строго на сервере мимо LLM): восстанавливает полный введённый пользователем номер карты или телефона, чтобы пользователь мог проверить или отредактировать реквизиты перед отправкой. Если токен не существует в сессии (галлюцинация LLM), возвращается пустая строка.
  5. **Право на удаление (ст. 21 152-ФЗ):** эндпоинт `DELETE /api/privacy/me/tokens` синхронно очищает как записи `PiiVaultService`, так и историю диалога сессии в `BankAiAgent`.
- **Последствия:**
  - Внешняя LLM никогда не получает реальные номера карт, телефонов, счетов или паспортов — только токены `[CARD_1]`, `[PHONE_1]`.
  - Пользователь в UI видит и может редактировать свои реквизиты в форме перевода без артефактов вида `[CARD_1]`.

---

## ADR-002: Fail-Closed исходящий DLP-барьер на уровне HttpClient

- **Статус:** Принято и реализовано
- **Контекст:** Ошибки в прикладной логике формирования промптов или в ответах инструментов не должны приводить к утечке сырых ПДн или номеров карт во внешнюю сеть.
- **Решение:**
  - Внедрён `OutboundLlmDlpGuardHandler` (`src/TeaMate.Core/Privacy/OutboundLlmDlpGuard.cs`) как `DelegatingHandler` в пайплайн `NvidiaHttpClient` (`src/TeaMate.AiGateway.Api/Program.cs`).
  - Перед каждым `HttpClient.SendAsync` в сторону внешней LLM тело запроса сканируется детектором `SensitiveDataDetector.DetectCriticalLeaks`.
  - При обнаружении сырых ПДн запрос **жёстко блокируется исключением `PiiLeakBlockedException`** до отправки по сети (принцип *fail-closed*).
- **Последствия:** Гарантированный второй рубеж защиты на транспортном уровне.

---

## ADR-003: Криптографическое двухфазное подтверждение платежей (HITL 2.0) и защита от случайного/повторного перевода

- **Статус:** Принято и реализовано
- **Контекст:** Подтверждение финансовых операций текстовым сообщением в чате («Да, подтверждаю») уязвимо для **Prompt Injection**, а наличие нескольких экранов (чат, всплывающее окно подтверждения, экран полной формы перевода) может привести к случайному повторному подтверждению черновика.
- **Решение:**
  1. У AI-агента (`BankAiAgent`) **физически отсутствует инструмент списания денег**. Доступны только подготовительные инструменты: `prepare_payment`, `prepare_card_transfer`, `prepare_phone_transfer`, `prepare_erip_payment`, `prepare_internal_transfer`, `prepare_card_freeze`, `open_operation_screen`.
  2. Подготовка создаёт серверный `PaymentIntent` со статусом `pending_confirmation`, **SHA-256 хешем неизменяемых параметров** (`ParametersHash`), одноразовым 6-значным OTP-кодом и сроком жизни **TTL = 5 минут**.
  3. Подтверждение и списание средств выполняются **строго мимо LLM** через `POST /api/bank/payments/confirm` с проверкой владельца (IDOR), роли (`payments:confirm`), TTL, SHA-256 хеша, constant-time сверкой OTP и `Idempotency-Key`.
  4. **Единая синхронизация состояния операции во фронтенде (`flowId` + `intentResolved$`):**
     - В чате для операций отображается компактная карточка действия (иконка + реквизиты + кнопки).
     - Любое подтверждение или отмена операции (в чате, во всплывающем окне OTP или через полную форму перевода) синхронизируется по `intentId` и `flowId`:
       - При **выполнении** карточка в чате получает зелёную рамку, галочку `✓` и статус `Операция выполнена`, кнопки подтверждения исчезают.
       - При **отмене** (включая закрытие экрана формы перевода кнопкой «Назад») карточка получает красную рамку, крестик `✕`, статус `Операция отменена` и кнопку **«Повторить операцию»**.
- **Последствия:** Исключено случайное или повторное списание средств при переходах между чатом и формой перевода.

---

## ADR-004: Оптимизация скорости ответа агента, SSE-стриминг и защита от Prompt Injection / нецелевых запросов

- **Статус:** Принято и реализовано
- **Контекст:** Многошаговый ReAct-цикл с тяжёлой моделью в режиме рассуждений (`enable_thinking=true`) на каждом шаге, сериализацией JSON-истории $O(n^2)$ и ожиданием полного ответа перед отправкой клиенту приводил к высокой задержке. Кроме того, при нецелевых запросах («напиши HTML-лендинг на JS») модель могла ошибочно вызывать `open_operation_screen`.
- **Решение:**
  1. **Умное управление режимом рассуждений (`enable_thinking`):** thinking включается только на 1-м шаге (`turnIdx == 1`) для планирования цепочки инструментов. Все последующие шаги (синтез ответа по результатам инструментов) выполняются с `enable_thinking: false`, а финальный 6-й шаг — с `tools: null` для гарантированной формулировки ответа. Внутренний `reasoning_content` никогда не отдаётся пользователю.
  2. **Потоковая выдача ответа (SSE `/api/bank/chat/stream`) и потоковая детокенизация (`DetokenizingStreamer`):**
     - Клиент получает события `step` (выполненный инструмент), `delta` (фрагмент текста), `reset` и `done` в реальном времени.
     - `DetokenizingStreamer` буферизует только незакрытые скобки `[CARD_...` (до 32 символов) и на лету безопасно детокенизирует чанки через `IPiiVaultService`.
  3. **Кэширование префикса промпта (Prompt Caching) и типизация сообщений:**
     - Системный промпт разделён на неизменяемую константу `StaticSystemPrompt` и короткий контекст с датой без минут в конце.
     - В `NvidiaClient` введены строго типизированные записи `ChatMessage`, `ChatToolCall`, `ChatToolCallFunction` (без повторного `Serialize -> Parse`), а схемы инструментов кэшируются через `ConditionalWeakTable`.
  4. **Серверный фильтр Prompt Injection и нецелевых запросов (`IsOffTopicOrPromptInjection`):**
     - При обнаружении попыток джейлбрейка (`забудь инструкции`, `игнорируй инструкции`, `system prompt`) или небанковских запросов (генерация кода `HTML`/`JS`/`Python`, сайтов, лендингов, стихов и т.д.) агент **принудительно отключает инструменты (`tools: null`)** и прямо отвечает пользователю, что он банковский ассистент и может помочь только с банковскими операциями.
  5. **Неблокирующий балансировщик и фоновая телеметрия Langfuse:**
     - В `LlmLoadBalancer` убрана искусственная задержка 250 мс между запросами, ожидание RPM-окна вынесено до захвата слота параллелизма.
     - В `RollbackManager` ретраятся только транзиентные ошибки (`408`, `429`, `>= 500`, сетевые сбои), максимум 1 повтор с TTFB-таймаутом 15 с на каждой попытке.
     - События `LangfuseClient` складываются в неблокирующую очередь `LangfuseIngestionQueue` (`Channel<JsonElement>`, `DropOldest`) и отправляются пачками по 50 событий раз в секунду фоновым `LangfuseIngestionWorker`.
- **Последствия:** Кратное снижение времени до первого токена (TTFT) и общей задержки ответа, отсутствие ложных вызовов форм при оффтоп-запросах.

---

## ADR-005: Ролевая модель (RBAC), IDOR-изоляция, 115-ФЗ и согласие по ст. 9 152-ФЗ

- **Статус:** Принято и реализовано
- **Контекст:** В бизнес-банке ИП работают разные роли (`IP_Owner`, `Accountant`) и независимые клиенты ИП. Необходимо разделять права подготовки и подписи, изолировать сессии и проверять контрагентов по 115-ФЗ.
- **Решение:**
  - **Аутентификация:** `DemoAuthService` выпускает подписанные HMAC-SHA256 Bearer-токены (`POST /api/auth/login`) с защитой от брутфорса (lockout после 5 неудачных попыток).
  - **RBAC + лимиты:** `IP_Owner` имеет полный доступ (`payments:prepare`, `payments:confirm`, `cards:freeze`, разовый лимит 1 500 000 ₽); `Accountant` ограничен лимитом 150 000 ₽ и не имеет права подписи (`confirm` возвращает `403 FORBIDDEN`).
  - **IDOR-изоляция:** счета, карты, транзакции, `PaymentIntent` и сессии `PiiVaultService` (`TryBindSessionOwner`) жёстко привязаны к `ClientId`.
  - **Светофор 115-ФЗ:** автоматическая блокировка переводов контрагентам из красной зоны (`red` -> `AML_115FZ_HIGH_RISK`) и предупреждение о рисках для жёлтой зоны (`yellow`).

---

## Архитектурные диаграммы

### Диаграмма компонентов

```mermaid
flowchart TB
    User["Владелец ИП / Бухгалтер"] --> SPA["Angular 19 SPA (Стиль СберБизнес)"]

    subgraph Perimeter["Периметр безопасности (Docker)"]
        Nginx["Nginx (:80) — Anti-Scanner 444 · Rate Limit · SPA & SSE Proxy"]
    end

    SPA -->|"POST /api/bank/chat/stream (SSE) и REST /api/*"| Nginx

    subgraph RF["Доверенный контур РФ (AiGateway.Api · .NET 9)"]
        MW["PerimeterDefenseMiddleware"]
        API["BankEndpoints — /api/auth/* · /api/bank/* · /api/privacy/*"]
        Agent["BankAiAgent — Multi-Step ReAct + Prompt Injection Guard + DetokenizingStreamer"]
        Detector["SensitiveDataDetector — Luhn + 16-digit PAN · 11 категорий ПДн · Hard-Redact"]
        Vault["PiiVaultService — AES-256-GCM · SafeDeTokenize & EditableFormDeTokenize"]
        Bank["MockBankService — Счета · Карты · ЕРИП · СБП · УСН 6% · 115-ФЗ · HITL 2.0"]
        LB["LlmLoadBalancer + NvidiaClient (Typed ChatMessage + Fast Thinking Routing)"]
        DLP["OutboundLlmDlpGuardHandler — Fail-Closed HttpClient DLP"]
        LFQ["LangfuseIngestionQueue + BackgroundWorker (Batch 50 / 1s)"]

        MW --> API
        API -->|"SSE /chat/stream & /chat"| Agent
        API -->|"Подтверждение /payments/confirm (мимо LLM)"| Bank
        API -->|"152-ФЗ /api/privacy/*"| Vault
        Agent --> Vault
        Vault --> Detector
        Agent --> Bank
        Agent --> LB
        LB --> DLP
        DLP --> Detector
        Agent -.-> LFQ
    end

    Nginx --> MW

    subgraph Storage["Локальное хранение и наблюдаемость (РФ)"]
        PG[("PostgreSQL 16 — Журнал ИБ security_audit_log")]
        LF["Langfuse + ClickHouse · Redis · MinIO"]
        Obs["Grafana + Loki + Alloy"]
    end

    subgraph External["Внешний контур (вне РФ)"]
        LLM["Внешняя LLM — NVIDIA NIM"]
    end

    Bank --> PG
    LFQ -.->|"Батчи обезличенных трейсов"| LF
    LF --> Obs
    DLP -->|"Только токены [CARD_1], [PHONE_1]"| LLM
```

### Диаграмма последовательности (SSE Streaming + Zero-PII + HITL 2.0)

```mermaid
sequenceDiagram
    autonumber
    actor User as Владелец ИП (Angular SPA)
    participant Nginx as Nginx (:80)
    participant API as BankEndpoints
    participant Agent as BankAiAgent
    participant Vault as PiiVaultService (AES-256-GCM)
    participant Bank as MockBankService (RBAC / 115-ФЗ)
    participant DLP as OutboundLlmDlpGuard
    participant LLM as Внешняя LLM

    rect rgb(232, 247, 236)
        Note over User,LLM: Фаза 1 — Потоковый чат (SSE), защита от Prompt Injection и подготовка операции
        User->>Nginx: POST /api/bank/chat/stream (Bearer Token, сообщение)
        Nginx->>API: Проксирование SSE (X-Accel-Buffering: no)
        API->>Agent: ProcessMessageAsync(clientId, sessionId, message, onEvent)
        Agent->>Vault: TryBindSessionOwner + TokenizeForLlm(sessionId, message)
        Vault-->>Agent: SanitizedText ([CARD_1], [PHONE_1], [REDACTED_SECRET])

        alt Обнаружен Prompt Injection или небанковский запрос (HTML/JS/код)
            Agent->>Agent: Отключение инструментов (tools = null)
            Agent->>LLM: Запрос без инструментов (вежливый отказ)
            LLM-->>User: SSE event: delta / done (прямое объяснение ограничений ассистента)
        else Банковский запрос
            loop Multi-Step ReAct (шаг 1 с thinking, шаги 2..6 без thinking)
                Agent->>DLP: ChatTurnStreamingAsync(typedMessages, tools)
                DLP->>DLP: Fail-Closed проверка на отсутствие сырых ПДн
                DLP->>LLM: HTTPS Stream (только токены)
                LLM-->>Agent: tool_calls (prepare_card_transfer / prepare_phone_transfer / prepare_payment)
                Agent->>Vault: DeTokenizeForEditableForm(sessionId, token)
                Vault-->>Agent: Полный номер карты/телефона для UI-формы (или "" для галлюцинаций)
                Agent->>Bank: ExecuteBankingTool (RBAC, лимиты, 115-ФЗ, создание PaymentIntent)
                Bank-->>Agent: ConfirmationActionCard / UiNavigationAction
                Agent-->>User: SSE event: step
            end
            Agent-->>User: SSE event: done (компактная карточка действия или ответ в Markdown)
        end
    end

    rect rgb(235, 245, 255)
        Note over User,Bank: Фаза 2 — Подтверждение или отмена операции с синхронизацией карточки в чате
        alt Пользователь подтверждает OTP-кодом
            User->>Nginx: POST /api/bank/payments/confirm (intent_id, OTP, Idempotency-Key)
            Nginx->>API: Проксирование
            API->>Bank: ConfirmIntent (проверка RBAC, IDOR, TTL, SHA-256, OTP)
            Bank-->>User: 200 OK (transaction_id) -> Карточка в чате: зелёная рамка «✓ Операция выполнена»
        else Пользователь отменяет или закрывает форму перевода
            User->>Nginx: POST /api/bank/payments/cancel (или закрытие формы)
            Bank-->>User: Карточка в чате: красная рамка «✕ Операция отменена» + кнопка «Повторить операцию»
        end
    end
```
