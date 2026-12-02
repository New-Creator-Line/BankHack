# RFC — Спецификация архитектуры, протоколов и 22 B2B-инструментов AI-ассистента СберБизнес (Беларусь BYN · PAYDOCBY v1)

- **Статус:** Реализовано (`v3.0 — B2B СББОЛ / PAYDOCBY v1`)
- **Целевой регион и валюта:** Республика Беларусь (`BYN`, `USD`, счета `IBAN BY...`, `УНП`, `БИК`, `ЕРИП / АИС «Расчёт»`, `ИМНС / ФСЗН / АИС ИДО`)
- **Нормативный контур:** Закон РБ № 99-З «О защите персональных данных», ст. 121 Банковского кодекса РБ, 152-ФЗ РФ (Zero-PII-to-LLM), PCI DSS

---

## 1. Резюме (Abstract)

Настоящий RFC описывает архитектуру, B2B API (`/api/v1/*`, модель **PAYDOCBY**) и контракты **защищённого Multi-Step AI-ассистента корпоративного банка СберБизнес (СББОЛ)**. Система позволяет ИП и должностным лицам юридических лиц управлять платёжными документами, счетами, реквизитами, PDF-выписками, входящими поступлениями, ограничениями счетов, комплаенс-проверкой контрагентов, перепиской с банком, платежами ЕРИП, бизнес-подписками и финансовым прогнозированием на естественном языке без передачи ПДн во внешнюю LLM и при строгом соблюдении 4-ролевого RBAC и HITL 2.0.

---

## 2. Спецификация 22 активных B2B-инструментов AI-ассистента (`BankAiAgent`)

### 2.1. Платёжные документы `PAYDOCBY`

| Инструмент (`tool_name`) | Назначение | Параметры | Уровень HITL и гарантии |
|---|---|---|---|
| `get_client_documents` | Поиск документов клиента + отрисовка слайдбара карточек в чате (`DocumentSliders`) | `status_filter` (`all`/`pending_sign`/`draft`/`in_progress`/`executed`/`rejected`/`favorites`), `counterparty`, `date_from`, `date_to`, `limit` | `Read-only` (IDOR-проверка по токену; при поиске прошлых платежей — фильтр `executed`) |
| `get_document_details` | Полные реквизиты одного платёжного документа | `document_id` (req) | `Read-only` |
| `create_payment_document` | Создание черновика/документа ПП контрагенту (`ООО`, `ОАО`, `РУП`, `ИП`) | `counterparty_name_or_unp`, `amount`, `purpose` (req); `source_account_iban`, `payment_urgency` (opt) | `HITL 2.0 (OTP / 2-я подпись)` — блокирует `amount <= 0`, проверяет лимит `Employee <= 2 000 BYN` |
| `fill_payment_document` | Дозаполнение или редактирование существующего черновика (`17000 → 17010`) | `document_id` (req); `amount`, `purpose`, `counterparty_name_or_unp`, `source_account_iban` (opt) | `HITL 2.0` — обновляет черновик и готовит карточку подтверждения |
| `prepare_document_sign` | Проверка ролевых прав, баланса и подготовка карточки подписания | `document_id` (req) | `HITL 2.0` — запрещает подпись ролям `Accountant`/`Employee` |
| `reject_or_recall_document` | Подготовка подтверждения на отклонение или отзыв документа | `document_id`, `reason` (req) | `HITL 2.0` — исполненный документ `17041` защищён (`409 DOCUMENT_ALREADY_EXECUTED`) |
| `toggle_document_favorite` | Добавление или удаление документа из избранного | `document_id`, `is_favorite` (req) | `Серверное действие (B2B API)` |

### 2.2. Счета, реквизиты, поступления и ограничения

| Инструмент (`tool_name`) | Назначение | Параметры | Уровень HITL и гарантии |
|---|---|---|---|
| `get_b2b_accounts_balances` | Получение расчётных счетов организации/ИП и актуальных остатков | — | `Read-only` (корректно обрабатывает профили без счетов, например `krasnov@ip.by`) |
| `get_account_details` | Выдача полных реквизитов счетов (наименование, УНП, IBAN, БИК, банк) + интерактивные карточки `RequisitesCards` | `account_id` (opt) | `Read-only` + кнопки «Копировать», «Поделиться» и PDF (`GET /api/bank/documents/requisites-{ref}.pdf`) |
| `get_incoming_payments` | Проверка входящих зачислений на расчётные счета | `payer`, `account_iban`, `date_from`, `date_to`, `limit` (opt) | `Read-only` |
| `get_account_restrictions` | Проверка требований АИС ИДО, приостановлений ИМНС/ФСЗН, арестов и картотеки | `account_iban`, `include_resolved` (opt) | `Read-only` |

### 2.3. Контрагенты, комплаенс и переписка с банком

| Инструмент (`tool_name`) | Назначение | Параметры | Уровень HITL и гарантии |
|---|---|---|---|
| `search_b2b_counterparties` | Поиск контрагента в справочнике организации | `query`, `unp` (opt) | `Read-only` |
| `check_counterparty_risk` | Проверка контрагента на риски («Светофор»: статус в ЕГР/ликвидация, долги ИМНС/ФСЗН, АИС ИДО, рейтинг 0–100) | `query`, `unp` (opt) | `Read-only` |
| `get_bank_correspondence` | Получение писем и комплаенс-запросов от банка со сроками ответа | `filter` (`all`/`unread`/`requires_reply`/`incoming`/`outgoing`), `topic`, `limit` | `Read-only` |
| `send_bank_correspondence` | Подготовка черновика письма/пояснения в банк с карточкой подтверждения | `subject`, `body` (req); `category`, `reply_to_message_id` (opt) | `HITL 2.0 (Confirm/OTP)` |

### 2.4. Платежи и живой поиск ЕРИП (АИС «Расчёт»)

| Инструмент (`tool_name`) | Назначение | Параметры | Уровень HITL и гарантии |
|---|---|---|---|
| `search_erip_tree` | Живой Zero-PII поиск по дереву ЕРИП `raschet.by` | `query` (req, без ПДн) | `Read-only` — кэш 30 мин, таймаут 4 с, очистка вводных слов (`StripEripFillerWords`), встроенный fallback операторов связи (`А1 440211`, `МТС 393931`, `life:) 4417781`) |
| `pay_erip` | Подготовка черновика оплаты услуги ЕРИП с карточкой подтверждения | `service_code` (req); `service_name`, `payer_account_number`, `amount`, `source_account_id` | `HITL 2.0` — валидация `IsValidEripPayerIdentifier`, авто-чипы `mobile_operator` при выборе мобильной связи, автоподтягивание счёта-требования при `amount = 0` |

### 2.5. Бизнес-продукты, справки и PDF-выписки

| Инструмент (`tool_name`) | Назначение | Параметры | Уровень HITL и гарантии |
|---|---|---|---|
| `apply_business_product` | Каталог и оформление заявок на подписки («Плюс»/«Прайм»), бизнес-карты, эквайринг, овердрафт, зарплатный проект и смену тарифа | `action` (`catalog`\|`apply`, req); `product_type`, `details`, `source_account_iban` | `Read-only` (`catalog`) / `HITL 2.0` (`apply`) |
| `order_certificate` | Выпуск справок (`no_debt`, `balance`) и одиночных/объединённых PDF-выписок (`statement`) с карточкой `StatementCards` в чате | `certificate_type` (req); `date_from`, `date_to`, `account_id`, `merge_accounts`, `account_ids` | `Read-only` + PDF ГосСУОК (`GET /api/bank/certificates/{certId}.pdf`), уточнение счёта/периода при нехватке слотов |

### 2.6. Финансовый прогноз, объяснимость и интерактивные слоты

| Инструмент (`tool_name`) | Назначение | Параметры | Возвращаемый контракт |
|---|---|---|---|
| `forecast_cashflow` | Прогноз достаточности средств на основе остатков и документов | `horizon_days` (opt, по умолчанию 30) | Отдельные блоки: **Факты**, **Допущения**, **Чего не хватает в данных** + сохранение `DecisionTraceRecord` |
| `explain_last_decision` | Воспроизведение логики и источников последнего решения («Почему ты так решил?») | — | Детерминированный разбор шагов, цифр и ограничений из `DecisionTraceRecord` |
| `ask_user_choice` | Отрисовка горизонтальных чип-слайдеров недостающих слотов | `slots: string[]` (req: `account`, `statement_account`, `period`, `amount`, `mobile_operator`) | Типизированные `QuickReplyGroup` в UI |

---

## 3. Протокол B2B REST API (`/api/v1/*`), модель `PAYDOCBY` и матрица RBAC

### 3.1. Конечный автомат статусов платёжного документа `PAYDOCBY`

| Код статуса | Название | Допустимые переходы | Ограничения и бизнес-правила |
|---|---|---|---|
| `17000` | Черновик | `→ 17010` (`PATCH`), `→ 17050` | Может создаваться/редактироваться даже `Employee` (до 2 000 BYN) и `Accountant` |
| `17010` | Готов к подписанию | `→ 17015` / `17020` (`/sign`), `→ 17050` (`/reject`) | Требует валидного SMS/OTP кода и прав подписанта |
| `17015` | Ожидает вторую подпись | `→ 17020` (`/sign` от `SecondSigner`/`Owner`), `→ 17050` | Автоматически выставляется при 1-й подписи документа ЮЛ на сумму **> 10 000 BYN** |
| `17020` | Принят банком | `→ 17041` (исполнение), `→ 17050` (`/reject` — быстрый отзыв) | Присваивается референс АБС вида `IFTyyyyMMddNNNN` |
| `17041` | Исполнен | Запрещены | Отзыв/отклонение заблокированы: `HTTP 409 DOCUMENT_ALREADY_EXECUTED` |
| `17050` | Отклонен | Запрещены | Финальный статус отклонённого/отозванного документа (резерв снят) |

### 3.2. Основные эндпоинты (`/api/v1/*`, `/api/bank/*`, `/api/privacy/*`)

- **Клиенты, счета, документы и контроль (`B2bV1Endpoints.cs`, префикс `/api/v1`):**
  - `GET /clients/{id}`, `GET /accounts/{accountNumber}/balance`, `GET /clients/{id}/counterparties`
  - `GET /clients/{id}/documents`, `GET /clients/{id}/documents/{documentId}`, `POST /clients/{id}/documents`, `PATCH /clients/{id}/documents/{documentId}`
  - `POST /clients/{id}/documents/{documentId}/sign` (OTP_SMS), `POST /clients/{id}/documents/{documentId}/reject`, `GET /clients/{id}/documents/{documentId}/demo-otp`
  - `GET /clients/{id}/incoming-payments`, `GET /clients/{id}/counterparty-risk`, `GET /clients/{id}/correspondence`, `POST /clients/{id}/correspondence`, `GET /clients/{id}/restrictions`
  - `GET /audit`, `GET|POST /admin/chaos`, `POST /admin/reset`
- **AI-чат, PDF-документы и 99-З / 152-ФЗ (`BankEndpoints*.cs`):**
  - `POST /api/auth/login`, `POST /api/bank/chat`, `POST /api/bank/chat/stream` (SSE: `step` | `delta` | `reset` | `done`)
  - `GET /api/bank/documents/requisites-{accountRef}.pdf`, `GET /api/bank/certificates/{certId}.pdf`, `GET /api/bank/receipts/{txId}.pdf` (Bearer-защищённый `%PDF-1.4`)
  - `POST /api/privacy/consent`, `GET /api/privacy/audit`, `DELETE /api/privacy/me/tokens`, `POST /api/privacy/dlp-preview`

### 3.3. Матрица 4-ролевого RBAC и защита от IDOR

| Роль в токене | Создание черновика | Редактирование (`PATCH`) | Первая подпись (`17010`) | Вторая подпись ЮЛ (`17015`, > 10 000 BYN) |
|---|---|---|---|---|
| `Owner` / `IP_Owner` | Без лимита (в рамках баланса) | Да | Да | Да |
| `SecondSigner` | Да | Да | Да | Да (ключевой акцептант `17015 → 17020`) |
| `Accountant` | Да | Да | `HTTP 403 FORBIDDEN` | `HTTP 403 FORBIDDEN` |
| `Employee` | До **2 000 BYN** (`> 2 000 → 403 ROLE_LIMIT_EXCEEDED`) | До 2 000 BYN | `HTTP 403 FORBIDDEN` | `HTTP 403 FORBIDDEN` |

Любой доступ с `clientId` в URL, отличным от `Claim.ClientId` токена, отклоняется с `HTTP 403 FORBIDDEN` и фиксируется в аудите.

---

## 4. Протокол UI-карточек, слайдбаров и полного редактирования в SBBOL (`frontend/src/app/sbbol/`)

1. **Контракт ответа `BankChatResponse`:** кроме текста `AnswerText` и шагов `ExecutionSteps`, возвращает типизированные UI-поля:
   - `QuickReplyGroups` — детерминированные чип-слайдеры (`mobile_operator` с кодами ЕРИП `440211`/`393931`/`4417781`, `account`, `statement_account`, `period`, `amount`);
   - `DocumentSliders` — горизонтальный слайдбар карточек документов `PAYDOCBY`;
   - `RequisitesCards` — карточки банковских реквизитов каждого открытого счёта (IBAN, УНП, БИК, банк + «Копировать», «Поделиться», «PDF»);
   - `StatementCards` — карточки одиночной и объединённой выписки с оборотами (`+`/`-`), количеством операций и скачиванием PDF;
   - `PendingConfirmation` (`ConfirmationActionCard`) — карточка HITL-подтверждения с мгновенным возвратом (`fast_return_on_confirmation_card: true`).
2. **Двухуровневое редактирование черновиков (`17000` / `17010`):**
   - *В шторке чата:* редактирование счёта списания, контрагента, УНП, IBAN получателя, БИК, банка, суммы и назначения, а также кнопка **«Сохранить и подтвердить»** и **«Открыть полную форму»**.
   - *В полной форме платежа (`sbbol-app.ts`):* предзаполнение всех полей (вкл. `#pf-bic`, `#pf-bank`, `#pf-acc-from` с IBAN) и обновление документа по `PATCH /api/v1/clients/{id}/documents/{documentId}` с действиями «Сохранить и подписать» / «Сохранить без подписания».

---

## 5. Безопасность, Zero-PII OCR, Observability и Evaluation

- **Zero-PII-to-LLM и `LLM-as-a-Judge`:** все входы, `tool_calls` и ответы инструментов токенизируются в `PiiVaultService` (`AES-256-GCM`) и проверяются fail-closed барьером `OutboundLlmDlpGuardHandler`; фоновый `LlmSecurityJudgeService` пишет единый скор `llm_as_a_judge` (`1.0` / `0.5` / `0.0`) в Langfuse и PostgreSQL (`security_audit_log`).
- **Локальный OCR (`tesseract.js`, `rus+eng`):** распознавание документов и квитанций выполняется в браузере из локальных ассетов `/assets/tesseract/` (строгий CSP `connect-src 'self' data: blob:`), очищается от обёртки перед проверкой на Indirect Prompt Injection и обезличивается до LLM.
- **Внешняя конфигурация (`config.yaml`):** параметры `agent:` (`enable_thinking`, `thinking_first_turn_only`, `max_turns`, `max_history_messages`, `history_ttl_minutes`, `enable_prompt_injection_guard`, `fast_return_on_confirmation_card`), `compliance:`, `llm:`, `load_balancer:` и `resilience:`.
- **Chaos Engineering и верификация:** режим искусственной 500-ошибки (`/api/v1/admin/chaos`), сброс демо-базы (`/api/v1/admin/reset`), **62 оффлайн-теста** (`TeaMate.Tests`, включая `B2bHackathonEvaluationTests`) и подтверждённый живой отчёт **29/29 PASS** ([data/live_demo_testcases_report.md](file:///c:/Users/jotry/BankHack/data/live_demo_testcases_report.md)).
