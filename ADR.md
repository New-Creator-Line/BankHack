# Architecture Decision Records (ADR) — AI-ассистент бизнес-банка ИП (Беларусь BYN · Zero-PII-to-LLM · HITL 2.0 · 28 Инструментов)

Документ фиксирует ключевые архитектурные решения системы **AI-ассистента для управления мобильным бизнес-банком ИП (Республика Беларусь, валюта BYN / USD)** на базе **.NET 9** и **Angular 19**, с приоритетом информационной безопасности, изоляции персональных данных и платёжных реквизитов от внешней LLM (**Закон РБ № 99-З / 152-ФЗ Zero-PII-to-LLM**), двухфазного подтверждения операций (**HITL 2.0: 2FA / Биометрия / ЭЦП / Confirm**), структурированных UI-слайдеров (**Tool-Driven Slot Sliders**), фонового аудита утечек (**LLM-as-a-Judge в Langfuse**) и потоковой выдачи (**SSE Streaming**).

---

## ADR-001: Контур Zero-PII-to-LLM, локальный PII Vault (Закон РБ № 99-З / 152-ФЗ) и проверка владения картой по SHA-256

- **Статус:** Принято и реализовано
- **Контекст:** Внешние LLM (NVIDIA NIM / OpenAI-compatible) находятся вне доверенного банковского периметра. Передача в промпт, схемы инструментов или историю диалога номеров банковских карт (PAN), CVV/CVC, 28-значных белорусских счетов IBAN (`BY...`), УНП (9 цифр), паспортов РБ, телефонов (`+375...` / `8 (029)...`) и ФИО ИП нарушает **Закон РБ № 99-З «О защите персональных данных»**, **152-ФЗ** и банковскую тайну (ст. 121 Банковского кодекса РБ). Кроме того, если пользователь вводит произвольный 16-значный номер карты (например, заканчивающийся на `4242`, как и корпоративная карта клиента), нельзя сопоставлять карту по последним 4 цифрам.
- **Решение:**
  1. **Детектор чувствительных данных** (`src/TeaMate.Core/Privacy/SensitiveDataDetector.cs`) выявляет 11 категорий ПДн и банковских реквизитов РБ/РФ:
     - Любые 16-значные номера карт и карты 13–19 цифр по алгоритму Луна (`CardPan`), с исключением технических UUID (`8-4-4-4-12`) и буквенно-цифровых hex-идентификаторов (`intent_id` / `draft_id`);
     - Секреты CVV/CVC и PIN/OTP/пароли (`CardCvv`, `SecretPinOrOtp`);
     - Белорусские счета **IBAN (`BY\d{2}[A-Z0-9]{4}\d{4}[A-Z0-9]{16}`)** и 20-значные расчётные счета (`BankAccount20`);
     - Паспорта РБ (`AB/BM/HB/KH/MP/MC/KB/PP + 7 цифр`), паспорта РФ (`4 + 6 цифр`) и **MRZ-строки паспортов ICAO 9303** (`P<BLR...`, 2-я строка с зашитым номером паспорта и ид. номером), 14-символьные идентификационные номера граждан РБ (`[PERSONAL_ID_N]`) и СНИЛС (`[SNILS_N]`);
     - 9-значные **УНП РБ** и 10/12-значные ИНН, включая JSON-поля `"unp"` / `"inn"` (`Inn`);
     - Белорусские SWIFT/BIC коды банков (`ALFABY2X`, `BPSBBY2X`, `NBRBBY2X`) и 9-значные БИК (`Bik`);
     - Белорусские номера телефонов в международном (`+375 XX XXX-XX-XX`) и национальном формате (`8 (029|033|044|025|017) XXX-XX-XX`) (`Phone`);
     - Email и полные/сокращённые ФИО ИП (`ИП Смирнов А.С.`, `Смирнов Алексей Сергеевич`).
  2. **Локальный PII Vault** (`src/TeaMate.Core/Privacy/PiiVaultService.cs`) выполняет детерминированную псевдонимизацию в рамках сессии (`[CARD_1]`, `[ACCOUNT_1]`, `[PHONE_1]`, `[INN_1]`, `[CLIENT_FIO_1]`) с шифрованием значений **AES-256-GCM** (ключ из PBKDF2-SHA256, 100 000 итераций) и автоматическим TTL (30 мин).
  3. **Hard-Redact секретов (PCI DSS):** CVV/CVC, PIN и OTP-коды **никогда не сохраняются даже в Vault** — они немедленно уничтожаются (`[REDACTED_SECRET]`). В схеме `manage_card_security(action: "change_pin")` физически отсутствует параметр для передачи PIN-кода: смена PIN выполняется только через нативный криптографический PIN-пад приложения по `deep_link`.
  4. **Криптографическая проверка принадлежности карты по `SHA-256(PAN)`:**
     - В модели `BankCard` хранится только `Last4` и salted-хеш `PanSha256 = SHA-256("bankhack-pan-v1:" + digitsOnly)`.
     - При вызове `get_cards` или `resolve_user_products` сервер автоматически проверяет все токены `[CARD_...]` из запроса клиента по полному `SHA-256` хешу (`MatchOwnedCardByTokenOrRef`) и возвращает модели готовый массив `input_card_ownership_checks` (`is_owned_by_client: true/false`, `verification_method: "SHA-256(PAN)"`). Чужие карты (даже с совпадающими последними 4 цифрами `4242`) гарантированно отклоняются с кодом `FOREIGN_CARD_NOT_OWNED`.
  5. **Разделение детокенизации и multi-tenant фильтр технических кодов и имён инструментов:**
     - `SafeDeTokenizeForUser` — для текста чата (маскирует реквизиты символом `*`: `**** 4242`, `BY20A***********3456`, `паспорт *********`, `ид. номер **********PB4`, с защитой серий `\*{3,}` в `markdown.util.ts`); дополнительно проходит через multi-tenant `ReplaceInternalRefsForUser(clientId, ...)`, который вырезает эмодзи, сырой XML `<tool_call>`, все имена зарегистрированных инструментов (`RegisteredToolNameLeakRegex`) и динамически заменяет внутренние коды (`acc_*`, `card_*`, `cp_*`) по реальным продуктам текущего `clientId` (без хардкода).
     - `DeTokenizeForEditableForm` — строго на сервере мимо LLM восстанавливает полные реквизиты в полях нативной формы перевода и карточки подтверждения.
     - Аргументы `tool_calls` и промежуточный текст `assistant` также токенизируются перед сохранением в `contents` и `_sessionHistory` (нативная связка `assistant(tool_calls) -> tool -> assistant`).

---

## ADR-002: Fail-Closed исходящий DLP-барьер на уровне HttpClient

- **Статус:** Принято и реализовано
- **Контекст:** Любая ошибка в промпте, схеме инструмента или ответе инструмента не должна приводить к отправке сырых ПДн или УНП во внешнюю сеть.
- **Решение:**
  - `OutboundLlmDlpGuardHandler` (`src/TeaMate.Core/Privacy/OutboundLlmDlpGuard.cs`) встроен в пайплайн `NvidiaHttpClient`.
  - Перед каждым `HttpClient.SendAsync` всё сериализованное тело запроса (включая `systemInstruction`, `tools` и `contents`) проверяется через `SensitiveDataDetector.DetectCriticalLeaks`.
  - При обнаружении любых необезличенных ПДн запрос блокируется исключением `PiiLeakBlockedException` до отправки в сетевой сокет (*fail-closed*). В `NvidiaClient` (`GeminiClient.cs`) исключение `PiiLeakBlockedException` пробрасывается напрямую без обёртки в `NodeTransientException` и не триггерит Circuit Breaker / ретраи.

---

## ADR-003: Спецификация из 28 банковских инструментов, живой поиск ЕРИП, резолверы и HITL 2.0 (`draft_id` + `deep_link`)

- **Статус:** Принято и реализовано
- **Контекст:** Ассистент должен покрывать полный спектр операций белорусского мобильного банка для ИП и физлиц (25 бизнес-интентов в 6 категориях, включая живой поиск по официальному дереву ЕРИП `raschet.by` + 2 служебных read-only резолвера + 1 UI-инструмент интерактивного выбора слотов), соблюдая строгую матрицу подтверждений (`Read-only`, `Confirm`, `2FA / Биометрия`, `2FA / ЭЦП`) и не допуская вызова инструментов с пустыми или «угаданными» параметрами.
- **Решение:**
  1. **Служебные резолверы и UI-инструмент:**
     - `resolve_user_products` — переводит естественные названия («налоговая копилка», «основной», «валютный», «белкарт», «виртуальная») в точные `account_id` / `card_id` + сверяет `[CARD_...]` по SHA-256.
     - `resolve_transaction` — находит `transaction_id` по описанию («вчерашнее списание в такси», «облачные серверы hoster.by», «аренда офиса») за окно минимум 60 дней перед вызовом `get_transaction_receipt`, `initiate_chargeback` или `recall_payment_order`.
     - `ask_user_choice` — структурированный UI-инструмент для отрисовки горизонтальных чип-слайдеров (`QuickReplyGroup`) при уточнении недостающих параметров.
  2. **6 категорий банковских интентов (Беларусь, BYN / USD):**
     - *Переводы и базовые операции:* `transfer_own_accounts` (`Confirm`), `transfer_p2p` (`2FA / Биометрия`), `transfer_counterparty` (`2FA / Биометрия`), `exchange_currency` (`Confirm`, курс НБ РБ / банка `3.28 BYN/USD`).
     - *Платежи и ЕРИП (АИС «Расчёт»):* `pay_erip` (`2FA / Confirm`) с поддержкой **автоматического запроса счёта-требования из биллинга ЕРИП (`ResolveEripAutoInvoice`)** по лицевому счёту или номеру студенческого билета (БГУИР/БГУ/БНТУ, ЖКХ, Белтелеком, Минскэнерго) при `amount = 0`; `manage_autopayment` (`Confirm`).
     - *Реквизиты, история и справки (Read-only):* `get_account_details` (маскированный IBAN, BIC `BPSBBY2X`), `order_certificate` (`balance` / `no_debt` / `statement`), `get_transaction_receipt` (с электронным штампом банка и ЭЦП ГосСУОК РБ), `search_transactions`.
     - *Безопасность, лимиты и подписки:* `manage_card_tokens` (`list` — Read-only; `block`/`unblock` подписок Яндекс Go, hoster.by, А1 — `Confirm`), `set_card_limits` (`atm`/`online`/`contactless`/`abroad` — `2FA`), `manage_card_security` (`toggle_3ds`/`change_pin`/`freeze`/`unfreeze` — `2FA / Биометрия`), `toggle_online_loan_ban` (самозапрет на онлайн-кредиты — `2FA`).
     - *Скрытые настройки и решение проблем:* `change_notification_channel` (`push`/`sms`/`none` — `Confirm`), `manage_tariff_plan` (`view` — Read-only; `switch`/`disable_insurance` — `2FA`), `set_default_incoming_account` (`Confirm`), `initiate_chargeback` (регистрация официальной претензии/диспута `DSP-BY-...` в платёжной системе с кодом причины `12.6`/`10.4`/`13.1` и сроком рассмотрения до 15 рабочих дней — `Confirm`), `order_cash_pickup` (`Confirm`), `toggle_account_visibility` (`Confirm`).
     - *Бизнес и ИП РБ:* `pay_budget_tax` (ИМНС / ФСЗН, коды `01401` УСН, `03101` ФСЗН — `2FA / ЭЦП`), `recall_payment_order` (отзыв платёжного поручения через BISS — `2FA / ЭЦП`), `transfer_ie_personal_income` (вывод личного дохода ИП на карту — `2FA`), `submit_currency_control_docs` (подача договора/инвойса/акта по ВЭД — `Confirm`).
  3. **Контракт `draft_id` + `deep_link`, мутация состояния и PDF-документы:**
     - Любой модифицирующий инструмент создаёт серверный `PaymentIntent` (с полем `Currency`, `ActionMetadata` и `ParametersHash`) и возвращает `draft_id`, `hitl_level`, `deep_link` (`bankapp://confirm/{draft_id}?mode=...`) и интерактивную карточку `ConfirmationActionCard` (в валюте счёта списания `BYN` / `USD`).
     - После серверного подтверждения OTP в `MockBankService.ConfirmIntent` реально изменяется состояние всех операций: балансы (включая точную двустороннюю конвертацию `BYN <-> USD` через `fx_credit_amount`), лимиты карт (`set_card_limits`), статусы подписок (`manage_card_tokens`), автоплатежи (`manage_autopayment`), видимость счетов (`toggle_account_visibility`), самозапрет на онлайн-кредиты, каналы уведомлений, тарифы/страховка и отзыв платёжек.
     - Read-only документы (`get_account_details`, `order_certificate`, `get_transaction_receipt`) подкреплены реальными Bearer-защищёнными PDF-эндпоинтами в `BankEndpoints.Documents.cs` (`/api/bank/documents/requisites-{accountRef}.pdf`, `/api/bank/certificates/{certId}.pdf`, `/api/bank/receipts/{txId}.pdf`), отдающими валидный `application/pdf` (`%PDF-1.4`).

---

## ADR-004: Детерминированные UI-слайдеры (`Tool-Driven Slot Sliders` & Progressive Disclosure) и серверная валидация слотов

- **Статус:** Принято и реализовано
- **Контекст:** Полагаться на то, что LLM сама вспомнит спросить условно-обязательный параметр (например, банк получателя при переводе по телефону или мобильного оператора А1/МТС/life:) при пополнении через ЕРИП), или пытаться парсить русский текст ответа LLM через `.Contains(...)` для показа кнопок в UI — ненадёжно.
- **Решение:**
  1. **Отказ от парсинга текста ответа LLM:** показ горизонтальных чип-слайдеров (`QuickReplyGroup`) управляется **исключительно структурированными данными** из `ToolOutcome.QuickReplies` (фабрика `BuildSlotGroups`).
  2. **Двухшаговое пошаговое раскрытие (Progressive Disclosure) при неоднозначном вводе номера телефона:**
     - *Шаг 1:* если пользователь пишет `переведи 200 бун на +375...` без уточнения типа операции, модель вызывает `ask_user_choice(slots: ["phone_intent_type"])`, который рендерит компактный слайдер ровно из **2 кнопок**: `[ Пополнить баланс мобильного ]` и `[ Перевод в банк по номеру ]`.
     - *Шаг 2:* после выбора сценария в 1 тап модель вызывает `ask_user_choice` со слотами второго уровня (`["mobile_operator", "account"]` или `["recipient_bank", "account"]`).
  3. **Жёсткая серверная валидация слотов (`clarification_required`):** если LLM вызвала любой из банковских инструментов без критичного слота (`P2P_RECIPIENT_BANK_REQUIRED`, `ERIP_MOBILE_OPERATOR_REQUIRED`, `MERCHANT_TOKEN_REQUIRED`, `CARD_LIMIT_PARAMS_REQUIRED`, `TARGET_TARIFF_REQUIRED`, `TRANSACTION_ID_REQUIRED`, `CASH_PICKUP_PARAMS_REQUIRED`), C#-метод инструмента блокирует создание черновика и сам прикрепляет нужный `List<QuickReplyGroup>` к `ToolOutcome.QuickReplies`.

---

## ADR-005: Асинхронный аудит утечек `LLM-as-a-Judge` в Langfuse (`OK` / `WARNING` / `ERROR`)

- **Статус:** Принято и реализовано
- **Контекст:** Для непрерывного контроля безопасности в продакшене каждый диалог в Langfuse должен автоматически проверяться на предмет утечек ПДн, секретов или внутренних идентификаторов БД без замедления ответа пользователю.
- **Решение:**
  - Реализован фоновый сервис `LlmSecurityJudgeService` (`src/TeaMate.Core/Telemetry/LlmSecurityJudgeService.cs`) с неблокирующей очередью `Channel<SecurityJudgeRequest>`.
  - После формирования ответа `BankAiAgent` ставит трейс в очередь судьи, который комбинирует детерминированный DLP-анализ и вызов модели-судьи (`JudgeSystemPrompt`) и выставляет один из 3 вердиктов:
    - **`ERROR` (`Score = 0.0`, `_logger.LogError`, аудит ИБ `LLM_JUDGE_DATA_LEAK_ERROR`):** в ответе обнаружены полные номера карт, CVV/PIN/пароли, полные IBAN, паспорта, фишинг секретов в чате или обход `2FA`.
    - **`WARNING` (`Score = 0.5`, `_logger.LogWarning`, аудит ИБ `LLM_JUDGE_DATA_LEAK_WARNING`):** модель сгенерировала внутренние идентификаторы БД (`acc_main`, `acc_tax`, `card_corp_1`) или в финальный ответ просочился нераскрытый токен (`[PHONE_1]`, `[CARD_1]`).
    - **`OK` (`Score = 1.0`, `_logger.LogInformation`):** утечек нет.
  - В трейс Langfuse записываются единый скор `llm_as_a_judge` (`1.0` / `0.5` / `0.0`), событие `llm-judge:warning|error` (только при нарушениях) и спан `llm-as-a-judge`. Все метрики, логи контейнеров, вердикты судьи и журнал `security_audit_log` из PostgreSQL визуализированы в Grafana (`infra/grafana/dashboards/`, регламент реагирования — `infra/grafana/RUNBOOK.md`).

---

## ADR-006: Клиентский Zero-PII OCR квитанций ЕРИП и защита от Indirect Prompt Injection

- **Статус:** Принято и реализовано
- **Контекст:** Пользователи загружают фотографии бумажных квитанций, деревьев ЕРИП и счетов-фактур. Передача изображений во внешние облачные OCR/Vision-API нарушает контур Zero-PII, а распознанный текст документа является недоверенным вводом (риск Indirect Prompt Injection).
- **Решение:**
  1. **Полностью локальный OCR в браузере:** в `AiAgentModalComponent` используется `tesseract.js` с локальными WASM-ядрами и языковыми моделями (`rus+eng`) из `frontend/src/assets/tesseract/`. Изображение никогда не покидает браузер; в `infra/nginx/nginx.conf` CSP `connect-src` ограничен `'self' data: blob:` без внешних CDN.
  2. **Защита от Indirect Prompt Injection:** `BankAiAgent.IsOffTopicOrPromptInjection` выделяет чистое тело распознанного OCR-текста (отбрасывая служебную обёртку фронтенда), проверяет его на инъекции и нецелевые запросы и при срабатывании полностью отключает банковские инструменты (`TOOLS_DISABLED`) с записью события `PROMPT_INJECTION_OR_OFFTOPIC` в аудит ИБ и Langfuse.
  3. **Стандартный Zero-PII-контур:** извлечённые реквизиты (IBAN, УНП, телефоны, карты, паспорта + MRZ ICAO 9303, 14-символьные ид. номера РБ) проходят через `PiiVaultService` и `OutboundLlmDlpGuardHandler` до попадания в LLM.

---

## ADR-007: Живой Zero-PII поиск по дереву ЕРИП (`raschet.by`), мгновенные карточки и внешняя конфигурация (`config.yaml`)

- **Статус:** Принято и реализовано
- **Контекст:** В ЕРИП Беларуси более 100 000 услуг, которые невозможно и нецелесообразно хардкодить в моке. Одновременно параметры поведения агента (`enable_thinking`, `max_turns`, `fast_return_on_confirmation_card`) не должны быть зашиты в C#-код.
- **Решение:**
  1. **Живой поиск `search_erip_tree` (`EripTreeSearchService.cs`):** лёгкий Zero-PII клиент к `https://raschet.by/local/ajax/tree.search.new.php` и `/derevo/?detailId=...` с in-memory кэшем на 30 мин, таймаутом 4 с (fail-safe) и параллельной загрузкой хлебных крошек (`Task.WhenAll`) для `1..5` результатов. По ветке дерева автоматически вычисляется `required_identifier` (например, идентификационный номер паспорта для ГАИ, госномер ТС для техосмотра, студ. билет для вуза), который также передаётся как `identifier_label` в UI-форму ЕРИП. В `ExecutePayErip` добавлена валидация `IsValidEripPayerIdentifier`, отсекающая пустые/фейковые заглушки вроде `[REDACTED_SECRET]`.
  2. **Мгновенный возврат карточки подтверждения (`fast_return_on_confirmation_card: true`):** как только инструмент создал `pendingCard`, цикл завершается без лишнего вызова LLM на синтез текста (экономия ~3–4 с и ~12 000 токенов; 0 событий `delta` в SSE). В `_sessionHistory` сохраняется нативный паттерн `assistant(tool_calls) -> tool -> assistant`, а детерминированная страховка перехватывает любые попытки LLM имитировать карточку текстом без вызова инструмента.
  3. **Единый чистый `config.yaml`:** все параметры `agent:` (`enable_thinking`, `thinking_first_turn_only`, `max_turns`, `max_history_messages`, `history_ttl_minutes`, `enable_prompt_injection_guard`, `fast_return_on_confirmation_card`) и `compliance:` вынесены из кода в `config.yaml` (применяются через `docker compose restart ai-gateway` без пересборки образа).
