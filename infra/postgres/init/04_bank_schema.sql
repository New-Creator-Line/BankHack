-- 04_bank_schema.sql
-- Схема БД бизнес-банка ИП + контур соответствия 152-ФЗ (PII Vault, согласия, аудит ИБ)

\c fotoprint;

CREATE TABLE IF NOT EXISTS bank_clients (
    client_id BIGINT PRIMARY KEY,
    role VARCHAR(32) NOT NULL DEFAULT 'IP_Owner', -- IP_Owner, Accountant, Operator
    full_name_encrypted BYTEA,
    company_name VARCHAR(255) NOT NULL,
    inn_hash VARCHAR(64) NOT NULL,
    tax_regime VARCHAR(64) NOT NULL DEFAULT 'УСН 6% (Доходы)',
    single_payment_limit_rub NUMERIC(18, 2) NOT NULL DEFAULT 1000000.00,
    daily_payment_limit_rub NUMERIC(18, 2) NOT NULL DEFAULT 3000000.00,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS bank_accounts (
    account_ref VARCHAR(64) PRIMARY KEY,
    owner_client_id BIGINT NOT NULL REFERENCES bank_clients(client_id) ON DELETE CASCADE,
    account_number_encrypted BYTEA NOT NULL, -- AES-256-GCM (никогда не попадает в LLM)
    masked_number VARCHAR(32) NOT NULL,
    title VARCHAR(255) NOT NULL,
    currency VARCHAR(8) NOT NULL DEFAULT 'RUB',
    balance NUMERIC(18, 2) NOT NULL DEFAULT 0.00,
    account_type VARCHAR(32) NOT NULL DEFAULT 'settlement',
    status VARCHAR(32) NOT NULL DEFAULT 'active',
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Карты: PAN и CVV НЕ хранятся в БД приложения (только непрозрачный card_ref + last4)
CREATE TABLE IF NOT EXISTS bank_cards (
    card_ref VARCHAR(64) PRIMARY KEY,
    owner_client_id BIGINT NOT NULL REFERENCES bank_clients(client_id) ON DELETE CASCADE,
    account_ref VARCHAR(64) NOT NULL REFERENCES bank_accounts(account_ref) ON DELETE CASCADE,
    last4 VARCHAR(4) NOT NULL,
    payment_system VARCHAR(64) NOT NULL DEFAULT 'МИР Бизнес',
    holder_label VARCHAR(128) NOT NULL,
    monthly_limit_rub NUMERIC(18, 2) NOT NULL DEFAULT 300000.00,
    spent_this_month_rub NUMERIC(18, 2) NOT NULL DEFAULT 0.00,
    status VARCHAR(32) NOT NULL DEFAULT 'active',
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS payment_intents (
    intent_id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    owner_client_id BIGINT NOT NULL REFERENCES bank_clients(client_id) ON DELETE CASCADE,
    action_type VARCHAR(32) NOT NULL, -- payment, internal_transfer, card_freeze
    from_account_ref VARCHAR(64) NOT NULL,
    to_account_ref VARCHAR(64),
    counterparty_ref VARCHAR(64),
    card_ref VARCHAR(64),
    amount_rub NUMERIC(18, 2) NOT NULL DEFAULT 0.00,
    commission_rub NUMERIC(18, 2) NOT NULL DEFAULT 0.00,
    purpose TEXT NOT NULL,
    risk_level_115fz VARCHAR(16) NOT NULL DEFAULT 'green',
    parameters_hash VARCHAR(64) NOT NULL, -- SHA-256 неизменяемых параметров (HITL 2.0)
    status VARCHAR(32) NOT NULL DEFAULT 'pending_confirmation',
    idempotency_key VARCHAR(128) UNIQUE,
    executed_transaction_id VARCHAR(64),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    expires_at TIMESTAMPTZ NOT NULL,
    executed_at TIMESTAMPTZ
);

-- 152-ФЗ: Локальное хранилище токенов обезличивания (с TTL и AES-256-GCM)
CREATE TABLE IF NOT EXISTS pii_vault_tokens (
    token_id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    session_id VARCHAR(128) NOT NULL,
    token_label VARCHAR(64) NOT NULL,
    category VARCHAR(32) NOT NULL,
    value_hash VARCHAR(64) NOT NULL,
    encrypted_value BYTEA NOT NULL,
    expires_at TIMESTAMPTZ NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (session_id, token_label)
);

-- 152-ФЗ Ст. 9: Реестр согласий субъектов ПДн
CREATE TABLE IF NOT EXISTS pdn_consents (
    consent_id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    client_id BIGINT NOT NULL REFERENCES bank_clients(client_id) ON DELETE CASCADE,
    policy_version VARCHAR(32) NOT NULL DEFAULT '1.0-fz152',
    granted BOOLEAN NOT NULL,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 152-ФЗ Ст. 19: Неизменяемый журнал аудита ИБ (без сырых ПДн!)
CREATE TABLE IF NOT EXISTS security_audit_log (
    event_id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    timestamp_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    client_id BIGINT NOT NULL,
    trace_id VARCHAR(64) NOT NULL,
    event_type VARCHAR(64) NOT NULL,
    action VARCHAR(128) NOT NULL,
    outcome VARCHAR(32) NOT NULL,
    safe_details TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_payment_intents_owner_status ON payment_intents(owner_client_id, status);
CREATE INDEX IF NOT EXISTS idx_pii_vault_expires ON pii_vault_tokens(expires_at);
CREATE INDEX IF NOT EXISTS idx_security_audit_client_ts ON security_audit_log(client_id, timestamp_utc DESC);
