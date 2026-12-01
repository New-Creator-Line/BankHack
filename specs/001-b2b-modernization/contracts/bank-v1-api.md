# Contracts: B2B Mock REST API (`/api/v1/*`) и AI Agent Tools

**Sources**: `API Клиенты.docx`, `API Баланс.docx`, `API Контрагенты.docx`, `API Документы.docx`, `API Создание документа.docx`, `API Заполнение документа.docx`, `API Подписание и отправка.docx`.

---

## 1. Общие правила HTTP-контракта `/api/v1/*`

- **Аутентификация:** `Authorization: Bearer <token>` (JWT / HMAC-токен от `DemoAuthService`; при отсутствии/истечении -> `401 Unauthorized`).
- **Обязательный заголовок трассировки:** `X-Request-ID: <uuid>` (при отсутствии -> `400 Bad Request`).
- **Идемпотентность мутаций (`POST /documents`, `POST /sign`):** `X-Idempotency-Key: <uuid>`. Повтор с тем же ключом и телом возвращает кэшированный ответ; с тем же ключом и другим телом -> `409 Conflict`.
- **IDOR-защита:** `clientId` в path `{id}` сопоставляется с доступными организациями текущего токена; при чужом клиенте -> `403 Forbidden`.
- **Chaos-режим для демо жюри (критерий «Обработка ошибок» 16 б.):**
  - Заголовок `X-Simulate-Error: 500 | 502 | 504` на любом `/api/v1/*` запросе ИЛИ активный флаг через `POST /api/v1/admin/chaos` возвращает типовое тело ошибки и пишет запись в аудит.

---

## 2. Сводка 7 официальных + 3 служебных эндпоинтов

### 2.1. `GET /api/v1/clients/{id}`
- **Назначение:** регистрационные данные ИП/ЮЛ, филиал (`BPSBBY2X`), УНП, контакты, список IBAN-счетов.
- **Коды:** `200`, `400` (нечисловой `id` или нет `X-Request-ID`), `401`, `403`, `404`, `500`.

### 2.2. `GET /api/v1/accounts/{accountNumber}/balance`
- **Назначение:** баланс счёта (`accountNumber` — IBAN BY 28 символов).
- **Валидация:** маска `^BY\d{2}[A-Z0-9]{4}\d{20}$` (ровно 28 символов, иначе `400 Bad Request`). *Примечание: строгая проверка контрольной суммы ISO 7064 Mod-97 не применяется к счетам сида, так как 11 из 15 клиентских счетов в исходном датасете имеют синтетические контрольные цифры (см. `data-model.md` п. 3.5).*
- **Ответ `200 OK`:** `{ accountNumber, clientId, currency: { code: "933", alphaCode: "BYN" }, balance: "24950.00" }`.
- **Коды:** `200`, `400`, `401`, `403` (чужой счёт), `404`, `502` (АБС недоступна), `504` (таймаут АБС).

### 2.3. `GET /api/v1/clients/{id}/counterparties`
- **Query:** `unp` (точное совпадение), `name` (регистронезависимый поиск подстроки).
- **Ответ `200 OK`:** массив `[{ counterparty_id, name, unp, account, bank, bic }]` (или `[]`).
- **Коды:** `200`, `400`, `401`, `403`, `404`, `500`.

### 2.4. `GET /api/v1/clients/{id}/documents`
- **Query:** `docType` (`PAYDOCBY`), `statusId` (`17000`, `17010`, `17015`, `17020`, `17041`, `17050`), `dateFrom` (`YYYY-MM-DD`), `dateTo` (`YYYY-MM-DD`), `isFavorite` (`bool`), `limit` (default `20`, max `100`), `offset` (default `0`).
- **Примечание:** дополнительно допускается серверный фильтр для слайдбара/агента `?counterparty=` и `?statusGroup=pending_sign` (`17010` + `17015`).
- **Ответ `200 OK`:** массив канонических EAV-документов (см. `data-model.md` п. 4.3).

### 2.5. `POST /api/v1/clients/{id}/documents`
- **Заголовки:** `Authorization`, `X-Request-ID`, `X-Idempotency-Key`.
- **Body:** `{ docType: "PAYDOCBY", serviceType: "MOBILE_CLIENT" | "INTERNET_CLIENT", customerCreatorId: long }`.
- **Ответ `201 Created`:** заголовок `Location: /api/v1/clients/{id}/documents/{docId}` + тело `{ "id": 20096013 }`.
- **Коды:** `201`, `400`, `401`, `403` (нет прав создания `docType`), `404`, `409` (конфликт `X-Idempotency-Key`), `500`.

### 2.6. `PATCH /api/v1/clients/{id}/documents/{documentId}`
- **Body:** `{ isFavorite?: bool, attributes: [{ enumName: string, value: string | null }] }`.
- **Бизнес-правила:**
  - Если документ в статусе `17020`, `17041`, `17050` -> `409 Conflict`.
  - Если в массиве дублируются `enumName` или передан read-only атрибут (`COMMON_COLUMNS_DOC_REFERENCE`, `COMMON_COLUMNS_DATE_RECEIVED`, `COMMON_COLUMNS_DATE_EXECUTION`) -> `400 Bad Request`.
  - Если сумма `<= 0`, некорректный формат IBAN (`^BY\d{2}[A-Z0-9]{4}\d{20}$`, 28 симв., без блокировки счетов сида по Mod-97), некорректный УНП (`^\d{9}$`), пустой контрагент или отсутствует назначение -> `422 Unprocessable Entity`.
  - Если все обязательные поля заполнены и валидны -> статус автоматически переходит из `17000 Черновик` в `17010 Готов к подписанию` (`#F5A623`).
  - Если заполнена только часть полей (либо `isFavorite` без изменений атрибутов) -> сохраняет `17000 Черновик` с перечнем недостающих полей в `status.businessDescription`.
- **Ответ `200 OK`:** полный обновлённый объект документа.

### 2.7. `POST /api/v1/clients/{id}/documents/{documentId}/sign`
- **Заголовки:** `Authorization`, `X-Request-ID`, `X-Idempotency-Key`.
- **Body:** `{ signerId: long, postClientSignerId?: long, signType: "GOS_ECP" | "OTP_SMS", signature: string, certificateSerial?: string }`.
- **Бизнес-правила:**
  - Проверка роли (`Accountant` / `Employee` -> `403 Forbidden`) и лимитов.
  - Проверка достаточности баланса счёта списания (`422 Unprocessable Entity` при нехватке средств, например у `2000000022`).
  - Проверка статуса: подписывать можно только `17010` или `17015` (иначе `409 Conflict`).
  - Проверка подписи: для `OTP_SMS` — верификация 6-значного OTP (или demo-кода) в constant-time; для `GOS_ECP` — непустая Base64-подпись и валидный `certificateSerial` (тестовый отозванный серийник `"REVOKED..."` -> `422`).
  - При успехе добавляется `COMMON_COLUMNS_DATE_RECEIVED` и для `17020` (`Принят банком`, `#2B7DE9`) генерируется `COMMON_COLUMNS_DOC_REFERENCE` (`IFT...`), списывается резерв со счёта.
- **Ответ `200 OK`:** обновлённый объект документа.

### 2.8. Служебные эндпоинты для B2B-слайдбара, аудита и демо жюри
1. `POST /api/v1/clients/{id}/documents/{documentId}/reject` — отзыв (из `17020`) или отклонение (из `17010`/`17015`) с обязательным `reason`. Переводит статус в `17050 Отклонен` (`#E53935`).
2. `GET /api/v1/audit?clientId=&limit=50` — структурированный журнал операций ИБ/агента (`timestampUtc`, `requestId`, `clientId`, `actorRole`, `endpoint`, `httpStatus`, `documentId`, `action`, `confirmationStatus`, `durationMs`, `errorCode`).
3. `POST /api/v1/admin/chaos` — управление симуляцией ошибок для живой демонстрации жюри: `{ enabled: bool, statusCode: 500 | 502 | 504, targetPathPrefix: "/api/v1/clients/" }`.

---

## 3. Контракты новых B2B-инструментов AI-агента (`BankAiAgent.ToolExecutor.B2b.cs`)

> Все аргументы и выходы инструментов проходят через `_piiVault.TokenizeForLlm(sessionId, ...)` до попадания в LLM.

| Инструмент | Входные параметры (JSON) | Что делает и что возвращает |
|---|---|---|
| `get_client_documents` | `{ status_filter?: "all"\|"pending_sign"\|"draft"\|"in_progress"\|"executed"\|"rejected"\|"favorites", counterparty?: string, date_from?: string, date_to?: string, limit?: int }` | Вызывает `GET /api/v1/clients/{id}/documents`. Возвращает краткую сводку + формирует `ToolOutcome.DocumentSliders` для рендеринга горизонтального слайдбара в чате. |
| `get_document_details` | `{ document_id: long }` | Возвращает полные реквизиты одного документа `PAYDOCBY` и указывает источник (`GET /api/v1/clients/{id}/documents/{document_id}`). |
| `get_b2b_accounts_balances` | `{}` | Вызывает `GET /clients/{id}` + `GET /accounts/{iban}/balance` по каждому счёту. Обрабатывает `accounts: []` без ошибки. |
| `search_b2b_counterparties` | `{ query?: string, unp?: string }` | Вызывает `GET /clients/{id}/counterparties`. При `[]` предлагает уточнить название/УНП или показать полный список. |
| `create_payment_document` | `{ counterparty_name_or_unp: string, amount: decimal, purpose: string, source_account_iban?: string, payment_urgency?: string }` | Валидирует `amount > 0` и обязательные поля (при провале возвращает понятный validation gap). Выполняет цепочку: поиск контрагента -> выбор счёта списания -> `POST /documents` -> `PATCH /documents/{id}`. Затем **НЕ подписывает**, а переходит в `prepare_document_sign`. |
| `fill_payment_document` | `{ document_id: long, amount?: decimal, purpose?: string, counterparty_name_or_unp?: string, source_account_iban?: string }` | Дозаполняет существующий черновик `17000` через `PATCH /documents/{id}`. |
| `prepare_document_sign` | `{ document_id: long }` | Проверяет права роли и баланс. Возвращает `ConfirmationActionCard` (HITL) с суммой, получателем, счётом и назначением + текстом *«Черновик платежа подготовлен. Подтвердите отправку»*. |
| `reject_or_recall_document` | `{ document_id: long, reason: string }` | Создаёт HITL-подтверждение на отзыв/отклонение документа (`17050`). |
| `toggle_document_favorite` | `{ document_id: long, is_favorite: bool }` | Вызывает `PATCH /documents/{id}` с `{ isFavorite }` (безопасная нефинансовая мутация, без списания средств). |
| `forecast_cashflow` | `{ horizon_days?: int }` | Детерминированный расчёт на базе `GET /balance` + `GET /documents`. Возвращает: `total_balance_byn`, `pending_documents_sum_byn`, `avg_historical_outflow_byn`, `projected_remainder_byn`, `is_sufficient`, `facts[]`, `assumptions[]`, `data_gaps[]`. |
| `explain_last_decision` | `{}` | Читает `DecisionTraceRecord` предыдущего хода сессии и возвращает структурированное объяснение для вопроса *«Почему ты так решил?»* (вызванные API, цифры, логика, факты vs допущения, пробелы). |
