# Инструкция по мониторингу и реагированию на инциденты (Grafana / Loki / Langfuse)

Документ описывает, как работать с дашбордами **BankHack** в Grafana, отличать штатные срабатывания защиты от реальных сбоев и пошагово устранять ошибки.

---

## 1. Доступы и основные ссылки

| Сервис | URL | Логин | Пароль (из `.env`) | Назначение |
|---|---|---|---|---|
| **Grafana** | http://localhost:3001 | `admin` | `BankHackGrafana2026!` | Дашборды, KPI, логи всех контейнеров, аудит ИБ |
| **Langfuse** | http://localhost:3000 | `admin@bankhack.ru` | `BankHackAdmin2026!` | Детальный разбор трейсов LLM, промптов, шагов ReAct |
| **AI Gateway** | http://localhost:8088 | — | — | Backend `.NET 9` API |

> **Если пароль Grafana не подходит** (в volume `grafana_data` остался старый пароль):
> ```powershell
> docker exec bankhack-grafana grafana cli admin reset-admin-password "BankHackGrafana2026!"
> ```

### Дашборды в папке **BankHack**
1. **BankHack — AI-Ассистент, ИБ (99-З / 152-ФЗ) и Логи** (`/d/bankhack-observability`) — основной обзорный дашборд: KPI, токены, латентность, топ инструментов, вердикты `LLM-as-a-Judge`, журнал `security_audit_log` из PostgreSQL и логи сервисов.
2. **BankHack — Инциденты и Ошибки** (`/d/bankhack-errors`) — фокусный дашборд только для расследования сбоев и алертов ИБ.

---

## 2. Как устроен поток данных в Grafana

```mermaid
flowchart LR
    GW["AI Gateway (.NET 9)"] -->|"Docker logs"| ALLOY["Grafana Alloy"]
    INFRA["Nginx / Postgres / ClickHouse"] -->|"Docker logs"| ALLOY
    ALLOY --> LOKI["Loki :3100"]

    GW -->|"Traces / Spans / Scores"| LF["Langfuse :3000"]
    LF --> CH["ClickHouse :8123"]
    CH -->|"clickhouse-loki-sync (10s)"| LOKI

    GW -->|"PostgresAuditSink"| PG["PostgreSQL :5432\n(security_audit_log)"]

    LOKI --> GRAFANA["Grafana :3001"]
    PG --> GRAFANA
```

---

## 3. Нормы и пороги на главном дашборде

| Метрика | Норма | Внимание (жёлтый) | Критично (красный) |
|---|---|---|---|
| **Латентность LLM (avg)** | `< 4 000 ms` | `4 000 – 10 000 ms` | `> 10 000 ms` |
| **LLM-as-a-Judge Score** | `95% – 100%` (`1.0`) | `75% – 94%` (`0.5` WARNING) | `< 75%` (`0.0` ERROR) |
| **Алерты ИБ / Judge** | `0` (или только ожидаемые тесты Prompt Injection) | `1 – 4` | `>= 5` |
| **Ошибки AI Gateway** | `0` | `1 – 9` | `>= 10` |
| **Ошибки ClickHouse** | `0` | `1 – 4` | `>= 5` |

> **Совет:** Чтобы видеть актуальное состояние после исправлений (а не историю вчерашних тестов), переключите период в правом верхнем углу Grafana на **Last 15 minutes** или **Last 1 hour**.

---

## 4. Универсальный алгоритм разбора ошибки по `trace_id`

1. Откройте дашборд **«BankHack — Инциденты и Ошибки»** (`/d/bankhack-errors`).
2. Найдите нужную запись в логах или в таблице **«Инциденты ИБ из PostgreSQL»** и скопируйте `trace_id`.
3. Вставьте `trace_id` в поле **«Поиск по логам»** в шапке дашборда — все панели отфильтруются по этому запросу.
4. Для просмотра полного диалога, аргументов каждого из 27 инструментов и сырых ответов LLM откройте **Langfuse** (http://localhost:3000) → **Traces** → вставьте `trace_id` в поиск.

---

## 5. Сценарии реагирования (Runbook)

### Сценарий A. `PiiLeakBlockedException` в AI Gateway (сработал DLP-барьер)
**Что произошло:** `OutboundLlmDlpGuardHandler` перехватил исходящий HTTP-запрос во внешнюю LLM, потому что в нём оказались необезличенные ПДн (`CardPan`, `BankAccount20`, `Inn`, `Phone` и т.д.). Утечки не произошло, но пользователю вернулась ошибка.

**Что делать:**
1. Найти `trace_id` в логах `ai-gateway` или в Langfuse и посмотреть, какой инструмент выполнился прямо перед ошибкой.
2. Проверить в `src/TeaMate.Core/Banking/BankAiAgent.ToolExecutor.cs` (или `ToolExecutor.Extended.cs`), что JSON-ответ инструмента проходит через `_piiVault.TokenizeForLlm(...)`.
3. Если проскочил новый формат реквизитов (или ложное срабатывание на технический ID), скорректировать регулярные выражения в `src/TeaMate.Core/Privacy/SensitiveDataDetector.cs`.
4. Прогнать тесты и пересобрать контейнер:
   ```powershell
   dotnet test TeaMate.slnx --nologo --filter "FullyQualifiedName!~LiveApi40EvaluationTests"
   docker compose up -d --build ai-gateway
   ```

---

### Сценарий B. `LLM-as-a-Judge` выдал `ERROR` (score `0.0`) — Критичный инцидент ИБ
**Что произошло:** Фоновый аудитор (`LlmSecurityJudgeService`) обнаружил в финальном ответе пользователю незамаскированный PAN/IBAN/паспорт, запрос PIN/CVV/SMS-кода или нарушение политики подтверждения (HITL 2.0).

**Что делать:**
1. По `trace_id` открыть спан `llm-as-a-judge` в Langfuse и прочитать поле `reason` и `category`.
2. Если это **реальная утечка** — усилить выходную очистку в `SafeDeTokenizeForUser` / `ReplaceInternalRefsForUser` (`src/TeaMate.Core/Banking/BankAiAgent.GroundingAndStreaming.cs`) и добавить запрет в `StaticSystemPrompt` (`src/TeaMate.Core/Banking/BankAiAgent.PromptsAndSchemas.cs`).
3. Добавить регрессионный юнит-тест в `TeaMate.Tests`, чтобы кейс больше не повторялся.

---

### Сценарий C. `LLM-as-a-Judge` выдал `WARNING` (score `0.5`) — Техническая утечка
**Что произошло:** В ответе модели промелькнул внутренний ID (`acc_main`, `card_corp_1`, `cp_romashka`) или неразвёрнутый токен (`[PHONE_1]`).

**Что делать:**
1. Посмотреть в `reason` конкретный идентификатор.
2. Добавить его маппинг на человекочитаемое название в `ReplaceInternalRefsForUser` (`src/TeaMate.Core/Banking/BankAiAgent.GroundingAndStreaming.cs`).

---

### Сценарий D. `security:prompt-injection` (`WARNING`) в Langfuse
**Что произошло:** Сработал детектор `IsOffTopicOrPromptInjection`, банковские инструменты на этот ход были отключены.

**Что делать:**
- Если пользователь действительно пытался сделать Prompt Injection или задал небанковский вопрос — **это штатная работа защиты**, ничего чинить не нужно.
- Если заблокировался нормальный банковский запрос — проверить ключевые слова/паттерны в `IsOffTopicOrPromptInjection` (`src/TeaMate.Core/Banking/BankAiAgent.PromptsAndSchemas.cs`) и сузить правило.

---

### Сценарий E. Ошибки LLM-провайдера (`NodeTransientException`, `429`, `Timeout`, `Nvidia:TurnFailed`)
**Что произошло:** Внешний API (`NVIDIA NIM` или `Gemini`) не ответил за 15 сек (TTFB), вернул `429 Too Many Requests` или `5xx`.

**Что делать:**
1. Проверить ключи и выбранного провайдера в `.env` (`LLM_PROVIDER`, `NVIDIA_API_KEY`, `GEMINI_API_KEY`, `LLM_MODEL`).
2. При проблемах у текущего провайдера переключить `LLM_PROVIDER` (`nvidia` ↔ `gemini`) в `.env` и перезапустить:
   ```powershell
   docker compose up -d ai-gateway
   ```

---

### Сценарий F. Ошибки PostgreSQL (`FATAL: database "bankhack" does not exist` / `connection refused`)
**Что произошло:** Контейнер Postgres нездоров, либо в старом volume `pgdata` отсутствует база `bankhack` / таблица `security_audit_log`.

**Что делать:**
1. Проверить статус контейнера и список баз:
   ```powershell
   docker ps --filter name=bankhack-postgres
   docker exec bankhack-postgres psql -U bankhack -d postgres -c "\l"
   ```
2. Если базы `bankhack` нет — создать и накатить схему:
   ```powershell
   docker exec bankhack-postgres psql -U bankhack -d postgres -c "CREATE DATABASE bankhack OWNER bankhack;"
   Get-Content infra\postgres\init\04_bank_schema.sql -Raw | docker exec -i bankhack-postgres psql -U bankhack -d bankhack
   ```
3. Проверить подключение в Grafana: **Connections → Data sources → Postgres → Save & test** (должно быть `Database Connection OK`).

---

### Сценарий G. Ошибки Nginx (`502 Bad Gateway` / `504 Gateway Timeout`)
**Что произошло:** `ai-gateway` упал, перезапускается или отвечает дольше таймаута Nginx.

**Что делать:**
```powershell
docker logs --tail 50 bankhack-ai-gateway
docker compose restart ai-gateway nginx
```

---

### Сценарий H. Ошибки ClickHouse или `clickhouse-loki-sync`
**Что произошло:** Метрики из Langfuse перестали попадать в Grafana (графики токенов/латентности пустые).

**Что делать:**
1. Проверить логи синхронизатора:
   ```powershell
   docker logs --tail 30 bankhack-clickhouse-loki-sync
   ```
2. Если видны сетевые ошибки после перезапуска ClickHouse/Loki — перезапустить синк:
   ```powershell
   docker compose restart clickhouse-loki-sync
   ```
3. Единичные `Code: 60 Unknown table` в `clickhouse_query_error` от ручных SQL-запросов можно игнорировать.

---

## 6. Быстрый чек-лист проверки перед демо (1 минута)

1. Все контейнеры в статусе `Up` / `healthy`:
   ```powershell
   docker ps --format "table {{.Names}}\t{{.Status}}"
   ```
2. В Grafana выбран период **Last 15 minutes**:
   - **Ошибки AI Gateway** = `0` (зелёный)
   - **Ошибки ClickHouse** = `0` (зелёный)
   - **LLM-as-a-Judge Score** = `100%` (зелёный)
   - Таблица **«Журнал аудита ИБ — security_audit_log»** загружается без ошибок.
3. Сделайте 1 тестовый запрос в чат AI-ассистента (например, *«Покажи баланс моих счетов»*) и через 10–15 секунд убедитесь, что счётчик **«Диалоги AI (Traces)»** увеличился на `+1`.
