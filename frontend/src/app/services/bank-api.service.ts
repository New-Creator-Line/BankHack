import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Observable, catchError, of } from 'rxjs';

export interface BankAccountDto {
  account_ref: string;
  title: string;
  masked_number: string;
  balance_rub: number;
  currency: string;
  type: string;
  status: string;
}

export interface BankCardDto {
  card_ref: string;
  account_ref: string;
  masked_pan: string;
  payment_system: string;
  holder_label: string;
  monthly_limit_rub: number;
  spent_this_month_rub: number;
  status: string;
}

export interface BankTransactionDto {
  transactionId: string;
  accountRef: string;
  cardRef?: string;
  direction: 'debit' | 'credit';
  amount: number;
  currency: string;
  category: string;
  counterpartyName: string;
  purpose: string;
  occurredAtUtc: string;
}

export interface ExecutionStepDto {
  step: number;
  tool: string;
  status: string;
  summary: string;
  arguments?: string | null;
  error_code?: string | null;
  reason?: string | null;
  source?: string | null;
  duration_ms?: number;
}

export interface GroundingReport {
  verified: boolean;
  checked_amounts: number;
  unverified_amounts: number[];
  note: string;
}

export interface PiiProtectionReport {
  fz152Compliant: boolean;
  totalItemsProtected: number;
  hardBlockedSecrets: number;
  protectedByCategory: Record<string, number>;
  warnings: string[];
  vaultEncryptionAlgorithm: string;
}

export interface ConfirmationActionCard {
  intent_id: string;
  action_type: string;
  title: string;
  from_account: string;
  recipient: string;
  amount_rub: number;
  commission_rub: number;
  total_debit_rub: number;
  purpose: string;
  risk_115fz: string;
  expires_at_utc: string;
  confirm_endpoint: string;
  bank_name?: string | null;
  channel?: string | null;
  risk_comment?: string | null;
}

export interface UiNavigationAction {
  screen: 'transfer_card' | 'transfer_phone' | 'erip_payment' | string;
  title: string;
  subtitle: string;
  prefill: Record<string, string>;
}

export interface BankChatResponse {
  isSuccess: boolean;
  answerText: string;
  traceId: string;
  sessionId: string;
  executionSteps: ExecutionStepDto[];
  piiProtection: PiiProtectionReport;
  pendingConfirmation?: ConfirmationActionCard | null;
  navigationAction?: UiNavigationAction | null;
  totalLlmCalls: number;
  totalTokensUsed: number;
  errorCode?: string | null;
  planSteps?: string[] | null;
  grounding?: GroundingReport | null;
}

export interface LoginResponse {
  ok: boolean;
  access_token?: string;
  expires_at_utc?: string;
  user?: { client_id: number; display_name: string; role: string };
  error_code?: string;
  message?: string;
}

export interface DlpPreviewResponse {
  fz152_compliant: boolean;
  sent_to_llm: string;
  safe_user_display: string;
  total_redacted: number;
  hard_blocked_secrets: number;
  categories: Record<string, number>;
  warnings: string[];
}

export interface ConfirmPaymentResponse {
  ok: boolean;
  status?: string;
  intent_id?: string;
  transaction_id?: string;
  amount_rub?: number;
  commission_rub?: number;
  error_code?: string;
  message?: string;
}

@Injectable({ providedIn: 'root' })
export class BankApiService {
  private readonly http = inject(HttpClient);
  clientId = 100001;
  clientRole = 'IP_Owner';
  clientName = 'ИП Смирнов А.С.';
  sessionId = `web-mobile-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
  private accessToken = '';

  private headers(extra?: Record<string, string>): HttpHeaders {
    const base: Record<string, string> = { ...extra };
    if (this.accessToken) {
      base['Authorization'] = `Bearer ${this.accessToken}`;
    }
    return new HttpHeaders(base);
  }

  login(login: string, password: string): Observable<LoginResponse> {
    return this.http.post<LoginResponse>('/api/auth/login', { login, password });
  }

  applyAuth(res: LoginResponse): void {
    this.accessToken = res.access_token ?? '';
    if (res.user) {
      this.clientId = res.user.client_id;
      this.clientName = res.user.display_name;
      this.clientRole = res.user.role;
      this.sessionId = `web-mobile-${res.user.client_id}-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
    }
  }

  logout(): void {
    this.accessToken = '';
  }

  setProfile(clientId: number, name: string, role: string): void {
    this.clientId = clientId;
    this.clientName = name;
    this.clientRole = role;
    this.sessionId = `web-mobile-${clientId}-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
  }

  requestDemoSmsCode(intentId: string): Observable<{ ok: boolean; sms_code?: string; message?: string }> {
    return this.http.get<{ ok: boolean; sms_code?: string; message?: string }>(
      `/api/bank/demo-sms/${encodeURIComponent(intentId)}`,
      { headers: this.headers() }
    );
  }

  getAccounts(): Observable<{ client_id: number; accounts: BankAccountDto[] }> {
    return this.http
      .get<{ client_id: number; accounts: BankAccountDto[] }>('/api/bank/accounts', { headers: this.headers() })
      .pipe(
        catchError(() =>
          of({
            client_id: this.clientId,
            accounts: [
              {
                account_ref: 'acc_main',
                title: 'Основной расчётный счёт ИП',
                masked_number: '40802•••••••••••3456',
                balance_rub: 485200,
                currency: 'RUB',
                type: 'settlement',
                status: 'active'
              },
              {
                account_ref: 'acc_tax',
                title: 'Налоговая копилка (УСН)',
                masked_number: '40802•••••••••••7654',
                balance_rub: 42000,
                currency: 'RUB',
                type: 'tax_reserve',
                status: 'active'
              }
            ]
          })
        )
      );
  }

  getCards(): Observable<{ client_id: number; cards: BankCardDto[] }> {
    return this.http
      .get<{ client_id: number; cards: BankCardDto[] }>('/api/bank/cards', { headers: this.headers() })
      .pipe(
        catchError(() =>
          of({
            client_id: this.clientId,
            cards: [
              {
                card_ref: 'card_corp_1',
                account_ref: 'acc_main',
                masked_pan: '•••• 4242',
                payment_system: 'МИР Бизнес',
                holder_label: 'Основная бизнес-карта ИП',
                monthly_limit_rub: 300000,
                spent_this_month_rub: 64500,
                status: 'active'
              },
              {
                card_ref: 'card_corp_2',
                account_ref: 'acc_main',
                masked_pan: '•••• 8819',
                payment_system: 'МИР Виртуальная',
                holder_label: 'Карта для рекламы',
                monthly_limit_rub: 150000,
                spent_this_month_rub: 38000,
                status: 'active'
              }
            ]
          })
        )
      );
  }

  getTransactions(days = 30): Observable<{ client_id: number; count: number; transactions: BankTransactionDto[] }> {
    return this.http
      .get<{ client_id: number; count: number; transactions: BankTransactionDto[] }>(
        `/api/bank/transactions?days=${days}`,
        { headers: this.headers() }
      )
      .pipe(
        catchError(() =>
          of({
            client_id: this.clientId,
            count: 3,
            transactions: [
              {
                transactionId: 'TX-9001',
                accountRef: 'acc_main',
                direction: 'credit' as const,
                amount: 620000,
                currency: 'RUB',
                category: 'Выручка от клиентов',
                counterpartyName: 'ООО «ТехноРитейл»',
                purpose: 'Оплата по договору №14',
                occurredAtUtc: new Date().toISOString()
              },
              {
                transactionId: 'TX-9004',
                accountRef: 'acc_main',
                cardRef: 'card_corp_2',
                direction: 'debit' as const,
                amount: 38000,
                currency: 'RUB',
                category: 'Маркетинг и реклама',
                counterpartyName: 'ООО «Яндекс»',
                purpose: 'Пополнение Яндекс.Директ',
                occurredAtUtc: new Date(Date.now() - 86400000 * 2).toISOString()
              },
              {
                transactionId: 'TX-9003',
                accountRef: 'acc_main',
                direction: 'debit' as const,
                amount: 45000,
                currency: 'RUB',
                category: 'Аренда офиса',
                counterpartyName: 'ООО «Ромашка»',
                purpose: 'Аренда офиса за прошлый месяц',
                occurredAtUtc: new Date(Date.now() - 86400000 * 5).toISOString()
              }
            ]
          })
        )
      );
  }

  sendChat(message: string): Observable<BankChatResponse> {
    return this.http.post<BankChatResponse>(
      '/api/bank/chat',
      {
        message,
        client_id: this.clientId,
        session_id: this.sessionId
      },
      { headers: this.headers() }
    );
  }

  prepareDirectTransfer(payload: {
    action_type: string;
    from_account_ref: string;
    recipient: string;
    bank_name?: string;
    amount_rub: number;
    purpose?: string;
  }): Observable<{ ok: boolean; confirmation_card: ConfirmationActionCard }> {
    return this.http.post<{ ok: boolean; confirmation_card: ConfirmationActionCard }>(
      '/api/bank/payments/prepare-direct',
      { ...payload, client_id: this.clientId },
      { headers: this.headers() }
    );
  }

  confirmPayment(intentId: string, confirmationCode: string): Observable<ConfirmPaymentResponse> {
    return this.http.post<ConfirmPaymentResponse>(
      '/api/bank/payments/confirm',
      {
        intent_id: intentId,
        confirmation_code: confirmationCode,
        client_id: this.clientId,
        idempotency_key: `ui-${intentId}`
      },
      { headers: this.headers() }
    );
  }

  cancelPayment(intentId: string): Observable<{ ok: boolean; status: string }> {
    return this.http.post<{ ok: boolean; status: string }>(
      '/api/bank/payments/cancel',
      { intent_id: intentId, client_id: this.clientId },
      { headers: this.headers() }
    );
  }

  setFz152Consent(granted: boolean): Observable<{ ok: boolean; fz152_consent: boolean }> {
    return this.http.post<{ ok: boolean; fz152_consent: boolean }>(
      '/api/privacy/consent',
      { granted, client_id: this.clientId },
      { headers: this.headers() }
    );
  }

  dlpPreview(text: string): Observable<DlpPreviewResponse> {
    return this.http.post<DlpPreviewResponse>(
      '/api/privacy/dlp-preview',
      { text, session_id: this.sessionId },
      { headers: this.headers() }
    );
  }

  purgeVaultTokens(): Observable<{ ok: boolean; purged_tokens: number }> {
    return this.http.delete<{ ok: boolean; purged_tokens: number }>(
      `/api/privacy/me/tokens?session_id=${encodeURIComponent(this.sessionId)}`,
      { headers: this.headers() }
    );
  }
}
