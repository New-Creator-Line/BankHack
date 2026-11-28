# BankHack — AI-ассистент мобильного бизнес-банка ИП (Беларусь BYN · Zero-PII-to-LLM · HITL 2.0)

Мобильное веб-приложение белорусского бизнес-банка для ИП в стиле **СберБизнес** (**Angular 19** + **.NET 9 Minimal API**) со встроенным **Multi-Step AI-ассистентом (27 инструментов)**, потоковой выдачей ответов (**SSE**), интерактивными чип-слайдерами (**Tool-Driven Slot Sliders**), защитой персональных данных (**Закон РБ № 99-З / 152-ФЗ Zero-PII-to-LLM**), фоновым аудитом утечек **LLM-as-a-Judge в Langfuse** и двухфазным серверным подтверждением операций (**HITL 2.0: 2FA / Биометрия / ЭЦП / Confirm**).

---

## Ключевые возможности

### 1. Полная спецификация из 27 банковских инструментов (Беларусь, BYN / USD)
- **Служебные резолверы и UI-слоты:** `resolve_user_products` (перевод фраз «налоговая копилка», «валютный», «виртуальная» в точные ID + проверка владения картой по **SHA-256 хешу полного PAN**), `resolve_transaction` (поиск операций по фразам «вчерашнее списание в такси», «облачные серверы hoster.by», «аренда офиса»), `ask_user_choice` (отрисовка пошаговых горизонтальных чип-слайдеров в чате).
- **Переводы и обмен валют:** `transfer_own_accounts`, `transfer_p2p` (на карту и по номеру телефона в банки РБ), `transfer_counterparty` (по IBAN `BY...` и 9-значному УНП), `exchange_currency` (`BYN <-> USD`).
- **Платежи в системе «Расчёт» (ЕРИП):** `pay_erip` (с обязательным уточнением оператора `А1` / `МТС` / `life:)` для мобильной связи и **автоматическим подтягиванием счёта-требования из биллинга ЕРИП** при `amount = 0`, например оплаты обучения в БГУИР по номеру студенческого билета, ЖКХ или Белтелекома), `manage_autopayment`.
- **Реквизиты, справки и квитанции с ЭЦП:** `get_account_details`, `order_certificate`, `get_transaction_receipt` (с электронным штампом банка ГосСУОК РБ), `search_transactions`.
- **Безопасность карт, подписки и лимиты:** `manage_card_tokens` (просмотр и блокировка подписок мерчантов: Яндекс Go, hoster.by, А1), `set_card_limits` (`atm`, `online`, `contactless`, `abroad`), `manage_card_security` (`freeze`, `unfreeze`, `toggle_3ds`, `change_pin` через защищённый PIN-пад без передачи PIN в чат), `toggle_online_loan_ban` (самозапрет на онлайн-кредиты).
- **Настройки, тарифы и диспуты:** `change_notification_channel`, `manage_tariff_plan` (просмотр/смена тарифа РКО и отключение платной страховки), `set_default_incoming_account`, `initiate_chargeback` (регистрация официальной заявки на чарджбэк № `DSP-BY-...` в платёжной системе), `order_cash_pickup` (заказ наличных в кассе отделения), `toggle_account_visibility`.
- **Бизнес и ИП РБ:** `pay_budget_tax` (налоги в бюджет ИМНС / взносы ФСЗН с подписью `2FA / ЭЦП`), `recall_payment_order` (отзыв платёжного поручения через BISS), `transfer_ie_personal_income` (вывод личного дохода ИП на карту), `submit_currency_control_docs` (подача документов валютного контроля по ВЭД).

### 2. Интерактивные горизонтальные слайдеры (Tool-Driven Slot Sliders & Progressive Disclosure)
- **В чате с AI-ассистентом:** когда для операции нужно уточнить параметр, инструмент `ask_user_choice` или серверный валидатор слотов возвращает типизированные `QuickReplyGroup`. При неоднозначном вводе номера телефона сначала показывается компактный слайдер из 2 кнопок (`Пополнить баланс мобильного` vs `Перевод в банк по номеру`), а на следующем шаге — слайдер операторов (`А1`, `МТС`, `life:)`) или банков РБ (`Беларусбанк`, `Альфа-Банк`, `Сбер Банк`, `Приорбанк`, `МТБанк`) и счетов списания с живыми балансами в `BYN`/`USD`.
- **В нативной форме перевода / ЕРИП (`TransferScreenComponent`):** горизонтальные чип-слайдеры для выбора услуги ЕРИП, банка получателя, счёта списания и быстрой суммы (`20`, `50`, `100`, `200`, `500`, `1000 BYN`).
- **Строгий деловой стиль без эмодзи** и автопрокрутка чата вниз по мере потоковой генерации ответа.

### 3. Контур Zero-PII-to-LLM, SHA-256 сверка карт и LLM-as-a-Judge в Langfuse
- **Детектор 11 категорий ПДн (`SensitiveDataDetector`):** карты (алгоритм Луна + любые 16-значные номера), CVV/CVC, PIN/OTP, белорусские IBAN (`BY...`) и 20-значные счета, паспорта РБ и РФ, идентификационные номера / СНИЛС, 9-значные УНП и ИНН, BIC/БИК, телефоны (`+375...` и `8 (029)...`), email, ФИО ИП.
- **Локальный `PiiVaultService` (`AES-256-GCM`) + `OutboundLlmDlpGuardHandler` (Fail-Closed):** внешняя LLM видит только токены (`[CARD_1]`, `[PHONE_1]`, `[INN_1]`).
- **Асинхронный `LlmSecurityJudgeService` (LLM-as-a-Judge для Langfuse):** в фоне проверяет каждый трейс (вопрос, вызовы инструментов и ответ) на утечки данных, логирует через `LogWarning` / `LogError` и записывает в Langfuse метрики `security_judge_score` (`1.0` = `OK`, `0.5` = `WARNING`, `0.0` = `ERROR`) и `pii_leak_detected` (`0` / `1`).

---

## Архитектура

```mermaid
flowchart LR
    UI["Angular 19 SPA (:80, BYN)"] -->|"SSE /api/bank/chat/stream"| Nginx["Nginx (:80)"]
    Nginx --> GW["AiGateway.Api (.NET 9 :8088)"]
    subgraph Trusted["Доверенный контур банка"]
        GW --> Vault["PiiVaultService (AES-256-GCM)"]
        Vault --> Agent["BankAiAgent (27 Tools + Slot Sliders)"]
        Agent --> Bank["MockBankService (BYN/USD, IBAN BY, ЕРИП, ИМНС)"]
        Agent --> DLP["OutboundLlmDlpGuardHandler (Fail-Closed)"]
        Agent -.-> Judge["LlmSecurityJudgeService (OK / WARNING / ERROR)"]
    end
    DLP -->|"Только токены [CARD_1], [PHONE_1]"| LLM["Внешняя LLM (NVIDIA NIM)"]
    Judge -.->|"Scores & Events"| LF["Langfuse (:3000) + ClickHouse"]
    UI -->|"POST /api/bank/payments/confirm (OTP + IntentId)"| Nginx
```

---

## Структура репозитория

```text
BankHack/
├── TeaMate.slnx                              # Решение .NET 9 (TeaMate.Core, TeaMate.AiGateway.Api, TeaMate.Tests)
├── ADR.md                                    # Архитектурные решения (Zero-PII, SHA-256 PAN, 27 Tools, Slot Sliders, LLM Judge)
├── RFC.md                                    # Спецификация 27 интентов, матрица HITL и протоколы безопасности
├── AGENTS.md                                 # Навигационная карта репозитория для AI-агентов
├── README.md                                 # Документация проекта
├── config.yaml                               # Конфигурация моделей LLM, лимитов, балансировщика и DLP
├── docker-compose.yml                        # Полный стек: Nginx, AI Gateway, PostgreSQL 16, Langfuse, Grafana/Loki/ClickHouse
├── frontend/                                 # Мобильный веб-интерфейс в стиле СберБизнес Беларусь (Angular 19)
├── src/
│   ├── TeaMate.Core/
│   │   ├── Banking/                          # BankAiAgent (partial-файлы), MockBankService, BankingModels
│   │   ├── Privacy/                          # SensitiveDataDetector, PiiVaultService, OutboundLlmDlpGuard
│   │   ├── Llm/                              # NvidiaClient (стриминговый клиент с ротацией ключей и Circuit Breaker)
│   │   ├── Resilience/                       # LlmLoadBalancer, RollbackManager
│   │   ├── Security/                         # DemoAuthService (HMAC-SHA256 Bearer), PerimeterDefenseMiddleware
│   │   ├── Telemetry/                        # LangfuseClient, LangfuseIngestionQueue, LlmSecurityJudgeService
│   │   └── Data/                             # PostgresAuditSink
│   └── TeaMate.AiGateway.Api/                # Minimal API эндпоинты (/api/auth/*, /api/bank/*, /api/privacy/*)
└── tests/TeaMate.Tests/                      # 41 модульный и интеграционный тест (.NET 9 / xUnit)
```

---

## Быстрый старт

```powershell
# 1. Запуск всех сервисов в Docker Compose
docker compose up -d --build

# 2. Прогон всех тестов бэкенда (.NET 9)
dotnet test TeaMate.slnx --nologo

# 3. Сборка фронтенда Angular 19 и обновление статики в Nginx
cd frontend
npm run build
cd ..
docker restart bankhack-nginx
```

После запуска доступны:
- **Веб-приложение (Angular SPA + API через Nginx):** `http://localhost` (порт `80`)
- **AI Gateway напрямую:** `http://localhost:8088/health`
- **Langfuse (трейсы LLM и скоры `LLM-as-a-Judge`):** `http://localhost:3000`
- **Grafana (дашборды и логи):** `http://localhost:3001`

---

## Демо-профили для входа в UI

На экране входа доступны быстрые переключатели профилей (пароль по умолчанию: `Demo2026!`):
- **ИП Смирнов (Владелец)** (`+375 (29) 100-00-01`, `client_id: 100001`, УНП `193456789`, роль `IP_Owner`): полный доступ, счета в `BYN` и `USD`, разовый лимит 1 500 000 BYN, право подтверждения операций.
- **Бухгалтер (лимит 150к BYN)** (`accountant@ip-smirnov.by`, `client_id: 100004`, роль `Accountant`): может готовить черновики операций до 150 000 BYN, без права финальной подписи (`403 FORBIDDEN`).
