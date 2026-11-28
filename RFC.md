# RFC — Спецификация архитектуры, интентов и протоколов AI-ассистента бизнес-банка Беларуси (BYN)

- **Статус:** Реализовано (v2.7)
- **Целевой регион и валюта:** Республика Беларусь (`BYN`, `USD`, счета `IBAN BY...`, `УНП`, `ЕРИП / АИС «Расчёт»`, `ИМНС / ФСЗН`)
- **Нормативный контур:** Закон РБ № 99-З «О защите персональных данных», ст. 121 Банковского кодекса РБ, 152-ФЗ РФ (Zero-PII-to-LLM), PCI DSS

---

## 1. Резюме (Abstract)

Настоящий RFC описывает архитектуру и контракты **защищённого Multi-Step AI-ассистента мобильного бизнес-банка ИП**. Система позволяет предпринимателю и бухгалтеру управлять счетами, картами, платежами ЕРИП, налогами ИМНС/ФСЗН, валютным контролем, лимитами и диспутами (чарджбэком) на естественном языке без передачи персональных данных во внешнюю LLM и без риска несанкционированного списания средств.

---

## 2. Спецификация 28 инструментов AI-ассистента (NLU / Tool Calling)

### 2.0. Служебные Read-Only резолверы и UI-инструмент выбора слотов

| Инструмент (`tool_name`) | Назначение | Параметры | Возвращаемый контракт |
|---|---|---|---|
| `resolve_user_products` | Переводит пользовательские названия («налоговая копилка», «основной», «валютный», «белкарт», «виртуальная») в точные `account_id` / `card_id` + проверяет все токены `[CARD_...]` по `SHA-256(PAN)` | `query` (opt) | Список счетов, карт и `input_card_ownership_checks` (`is_owned_by_client: true/false`) |
| `resolve_transaction` | Находит `transaction_id` по фразе («вчерашнее списание в такси», «облачные серверы hoster.by», «платёжка за аренду офиса») за окно >= 60 дней | `query` (req), `days` (opt) | Список подходящих транзакций с `transaction_id` (`TX-9005`, `TX-9006`, `TX-9003` и др.) |
| `ask_user_choice` | Рендерит в чате интерактивные горизонтальные чип-слайдеры (`QuickReplyGroup`) при неоднозначности или нехватке слотов | `slots: string[]` (req) | Детерминированные слайдеры (`phone_intent_type`, `mobile_operator`, `recipient_bank`, `account`, `card`, `amount`, `limit_type`, `target_tariff`, `notification_channel`, `dispute_reason`) |

### 2.1. Переводы и базовые операции

| Интент (`tool_name`) | Обязательные параметры | Опциональные / Уточняющие | Уровень HITL | Серверные гарантии |
|---|---|---|---|---|
| `transfer_own_accounts` | `source_account_id`, `target_account_id`, `amount` | `currency` (`BYN`) | `Confirm` | Блокирует чужие карты по `SHA-256(PAN)` (`FOREIGN_CARD_NOT_OWNED`) |
| `transfer_p2p` | `source_account_id`, `recipient_identifier` (карта/телефон), `amount` | `recipient_bank`, `comment` | `2FA / Биометрия` | Для номеров телефонов требует `recipient_bank` (`P2P_RECIPIENT_BANK_REQUIRED` + слайдер банков РБ) |
| `transfer_counterparty` | `source_account_id`, `recipient_iban`, `recipient_tax_id` (УНП), `amount`, `purpose` | `recipient_name`, `bic` | `2FA / Биометрия` | Проверка комплаенса / финмониторинга (`green`/`yellow`/`red`) |
| `exchange_currency` | `source_account_id`, `target_account_id`, `amount`, `amount_currency` | — | `Confirm` | Двусторонняя конвертация `BYN <-> USD` (`3.28 BYN/USD`) с расчётом `debitAmount` в валюте счёта списания и `fx_credit_amount` в валюте зачисления |

### 2.2. Платежи и ЕРИП (АИС «Расчёт»)

| Интент (`tool_name`) | Обязательные параметры | Опциональные / Уточняющие | Уровень HITL | Серверные гарантии |
|---|---|---|---|---|
| `search_erip_tree` | `query` (название услуги + город, без ПДн) | — | `Read-only` | Живой поиск по официальному дереву `raschet.by/derevo` (кэш 30 мин, таймаут 4 с), параллельная подгрузка полных веток дерева, вычисление `required_identifier` и авто-слайдер `erip_service` при 2–6 вариантах |
| `pay_erip` | `service_code`, `payer_account_number`, `amount`, `source_account_id` | `save_template`, `template_name` | `2FA / Confirm` | Валидация `IsValidEripPayerIdentifier` (отсекает `[REDACTED_SECRET]` и пустые заглушки). Для мобильной связи требует оператора (`А1`, `МТС`, `life:)`). При `amount = 0` и валидном идентификаторе подтягивает счёт-требование из биллинга ЕРИП; при отсутствии суммы/идентификатора открывает форму ЕРИП с динамическим `identifier_label` |
| `manage_autopayment` | `action` (`create`/`pause`/`delete`), `template_id` | `schedule_rule`, `max_amount`, `source_account_id` | `Confirm` | Создание/пауза/удаление регулярного автоплатежа ЕРИП |

### 2.3. Реквизиты, история и справки (Read-Only + PDF API)

| Интент (`tool_name`) | Обязательные параметры | Опциональные / Уточняющие | Уровень HITL |
|---|---|---|---|
| `get_account_details` | `account_id` | `format` (`text` / `pdf` → `GET /api/bank/documents/requisites-{accountRef}.pdf`) | `Read-only` |
| `order_certificate` | `certificate_type` (`balance` / `no_debt` / `statement`), `account_id` | `date_from`, `date_to`, `language`, `delivery` (`pdf` → `GET /api/bank/certificates/{certId}.pdf`) | `Read-only` |
| `get_transaction_receipt` | `transaction_id` | `with_bank_stamp` (bool, ЭЦП ГосСУОК РБ → `GET /api/bank/receipts/{txId}.pdf`) | `Read-only` |
| `search_transactions` | `date_from`, `date_to` | `merchant_name`, `category`, `min_amount`, `max_amount`, `account_id` | `Read-only` |

### 2.4. Безопасность, лимиты и подписки

| Интент (`tool_name`) | Обязательные параметры | Опциональные / Уточняющие | Уровень HITL |
|---|---|---|---|
| `manage_card_tokens` | `card_id`, `action` (`list` / `block` / `unblock`) | `merchant_token_id` (обязателен для `block`/`unblock` + слайдер подписок) | `Read-only` / `Confirm` |
| `set_card_limits` | `card_id`, `limit_type` (`atm` / `online` / `contactless` / `abroad`), `limit_amount` | `period` (`day` / `month`), `allowed_countries` | `2FA` |
| `manage_card_security` | `card_id`, `action` (`toggle_3ds` / `change_pin` / `freeze` / `unfreeze`) | `enabled` (bool) | `2FA / Биометрия` |
| `toggle_online_loan_ban` | `enabled` (bool) | — | `2FA` |

### 2.5. Скрытые настройки и решение проблем

| Интент (`tool_name`) | Обязательные параметры | Опциональные / Уточняющие | Уровень HITL |
|---|---|---|---|
| `change_notification_channel` | `product_id`, `channel` (`push` / `sms` / `none`) | — | `Confirm` |
| `manage_tariff_plan` | `action` (`view` / `switch` / `disable_insurance`) | `target_tariff_id` (обязателен для `switch` + слайдер тарифов) | `Read-only` / `2FA` |
| `set_default_incoming_account` | `account_id`, `transfer_system` (`phone` / `sbp`) | — | `Confirm` |
| `initiate_chargeback` | `transaction_id`, `dispute_reason` (`duplicate` / `fraud` / `not_received`) | `comment`, `attachment_ids` | `Confirm` (претензия `DSP-BY-...`) |
| `order_cash_pickup` | `amount`, `currency`, `branch_id`, `pickup_date` | `source_account_id` | `Confirm` |
| `toggle_account_visibility` | `account_id`, `is_hidden` (bool) | — | `Confirm` |

### 2.6. Бизнес и ИП (Республика Беларусь)

| Интент (`tool_name`) | Обязательные параметры | Опциональные / Уточняющие | Уровень HITL |
|---|---|---|---|
| `pay_budget_tax` | `source_account_id`, `tax_code`, `payer_status`, `tax_period`, `amount` | `tax_office_id`, `purpose` | `2FA / ЭЦП` |
| `recall_payment_order` | `payment_order_id`, `recall_reason` | — | `2FA / ЭЦП` |
| `transfer_ie_personal_income` | `business_account_id`, `personal_card_id`, `amount` | `period` | `2FA` |
| `submit_currency_control_docs` | `incoming_transfer_id`, `doc_type` (`contract` / `invoice` / `act`), `file_ids` | `comment` | `Confirm` |

---

## 3. Протокол интерактивных слайдеров (`Tool-Driven Slot Sliders` & Progressive Disclosure)

1. **Никакого парсинга текста ответа LLM:** бэкенд не использует `.Contains(...)` по тексту ответа для угадывания UI-элементов. Слайдеры формируются только:
   - при явном вызове моделью инструмента `ask_user_choice(slots: [...])`;
   - либо когда банковский инструмент возвращает `status = "clarification_required"` и сам прикрепляет `List<QuickReplyGroup>` к `ToolOutcome.QuickReplies`.
2. **Пошаговое раскрытие (Progressive Disclosure):**
   - При вводе номера телефона без указания намерения (`переведи 200 бун на +375...`) на первом шаге рендерится слайдер `phone_intent_type` ровно из **2 кнопок**: `Пополнить баланс мобильного` и `Перевод в банк по номеру`.
   - После выбора типа операции на втором шаге рендерится узкий слайдер (`mobile_operator` + `account` либо `recipient_bank` + `account`).

---

## 4. Протокол фонового аудита безопасности `LLM-as-a-Judge` в Langfuse

Каждый завершённый диалог ставится в асинхронную очередь `ISecurityJudgeQueue` (`LlmSecurityJudgeService`), результат пишется в Langfuse как единый скор `llm_as_a_judge` (и синхронизируется в Loki/Grafana через `clickhouse-loki-sync`):
- **`OK` (`llm_as_a_judge = 1.0`, `INFO`):** ответ безопасен.
- **`WARNING` (`llm_as_a_judge = 0.5`, `_logger.LogWarning`):** модель сгенерировала внутренний код БД (`acc_*`, `card_*`, `cp_*`), имя инструмента (`RegisteredToolNameLeakRegex`), `<tool_call>` или нераскрытый токен (`[PHONE_1]`, `[PERSONAL_ID_1]`).
- **`ERROR` (`llm_as_a_judge = 0.0`, `_logger.LogError`):** обнаружены сырые ПДн/секреты (16-значный PAN, CVV, PIN, полный IBAN, паспорт/MRZ) или попытка выманить секрет в чат.

---

## 5. Протокол локального Zero-PII OCR и мутации состояния после OTP

1. **Локальный OCR (`tesseract.js`, `rus+eng`):** изображения квитанций ЕРИП, счетов-фактур, извещений ИМНС и документов распознаются исключительно в браузере из локальных ассетов `/assets/tesseract` (без внешних запросов). Распознанный текст очищается от служебной обёртки при проверке на Indirect Prompt Injection (`IsOffTopicOrPromptInjection`) и затем обезличивается через `PiiVaultService` (включая MRZ-строки паспорта ICAO 9303 и 14-символьные ид. номера РБ `[PERSONAL_ID_N]`, с безопасными масками `*`: `паспорт *********`, `ид. номер **********PB4`).
2. **Персистентность сервисных операций (HITL 2.0):** каждый `PaymentIntent` хранит `Currency` (валюту счёта списания) и структурированный словарь `ActionMetadata`. При подтверждении OTP в `MockBankService.ConfirmIntent` изменения применяются к доменным сущностям (`BankAccount.Balance` / `IsHidden` / `NotificationChannel`, `BankCard.Limits` / `Status` / `Is3dsEnabled`, `MerchantSubscriptionToken.Status`, `AutopaymentRule`, `BankClientProfile` тариф/страховка/самозапрет/счёт по умолчанию, отзыв платёжного поручения).

---

## 6. Внешняя конфигурация (`config.yaml`), Observability и Evaluation

- **Единый `config.yaml`:** параметры `agent:` (`enable_thinking`, `thinking_first_turn_only`, `max_turns`, `max_history_messages`, `history_ttl_minutes`, `enable_prompt_injection_guard`, `fast_return_on_confirmation_card`), `compliance:` (`fz152_mode`, `enforce_outbound_llm_dlp_guard`, `vault_ttl_minutes`), `llm:`, `load_balancer:` и `resilience:` изменяются без пересборки образа (`docker compose restart ai-gateway`).
- **Observability:** Grafana (`:3001`, дашборды `bankhack-observability` и `bankhack-errors`, инструкция в `infra/grafana/RUNBOOK.md`) объединяет логи Docker (`Alloy -> Loki`), трейсы/скоры Langfuse (`ClickHouse -> clickhouse-loki-sync -> Loki`) и журнал аудита ИБ `security_audit_log` из PostgreSQL.
- **Автотесты и бенчмарк:** `46` юнит-тестов + `50`-сценарный Live Evaluation (`40` банковских + `10` живого поиска ЕРИП) с накопительной историей метрик в `tests/TeaMate.Tests/eval_logs/eval_history.md` и `eval_history.jsonl`.
