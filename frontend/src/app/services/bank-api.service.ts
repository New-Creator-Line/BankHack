import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Observable, Subject, catchError, firstValueFrom, of, tap } from 'rxjs';
import {
  AccountRequisitesCard,
  B2bDocumentAttributeDto,
  B2bDocumentDetailDto,
  B2bDocumentUpdatedEvent,
  BankAccountDto,
  BankCardDto,
  BankChatResponse,
  BankTransactionDto,
  ConfirmationActionCard,
  ConfirmPaymentResponse,
  DocumentActionKey,
  DocumentSliderGroup,
  DocumentSliderItem,
  ExecutionStepDto,
  IntentResolutionEvent,
  LoginResponse,
  QuickReplyGroup,
  QuickReplyOption,
  StatementCard,
  UiNavigationAction
} from '../models/bank.models';

export type {
  AccountRequisitesCard,
  B2bDocumentAttributeDto,
  B2bDocumentDetailDto,
  B2bDocumentUpdatedEvent,
  BankAccountDto,
  BankCardDto,
  BankChatResponse,
  BankTransactionDto,
  ConfirmationActionCard,
  ConfirmPaymentResponse,
  DocumentActionKey,
  DocumentSliderGroup,
  DocumentSliderItem,
  ExecutionStepDto,
  IntentResolutionEvent,
  LoginResponse,
  QuickReplyGroup,
  QuickReplyOption,
  StatementCard,
  UiNavigationAction
};

@Injectable({ providedIn: 'root' })
export class BankApiService {
  readonly http = inject(HttpClient);
  readonly intentResolved$ = new Subject<IntentResolutionEvent>();
  readonly documentUpdated$ = new Subject<B2bDocumentUpdatedEvent>();
  private readonly resolvedIntents = new Map<string, IntentResolutionEvent>();
  activeFlowId?: string;

  clientId = 100001;
  clientRole = 'IP_Owner';
  clientName = 'ИП Смирнов А.С.';
  sessionId = `web-mobile-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
  readonly sandboxId = BankApiService.resolveSandboxId();
  private accessToken = '';

  private static resolveSandboxId(): string {
    const storageKey = 'sbbol_demo_sandbox_id';
    try {
      const existing = localStorage.getItem(storageKey)?.trim();
      if (existing && /^[a-zA-Z0-9_-]{1,64}$/.test(existing)) {
        return existing;
      }
      const created = typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
        ? crypto.randomUUID()
        : `sb-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
      localStorage.setItem(storageKey, created);
      return created;
    } catch {
      return `sb-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
    }
  }

  getIntentResolution(intentId: string): IntentResolutionEvent | undefined {
    return this.resolvedIntents.get(intentId) || (this.activeFlowId ? this.resolvedIntents.get(this.activeFlowId) : undefined);
  }

  getFlowResolution(flowId: string): IntentResolutionEvent | undefined {
    return this.resolvedIntents.get(flowId);
  }

  async fetchProtectedPdfBlob(pdfUrl: string): Promise<Blob> {
    const headers: Record<string, string> = { 'X-Demo-Sandbox': this.sandboxId };
    if (this.accessToken) {
      headers['Authorization'] = `Bearer ${this.accessToken}`;
    }
    const resp = await fetch(pdfUrl, { headers });
    if (!resp.ok) {
      throw new Error(`HTTP ${resp.status}`);
    }
    return await resp.blob();
  }

  async downloadProtectedPdf(pdfUrl: string, filename = 'requisites.pdf'): Promise<void> {
    const blob = await this.fetchProtectedPdfBlob(pdfUrl);
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 10000);
  }

  notifyIntentResolved(event: IntentResolutionEvent): void {
    const flowId = event.flowId || this.activeFlowId;
    const enriched: IntentResolutionEvent = { ...event, flowId };
    if (enriched.intentId) {
      this.resolvedIntents.set(enriched.intentId, enriched);
    }
    if (flowId) {
      this.resolvedIntents.set(flowId, enriched);
    }
    this.intentResolved$.next(enriched);
  }

  private headers(extra?: Record<string, string>): HttpHeaders {
    const base: Record<string, string> = { 'X-Demo-Sandbox': this.sandboxId, ...extra };
    if (this.accessToken) {
      base['Authorization'] = `Bearer ${this.accessToken}`;
    }
    return new HttpHeaders(base);
  }

  login(login: string, password: string): Observable<LoginResponse> {
    return this.http.post<LoginResponse>(
      '/api/auth/login',
      { login, password },
      { headers: new HttpHeaders({ 'X-Demo-Sandbox': this.sandboxId }) }
    );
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
                masked_number: 'BY20A•••••••••••3456',
                balance_rub: 485200,
                currency: 'BYN',
                type: 'settlement',
                status: 'active'
              },
              {
                account_ref: 'acc_tax',
                title: 'Налоговая копилка (УСН)',
                masked_number: 'BY86B•••••••••••7654',
                balance_rub: 42000,
                currency: 'BYN',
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
                payment_system: 'Белкарт Бизнес',
                holder_label: 'Основная бизнес-карта ИП',
                monthly_limit_rub: 300000,
                spent_this_month_rub: 64500,
                status: 'active'
              },
              {
                card_ref: 'card_corp_2',
                account_ref: 'acc_main',
                masked_pan: '•••• 8819',
                payment_system: 'Visa Business Виртуальная',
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
                currency: 'BYN',
                category: 'Выручка от клиентов',
                counterpartyName: 'ООО «ТехноРитейл Бел»',
                purpose: 'Оплата по договору №14',
                occurredAtUtc: new Date().toISOString()
              },
              {
                transactionId: 'TX-9004',
                accountRef: 'acc_main',
                cardRef: 'card_corp_2',
                direction: 'debit' as const,
                amount: 38000,
                currency: 'BYN',
                category: 'Маркетинг и реклама',
                counterpartyName: 'ООО «ЯндексБел»',
                purpose: 'Пополнение Яндекс.Директ',
                occurredAtUtc: new Date(Date.now() - 86400000 * 2).toISOString()
              },
              {
                transactionId: 'TX-9003',
                accountRef: 'acc_main',
                direction: 'debit' as const,
                amount: 45000,
                currency: 'BYN',
                category: 'Аренда офиса',
                counterpartyName: 'ООО «РомашкаБел»',
                purpose: 'Аренда офиса в Минске',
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

  async sendChatStream(
    message: string,
    handlers: {
      onStepStart?: (s: { tool: string; arguments?: string }) => void;
      onStep?: (s: ExecutionStepDto) => void;
      onDelta?: (t: string) => void;
      onReset?: () => void;
    },
    signal?: AbortSignal
  ): Promise<BankChatResponse> {
    const headers: Record<string, string> = {
      'Content-Type': 'application/json',
      Accept: 'text/event-stream',
      'X-Demo-Sandbox': this.sandboxId
    };
    if (this.accessToken) headers['Authorization'] = `Bearer ${this.accessToken}`;

    const resp = await fetch('/api/bank/chat/stream', {
      method: 'POST',
      headers,
      body: JSON.stringify({ message, client_id: this.clientId, session_id: this.sessionId }),
      signal
    });
    if (resp.status === 404) {
      return await firstValueFrom(this.sendChat(message));
    }
    if (!resp.ok || !resp.body) {
      let errBody: any = null;
      try {
        errBody = await resp.json();
      } catch { }
      throw { status: resp.status, error: errBody || { error: `HTTP ${resp.status}` } };
    }

    const reader = resp.body.getReader();
    const decoder = new TextDecoder();
    let buffer = '';
    let final: BankChatResponse | null = null;

    while (true) {
      const { value, done } = await reader.read();
      if (done) break;
      buffer += decoder.decode(value, { stream: true });

      let sep: number;
      while ((sep = buffer.indexOf('\n\n')) >= 0) {
        const raw = buffer.slice(0, sep);
        buffer = buffer.slice(sep + 2);
        let type = 'message';
        let data = '';
        for (const line of raw.split('\n')) {
          if (line.startsWith('event:')) type = line.slice(6).trim();
          else if (line.startsWith('data:')) data += line.slice(5).trim();
        }
        const payload = data ? JSON.parse(data) : null;
        if (type === 'step_start') handlers.onStepStart?.(payload);
        else if (type === 'step') handlers.onStep?.(payload);
        else if (type === 'delta') handlers.onDelta?.(payload);
        else if (type === 'reset') handlers.onReset?.();
        else if (type === 'done') final = payload;
      }
    }

    if (!final) throw { error: { error: 'Поток ответа прерван.' } };
    return final;
  }

  prepareDirectTransfer(payload: {
    action_type: string;
    from_account_ref: string;
    recipient: string;
    bank_name?: string;
    amount_rub: number;
    purpose?: string;
    document_id?: number;
    recipient_unp?: string;
    recipient_account?: string;
    bank_bic?: string;
  }): Observable<{ ok: boolean; confirmation_card: ConfirmationActionCard }> {
    return this.http.post<{ ok: boolean; confirmation_card: ConfirmationActionCard }>(
      '/api/bank/payments/prepare-direct',
      { ...payload, client_id: this.clientId },
      { headers: this.headers() }
    );
  }

  confirmPayment(intentId: string, confirmationCode: string): Observable<ConfirmPaymentResponse> {
    return this.http
      .post<ConfirmPaymentResponse>(
        '/api/bank/payments/confirm',
        {
          intent_id: intentId,
          confirmation_code: confirmationCode,
          client_id: this.clientId,
          idempotency_key: `ui-${intentId}`
        },
        { headers: this.headers() }
      )
      .pipe(
        tap((res) => {
          if (res.ok) {
            this.notifyIntentResolved({
              intentId,
              state: 'confirmed',
              transactionId: res.transaction_id,
              message: `Операция исполнена (${res.transaction_id || 'OK'}). Баланс обновлён.`
            });
          }
        })
      );
  }

  cancelPayment(intentId: string, customMessage?: string): Observable<{ ok: boolean; status: string }> {
    return this.http
      .post<{ ok: boolean; status: string }>(
        '/api/bank/payments/cancel',
        { intent_id: intentId, client_id: this.clientId },
        { headers: this.headers() }
      )
      .pipe(
        tap(() => {
          this.notifyIntentResolved({
            intentId,
            state: 'cancelled',
            message: customMessage || 'Операция отменена пользователем.'
          });
        })
      );
  }

  setFz152Consent(granted: boolean): Observable<{ ok: boolean; fz152_consent: boolean }> {
    return this.http.post<{ ok: boolean; fz152_consent: boolean }>(
      '/api/privacy/consent',
      { granted, client_id: this.clientId },
      { headers: this.headers() }
    );
  }

  getB2bClientId(): number {
    if (this.clientId === 100001) return 2000000020;
    if (this.clientId === 100004) return 2000000030;
    if (this.clientId === 200001) return 2000000021;
    return this.clientId;
  }

  private newUuid(): string {
    return typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
      ? crypto.randomUUID()
      : `${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
  }

  private v1Headers(withIdempotency = false): HttpHeaders {
    const extra: Record<string, string> = { 'X-Request-ID': this.newUuid() };
    if (withIdempotency) {
      extra['X-Idempotency-Key'] = this.newUuid();
    }
    return this.headers(extra);
  }

  getB2bDocuments(statusGroup?: string): Observable<B2bDocumentDetailDto[]> {
    const cid = this.getB2bClientId();
    const qs = statusGroup && statusGroup !== 'all' ? `?statusGroup=${encodeURIComponent(statusGroup)}` : '';
    return this.http.get<B2bDocumentDetailDto[]>(
      `/api/v1/clients/${cid}/documents${qs}`,
      { headers: this.v1Headers() }
    );
  }

  getB2bDocumentDetails(documentId: number): Observable<B2bDocumentDetailDto> {
    const cid = this.getB2bClientId();
    return this.http.get<B2bDocumentDetailDto>(
      `/api/v1/clients/${cid}/documents/${documentId}`,
      { headers: this.v1Headers() }
    );
  }

  patchB2bDocument(
    documentId: number,
    payload: { isFavorite?: boolean; attributes?: B2bDocumentAttributeDto[] },
    action: 'edit' | 'favorite' = 'edit'
  ): Observable<B2bDocumentDetailDto> {
    const cid = this.getB2bClientId();
    return this.http
      .patch<B2bDocumentDetailDto>(
        `/api/v1/clients/${cid}/documents/${documentId}`,
        payload,
        { headers: this.v1Headers() }
      )
      .pipe(tap((doc) => this.emitDocUpdate(doc, action)));
  }

  getB2bDemoOtp(documentId: number): Observable<{ ok: boolean; sms_code?: string; message?: string }> {
    const cid = this.getB2bClientId();
    return this.http.get<{ ok: boolean; sms_code?: string; message?: string }>(
      `/api/v1/clients/${cid}/documents/${documentId}/demo-otp`,
      { headers: this.v1Headers() }
    );
  }

  signB2bDocument(
    documentId: number,
    signType: 'OTP_SMS' | 'GOS_ECP',
    signature: string,
    certificateSerial?: string
  ): Observable<B2bDocumentDetailDto> {
    const cid = this.getB2bClientId();
    const signerId = this.clientRole === 'SecondSigner' ? 30700049 : 30700047;
    return this.http
      .post<B2bDocumentDetailDto>(
        `/api/v1/clients/${cid}/documents/${documentId}/sign`,
        {
          signerId,
          signType,
          signature,
          certificateSerial
        },
        { headers: this.v1Headers(true) }
      )
      .pipe(tap((doc) => this.emitDocUpdate(doc, 'sign')));
  }

  rejectB2bDocument(documentId: number, reason: string): Observable<B2bDocumentDetailDto> {
    const cid = this.getB2bClientId();
    return this.http
      .post<B2bDocumentDetailDto>(
        `/api/v1/clients/${cid}/documents/${documentId}/reject`,
        { reason },
        { headers: this.v1Headers() }
      )
      .pipe(tap((doc) => this.emitDocUpdate(doc, 'reject')));
  }

  sendB2bCorrespondence(
    subject: string,
    body: string,
    category = 'inquiry',
    replyToMessageId?: string
  ): Observable<{ message_id: string; subject: string; sent_date: string }> {
    const cid = this.getB2bClientId();
    return this.http.post<{ message_id: string; subject: string; sent_date: string }>(
      `/api/v1/clients/${cid}/correspondence`,
      { subject, body, category, replyToMessageId },
      { headers: this.v1Headers() }
    );
  }

  private emitDocUpdate(doc: B2bDocumentDetailDto, action: 'sign' | 'reject' | 'edit' | 'favorite'): void {
    const attr = (name: string) => doc.attributes.find((a) => a.enumName === name)?.value ?? null;
    const amtRaw = attr('COMMON_COLUMNS_AMOUNT');
    const amount = amtRaw ? Number(amtRaw) : undefined;
    this.documentUpdated$.next({
      documentId: doc.id,
      statusId: doc.status.id,
      statusName: doc.status.id === 17010 ? 'На подпись' : doc.status.name,
      statusColor: doc.status.statusColor,
      isFavorite: doc.isFavorite,
      businessDescription: doc.status.businessDescription,
      amount: Number.isFinite(amount) ? amount : undefined,
      purpose: attr('PAYMENT_PURPOSE') ?? undefined,
      docReference: attr('COMMON_COLUMNS_DOC_REFERENCE'),
      action
    });
  }
}
