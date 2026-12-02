import { firstValueFrom } from 'rxjs';
import {
  B2bDocumentAttributeDto,
  B2bDocumentDetailDto,
  BankApiService,
  ConfirmationActionCard,
  ExecutionStepDto,
  LoginResponse
} from '../services/bank-api.service';

export interface UpdateB2bDocumentPayload {
  amount: number;
  purpose: string;
  fromAccount?: string;
  counterpartyName?: string;
  counterpartyUnp?: string;
  counterpartyAccount?: string;
  bankBic?: string;
  bankName?: string;
}
import {
  DOC_STATUS_META,
  RES_BASE,
  SBBOL_PROFILES,
  SbbolAccount,
  SbbolCard,
  SbbolContractor,
  SbbolDocument,
  SbbolLetter,
  SbbolOperation,
  SbbolOrgState,
  SbbolProfileMeta,
  mapB2bStatusId,
  normalizeIbanDisplay
} from './sbbol-types';

interface AccountPref {
  visible?: boolean;
  favorite?: boolean;
  note?: string;
  order?: number;
}

const DEFAULT_CARDS: SbbolCard[] = [
  { id: 'cd1', name: 'Белкарт Бизнес', masked: '•••• 4242', cur: 'BYN', limit: '5 000 BYN / мес', frozen: false, img: `${RES_BASE}/drawable/credit_card_malachite.png` },
  { id: 'cd2', name: 'Visa Business', masked: '•••• 8819', cur: 'USD', limit: '3 000 USD / мес', frozen: false, img: `${RES_BASE}/drawable/credit_card_dark.png` }
];

const DEFAULT_LETTERS: SbbolLetter[] = [
  {
    id: 'l1',
    dir: 'in',
    status: 'Новый',
    date: '01 декабря 2026',
    subject: 'Условия расчётно-кассового обслуживания СберБизнес',
    preview: 'Актуальные тарифы для ИП и юридических лиц в системе СберБизнес Беларусь.',
    unread: true,
    fav: false
  },
  {
    id: 'l2',
    dir: 'in',
    status: 'Просмотрен',
    date: '26 ноября 2026',
    subject: 'Напоминание о сроках уплаты налогов ИМНС и взносов ФСЗН',
    preview: 'Рекомендуем заранее проверять достаточность средств на расчётном счёте.',
    unread: false,
    fav: false
  }
];

function ruDateParts(rawDate: string | undefined | null): { date: string; shortDate: string; iso: string; daysAgo: number } {
  const txt = String(rawDate || '').trim();
  const months = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня', 'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря'];
  let dt: Date | null = null;
  const ddmmyyyy = txt.match(/^(\d{2})\.(\d{2})\.(\d{4})$/);
  if (ddmmyyyy) {
    dt = new Date(Number(ddmmyyyy[3]), Number(ddmmyyyy[2]) - 1, Number(ddmmyyyy[1]));
  } else if (txt) {
    const parsed = new Date(txt);
    if (!Number.isNaN(parsed.getTime())) dt = parsed;
  }
  if (!dt) {
    return { date: '01 декабря 2026', shortDate: '01.12.2026', iso: '2026-12-01', daysAgo: 0 };
  }
  const dd = String(dt.getDate()).padStart(2, '0');
  const mm = String(dt.getMonth() + 1).padStart(2, '0');
  const yyyy = dt.getFullYear();
  const iso = `${yyyy}-${mm}-${dd}`;
  const diffDays = Math.max(0, Math.round((Date.now() - dt.getTime()) / 86400000));
  return {
    date: `${dd} ${months[dt.getMonth()] || 'декабря'} ${yyyy}`,
    shortDate: `${dd}.${mm}.${yyyy}`,
    iso,
    daysAgo: Number.isFinite(diffDays) ? Math.min(diffDays, 90) : 0
  };
}

function getB2bAttr(doc: B2bDocumentDetailDto, name: string): string {
  return doc.attributes?.find((a) => a.enumName === name)?.value ?? '';
}

export class SbbolBackendBridge {
  private accessToken = '';

  constructor(readonly api: BankApiService) {}

  get token(): string {
    return this.accessToken;
  }

  hasToken(): boolean {
    return Boolean(this.accessToken);
  }

  clearAuth(): void {
    this.accessToken = '';
    this.api.applyAuth({ ok: false });
  }

  private headers(withIdempotency = false): Record<string, string> {
    const h: Record<string, string> = {
      'X-Demo-Sandbox': this.api.sandboxId,
      'X-Request-ID': typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
        ? crypto.randomUUID()
        : `${Date.now()}-${Math.random().toString(36).slice(2, 9)}`
    };
    if (this.accessToken) {
      h['Authorization'] = `Bearer ${this.accessToken}`;
    }
    if (withIdempotency) {
      h['X-Idempotency-Key'] = typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
        ? crypto.randomUUID()
        : `idem-${Date.now()}-${Math.random().toString(36).slice(2, 9)}`;
    }
    return h;
  }

  private async fetchJson<T>(url: string, init?: RequestInit, withIdempotency = false): Promise<{ ok: boolean; status: number; data: T | null; errorText: string }> {
    const hdrs: Record<string, string> = {
      ...this.headers(withIdempotency),
      ...((init?.headers as Record<string, string> | undefined) || {})
    };
    if (init?.body && !hdrs['Content-Type']) {
      hdrs['Content-Type'] = 'application/json';
    }
    const resp = await fetch(url, { ...init, headers: hdrs });
    let data: T | null = null;
    let errorText = '';
    const txt = await resp.text();
    if (txt) {
      try {
        data = JSON.parse(txt) as T;
        const anyData = data as Record<string, unknown>;
        if (!resp.ok && anyData && typeof anyData['message'] === 'string') {
          errorText = anyData['message'];
        } else if (!resp.ok && anyData && typeof anyData['error'] === 'string') {
          errorText = anyData['error'];
        }
      } catch {
        errorText = txt;
      }
    }
    return { ok: resp.ok, status: resp.status, data, errorText };
  }

  async login(loginInput: string, password: string): Promise<{ res: LoginResponse; profile: SbbolProfileMeta }> {
    const res = await firstValueFrom(this.api.login(loginInput, password));
    if (!res.ok || !res.access_token || !res.user) {
      throw new Error(res.message || 'Неверный логин или пароль.');
    }
    this.accessToken = res.access_token;
    this.api.applyAuth(res);

    if (res.user.client_id < 2000000000) {
      try {
        await firstValueFrom(this.api.setFz152Consent(true));
      } catch {
        // Non-fatal consent sync
      }
    }

    const user = res.user;
    const normalizedInput = loginInput.trim().toLowerCase();
    const matched =
      SBBOL_PROFILES.find((p) => p.login.toLowerCase() === normalizedInput) ||
      SBBOL_PROFILES.find((p) => p.clientId === user.client_id && p.role === user.role) ||
      SBBOL_PROFILES.find((p) => p.clientId === user.client_id);

    const b2bCid = this.api.getB2bClientId();
    const displayName = matched?.displayName || user.display_name.replace(/\s*\((Владелец|Директор|Бухгалтер|Фин\. директор|Сотрудник)\)\s*$/i, '').trim();
    const words = displayName.replace(/[«»"']/g, '').split(/\s+/).filter(Boolean);
    const mono = matched?.monogram || (words.length >= 2 ? (words[0][0] + words[1][0]).toUpperCase() : displayName.slice(0, 2).toUpperCase());
    const canSign = ['IP_Owner', 'Owner', 'Director', 'SecondSigner'].includes(user.role);

    const profile: SbbolProfileMeta = matched
      ? { ...matched, role: user.role, canSign }
      : {
          id: `u_${user.client_id}_${user.role}`,
          login: loginInput.trim(),
          displayName,
          monogram: mono,
          clientId: user.client_id,
          b2bClientId: b2bCid,
          unp: '193456789',
          address: 'г. Минск, пр-т Независимости, 32А',
          role: user.role,
          roleLabel: canSign ? 'Руководитель' : 'Бухгалтер (без 1-й подписи)',
          canSign,
          subtitle: 'Корпоративный профиль'
        };

    return { res, profile };
  }

  private getAccPrefsKey(clientId: number): string {
    return `sbbol_acc_prefs_${clientId}`;
  }

  loadAccountPrefs(clientId: number): Record<string, AccountPref> {
    try {
      const raw = localStorage.getItem(this.getAccPrefsKey(clientId));
      return raw ? (JSON.parse(raw) as Record<string, AccountPref>) : {};
    } catch {
      return {};
    }
  }

  saveAccountPrefs(clientId: number, accounts: SbbolAccount[]): void {
    const prefs: Record<string, AccountPref> = {};
    accounts.forEach((a, idx) => {
      prefs[a.id] = { visible: a.visible, favorite: a.favorite, note: a.note, order: idx };
    });
    try {
      localStorage.setItem(this.getAccPrefsKey(clientId), JSON.stringify(prefs));
    } catch {
      // Ignore storage quota errors
    }
  }

  async loadOrganizationData(profile: SbbolProfileMeta): Promise<SbbolOrgState> {
    const b2bId = profile.b2bClientId || this.api.getB2bClientId();

    const [accRes, cliRes, cardsRes, txRes, docsRes, cpsRes, corrRes] = await Promise.allSettled([
      this.fetchJson<{ accounts?: Record<string, unknown>[] }>('/api/bank/accounts'),
      this.fetchJson<{
        id?: number;
        name?: string;
        unp?: string;
        lawAddress?: { address?: string };
        accounts?: string[];
      }>(`/api/v1/clients/${b2bId}`),
      this.fetchJson<{ cards?: Record<string, unknown>[] }>('/api/bank/cards'),
      this.fetchJson<{ transactions?: Record<string, unknown>[] }>('/api/bank/transactions?days=60'),
      this.fetchJson<B2bDocumentDetailDto[]>(`/api/v1/clients/${b2bId}/documents?limit=50`),
      this.fetchJson<Record<string, unknown>[]>(`/api/v1/clients/${b2bId}/counterparties`),
      this.fetchJson<Record<string, unknown>[]>(`/api/v1/clients/${b2bId}/correspondence`)
    ]);

    const updatedProfile: SbbolProfileMeta = { ...profile };
    let cliAccountNumbers: string[] = [];
    if (cliRes.status === 'fulfilled' && cliRes.value.ok && cliRes.value.data) {
      const c = cliRes.value.data;
      if (c.unp) updatedProfile.unp = c.unp;
      if (c.lawAddress?.address) updatedProfile.address = c.lawAddress.address;
      if (Array.isArray(c.accounts)) cliAccountNumbers = c.accounts;
    }

    let accounts: SbbolAccount[] = [];
    const rawAccounts = accRes.status === 'fulfilled' && accRes.value.ok ? accRes.value.data?.accounts || [] : [];
    if (rawAccounts.length > 0) {
      accounts = rawAccounts.map((a, idx) => {
        const num = String(a['masked_number'] || a['account_ref'] || '');
        return {
          id: String(a['account_ref'] || `acc_${idx}`),
          accountRef: String(a['account_ref'] || `acc_${idx}`),
          type: String(a['title'] || 'Расчётный счёт'),
          iban: normalizeIbanDisplay(num),
          maskedIban: num,
          balance: Number(a['balance_rub'] ?? a['balance'] ?? 0),
          currency: String(a['currency'] || 'BYN'),
          favorite: idx === 0,
          visible: true,
          note: idx === 0 ? 'Основной счёт' : ''
        };
      });
    } else if (cliAccountNumbers.length > 0) {
      const balCalls = await Promise.allSettled(
        cliAccountNumbers.map((accNum) =>
          this.fetchJson<{ accountNumber?: string; currency?: { alphaCode?: string }; balance?: string | number }>(
            `/api/v1/accounts/${encodeURIComponent(accNum)}/balance`
          )
        )
      );
      accounts = cliAccountNumbers.map((accNum, idx) => {
        const call = balCalls[idx];
        const bData = call.status === 'fulfilled' && call.value.ok ? call.value.data : null;
        return {
          id: accNum,
          accountRef: accNum,
          type: idx === 0 ? 'Расчётный счёт' : 'Дополнительный счёт',
          iban: normalizeIbanDisplay(accNum),
          maskedIban: accNum,
          balance: Number(bData?.balance ?? 0),
          currency: bData?.currency?.alphaCode || 'BYN',
          favorite: idx === 0,
          visible: true,
          note: idx === 0 ? 'Основной счёт' : ''
        };
      });
    }

    const prefs = this.loadAccountPrefs(updatedProfile.clientId);
    if (Object.keys(prefs).length > 0 && accounts.length > 0) {
      accounts = accounts
        .map((a, idx) => {
          const p = prefs[a.id];
          if (!p) return { acc: a, ord: idx };
          return {
            acc: {
              ...a,
              visible: p.visible ?? a.visible,
              favorite: p.favorite ?? a.favorite,
              note: p.note !== undefined ? p.note : a.note
            },
            ord: p.order ?? idx
          };
        })
        .sort((x, y) => x.ord - y.ord)
        .map((x) => x.acc);
    }

    const rawDocs = docsRes.status === 'fulfilled' && docsRes.value.ok && Array.isArray(docsRes.value.data) ? docsRes.value.data : [];
    const fallbackIban = accounts[0]?.iban || '';
    const documents: SbbolDocument[] = rawDocs.map((d) => {
      const statusId = d.status?.id ?? 17000;
      const status = mapB2bStatusId(statusId);
      const docNum = getB2bAttr(d, 'COMMON_COLUMNS_DOC_NUMBER') || String(d.id);
      const rawDate = getB2bAttr(d, 'COMMON_COLUMNS_DOC_DATE') || '01.12.2026';
      const dp = ruDateParts(rawDate);
      const amt = Number(getB2bAttr(d, 'COMMON_COLUMNS_AMOUNT') || 0);
      const cpName = getB2bAttr(d, 'COMMON_COLUMNS_CONTRAGENT') || 'Контрагент';
      const purpose = getB2bAttr(d, 'PAYMENT_PURPOSE') || d.status?.businessDescription || 'Оплата по договору';
      const rawCustAcc = getB2bAttr(d, 'COMMON_COLUMNS_CUSTOMER_ACCOUNT') || fallbackIban;
      const rawCpAcc = getB2bAttr(d, 'COMMON_COLUMNS_CONTRAGENT_ACCOUNT') || '—';

      return {
        id: String(d.id),
        documentId: d.id,
        num: docNum.startsWith('№') ? docNum : `№${docNum}`,
        date: dp.date,
        shortDate: dp.shortDate,
        statusId,
        status,
        statusLabel: d.status?.id === 17010 ? 'На подпись' : DOC_STATUS_META[status].label,
        amount: Number.isFinite(amt) ? amt : 0,
        cur: 'BYN',
        type: d.docType === 'PAYDOCBY' ? 'Платёжное поручение' : d.docType || 'Платёжное поручение',
        cp: cpName,
        cpStatus: 'Контрагент РБ',
        unp: getB2bAttr(d, 'COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER') || '000000000',
        iban: normalizeIbanDisplay(rawCpAcc),
        bic: getB2bAttr(d, 'COMMON_COLUMNS_CONTRAGENT_BANK_BIC') || 'BPSBBY2X',
        cpBank: getB2bAttr(d, 'CONTRAGENT_BANK_NAME') || 'ОАО «Сбер Банк», г. Минск',
        fromIban: normalizeIbanDisplay(rawCustAcc),
        paySign: 'Прямой платёж',
        payCode: '40101',
        payQueue: getB2bAttr(d, 'PAYMENT_URGENCY') || '21',
        purpose,
        rejectReason: status === 'rejected' ? d.status?.businessDescription || 'Отклонён' : undefined,
        fav: Boolean(d.isFavorite)
      };
    });

    const rawOps = txRes.status === 'fulfilled' && txRes.value.ok ? txRes.value.data?.transactions || [] : [];
    const operations: SbbolOperation[] = rawOps.map((tx, idx) => {
      const occurred = String(tx['occurredAtUtc'] || tx['occurred_at_utc'] || '');
      const dp = ruDateParts(occurred);
      const dirRaw = String(tx['direction'] || 'debit').toLowerCase();
      return {
        id: String(tx['transactionId'] || tx['transaction_id'] || `tx_${idx}`),
        accId: String(tx['accountRef'] || tx['account_ref'] || accounts[0]?.id || 'acc_main'),
        date: dp.date,
        iso: dp.iso,
        daysAgo: dp.daysAgo,
        title: String(tx['counterpartyName'] || tx['counterparty_name'] || tx['category'] || 'Операция по счёту'),
        unp: '',
        cpIban: '',
        sub: String(tx['purpose'] || tx['category'] || ''),
        amount: Number(tx['amount'] ?? 0),
        cur: String(tx['currency'] || 'BYN'),
        dir: dirRaw === 'credit' ? 'in' : 'out'
      };
    });

    const rawCps = cpsRes.status === 'fulfilled' && cpsRes.value.ok && Array.isArray(cpsRes.value.data) ? cpsRes.value.data : [];
    const contractors: SbbolContractor[] = rawCps.map((c, idx) => ({
      id: String(c['counterparty_id'] || c['id'] || `cp_${idx}`),
      name: String(c['name'] || 'Контрагент'),
      unp: String(c['unp'] || '000000000'),
      iban: normalizeIbanDisplay(String(c['account'] || c['iban'] || '')),
      bic: String(c['bic'] || 'BPSBBY2X'),
      bank: String(c['bank'] || 'Банк РБ')
    }));

    const rawCards = cardsRes.status === 'fulfilled' && cardsRes.value.ok ? cardsRes.value.data?.cards || [] : [];
    const cards: SbbolCard[] =
      rawCards.length > 0
        ? rawCards.map((c, idx) => {
            const sys = String(c['payment_system'] || 'Корпоративная карта');
            const isVisa = /visa|master/i.test(sys);
            const lim = Number(c['monthly_limit_rub'] ?? 5000);
            return {
              id: String(c['card_ref'] || `card_${idx}`),
              name: sys,
              masked: String(c['masked_pan'] || '•••• 0000').replace(/\*{4}/g, '••••'),
              cur: 'BYN',
              limit: `${lim.toLocaleString('ru-RU')} BYN / мес`,
              frozen: String(c['status'] || 'active') !== 'active',
              img: isVisa ? `${RES_BASE}/drawable/credit_card_dark.png` : `${RES_BASE}/drawable/credit_card_malachite.png`
            };
          })
        : updatedProfile.clientId === 100001
          ? DEFAULT_CARDS.map((c) => ({ ...c }))
          : [];

    const rawCorr = corrRes.status === 'fulfilled' && corrRes.value.ok && Array.isArray(corrRes.value.data) ? corrRes.value.data : [];
    const letters: SbbolLetter[] =
      rawCorr.length > 0
        ? rawCorr.map((m, idx) => ({
            id: String(m['message_id'] || m['id'] || `l_${idx}`),
            dir: String(m['direction'] || 'incoming').startsWith('out') ? 'out' : 'in',
            status: String(m['status'] || (idx === 0 ? 'Новый' : 'Просмотрен')),
            date: String(m['date'] || m['sent_date'] || '01 декабря 2026'),
            subject: String(m['subject'] || 'Сообщение из банка'),
            preview: String(m['body'] || m['preview'] || ''),
            unread: idx === 0 && !String(m['direction'] || '').startsWith('out'),
            fav: false
          }))
        : DEFAULT_LETTERS.map((l) => ({ ...l }));

    return { profile: updatedProfile, accounts, documents, operations, contractors, cards, letters };
  }

  async toggleFavorite(docId: number, fav: boolean): Promise<B2bDocumentDetailDto> {
    return await firstValueFrom(this.api.patchB2bDocument(docId, { isFavorite: fav }, 'favorite'));
  }

  async getDocumentDetail(docId: number): Promise<B2bDocumentDetailDto> {
    return await firstValueFrom(this.api.getB2bDocumentDetails(docId));
  }

  async updateDocument(
    docId: number,
    amountOrPayload: number | UpdateB2bDocumentPayload,
    purposeArg?: string
  ): Promise<B2bDocumentDetailDto> {
    const payload: UpdateB2bDocumentPayload =
      typeof amountOrPayload === 'number'
        ? { amount: amountOrPayload, purpose: purposeArg ?? '' }
        : amountOrPayload;

    const attrs: B2bDocumentAttributeDto[] = [
      { enumName: 'COMMON_COLUMNS_AMOUNT', value: payload.amount.toFixed(2) },
      { enumName: 'PAYMENT_PURPOSE', value: payload.purpose.trim() }
    ];

    const cleanFrom = (payload.fromAccount || '').replace(/\s+/g, '').trim();
    if (cleanFrom) attrs.push({ enumName: 'COMMON_COLUMNS_CUSTOMER_ACCOUNT', value: cleanFrom });

    const cleanName = (payload.counterpartyName || '').trim();
    if (cleanName) attrs.push({ enumName: 'COMMON_COLUMNS_CONTRAGENT', value: cleanName });

    const cleanUnp = (payload.counterpartyUnp || '').replace(/\s+/g, '').trim();
    if (cleanUnp) attrs.push({ enumName: 'COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER', value: cleanUnp });

    const cleanIban = (payload.counterpartyAccount || '').replace(/\s+/g, '').trim().toUpperCase();
    if (cleanIban) attrs.push({ enumName: 'COMMON_COLUMNS_CONTRAGENT_ACCOUNT', value: cleanIban });

    const cleanBic = (payload.bankBic || '').trim().toUpperCase();
    if (cleanBic) attrs.push({ enumName: 'COMMON_COLUMNS_CONTRAGENT_BANK_BIC', value: cleanBic });

    const cleanBank = (payload.bankName || '').trim();
    if (cleanBank) attrs.push({ enumName: 'CONTRAGENT_BANK_NAME', value: cleanBank });

    return await firstValueFrom(this.api.patchB2bDocument(docId, { attributes: attrs }, 'edit'));
  }

  async rejectDocument(docId: number, reason: string): Promise<B2bDocumentDetailDto> {
    return await firstValueFrom(this.api.rejectB2bDocument(docId, reason));
  }

  async getDocumentDemoOtp(docId: number): Promise<string> {
    const res = await firstValueFrom(this.api.getB2bDemoOtp(docId));
    if (!res.ok || !res.sms_code) {
      throw new Error(res.message || 'Не удалось получить SMS-код.');
    }
    return res.sms_code;
  }

  async signDocument(docId: number, signType: 'OTP_SMS' | 'GOS_ECP', signature: string): Promise<B2bDocumentDetailDto> {
    return await firstValueFrom(
      this.api.signB2bDocument(
        docId,
        signType,
        signature,
        signType === 'GOS_ECP' ? 'BY-GOSSUOK-2026-0047' : undefined
      )
    );
  }

  async prepareDirectPayment(payload: {
    action_type: string;
    from_account_ref: string;
    recipient: string;
    bank_name?: string;
    amount_rub: number;
    purpose?: string;
    recipient_unp?: string;
    recipient_account?: string;
    bank_bic?: string;
  }): Promise<ConfirmationActionCard> {
    const res = await firstValueFrom(this.api.prepareDirectTransfer(payload));
    if (!res.ok || !res.confirmation_card) {
      throw new Error('Не удалось подготовить платёж.');
    }
    return res.confirmation_card;
  }

  async getIntentDemoSms(intentId: string): Promise<string> {
    const res = await firstValueFrom(this.api.requestDemoSmsCode(intentId));
    if (!res.ok || !res.sms_code) {
      throw new Error(res.message || 'Не удалось получить SMS-код.');
    }
    return res.sms_code;
  }

  async confirmIntent(intentId: string, code: string) {
    return await firstValueFrom(this.api.confirmPayment(intentId, code));
  }

  async cancelIntent(intentId: string) {
    return await firstValueFrom(this.api.cancelPayment(intentId));
  }

  async sendCorrespondence(subject: string, body: string) {
    return await firstValueFrom(this.api.sendB2bCorrespondence(subject, body, 'inquiry'));
  }

  async setChaosEnabled(enabled: boolean): Promise<void> {
    await this.fetchJson('/api/v1/admin/chaos', {
      method: 'POST',
      body: JSON.stringify({ enabled, statusCode: 500, targetPathPrefix: '/api/v1/clients/' })
    });
  }

  fetchProtectedPdfBlob(pdfUrl: string): Promise<Blob> {
    return this.api.fetchProtectedPdfBlob(pdfUrl);
  }

  downloadProtectedPdf(pdfUrl: string, filename?: string): Promise<void> {
    return this.api.downloadProtectedPdf(pdfUrl, filename);
  }

  async getAuditSummary(clientId: number): Promise<string> {
    const res = await this.fetchJson<{ count?: number }>(`/api/v1/audit?clientId=${clientId}&limit=10`);
    if (!res.ok || !res.data) return 'Журнал активен';
    return `Записей в журнале аудита: ${res.data.count ?? 0}`;
  }

  sendChatStream(
    message: string,
    handlers: {
      onStepStart?: (s: { tool: string; arguments?: string }) => void;
      onStep?: (s: ExecutionStepDto) => void;
      onDelta?: (t: string) => void;
      onReset?: () => void;
    },
    signal?: AbortSignal
  ) {
    return this.api.sendChatStream(message, handlers, signal);
  }

  async recognizePhotoLocally(file: File, onProgress?: (pct: number) => void): Promise<string> {
    const tesseractMod: any = await import('tesseract.js');
    const createWorker = tesseractMod.createWorker || tesseractMod.default?.createWorker;
    if (typeof createWorker !== 'function') {
      throw new Error('Модуль локального распознавания (tesseract.js) не загружен.');
    }
    const worker = await createWorker('rus+eng', 1, {
      workerPath: '/assets/tesseract/worker.min.js',
      corePath: '/assets/tesseract',
      langPath: '/assets/tesseract/lang',
      workerBlobURL: false,
      logger: (m: { status?: string; progress?: number }) => {
        if (m.status === 'recognizing text' && typeof m.progress === 'number') {
          onProgress?.(Math.round(m.progress * 100));
        }
      }
    });
    try {
      const { data } = await worker.recognize(file);
      return String(data?.text || '')
        .replace(/\r/g, '')
        .replace(/\n{3,}/g, '\n\n')
        .trim();
    } finally {
      await worker.terminate();
    }
  }
}
