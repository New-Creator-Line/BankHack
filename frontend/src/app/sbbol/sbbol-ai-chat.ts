import {
  AccountRequisitesCard,
  ConfirmationActionCard,
  DocumentSliderGroup,
  DocumentSliderItem,
  ExecutionStepDto,
  PiiProtectionReport,
  QuickReplyGroup,
  StatementCard,
  UiNavigationAction
} from '../models/bank.models';
import { renderChatMarkdownHtml } from '../utils/markdown.util';
import { SbbolBackendBridge } from './sbbol-api';
import {
  DOC_STATUS_META,
  SbbolOrgState,
  TOOL_LABELS,
  esc,
  fmtMaskIban,
  fmtMoney,
  mapB2bStatusId,
  normalizeIbanDisplay,
  validateForm,
  setFieldValidity
} from './sbbol-types';

const AI_ICO = {
  bot: '<svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 2L14.8 8.2L21 11L14.8 13.8L12 20L9.2 13.8L3 11L9.2 8.2L12 2Z"/></svg>',
  starOn: '<svg width="18" height="18" viewBox="0 0 24 24" fill="currentColor" stroke="currentColor" stroke-width="1.5" aria-hidden="true"><polygon points="12 2 15.09 8.26 22 9.27 17 14.14 18.18 21.02 12 17.77 5.82 21.02 7 14.14 2 9.27 8.91 8.26 12 2"/></svg>',
  starOff: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true"><polygon points="12 2 15.09 8.26 22 9.27 17 14.14 18.18 21.02 12 17.77 5.82 21.02 7 14.14 2 9.27 8.91 8.26 12 2"/></svg>',
  chevR: '<svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" aria-hidden="true"><polyline points="9 18 15 12 9 6"/></svg>',
  doc: '<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><polyline points="14 2 14 8 20 8"/><line x1="16" y1="13" x2="8" y2="13"/><line x1="16" y1="17" x2="8" y2="17"/></svg>',
  check: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><polyline points="20 6 9 17 4 12"/></svg>',
  x: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" aria-hidden="true"><line x1="18" y1="6" x2="6" y2="18"/><line x1="6" y1="6" x2="18" y2="18"/></svg>',
  warn: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M10.29 3.86L1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z"/><line x1="12" y1="9" x2="12" y2="13"/><line x1="12" y1="17" x2="12.01" y2="17"/></svg>',
  shield: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/></svg>',
  edit: '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><path d="M11 4H4a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-7"/><path d="M18.5 2.5a2.121 2.121 0 0 1 3 3L12 15l-4 1 1-4 9.5-9.5z"/></svg>',
  print: '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><polyline points="6 9 6 2 18 2 18 9"/><path d="M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2"/><rect x="6" y="14" width="12" height="8"/></svg>',
  repeat: '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><polyline points="17 1 21 5 17 9"/><path d="M3 11V9a4 4 0 0 1 4-4h14"/><polyline points="7 23 3 19 7 15"/><path d="M21 13v2a4 4 0 0 1-4 4H3"/></svg>',
  upload: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="17 8 12 3 7 8"/><line x1="12" y1="3" x2="12" y2="15"/></svg>',
  copy: '<svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="9" y="9" width="13" height="13" rx="2" ry="2"/><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"/></svg>',
  share: '<svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="18" cy="5" r="3"/><circle cx="6" cy="12" r="3"/><circle cx="18" cy="19" r="3"/><line x1="8.59" y1="13.51" x2="15.42" y2="17.49"/><line x1="15.41" y1="6.51" x2="8.59" y2="10.49"/></svg>',
  download: '<svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>'
};

interface SliderInstance {
  id: string;
  group: DocumentSliderGroup;
  el: HTMLElement;
}

interface HitlCardRecord {
  id: string;
  card: ConfirmationActionCard;
  state: 'pending' | 'confirmed' | 'cancelled';
  refText?: string;
  el?: HTMLElement;
  rerender?: () => void;
}

export interface AiChatController {
  syncOrg: (reset?: boolean) => void;
  scrollBottom: () => void;
  destroy: () => void;
}

export function initSbbolAiChat(opts: {
  bridge: SbbolBackendBridge;
  getOrg: () => SbbolOrgState;
  onDataRefresh: () => Promise<void>;
  onOpenNavForm: (nav: UiNavigationAction) => void;
}): AiChatController {
  const { bridge, getOrg, onDataRefresh, onOpenNavForm } = opts;

  let faultMode = false;
  let busy = false;
  let hitlSeq = 1;
  let hitlCards: Record<string, HitlCardRecord> = {};
  let sliderInstances: SliderInstance[] = [];
  let lastSyncedKey = '';
  let lastPiiReport: PiiProtectionReport | null = null;
  let abortCtrl: AbortController | null = null;
  type PendingAttachment = {
    fileName: string;
    previewUrl: string;
    recognizedText: string;
    badge: string;
    recognizing: boolean;
    progress: number;
    error?: string;
    isDemoInvoice?: boolean;
  };
  let pendingAttachment: PendingAttachment | null = null;
  const cleanups: (() => void)[] = [];

  const feed = document.getElementById('ai-chat-feed') as HTMLElement;
  const attachBar = document.getElementById('ai-attach-bar') as HTMLElement | null;
  const input = document.getElementById('ai-chat-input') as HTMLTextAreaElement;
  const defaultPlaceholder = input?.placeholder || 'Запрос по счетам или платежам';
  const sendBtn = document.getElementById('ai-btn-send') as HTMLButtonElement;
  const ocrBtn = document.getElementById('ai-btn-ocr') as HTMLButtonElement;
  const voiceBtn = document.getElementById('ai-btn-voice') as HTMLButtonElement;
  const ocrFile = document.getElementById('ai-ocr-file-input') as HTMLInputElement;
  const hdrCtx = document.getElementById('ai-hdr-ctx-text') as HTMLElement;
  const zeroPiiBtn = document.getElementById('ai-btn-zero-pii') as HTMLButtonElement | null;
  const infoBtn = document.getElementById('ai-btn-info') as HTMLButtonElement | null;
  const faultBtn = document.getElementById('ai-btn-fault-toggle') as HTMLButtonElement | null;
  const faultBanner = document.getElementById('ai-fault-banner') as HTMLElement | null;
  const faultOff = document.getElementById('ai-btn-fault-off') as HTMLButtonElement | null;
  const toastEl = document.getElementById('ai-toast') as HTMLElement;

  const dlgDoc = document.getElementById('dlg-ai-doc') as HTMLDialogElement;
  const docTitle = document.getElementById('ai-doc-sheet-title') as HTMLElement;
  const docBody = document.getElementById('ai-doc-sheet-body') as HTMLElement;
  const dlgConfirm = document.getElementById('dlg-ai-confirm') as HTMLDialogElement;
  const confirmTitle = document.getElementById('ai-confirm-sheet-title') as HTMLElement;
  const confirmBody = document.getElementById('ai-confirm-sheet-body') as HTMLElement;
  const dlgOcr = document.getElementById('dlg-ai-ocr') as HTMLDialogElement;
  const ocrBody = document.getElementById('ai-ocr-sheet-body') as HTMLElement;
  const dlgInfo = document.getElementById('dlg-ai-info') as HTMLDialogElement;
  const infoBody = document.getElementById('ai-info-sheet-body') as HTMLElement;

  const debugEnabled = new URLSearchParams(location.search).get('debug') === '1';
  if (faultBtn) faultBtn.hidden = !debugEnabled;

  let toastTimer: ReturnType<typeof setTimeout> | undefined;
  const aiShowToast = (msg: string) => {
    toastEl.textContent = msg;
    toastEl.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => toastEl.classList.remove('show'), 2600);
  };

  const scrollBottom = () => {
    requestAnimationFrame(() => {
      if (feed) feed.scrollTop = feed.scrollHeight;
    });
  };

  const timeNow = () => {
    const d = new Date();
    return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
  };

  const syncHeaderContext = () => {
    const org = getOrg();
    if (hdrCtx) {
      const shortRole = org.profile.canSign ? (org.profile.role === 'SecondSigner' ? 'Фин. директор' : 'Руководитель') : 'Бухгалтер';
      hdrCtx.textContent = `${org.profile.displayName} · ${shortRole}`;
    }
  };

  const syncFaultUi = () => {
    faultBtn?.classList.toggle('fault-on', faultMode);
    faultBanner?.classList.toggle('visible', faultMode);
  };

  const renderWelcomeCard = () => {
    const card = document.createElement('div');
    card.className = 'welcome-card';
    const starters = [
      'Документы на подпись',
      'Покажи остатки по счетам',
      'Прогноз до конца месяца',
      'Подготовить перевод'
    ];
    card.innerHTML = `
      <div class="welcome-top">
        <div class="bot-avatar">${AI_ICO.bot}</div>
        <div class="welcome-text">
          <strong>СберБизнес AI</strong>
          Помогу проверить остатки и документы, рассчитать прогноз до конца месяца или подготовить платёж на подпись.
        </div>
      </div>
      <div class="starter-chips">
        ${starters.map((s) => `<button type="button" class="starter-chip" data-ai-starter="${esc(s)}">${esc(s)}</button>`).join('')}
      </div>
    `;
    feed.appendChild(card);
    scrollBottom();
  };

  const syncSendButton = () => {
    if (pendingAttachment?.recognizing) {
      sendBtn.disabled = true;
      return;
    }
    const hasValidAttachment = Boolean(pendingAttachment && !pendingAttachment.error);
    sendBtn.disabled = busy || (!input.value.trim() && !hasValidAttachment);
  };

  const renderPendingAttachment = () => {
    if (!attachBar) return;
    if (!pendingAttachment) {
      attachBar.hidden = true;
      attachBar.innerHTML = '';
      input.placeholder = defaultPlaceholder;
      syncSendButton();
      return;
    }
    const att = pendingAttachment;
    let statusClass = 'ai-attach-status';
    let statusText = '';
    if (att.recognizing) {
      statusText = att.progress > 0 ? `Распознаю текст локально (${att.progress}%)...` : 'Распознаю текст локально (Zero-PII)...';
    } else if (att.error) {
      statusClass = 'ai-attach-status err';
      statusText = att.error;
    } else {
      statusClass = 'ai-attach-status ok';
      statusText = 'Распознано локально · добавьте текст и отправьте';
    }

    attachBar.hidden = false;
    attachBar.innerHTML = `
      ${att.previewUrl ? `<img class="ai-attach-thumb" src="${att.previewUrl}" alt="Вложение">` : ''}
      <div class="ai-attach-meta">
        <div class="ai-attach-name">${esc(att.fileName)}</div>
        <div class="${statusClass}">${esc(statusText)}</div>
      </div>
      <button type="button" class="ai-attach-rm" id="ai-attach-remove" aria-label="Удалить вложение">×</button>
    `;
    attachBar.querySelector('#ai-attach-remove')?.addEventListener('click', () => {
      pendingAttachment = null;
      renderPendingAttachment();
    });
    input.placeholder = 'Добавьте сообщение к фото или нажмите Отправить';
    syncSendButton();
  };

  const resetSession = (withSystemNote?: string) => {
    abortCtrl?.abort();
    abortCtrl = null;
    busy = false;
    pendingAttachment = null;
    renderPendingAttachment();
    syncSendButton();
    const org = getOrg();
    lastSyncedKey = `${org.profile.clientId}:${org.profile.role}`;
    syncHeaderContext();
    hitlCards = {};
    sliderInstances = [];
    lastPiiReport = null;
    feed.innerHTML = '';
    if (withSystemNote) {
      const pill = document.createElement('div');
      pill.className = 'system-pill';
      pill.textContent = withSystemNote;
      feed.appendChild(pill);
    }
    renderWelcomeCard();
  };

  const appendUserBubble = (text: string, imageUrl?: string, ocrBadge?: string) => {
    const row = document.createElement('div');
    row.className = 'msg-row user';
    const attHtml = imageUrl
      ? `<div class="ocr-att"><img src="${imageUrl}" alt="Распознанный документ"><span class="ocr-badge">${AI_ICO.shield} ${esc(ocrBadge || 'Распознано локально · Zero-PII')}</span></div>`
      : '';
    row.innerHTML = `
      <div class="bubble user-bubble">${attHtml}${esc(text)}</div>
      <div class="msg-time money">${timeNow()}</div>
    `;
    feed.appendChild(row);
    scrollBottom();
  };

  const statusStyleForDoc = (statusId: number) => {
    const key = mapB2bStatusId(statusId);
    const meta = DOC_STATUS_META[key];
    const styles: Record<string, { dot: string; text: string; bg: string }> = {
      for_signing: { dot: 'var(--pumpkin-02)', text: 'var(--status-warn-text)', bg: 'var(--status-warn-bg)' },
      draft: { dot: 'var(--asphalt-02)', text: 'var(--status-draft-text)', bg: 'var(--status-draft-bg)' },
      in_processing: { dot: 'var(--sky-03)', text: 'var(--status-info-text)', bg: 'var(--status-info-bg)' },
      signed: { dot: 'var(--malachite-02)', text: 'var(--text-accent)', bg: 'var(--malachite-06)' },
      completed: { dot: 'var(--meadow-dot)', text: 'var(--status-success-text)', bg: 'var(--status-success-bg)' },
      rejected: { dot: 'var(--ruby-03)', text: 'var(--status-danger-text)', bg: 'var(--status-danger-bg)' }
    };
    return { key, meta, ...(styles[key] || styles['draft']) };
  };

  const getFilteredSliderDocs = (grp: DocumentSliderGroup): DocumentSliderItem[] => {
    const f = grp.active_filter;
    if (!f || f === 'all') return grp.documents;
    if (f === 'favorites') return grp.documents.filter((d) => d.is_favorite);
    return grp.documents.filter((d) => d.filter_bucket === f);
  };

  const buildDocCardHtml = (doc: DocumentSliderItem, sliderId: string): string => {
    const st = statusStyleForDoc(doc.status_id);
    const starIco = doc.is_favorite ? AI_ICO.starOn : AI_ICO.starOff;
    const rejHtml = doc.status_id === 17050 && doc.business_description
      ? `<div class="reject-box">Причина: ${esc(doc.business_description)}</div>`
      : '';
    return `
      <article class="doc-card" data-ai-open-doc="${doc.document_id}" data-ai-slider-ref="${esc(sliderId)}" tabindex="0" role="button">
        <div class="doc-card-top">
          <span class="doc-status"><span class="s-dot" style="background:${st.dot}"></span>${esc(doc.status_name || st.meta.label)}</span>
          <button type="button" class="fav-btn ${doc.is_favorite ? 'active' : ''}" data-ai-fav="${doc.document_id}" data-ai-slider-ref="${esc(sliderId)}" aria-label="${doc.is_favorite ? 'Убрать из избранного' : 'Добавить в избранное'}" aria-pressed="${doc.is_favorite ? 'true' : 'false'}">${starIco}</button>
        </div>
        <div class="doc-amount money">${fmtMoney(doc.amount, doc.currency || 'BYN')}</div>
        <div class="doc-type">${esc(doc.payment_type_label || 'Платёжное поручение')}</div>
        <div class="doc-cp">${esc(doc.counterparty_name)}</div>
        <div class="doc-acc money">Счёт: ${esc(fmtMaskIban(doc.counterparty_account_masked))}</div>
        ${rejHtml}
        <div class="doc-foot">
          <span class="money doc-foot-date">№ ${esc(doc.doc_number)} · ${esc(doc.doc_date)}</span>
          <span class="doc-open">Открыть ${AI_ICO.chevR}</span>
        </div>
      </article>
    `;
  };

  const renderDocumentGroupDom = (inst: SliderInstance) => {
    const org = getOrg();
    const docs = inst.group.documents || [];
    const pills = (
      [
        { id: 'all', label: 'Все', count: docs.length },
        { id: 'pending_sign', label: 'На подпись', count: docs.filter((d) => d.filter_bucket === 'pending_sign').length },
        { id: 'draft', label: 'Черновики', count: docs.filter((d) => d.filter_bucket === 'draft').length },
        { id: 'in_progress', label: 'В обработке', count: docs.filter((d) => d.filter_bucket === 'in_progress').length },
        { id: 'executed', label: 'Исполненные', count: docs.filter((d) => d.filter_bucket === 'executed').length },
        { id: 'favorites', label: 'Избранные', count: docs.filter((d) => d.is_favorite).length },
        { id: 'rejected', label: 'Отклонённые', count: docs.filter((d) => d.filter_bucket === 'rejected').length }
      ] as { id: DocumentSliderGroup['active_filter']; label: string; count: number }[]
    ).filter((p) => p.id === 'all' || p.count > 0 || p.id === inst.group.active_filter);

    const filtered = getFilteredSliderDocs(inst.group);
    inst.el.innerHTML = `
      <div class="doc-group-head">
        <span>${esc(inst.group.title || 'Документы')} · ${filtered.length}</span>
        <span>${esc(org.profile.displayName)}</span>
      </div>
      <div class="filter-pills">
        ${pills.map((p) => `<button type="button" class="filter-pill ${inst.group.active_filter === p.id ? 'active' : ''}" data-ai-slider-id="${esc(inst.id)}" data-ai-filter="${esc(p.id)}" aria-pressed="${inst.group.active_filter === p.id ? 'true' : 'false'}">${esc(p.label)} <span class="pill-cnt money">${p.count}</span></button>`).join('')}
      </div>
      <div class="doc-slider">
        ${filtered.length ? filtered.map((d) => buildDocCardHtml(d, inst.id)).join('') : '<div class="doc-empty">Документов с таким статусом нет</div>'}
      </div>
    `;
  };

  const syncSliderDocById = (docId: number, patch: Partial<DocumentSliderItem>) => {
    sliderInstances = sliderInstances.filter((inst) => document.body.contains(inst.el));
    for (const inst of sliderInstances) {
      let touched = false;
      inst.group.documents = inst.group.documents.map((d) => {
        if (d.document_id !== docId) return d;
        touched = true;
        return { ...d, ...patch };
      });
      if (touched) renderDocumentGroupDom(inst);
    }
  };

  const findSliderDoc = (docId: number): DocumentSliderItem | null => {
    for (const inst of sliderInstances) {
      const hit = inst.group.documents.find((d) => d.document_id === docId);
      if (hit) return hit;
    }
    return null;
  };

  const renderHitlCardEl = (rec: HitlCardRecord): HTMLElement => {
    const org = getOrg();
    const el = document.createElement('div');
    rec.el = el;
    const card = rec.card;
    const isMsg = card.action_type === 'b2b_bank_message';

    const update = () => {
      el.className = `hitl-card ${rec.state === 'confirmed' ? 'state-confirmed' : rec.state === 'cancelled' ? 'state-cancelled' : ''}`;
      const ico = rec.state === 'confirmed'
        ? AI_ICO.check
        : rec.state === 'cancelled'
          ? AI_ICO.x
          : (org.profile.canSign || isMsg ? AI_ICO.doc : AI_ICO.warn);
      let actionsHtml = '';
      const canEditDraft = Boolean(card.document_id) && card.action_type !== 'b2b_document_reject' && !isMsg;
      if (rec.state === 'pending') {
        if (org.profile.canSign || isMsg) {
          actionsHtml = `
            <div class="hitl-btns">
              <button type="button" class="btn-pri" data-ai-hitl-confirm="${esc(rec.id)}">Подтвердить</button>
              ${canEditDraft ? `<button type="button" class="btn-sec" data-ai-hitl-edit="${esc(rec.id)}">Изменить</button>` : ''}
              <button type="button" class="btn-sec" data-ai-hitl-cancel="${esc(rec.id)}">Отмена</button>
            </div>
          `;
        } else {
          actionsHtml = `
            <div class="hitl-banner restricted">${AI_ICO.warn} Черновик подготовлен. Требуется подпись руководителя</div>
            <div class="hitl-btns">
              ${canEditDraft ? `<button type="button" class="btn-pri" data-ai-hitl-edit="${esc(rec.id)}">Изменить черновик</button>` : ''}
              <button type="button" class="btn-sec" data-ai-hitl-cancel="${esc(rec.id)}">Отменить черновик</button>
            </div>
          `;
        }
      } else if (rec.state === 'confirmed') {
        actionsHtml = `<div class="hitl-banner confirmed">${AI_ICO.check} ${esc(rec.refText || 'Операция выполнена')}</div>`;
      } else {
        actionsHtml = `
          <div class="hitl-banner cancelled">${AI_ICO.x} Операция отменена</div>
          <button type="button" class="btn-pri" data-ai-hitl-retry="${esc(rec.id)}">${AI_ICO.repeat} Повторить операцию</button>
        `;
      }

      const cur = card.currency || 'BYN';
      el.innerHTML = `
        <div class="hitl-row">
          <div class="hitl-ico ${!org.profile.canSign && !isMsg && rec.state === 'pending' ? 'warn' : ''}">${ico}</div>
          <div class="hitl-info">
            <div class="hitl-title">${esc(card.title)}</div>
            ${card.amount_rub > 0 ? `<div class="hitl-amt money">${fmtMoney(card.amount_rub, cur)}</div>` : ''}
            <div class="hitl-cp">${esc(card.recipient)}${card.bank_name ? ` · ${esc(card.bank_name)}` : ''}</div>
            ${card.from_account ? `<div class="hitl-meta money">Со счёта: ${esc(card.from_account)}</div>` : ''}
            <div class="hitl-purp">${esc(card.purpose)}</div>
          </div>
        </div>
        ${actionsHtml}
      `;
    };
    rec.rerender = update;
    update();
    return el;
  };

  const getAttrFromDetail = (attrs: { enumName: string; value?: string | null }[] | undefined, key: string): string =>
    (attrs?.find((a) => a.enumName.toUpperCase() === key.toUpperCase())?.value || '').trim();

  const openHitlEditSheet = async (rec: HitlCardRecord) => {
    const org = getOrg();
    const card = rec.card;
    if (!card.document_id) return;
    const cur = card.currency || 'BYN';
    const isErip = card.action_type === 'erip_payment';

    let fromAcc = (card.from_account || '').replace(/\s+/g, '').match(/BY\d{2}[A-Z0-9]{4}\d{20}/i)?.[0] || '';
    let cpName = (card.recipient || '').split('(')[0]?.trim() || card.recipient || '';
    let cpUnp = (card.recipient || '').match(/УНП\s*(\d{9})/i)?.[1] || '';
    let cpIban = (card.recipient || '').replace(/\s+/g, '').match(/BY\d{2}[A-Z0-9]{4}\d{20}/i)?.[0] || '';
    let bankBic = 'BPSBBY2X';
    let bankName = card.bank_name || "ОАО 'СБЕР БАНК' Г.МИНСК";
    let amtVal = card.amount_rub > 0 ? String(card.amount_rub) : '';
    let purpVal = card.purpose || '';

    try {
      const detail = await bridge.getDocumentDetail(card.document_id);
      const attrs = detail?.attributes;
      if (attrs?.length) {
        fromAcc = getAttrFromDetail(attrs, 'COMMON_COLUMNS_CUSTOMER_ACCOUNT') || fromAcc;
        cpName = getAttrFromDetail(attrs, 'COMMON_COLUMNS_CONTRAGENT') || cpName;
        cpUnp = getAttrFromDetail(attrs, 'COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER') || cpUnp;
        cpIban = getAttrFromDetail(attrs, 'COMMON_COLUMNS_CONTRAGENT_ACCOUNT') || cpIban;
        bankBic = getAttrFromDetail(attrs, 'COMMON_COLUMNS_CONTRAGENT_BANK_BIC') || bankBic;
        bankName = getAttrFromDetail(attrs, 'CONTRAGENT_BANK_NAME') || bankName;
        amtVal = getAttrFromDetail(attrs, 'COMMON_COLUMNS_AMOUNT') || amtVal;
        purpVal = getAttrFromDetail(attrs, 'PAYMENT_PURPOSE') || purpVal;
      }
    } catch {
      // Fallback to values extracted from HITL card
    }

    const fromOptions = org.accounts.length
      ? org.accounts
          .map((a) => {
            const cleanRef = a.accountRef.replace(/\s+/g, '');
            const selected = fromAcc && cleanRef.toUpperCase() === fromAcc.toUpperCase() ? 'selected' : '';
            return `<option value="${esc(cleanRef)}" ${selected}>${esc(a.type)} (${esc(normalizeIbanDisplay(cleanRef))}) · ${fmtMoney(a.balance, a.currency)}</option>`;
          })
          .join('')
      : `<option value="${esc(fromAcc)}">${esc(fromAcc || 'Основной расчётный счёт')}</option>`;

    confirmTitle.textContent = 'Изменение черновика';
    confirmBody.innerHTML = `
      <form id="ai-hitl-edit-form" novalidate style="display:flex;flex-direction:column;gap:10px;">
        <div class="f-grp">
          <label for="ai-hitl-edit-from">Счёт списания</label>
          <select class="f-in" id="ai-hitl-edit-from">${fromOptions}</select>
        </div>
        <div class="f-grp">
          <label for="ai-hitl-edit-cp">Получатель</label>
          <input type="text" class="f-in" id="ai-hitl-edit-cp" value="${esc(cpName)}" required minlength="2" data-error="ai-hitl-edit-cp-err">
          <div id="ai-hitl-edit-cp-err" class="error-msg">Укажите наименование получателя.</div>
        </div>
        <div class="f-grp">
          <label for="ai-hitl-edit-unp">УНП получателя (9 цифр${isErip ? ', опционально для ЕРИП' : ''})</label>
          <input type="text" class="f-in" id="ai-hitl-edit-unp" inputmode="numeric" maxlength="9" value="${esc(cpUnp)}" ${isErip ? '' : 'pattern="\\d{9}" required'} data-error="ai-hitl-edit-unp-err">
          <div id="ai-hitl-edit-unp-err" class="error-msg">УНП должен содержать 9 цифр.</div>
        </div>
        <div class="f-grp">
          <label for="ai-hitl-edit-iban">Счёт получателя (IBAN${isErip ? ', опционально для ЕРИП' : ''})</label>
          <input type="text" class="f-in" id="ai-hitl-edit-iban" value="${esc(normalizeIbanDisplay(cpIban))}" ${isErip ? '' : 'required minlength="20"'} data-error="ai-hitl-edit-iban-err">
          <div id="ai-hitl-edit-iban-err" class="error-msg">Укажите корректный IBAN получателя (28 символов BY...).</div>
        </div>
        <div class="f-grp">
          <label for="ai-hitl-edit-bic">БИК банка получателя</label>
          <input type="text" class="f-in" id="ai-hitl-edit-bic" value="${esc(bankBic)}">
        </div>
        <div class="f-grp">
          <label for="ai-hitl-edit-bank">Банк получателя</label>
          <input type="text" class="f-in" id="ai-hitl-edit-bank" value="${esc(bankName)}">
        </div>
        <div class="f-grp">
          <label for="ai-hitl-edit-amt">Сумма (${esc(cur)})</label>
          <input type="number" step="0.01" min="0.01" class="f-in" id="ai-hitl-edit-amt" value="${esc(amtVal)}" required data-error="ai-hitl-edit-amt-err">
          <div id="ai-hitl-edit-amt-err" class="error-msg">Укажите сумму больше 0.</div>
        </div>
        <div class="f-grp">
          <label for="ai-hitl-edit-purp">Назначение платежа</label>
          <textarea class="f-ta" id="ai-hitl-edit-purp" required minlength="3" data-error="ai-hitl-edit-purp-err">${esc(purpVal)}</textarea>
          <div id="ai-hitl-edit-purp-err" class="error-msg">Укажите назначение платежа.</div>
        </div>
        <div id="ai-hitl-edit-err" class="ai-err-inline" role="alert" hidden></div>
        ${org.profile.canSign ? `<button type="submit" class="cta-pill" data-submit-mode="confirm">Сохранить и подтвердить</button>` : ''}
        <button type="submit" class="${org.profile.canSign ? 'btn-sec' : 'cta-pill'}" data-submit-mode="save">Сохранить черновик</button>
        <button type="button" class="btn-sec" id="ai-hitl-open-full">Открыть полную форму</button>
        <button type="button" class="btn-sec" id="ai-hitl-edit-abort">Отмена</button>
      </form>
    `;

    let submitMode: 'save' | 'confirm' = org.profile.canSign ? 'confirm' : 'save';
    confirmBody.querySelectorAll<HTMLButtonElement>('[data-submit-mode]').forEach((btn) => {
      btn.addEventListener('click', () => {
        submitMode = (btn.dataset['submitMode'] as 'save' | 'confirm') || 'save';
      });
    });

    document.getElementById('ai-hitl-edit-abort')?.addEventListener('click', () => dlgConfirm.close());

    document.getElementById('ai-hitl-open-full')?.addEventListener('click', () => {
      const selFrom = (document.getElementById('ai-hitl-edit-from') as HTMLSelectElement)?.value || fromAcc;
      const curCp = (document.getElementById('ai-hitl-edit-cp') as HTMLInputElement)?.value.trim() || cpName;
      const curUnp = (document.getElementById('ai-hitl-edit-unp') as HTMLInputElement)?.value.trim() || cpUnp;
      const curIban = (document.getElementById('ai-hitl-edit-iban') as HTMLInputElement)?.value.trim() || cpIban;
      const curBic = (document.getElementById('ai-hitl-edit-bic') as HTMLInputElement)?.value.trim() || bankBic;
      const curBank = (document.getElementById('ai-hitl-edit-bank') as HTMLInputElement)?.value.trim() || bankName;
      const curAmt = (document.getElementById('ai-hitl-edit-amt') as HTMLInputElement)?.value.trim() || amtVal;
      const curPurp = (document.getElementById('ai-hitl-edit-purp') as HTMLTextAreaElement)?.value.trim() || purpVal;
      dlgConfirm.close();
      onOpenNavForm({
        screen: isErip ? 'erip_payment' : 'b2b_payment',
        title: card.title,
        subtitle: curPurp,
        prefill: {
          document_id: String(card.document_id),
          from_account: selFrom,
          recipient: curCp,
          recipient_unp: curUnp,
          recipient_account: curIban,
          bank_bic: curBic,
          bank_name: curBank,
          amount: curAmt,
          purpose: curPurp
        }
      });
    });

    document.getElementById('ai-hitl-edit-form')?.addEventListener('submit', async (e) => {
      e.preventDefault();
      const form = e.target as HTMLFormElement;
      const errEl = document.getElementById('ai-hitl-edit-err') as HTMLElement;
      errEl.hidden = true;
      if (!validateForm(form)) return;
      const nextFrom = (document.getElementById('ai-hitl-edit-from') as HTMLSelectElement).value.replace(/\s+/g, '').trim();
      const nextCp = (document.getElementById('ai-hitl-edit-cp') as HTMLInputElement).value.trim();
      const nextUnp = (document.getElementById('ai-hitl-edit-unp') as HTMLInputElement).value.replace(/\s+/g, '').trim();
      const nextIban = (document.getElementById('ai-hitl-edit-iban') as HTMLInputElement).value.replace(/\s+/g, '').trim().toUpperCase();
      const nextBic = (document.getElementById('ai-hitl-edit-bic') as HTMLInputElement).value.trim().toUpperCase();
      const nextBank = (document.getElementById('ai-hitl-edit-bank') as HTMLInputElement).value.trim();
      const amt = parseFloat((document.getElementById('ai-hitl-edit-amt') as HTMLInputElement).value);
      const purp = (document.getElementById('ai-hitl-edit-purp') as HTMLTextAreaElement).value.trim();

      try {
        const updated = await bridge.updateDocument(card.document_id!, {
          amount: amt,
          purpose: purp,
          fromAccount: nextFrom || undefined,
          counterpartyName: nextCp || undefined,
          counterpartyUnp: !isErip || /^\d{9}$/.test(nextUnp) ? nextUnp || undefined : undefined,
          counterpartyAccount: !isErip || /^BY\d{2}[A-Z0-9]{4}\d{20}$/i.test(nextIban) ? nextIban || undefined : undefined,
          bankBic: nextBic || undefined,
          bankName: nextBank || undefined
        });

        const matchedFrom = org.accounts.find((a) => a.accountRef.replace(/\s+/g, '').toUpperCase() === nextFrom.toUpperCase());
        if (nextFrom) {
          card.from_account = matchedFrom ? `${matchedFrom.type} (${nextFrom})` : nextFrom;
        }
        const cpDetails: string[] = [];
        if (nextUnp) cpDetails.push(`УНП ${nextUnp}`);
        if (nextIban) cpDetails.push(`счёт ${nextIban}`);
        card.recipient = cpDetails.length ? `${nextCp} (${cpDetails.join(', ')})` : nextCp;
        if (nextBank) card.bank_name = nextBank;
        card.amount_rub = amt;
        card.total_debit_rub = amt + (card.commission_rub || 0);
        card.purpose = purp;
        rec.rerender?.();

        syncSliderDocById(card.document_id!, {
          amount: amt,
          purpose: purp,
          customer_account_masked: nextFrom || undefined,
          counterparty_name: nextCp || undefined,
          counterparty_unp: nextUnp || undefined,
          counterparty_account_masked: nextIban || undefined,
          status_id: updated.status.id,
          status_name: updated.status.name
        });
        await onDataRefresh();
        if (submitMode === 'confirm' && org.profile.canSign) {
          aiShowToast('Изменения сохранены — подтвердите операцию');
          openConfirmSheet(rec);
        } else {
          dlgConfirm.close();
          aiShowToast('Черновик обновлён');
        }
      } catch (err: any) {
        errEl.textContent = err?.error?.message || err?.message || 'Ошибка сохранения черновика.';
        errEl.hidden = false;
      }
    });

    if (!dlgConfirm.open) dlgConfirm.showModal();
  };

  const openConfirmSheet = (rec: HitlCardRecord) => {
    const org = getOrg();
    const card = rec.card;
    const isMsg = card.action_type === 'b2b_bank_message';
    if (!isMsg && !org.profile.canSign) {
      aiShowToast('Подписание доступно только руководителю или владельцу ИП');
      return;
    }

    let authMethod: 'sms' | 'ecp' = 'sms';
    const cur = card.currency || 'BYN';
    confirmTitle.textContent = isMsg ? 'Отправка обращения в банк' : 'Подтверждение операции';

    const renderForm = () => {
      confirmBody.innerHTML = `
        <div class="summary-box">
          ${card.from_account ? `<div class="sum-r"><span>Счёт списания</span><span class="money">${esc(card.from_account)}</span></div>` : ''}
          <div class="sum-r"><span>Получатель</span><span>${esc(card.recipient)}</span></div>
          ${card.bank_name ? `<div class="sum-r"><span>Банк</span><span>${esc(card.bank_name)}</span></div>` : ''}
          ${card.amount_rub > 0 ? `<div class="sum-r big"><span>Сумма</span><span class="money">${fmtMoney(card.amount_rub, cur)}</span></div>` : ''}
          ${card.amount_rub > 0 ? `<div class="sum-r"><span>Комиссия</span><span class="money">${fmtMoney(card.commission_rub || 0, cur)}</span></div>` : ''}
          <div class="sum-r"><span>Назначение</span><span>${esc(card.purpose)}</span></div>
        </div>
        ${!isMsg ? `
          <div class="seg" role="group" aria-label="Способ подтверждения">
            <button type="button" class="${authMethod === 'sms' ? 'active' : ''}" data-ai-auth-tab="sms" aria-pressed="${authMethod === 'sms' ? 'true' : 'false'}">SMS-код</button>
            <button type="button" class="${authMethod === 'ecp' ? 'active' : ''}" data-ai-auth-tab="ecp" aria-pressed="${authMethod === 'ecp' ? 'true' : 'false'}">ЭЦП ГосСУОК</button>
          </div>
        ` : ''}
        <form id="ai-hitl-otp-form" novalidate style="display:flex;flex-direction:column;gap:10px;">
          ${!isMsg && authMethod === 'sms' ? `
            <div class="f-grp">
              <label for="ai-otp-input">Одноразовый код подтверждения (SMS)</label>
              <input
                type="text"
                id="ai-otp-input"
                name="otp"
                class="otp-in money"
                inputmode="numeric"
                autocomplete="one-time-code"
                pattern="\\d{6}"
                maxlength="6"
                placeholder="6 цифр"
                data-error="ai-otp-err"
                required>
              <div id="ai-otp-err" class="error-msg">Введите 6-значный SMS-код.</div>
            </div>
            <div id="ai-demo-sms-note" class="ai-demo-sms-note" hidden></div>
            <button type="button" class="link-btn" id="ai-btn-fill-sms">Получить демо SMS-код</button>
          ` : !isMsg ? `
            <div class="ecp-box">${AI_ICO.shield} Ключ ЭЦП ГосСУОК активен · Сертификат действителен до 14.08.2027</div>
          ` : ''}
          <div id="ai-confirm-server-err" class="ai-err-inline" role="alert" hidden></div>
          <button type="submit" class="cta-pill" id="ai-btn-confirm-submit">${isMsg ? 'Отправить обращение' : 'Подтвердить и подписать'}</button>
          <button type="button" class="btn-sec" id="ai-btn-abort-confirm">Отмена</button>
        </form>
      `;

      confirmBody.querySelectorAll<HTMLButtonElement>('[data-ai-auth-tab]').forEach((tab) => {
        tab.addEventListener('click', () => {
          authMethod = tab.dataset['aiAuthTab'] as 'sms' | 'ecp';
          renderForm();
        });
      });

      const otpEl = document.getElementById('ai-otp-input') as HTMLInputElement | null;
      const smsNote = document.getElementById('ai-demo-sms-note') as HTMLElement | null;
      const serverErr = document.getElementById('ai-confirm-server-err') as HTMLElement;
      const submitBtn = document.getElementById('ai-btn-confirm-submit') as HTMLButtonElement;

      document.getElementById('ai-btn-fill-sms')?.addEventListener('click', async () => {
        if (!smsNote || !otpEl) return;
        smsNote.hidden = false;
        smsNote.textContent = 'Запрашиваю SMS-код...';
        try {
          const code = card.document_id
            ? await bridge.getDocumentDemoOtp(card.document_id)
            : await bridge.getIntentDemoSms(card.intent_id);
          smsNote.textContent = `SMS от банка: код подтверждения ${code}`;
          otpEl.value = code;
          otpEl.setCustomValidity('');
          setFieldValidity(otpEl, true);
          otpEl.focus();
        } catch (err: any) {
          smsNote.textContent = err?.error?.message || err?.message || 'Нет прав на получение кода (RBAC).';
        }
      });

      if (otpEl) {
        otpEl.addEventListener('input', () => otpEl.setCustomValidity(''));
        requestAnimationFrame(() => otpEl.focus());
      }

      document.getElementById('ai-btn-abort-confirm')?.addEventListener('click', () => {
        dlgConfirm.close();
      });

      document.getElementById('ai-hitl-otp-form')?.addEventListener('submit', async (e) => {
        e.preventDefault();
        serverErr.hidden = true;
        const form = e.target as HTMLFormElement;
        if (!isMsg && authMethod === 'sms' && !validateForm(form)) return;

        submitBtn.disabled = true;
        submitBtn.textContent = 'Выполняю...';
        try {
          if (isMsg) {
            const sent = await bridge.sendCorrespondence(card.title, card.purpose);
            rec.state = 'confirmed';
            rec.refText = `Обращение отправлено (${sent.message_id || 'OK'})`;
            rec.rerender?.();
          } else if (card.document_id) {
            const sig = authMethod === 'ecp' ? 'ECP_SIGNATURE' : (otpEl?.value.trim() || '');
            const resDoc = card.action_type === 'b2b_document_reject'
              ? await bridge.rejectDocument(card.document_id, card.purpose || 'Отклонено пользователем')
              : await bridge.signDocument(card.document_id, authMethod === 'ecp' ? 'GOS_ECP' : 'OTP_SMS', sig);
            rec.state = 'confirmed';
            rec.refText = `Статус: ${resDoc.status.name} (№ ${resDoc.id})`;
            rec.rerender?.();
            syncSliderDocById(card.document_id, {
              status_id: resDoc.status.id,
              status_name: resDoc.status.name,
              filter_bucket: mapB2bStatusId(resDoc.status.id) === 'for_signing' ? 'pending_sign' : mapB2bStatusId(resDoc.status.id) === 'completed' ? 'executed' : mapB2bStatusId(resDoc.status.id) === 'in_processing' ? 'in_progress' : 'rejected'
            });
          } else {
            const sig = authMethod === 'ecp' ? 'ECP_SIGNATURE' : (otpEl?.value.trim() || '');
            const confirmed = await bridge.confirmIntent(card.intent_id, sig);
            if (!confirmed.ok) {
              throw new Error(confirmed.message || 'Ошибка подтверждения операции.');
            }
            rec.state = 'confirmed';
            rec.refText = `Исполнено · ${confirmed.transaction_id || 'OK'}`;
            rec.rerender?.();
          }

          await onDataRefresh();

          confirmBody.innerHTML = `
            <div class="ok-screen">
              <div class="ok-circle">${AI_ICO.check}</div>
              <div style="font-size:18px;font-weight:700;">Операция выполнена</div>
              ${card.amount_rub > 0 ? `<div class="money" style="font-size:22px;font-weight:700;color:var(--malachite-02);">${fmtMoney(card.amount_rub, cur)}</div>` : ''}
              <div style="font-size:14px;color:var(--graphite-02);">${esc(card.recipient)}</div>
              <div class="money" style="font-size:12px;color:var(--asphalt-01);">${esc(rec.refText)}</div>
              <button type="button" class="cta-pill" id="ai-btn-confirm-done" style="margin-top:6px;">Готово</button>
            </div>
          `;
          document.getElementById('ai-btn-confirm-done')?.addEventListener('click', () => dlgConfirm.close());
        } catch (err: any) {
          submitBtn.disabled = false;
          submitBtn.textContent = isMsg ? 'Отправить обращение' : 'Подтвердить и подписать';
          serverErr.hidden = false;
          serverErr.textContent = err?.error?.message || err?.message || 'Ошибка подтверждения. Проверьте код или права подписи.';
        }
      });
    };

    renderForm();
    dlgConfirm.showModal();
  };

  const openDocSheet = (doc: DocumentSliderItem, mode: 'view' | 'edit' | 'print' = 'view') => {
    const org = getOrg();
    const st = statusStyleForDoc(doc.status_id);
    docTitle.textContent = `№ ${doc.doc_number} от ${doc.doc_date}`;

    const canSignDoc = doc.status_id === 17010 || doc.status_id === 17015;
    const canEditDoc = doc.status_id === 17000 || doc.status_id === 17010;
    const cur = doc.currency || 'BYN';
    const fullDoc = org.documents.find((x) => x.documentId === doc.document_id);
    const curFrom = (doc.customer_account_masked || fullDoc?.fromIban || '').replace(/\s+/g, '');
    const curCpIban = (doc.counterparty_account_masked || fullDoc?.iban || '').replace(/\s+/g, '');
    const curBic = fullDoc?.bic || 'BPSBBY2X';
    const curBank = fullDoc?.cpBank || 'ОАО «Сбер Банк», г. Минск';

    let extraHtml = '';
    if (mode === 'edit') {
      const accOpts = org.accounts.length
        ? org.accounts
            .map((a) => {
              const cleanRef = a.accountRef.replace(/\s+/g, '');
              const sel = curFrom && cleanRef.toUpperCase() === curFrom.toUpperCase() ? 'selected' : '';
              return `<option value="${esc(cleanRef)}" ${sel}>${esc(a.type)} (${esc(normalizeIbanDisplay(cleanRef))}) · ${fmtMoney(a.balance, a.currency)}</option>`;
            })
            .join('')
        : `<option value="${esc(curFrom)}">${esc(curFrom || 'Основной расчётный счёт')}</option>`;

      extraHtml = `
        <form class="inline-form" id="ai-doc-edit-form" novalidate>
          <div style="font-size:13px;font-weight:700;color:var(--malachite-02);">Редактирование реквизитов документа</div>
          <div class="f-grp">
            <label for="ai-edit-from">Счёт плательщика</label>
            <select class="f-in" id="ai-edit-from">${accOpts}</select>
          </div>
          <div class="f-grp">
            <label for="ai-edit-cp">Получатель</label>
            <input type="text" class="f-in" id="ai-edit-cp" value="${esc(doc.counterparty_name)}" required minlength="2" data-error="ai-edit-cp-err">
            <div id="ai-edit-cp-err" class="error-msg">Укажите получателя.</div>
          </div>
          <div class="f-grp">
            <label for="ai-edit-unp">УНП получателя (9 цифр)</label>
            <input type="text" class="f-in" id="ai-edit-unp" inputmode="numeric" maxlength="9" value="${esc(doc.counterparty_unp)}" pattern="\\d{9}" required data-error="ai-edit-unp-err">
            <div id="ai-edit-unp-err" class="error-msg">УНП должен состоять из 9 цифр.</div>
          </div>
          <div class="f-grp">
            <label for="ai-edit-iban">Счёт получателя (IBAN)</label>
            <input type="text" class="f-in" id="ai-edit-iban" value="${esc(normalizeIbanDisplay(curCpIban))}" required minlength="20" data-error="ai-edit-iban-err">
            <div id="ai-edit-iban-err" class="error-msg">Укажите корректный IBAN получателя.</div>
          </div>
          <div class="f-grp">
            <label for="ai-edit-bic">БИК банка</label>
            <input type="text" class="f-in" id="ai-edit-bic" value="${esc(curBic)}">
          </div>
          <div class="f-grp">
            <label for="ai-edit-amt">Сумма (${esc(cur)})</label>
            <input type="number" step="0.01" min="0.01" class="f-in" id="ai-edit-amt" value="${doc.amount}" required data-error="ai-edit-amt-err">
            <div id="ai-edit-amt-err" class="error-msg">Укажите сумму больше 0.</div>
          </div>
          <div class="f-grp">
            <label for="ai-edit-purp">Назначение платежа</label>
            <textarea class="f-ta" id="ai-edit-purp" required minlength="3" data-error="ai-edit-purp-err">${esc(doc.purpose)}</textarea>
            <div id="ai-edit-purp-err" class="error-msg">Укажите назначение платежа.</div>
          </div>
          <div style="display:flex;gap:8px;">
            <button type="submit" class="s-act-btn pri" style="flex:1;" id="ai-edit-save-btn">Сохранить</button>
            <button type="button" class="btn-sec" id="ai-edit-cancel">Отмена</button>
          </div>
        </form>
      `;
    } else if (mode === 'print') {
      extraHtml = `
        <div class="print-doc">
          <div class="print-head"><span>Платёжное поручение № ${esc(doc.doc_number)}</span><span class="money">${esc(doc.doc_date)}</span></div>
          <div class="print-row"><span>Сумма</span><strong class="money">${fmtMoney(doc.amount, cur)}</strong></div>
          <div class="print-row"><span>Плательщик</span><span>${esc(org.profile.displayName)} (УНП ${esc(org.profile.unp)})</span></div>
          <div class="print-row"><span>Счёт плательщика</span><span class="money">${esc(doc.customer_account_masked)}</span></div>
          <div class="print-row"><span>Получатель</span><span>${esc(doc.counterparty_name)} (УНП ${esc(doc.counterparty_unp)})</span></div>
          <div class="print-row"><span>Счёт получателя</span><span class="money">${esc(doc.counterparty_account_masked)}</span></div>
          <div class="print-row"><span>Назначение</span><span>${esc(doc.purpose)}</span></div>
          <div class="print-stamp">ЭЦП ГосСУОК · ${esc(doc.status_name || st.meta.label)}</div>
        </div>
        <button type="button" class="btn-sec" id="ai-print-back">Скрыть печатную форму</button>
      `;
    }

    docBody.innerHTML = `
      <div style="display:flex;align-items:center;justify-content:space-between;gap:8px;">
        <span class="status-pill-lg" style="background:${st.bg};color:${st.text};">
          <span class="s-dot" style="background:${st.dot};width:8px;height:8px;border-radius:50%;display:inline-block;"></span>
          ${esc(doc.status_name || st.meta.label)}
        </span>
        <button type="button" class="s-act-btn" id="ai-sheet-fav-btn" style="width:auto;min-height:36px;padding:4px 10px;gap:6px;" aria-pressed="${doc.is_favorite ? 'true' : 'false'}">
          <span style="color:${doc.is_favorite ? 'var(--favorite-star)' : 'var(--asphalt-02)'};display:inline-flex;">${doc.is_favorite ? AI_ICO.starOn : AI_ICO.starOff}</span>
          <span>${doc.is_favorite ? 'В избранном' : 'В избранное'}</span>
        </button>
      </div>
      <div>
        <div class="money" style="font-size:24px;font-weight:700;">${fmtMoney(doc.amount, cur)}</div>
        <div style="font-size:13.5px;font-weight:600;color:var(--graphite-02);margin-top:2px;">${esc(doc.counterparty_name)} · УНП ${esc(doc.counterparty_unp)}</div>
      </div>
      ${doc.status_id === 17050 && doc.business_description ? `<div class="reject-box">Причина отклонения: ${esc(doc.business_description)}</div>` : ''}
      ${extraHtml}
      <div class="req-box">
        <div><span class="req-l">Счёт плательщика</span><span class="req-v money">${esc(doc.customer_account_masked)}</span></div>
        <div><span class="req-l">Счёт получателя</span><span class="req-v money">${esc(doc.counterparty_account_masked)}</span></div>
        <div><span class="req-l">Назначение платежа</span><span class="req-v">${esc(doc.purpose)}</span></div>
        <div><span class="req-l">Тип документа</span><span class="req-v">${esc(doc.payment_type_label || 'Платёжное поручение')}</span></div>
      </div>
      <div class="s-act-list">
        ${canSignDoc ? (org.profile.canSign
          ? `<button type="button" class="s-act-btn pri" id="ai-sheet-sign">${AI_ICO.check} Подписать и отправить</button>`
          : `<div class="hitl-banner restricted">${AI_ICO.warn} Подписание доступно только руководителю или владельцу ИП</div>`) : ''}
        ${canEditDoc ? `<button type="button" class="s-act-btn" id="ai-sheet-edit">${AI_ICO.edit} Редактировать</button>` : ''}
        ${canEditDoc ? `<button type="button" class="s-act-btn" id="ai-sheet-full-form">${AI_ICO.doc} Открыть полную форму</button>` : ''}
        <button type="button" class="s-act-btn" id="ai-sheet-repeat">${AI_ICO.repeat} Повторить платёж</button>
        <button type="button" class="s-act-btn" id="ai-sheet-print">${AI_ICO.print} Печатная форма</button>
        ${(canSignDoc || doc.status_id === 17020) ? `<button type="button" class="s-act-btn danger" id="ai-sheet-reject">${AI_ICO.x} Отклонить / Отозвать</button>` : ''}
      </div>
    `;

    document.getElementById('ai-sheet-fav-btn')?.addEventListener('click', async () => {
      try {
        const nextFav = !doc.is_favorite;
        await bridge.toggleFavorite(doc.document_id, nextFav);
        doc.is_favorite = nextFav;
        syncSliderDocById(doc.document_id, { is_favorite: nextFav });
        await onDataRefresh();
        openDocSheet(doc, mode);
        aiShowToast(nextFav ? 'Добавлено в избранное' : 'Убрано из избранного');
      } catch (err: any) {
        aiShowToast(err?.error?.message || 'Ошибка обновления избранного');
      }
    });

    const editForm = document.getElementById('ai-doc-edit-form') as HTMLFormElement | null;
    if (editForm) {
      editForm.addEventListener('submit', async (e) => {
        e.preventDefault();
        if (!validateForm(editForm)) return;
        const nextFrom = (document.getElementById('ai-edit-from') as HTMLSelectElement).value.replace(/\s+/g, '').trim();
        const nextCp = (document.getElementById('ai-edit-cp') as HTMLInputElement).value.trim();
        const nextUnp = (document.getElementById('ai-edit-unp') as HTMLInputElement).value.replace(/\s+/g, '').trim();
        const nextIban = (document.getElementById('ai-edit-iban') as HTMLInputElement).value.replace(/\s+/g, '').trim().toUpperCase();
        const nextBic = (document.getElementById('ai-edit-bic') as HTMLInputElement).value.trim().toUpperCase();
        const amt = parseFloat((document.getElementById('ai-edit-amt') as HTMLInputElement).value);
        const purp = (document.getElementById('ai-edit-purp') as HTMLTextAreaElement).value.trim();
        try {
          const updated = await bridge.updateDocument(doc.document_id, {
            amount: amt,
            purpose: purp,
            fromAccount: nextFrom || undefined,
            counterpartyName: nextCp || undefined,
            counterpartyUnp: nextUnp || undefined,
            counterpartyAccount: nextIban || undefined,
            bankBic: nextBic || undefined
          });
          doc.amount = amt;
          doc.purpose = purp;
          if (nextFrom) doc.customer_account_masked = nextFrom;
          if (nextCp) doc.counterparty_name = nextCp;
          if (nextUnp) doc.counterparty_unp = nextUnp;
          if (nextIban) doc.counterparty_account_masked = nextIban;
          doc.status_id = updated.status.id;
          doc.status_name = updated.status.name;
          syncSliderDocById(doc.document_id, {
            amount: amt,
            purpose: purp,
            customer_account_masked: doc.customer_account_masked,
            counterparty_name: doc.counterparty_name,
            counterparty_unp: doc.counterparty_unp,
            counterparty_account_masked: doc.counterparty_account_masked,
            status_id: updated.status.id,
            status_name: updated.status.name
          });
          await onDataRefresh();
          openDocSheet(doc, 'view');
          aiShowToast('Документ обновлён');
        } catch (err: any) {
          aiShowToast(err?.error?.message || 'Ошибка сохранения изменений');
        }
      });
      document.getElementById('ai-edit-cancel')?.addEventListener('click', () => openDocSheet(doc, 'view'));
    }

    document.getElementById('ai-sheet-full-form')?.addEventListener('click', () => {
      dlgDoc.close();
      onOpenNavForm({
        screen: 'b2b_payment',
        title: `Платёжное поручение № ${doc.doc_number}`,
        subtitle: doc.purpose,
        prefill: {
          document_id: String(doc.document_id),
          from_account: curFrom,
          recipient: doc.counterparty_name,
          recipient_unp: doc.counterparty_unp,
          recipient_account: curCpIban,
          bank_bic: curBic,
          bank_name: curBank,
          amount: String(doc.amount),
          purpose: doc.purpose
        }
      });
    });

    document.getElementById('ai-print-back')?.addEventListener('click', () => openDocSheet(doc, 'view'));

    document.getElementById('ai-sheet-sign')?.addEventListener('click', () => {
      dlgDoc.close();
      const rec: HitlCardRecord = {
        id: `hitl-${hitlSeq++}`,
        state: 'pending',
        card: {
          intent_id: `doc-${doc.document_id}-${Date.now()}`,
          action_type: 'b2b_document_sign',
          title: `Платёжное поручение № ${doc.doc_number}`,
          from_account: doc.customer_account_masked,
          recipient: doc.counterparty_name,
          amount_rub: doc.amount,
          commission_rub: 0,
          total_debit_rub: doc.amount,
          purpose: doc.purpose,
          risk_115fz: 'green',
          expires_at_utc: new Date(Date.now() + 15 * 60000).toISOString(),
          confirm_endpoint: `/api/v1/clients/${org.profile.b2bClientId}/documents/${doc.document_id}/sign`,
          currency: cur,
          document_id: doc.document_id
        }
      };
      hitlCards[rec.id] = rec;
      appendCustomAssistantMessage(
        `Подписание документа **№ ${doc.doc_number}** на сумму **${fmtMoney(doc.amount, cur)}**.`,
        (b) => b.appendChild(renderHitlCardEl(rec))
      );
      openConfirmSheet(rec);
    });

    document.getElementById('ai-sheet-edit')?.addEventListener('click', () => openDocSheet(doc, 'edit'));
    document.getElementById('ai-sheet-print')?.addEventListener('click', () => openDocSheet(doc, 'print'));

    document.getElementById('ai-sheet-repeat')?.addEventListener('click', () => {
      dlgDoc.close();
      sendUserQuery(`Повтори платёж по документу № ${doc.doc_number} для ${doc.counterparty_name} на ${doc.amount} ${cur}`);
    });

    document.getElementById('ai-sheet-reject')?.addEventListener('click', async () => {
      try {
        const resDoc = await bridge.rejectDocument(doc.document_id, 'Отклонён пользователем в мобильном приложении');
        doc.status_id = resDoc.status.id;
        doc.status_name = resDoc.status.name;
        doc.business_description = resDoc.status.businessDescription;
        syncSliderDocById(doc.document_id, {
          status_id: resDoc.status.id,
          status_name: resDoc.status.name,
          filter_bucket: 'rejected',
          business_description: resDoc.status.businessDescription
        });
        await onDataRefresh();
        openDocSheet(doc, 'view');
        aiShowToast(`Документ № ${doc.doc_number} отклонён`);
      } catch (err: any) {
        aiShowToast(err?.error?.message || 'Ошибка при отклонении документа');
      }
    });

    if (!dlgDoc.open) dlgDoc.showModal();
  };

  const appendCustomAssistantMessage = (md: string, attachFn?: (b: HTMLElement) => void, wide = false) => {
    const row = document.createElement('div');
    row.className = 'msg-row bot';
    const bubble = document.createElement('div');
    bubble.className = `bubble bot-bubble${wide ? ' wide' : ''}`;
    const mdEl = document.createElement('div');
    mdEl.className = 'md-content';
    mdEl.innerHTML = renderChatMarkdownHtml(md);
    bubble.appendChild(mdEl);
    attachFn?.(bubble);
    const tm = document.createElement('div');
    tm.className = 'msg-time money';
    tm.textContent = timeNow();
    row.append(bubble, tm);
    feed.appendChild(row);
    scrollBottom();
  };

  const renderQuickReplyGroups = (bubble: HTMLElement, groups: QuickReplyGroup[]) => {
    const wrap = document.createElement('div');
    wrap.className = 'quick-wrap';
    const selected: Record<string, { value: string; label: string }> = {};

    for (const grpData of groups) {
      const grp = document.createElement('div');
      grp.className = 'quick-grp';
      grp.innerHTML = `<div class="quick-lbl">${esc(grpData.title)}</div><div class="quick-chips"></div>`;
      const row = grp.querySelector('.quick-chips') as HTMLElement;
      for (const opt of grpData.options) {
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'q-chip';
        btn.setAttribute('aria-pressed', 'false');
        btn.innerHTML = `<span class="qc-l">${esc(opt.label)}</span>${opt.sublabel ? `<span class="qc-s money">${esc(opt.sublabel)}</span>` : ''}`;
        btn.addEventListener('click', () => {
          row.querySelectorAll('.q-chip').forEach((c) => {
            c.classList.remove('selected');
            c.setAttribute('aria-pressed', 'false');
          });
          btn.classList.add('selected');
          btn.setAttribute('aria-pressed', 'true');
          selected[grpData.slot_id] = { value: opt.value, label: opt.label };

          if (groups.every((g) => Boolean(selected[g.slot_id]))) {
            const values = groups.map((g) => selected[g.slot_id].value);
            wrap.querySelectorAll('.q-chip').forEach((c) => ((c as HTMLButtonElement).disabled = true));
            sendUserQuery(values.join(', '));
          }
        });
        row.appendChild(btn);
      }
      wrap.appendChild(grp);
    }

    if (groups.length > 1) {
      const hint = document.createElement('div');
      hint.className = 'quick-hint';
      hint.textContent = 'Выберите варианты — запрос отправится автоматически';
      wrap.appendChild(hint);
    }

    bubble.appendChild(wrap);
  };

  const writeClipboardText = async (text: string): Promise<boolean> => {
    try {
      if (navigator.clipboard?.writeText) {
        await navigator.clipboard.writeText(text);
        return true;
      }
    } catch {
      // fallback below
    }
    try {
      const ta = document.createElement('textarea');
      ta.value = text;
      ta.style.position = 'fixed';
      ta.style.opacity = '0';
      document.body.appendChild(ta);
      ta.focus();
      ta.select();
      const ok = document.execCommand('copy');
      ta.remove();
      return ok;
    } catch {
      return false;
    }
  };

  const renderRequisitesCards = (bubble: HTMLElement, cards: AccountRequisitesCard[]) => {
    if (!cards.length) return;
    bubble.classList.add('wide');
    const wrap = document.createElement('div');
    wrap.className = 'sbbol-req-wrap';
    const slider = document.createElement('div');
    slider.className = `sbbol-req-slider${cards.length === 1 ? ' single' : ''}`;

    const formatText = (rc: AccountRequisitesCard) => {
      const lines = [
        `Получатель: ${rc.recipient_name}`,
        `УНП: ${rc.unp}`,
        `Счёт (IBAN): ${rc.iban} (${rc.currency})`,
        `Банк: ${rc.bank_name}`,
        `БИК: ${rc.bic}`
      ];
      if (rc.address) lines.push(`Адрес: ${rc.address}`);
      return lines.join('\n');
    };

    for (const rc of cards) {
      const cardEl = document.createElement('div');
      cardEl.className = 'sbbol-req-card';
      cardEl.innerHTML = `
        <div class="sbbol-rc-head">
          <div>
            <div class="sbbol-rc-badge">Реквизиты счёта</div>
            <div class="sbbol-rc-title">${esc(rc.title)}</div>
          </div>
          <span class="sbbol-rc-cur">${esc(rc.currency)}</span>
        </div>
        <div class="sbbol-rc-rows">
          <div class="sbbol-rc-row"><span>Получатель</span><strong>${esc(rc.recipient_name)}</strong></div>
          <div class="sbbol-rc-row"><span>УНП</span><strong class="money">${esc(rc.unp)}</strong></div>
          <div class="sbbol-rc-row"><span>Счёт (IBAN)</span><strong class="money sbbol-rc-iban">${esc(normalizeIbanDisplay(rc.iban))}</strong></div>
          <div class="sbbol-rc-row"><span>Банк</span><strong>${esc(rc.bank_name)}</strong></div>
          <div class="sbbol-rc-row"><span>БИК</span><strong class="money">${esc(rc.bic)}</strong></div>
          ${rc.address ? `<div class="sbbol-rc-row"><span>Адрес</span><strong>${esc(rc.address)}</strong></div>` : ''}
        </div>
        <div class="sbbol-rc-actions">
          <button type="button" class="btn-pri sbbol-rc-btn" data-act="copy">${AI_ICO.copy}<span>Копировать</span></button>
          <button type="button" class="btn-sec sbbol-rc-btn" data-act="share">${AI_ICO.share}<span>Поделиться</span></button>
          ${rc.pdf_url ? `<button type="button" class="btn-sec sbbol-rc-pdf" data-act="pdf">PDF</button>` : ''}
        </div>
      `;

      cardEl.querySelector('[data-act="copy"]')?.addEventListener('click', async () => {
        const ok = await writeClipboardText(formatText(rc));
        aiShowToast(ok ? 'Реквизиты скопированы' : 'Не удалось скопировать');
      });
      cardEl.querySelector('[data-act="share"]')?.addEventListener('click', async () => {
        const text = formatText(rc);
        const nav = navigator as Navigator & { share?: (d: { title?: string; text?: string }) => Promise<void> };
        if (typeof nav.share === 'function') {
          try {
            await nav.share({ title: `Реквизиты счёта — ${rc.recipient_name}`, text });
            aiShowToast('Реквизиты отправлены');
            return;
          } catch (e: any) {
            if (e?.name === 'AbortError') return;
          }
        }
        const ok = await writeClipboardText(text);
        aiShowToast(ok ? 'Скопировано — можно вставить в мессенджер' : 'Не удалось поделиться');
      });
      cardEl.querySelector('[data-act="pdf"]')?.addEventListener('click', async () => {
        if (!rc.pdf_url) return;
        try {
          await bridge.downloadProtectedPdf(rc.pdf_url, `requisites-${rc.iban}.pdf`);
          aiShowToast('PDF реквизитов скачан');
        } catch {
          aiShowToast('Ошибка загрузки PDF');
        }
      });

      slider.appendChild(cardEl);
    }

    wrap.appendChild(slider);
    bubble.appendChild(wrap);
  };

  const renderStatementCards = (bubble: HTMLElement, cards: StatementCard[]) => {
    if (!cards.length) return;
    bubble.classList.add('wide');
    const wrap = document.createElement('div');
    wrap.className = 'sbbol-stmt-wrap';

    const formatSummary = (sc: StatementCard) => [
      sc.is_consolidated ? `${sc.title} (${sc.accounts.length} сч.)` : sc.title,
      `Организация: ${sc.organization} (УНП ${sc.unp})`,
      `Период: ${sc.date_from} — ${sc.date_to}`,
      `Счета: ${sc.accounts.join(', ')}`,
      `Поступления: +${sc.total_credit.toFixed(2)} ${sc.currency} | Списания: -${sc.total_debit.toFixed(2)} ${sc.currency} | Операций: ${sc.operations_count}`,
      `Текущий остаток: ${sc.total_balance.toFixed(2)} ${sc.currency}`
    ].join('\n');

    for (const sc of cards) {
      const badge = sc.is_consolidated
        ? `Объединённая выписка · ${sc.accounts.length} сч.`
        : sc.document_type === 'statement'
          ? 'Официальная выписка · PDF'
          : 'Официальная справка · PDF';

      const accPills = sc.accounts.map((a) => `<span class="sbbol-stmt-pill money">${esc(normalizeIbanDisplay(a))}</span>`).join('');
      const cardEl = document.createElement('div');
      cardEl.className = 'sbbol-stmt-card';
      cardEl.innerHTML = `
        <div class="sbbol-rc-head">
          <div>
            <div class="sbbol-rc-badge">${esc(badge)}</div>
            <div class="sbbol-rc-title">${esc(sc.title)}</div>
          </div>
          <span class="sbbol-rc-cur">${esc(sc.currency)}</span>
        </div>
        <div class="sbbol-rc-rows">
          <div class="sbbol-rc-row"><span>Организация</span><strong>${esc(sc.organization)} (УНП ${esc(sc.unp)})</strong></div>
          <div class="sbbol-rc-row"><span>Период</span><strong class="money">${esc(sc.date_from)} — ${esc(sc.date_to)}</strong></div>
          <div class="sbbol-rc-row"><span>${sc.is_consolidated ? 'Объединённые счета' : 'Расчётный счёт'}</span><div class="sbbol-stmt-pills">${accPills}</div></div>
        </div>
        ${sc.document_type === 'statement' ? `
          <div class="sbbol-stmt-stats">
            <div><span>Поступления</span><strong class="money in">+${fmtMoney(sc.total_credit, '')}</strong></div>
            <div><span>Списания</span><strong class="money out">-${fmtMoney(sc.total_debit, '')}</strong></div>
            <div><span>Операций</span><strong class="money">${sc.operations_count}</strong></div>
          </div>
        ` : ''}
        <div class="sbbol-stmt-bal"><span>Итоговый остаток</span><strong class="money">${fmtMoney(sc.total_balance, sc.currency)}</strong></div>
        <div class="sbbol-rc-actions">
          <button type="button" class="btn-pri sbbol-rc-btn" data-act="pdf">${AI_ICO.download}<span>Сохранить PDF</span></button>
          <button type="button" class="btn-sec sbbol-rc-btn" data-act="share">${AI_ICO.share}<span>Поделиться</span></button>
          <button type="button" class="btn-sec sbbol-rc-pdf" data-act="copy" title="Скопировать сводку">${AI_ICO.copy}</button>
        </div>
      `;

      cardEl.querySelector('[data-act="pdf"]')?.addEventListener('click', async () => {
        try {
          await bridge.downloadProtectedPdf(sc.pdf_url, sc.file_name || `${sc.statement_id}.pdf`);
          aiShowToast('PDF выписки сохранён');
        } catch {
          aiShowToast('Ошибка загрузки PDF');
        }
      });
      cardEl.querySelector('[data-act="share"]')?.addEventListener('click', async () => {
        const text = formatSummary(sc);
        const nav = navigator as Navigator & {
          canShare?: (d: { files?: File[]; title?: string; text?: string }) => boolean;
          share?: (d: { files?: File[]; title?: string; text?: string }) => Promise<void>;
        };
        if (typeof nav.share === 'function') {
          try {
            const blob = await bridge.fetchProtectedPdfBlob(sc.pdf_url);
            const file = new File([blob], sc.file_name || `${sc.statement_id}.pdf`, { type: 'application/pdf' });
            if (typeof nav.canShare === 'function' && nav.canShare({ files: [file] })) {
              await nav.share({ title: sc.title, text, files: [file] });
              aiShowToast('PDF выписки отправлен');
              return;
            }
            await nav.share({ title: sc.title, text });
            aiShowToast('Выписка отправлена');
            return;
          } catch (e: any) {
            if (e?.name === 'AbortError') return;
          }
        }
        const ok = await writeClipboardText(text);
        aiShowToast(ok ? 'Сводка выписки скопирована' : 'Не удалось поделиться');
      });
      cardEl.querySelector('[data-act="copy"]')?.addEventListener('click', async () => {
        const ok = await writeClipboardText(formatSummary(sc));
        aiShowToast(ok ? 'Сводка выписки скопирована' : 'Не удалось скопировать');
      });

      wrap.appendChild(cardEl);
    }

    bubble.appendChild(wrap);
  };

  const renderStepsList = (bubble: HTMLElement, steps: ExecutionStepDto[]) => {
    if (!steps.length) return;
    const det = document.createElement('details');
    det.className = 'ai-steps-list';
    const itemsHtml = steps
      .map((s) => {
        const label = TOOL_LABELS[s.tool] || 'Проверка банковских данных';
        return `<li><strong>${esc(label)}</strong>${s.summary ? ` — ${esc(s.summary)}` : ''}</li>`;
      })
      .join('');
    det.innerHTML = `
      <summary>Шаги проверки данных (${steps.length})</summary>
      <ul class="ai-steps-items">${itemsHtml}</ul>
    `;
    bubble.appendChild(det);
  };

  const sendUserQuery = async (rawText: string, ocrMeta?: { imageUrl?: string; displayPrompt?: string; badge?: string }) => {
    const promptToSend = (rawText || '').trim();
    const displayText = (ocrMeta?.displayPrompt || rawText || '').trim();
    if (!promptToSend || busy) return;
    if (!bridge.hasToken()) {
      aiShowToast('Сначала выполните вход в аккаунт');
      return;
    }

    busy = true;
    input.value = '';
    sendBtn.disabled = true;

    appendUserBubble(displayText, ocrMeta?.imageUrl, ocrMeta?.badge);

    const typing = document.createElement('div');
    typing.className = 'typing-row';
    typing.innerHTML = `<span class="pulse-dot"></span><span id="ai-step-txt">Обезличиваю запрос (Zero-PII)...</span>`;
    feed.appendChild(typing);
    scrollBottom();

    const setStepLabel = (txt: string) => {
      const el = typing.querySelector('#ai-step-txt');
      if (el) el.textContent = txt;
    };

    const row = document.createElement('div');
    row.className = 'msg-row bot';
    const bubble = document.createElement('div');
    bubble.className = 'bubble bot-bubble';
    const mdEl = document.createElement('div');
    mdEl.className = 'md-content';
    bubble.appendChild(mdEl);
    const tm = document.createElement('div');
    tm.className = 'msg-time money';
    tm.textContent = timeNow();
    row.append(bubble, tm);

    let streamedText = '';
    let bubbleInserted = false;
    const ensureBubbleInserted = () => {
      if (!bubbleInserted) {
        bubbleInserted = true;
        if (typing.parentNode === feed) {
          feed.insertBefore(row, typing);
        } else {
          feed.appendChild(row);
        }
      }
    };

    abortCtrl = new AbortController();
    try {
      const res = await bridge.sendChatStream(
        promptToSend,
        {
          onStepStart: (s) => {
            setStepLabel(`${TOOL_LABELS[s.tool] || 'Обрабатываю запрос'}...`);
            scrollBottom();
          },
          onStep: (s) => {
            setStepLabel(`${TOOL_LABELS[s.tool] || 'Проверяю данные'}...`);
            scrollBottom();
          },
          onDelta: (t) => {
            setStepLabel('Формирую ответ...');
            ensureBubbleInserted();
            streamedText += t;
            mdEl.innerHTML = renderChatMarkdownHtml(streamedText);
            scrollBottom();
          },
          onReset: () => {
            streamedText = '';
            mdEl.innerHTML = '';
          }
        },
        abortCtrl.signal
      );

      ensureBubbleInserted();
      typing.remove();
      mdEl.innerHTML = renderChatMarkdownHtml(res.answerText || streamedText);
      if (res.piiProtection) lastPiiReport = res.piiProtection;

      if (res.executionSteps?.length) {
        renderStepsList(bubble, res.executionSteps);
      }

      if (res.requisitesCards?.length) {
        renderRequisitesCards(bubble, res.requisitesCards);
      }

      if (res.statementCards?.length) {
        renderStatementCards(bubble, res.statementCards);
      }

      if (res.documentSliders?.length) {
        bubble.classList.add('wide');
        for (const sliderGrp of res.documentSliders) {
          const grpEl = document.createElement('div');
          grpEl.className = 'doc-group';
          const inst: SliderInstance = {
            id: sliderGrp.group_id || `sl-${sliderInstances.length + 1}`,
            group: { ...sliderGrp, documents: [...(sliderGrp.documents || [])] },
            el: grpEl
          };
          sliderInstances.push(inst);
          renderDocumentGroupDom(inst);
          bubble.appendChild(grpEl);
        }
      }

      if (res.quickReplyGroups?.length) {
        bubble.classList.add('wide');
        renderQuickReplyGroups(bubble, res.quickReplyGroups);
      }

      if (res.pendingConfirmation) {
        const rec: HitlCardRecord = {
          id: `hitl-${hitlSeq++}`,
          card: res.pendingConfirmation,
          state: 'pending'
        };
        hitlCards[rec.id] = rec;
        bubble.appendChild(renderHitlCardEl(rec));
      }

      if (res.navigationAction) {
        const navBtn = document.createElement('button');
        navBtn.type = 'button';
        navBtn.className = 'ai-nav-btn';
        navBtn.textContent = res.navigationAction.title || 'Открыть форму платежа';
        navBtn.addEventListener('click', () => onOpenNavForm(res.navigationAction!));
        bubble.appendChild(navBtn);
      }

      scrollBottom();
      await onDataRefresh();
    } catch (err: any) {
      typing.remove();
      if (err?.name !== 'AbortError') {
        ensureBubbleInserted();
        const msg = err?.error?.answerText || err?.error?.message || err?.error?.error || 'Не удалось получить ответ от сервиса AI-ассистента.';
        mdEl.innerHTML = renderChatMarkdownHtml(msg);
        scrollBottom();
      }
    } finally {
      busy = false;
      abortCtrl = null;
      syncSendButton();
    }
  };

  const openInfoSheet = async () => {
    const org = getOrg();
    const auditLine = await bridge.getAuditSummary(org.profile.b2bClientId).catch(() => 'Журнал активен');
    const piiSummary = lastPiiReport
      ? `Обезличено элементов в диалоге: ${lastPiiReport.totalItemsProtected} (${lastPiiReport.vaultEncryptionAlgorithm}).`
      : 'Все номера счетов, IBAN, УНП и фото документов маскируются до обращения к внешней модели.';

    infoBody.innerHTML = `
      <div class="req-box">
        <div><span class="req-l">Закон РБ № 99-З / Zero-PII-to-LLM</span><span class="req-v">${esc(piiSummary)}</span></div>
        <div><span class="req-l">Двухфазное подтверждение (HITL)</span><span class="req-v">Ассистент формирует только черновик; списание средств невозможно без SMS-кода или ЭЦП ГосСУОК.</span></div>
        <div><span class="req-l">Организация и права</span><span class="req-v">${esc(org.profile.displayName)} · ${esc(org.profile.roleLabel)} (${esc(auditLine)})</span></div>
      </div>
      <button type="button" class="s-act-btn pri" id="ai-btn-reset-dialog">${AI_ICO.repeat} Начать новый диалог</button>
      <details class="debug-details">
        <summary>Инструменты тестирования</summary>
        <div class="debug-details-body">
          <button type="button" class="s-act-btn" id="ai-info-fault-btn">${faultMode ? 'Выключить симуляцию сбоя АБС' : 'Включить симуляцию сбоя АБС (HTTP 500)'}</button>
        </div>
      </details>
    `;
    document.getElementById('ai-btn-reset-dialog')?.addEventListener('click', () => {
      dlgInfo.close();
      bridge.api.sessionId = `web-mobile-${org.profile.clientId}-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
      resetSession(`Новый диалог · ${org.profile.displayName}`);
      aiShowToast('Новый диалог начат');
    });
    document.getElementById('ai-info-fault-btn')?.addEventListener('click', async () => {
      faultMode = !faultMode;
      syncFaultUi();
      try {
        await bridge.setChaosEnabled(faultMode);
      } catch {
        // Ignore if chaos endpoint disabled
      }
      dlgInfo.close();
      aiShowToast(faultMode ? 'Симуляция сбоя АБС включена' : 'Симуляция сбоя АБС выключена');
    });
    dlgInfo.showModal();
  };

  const makeDemoInvoiceSvgUrl = () => {
    const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="320" height="200" viewBox="0 0 320 200"><rect width="320" height="200" fill="#fff"/><rect x="10" y="10" width="300" height="180" rx="8" fill="#f8fafc" stroke="#0e7683" stroke-width="2"/><text x="24" y="38" font-family="sans-serif" font-size="14" font-weight="bold" fill="#0e7683">СЧЁТ-ФАКТУРА № 412</text><text x="24" y="64" font-family="sans-serif" font-size="12" fill="#1f1f22">Поставщик: ООО «РомашкаБел»</text><text x="24" y="84" font-family="sans-serif" font-size="11" fill="#596068">УНП 192345112 · БИК ALFABY2X</text><text x="24" y="104" font-family="sans-serif" font-size="11" fill="#596068">BY44 ALFA 3012 0009 8100 1000 0000</text><line x1="24" y1="120" x2="296" y2="120" stroke="#dce0ec"/><text x="24" y="148" font-family="sans-serif" font-size="15" font-weight="bold" fill="#1f1f22">Итого к оплате: 1 240,00 BYN</text><text x="24" y="170" font-family="sans-serif" font-size="10" fill="#596068">Оплата за оборудование по счёту 412</text></svg>`;
    return 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg);
  };

  const openOcrSheet = () => {
    ocrBody.innerHTML = `
      <div class="req-box">
        <div><span class="req-l">Локальное распознавание (Tesseract WASM)</span><span class="req-v">Изображения счетов и квитанций ЕРИП обрабатываются прямо в браузере без отправки фото на сервер.</span></div>
      </div>
      <button type="button" class="s-act-btn pri" id="ai-ocr-demo-btn">${AI_ICO.doc} Проверить на демо-счёте (1 240,00 BYN)</button>
      <button type="button" class="s-act-btn" id="ai-ocr-file-btn">${AI_ICO.upload} Выбрать фото с устройства</button>
    `;
    document.getElementById('ai-ocr-demo-btn')?.addEventListener('click', () => {
      dlgOcr.close();
      const ocrText = [
        'СЧЕТ-ФАКТУРА № 412',
        'Получатель: ООО «РомашкаБел»',
        'УНП: 192345112',
        'БИК: ALFABY2X',
        'IBAN: BY44ALFA30120009810010000000',
        'Сумма к оплате: 1240.00 BYN',
        'Назначение: Оплата за оборудование по счёту-фактуре № 412'
      ].join('\n');
      pendingAttachment = {
        fileName: 'Счёт-фактура № 412 (1 240,00 BYN)',
        previewUrl: makeDemoInvoiceSvgUrl(),
        recognizedText: ocrText,
        badge: 'Локальный OCR · Zero-PII',
        recognizing: false,
        progress: 100,
        isDemoInvoice: true
      };
      renderPendingAttachment();
      input.focus();
    });
    document.getElementById('ai-ocr-file-btn')?.addEventListener('click', () => ocrFile.click());
    dlgOcr.showModal();
  };

  const submitComposer = async () => {
    if (busy) return;
    const caption = input.value.trim();
    if (pendingAttachment) {
      if (pendingAttachment.recognizing) {
        aiShowToast('Дождитесь завершения распознавания фото');
        return;
      }
      if (pendingAttachment.error) {
        if (!caption) {
          aiShowToast(pendingAttachment.error);
          return;
        }
      } else {
        const att = pendingAttachment;
        pendingAttachment = null;
        renderPendingAttachment();

        const tail = caption
          ? `Комментарий пользователя: ${caption}`
          : att.isDemoInvoice
            ? 'Подготовь платёж контрагенту по этим реквизитам.'
            : 'Определи тип банковской операции (ЕРИП, платёж контрагенту по УНП/IBAN, налог в ИМНС/ФСЗН, перевод). Если счёт списания не указан — предложи выбор счёта.';
        const prompt = `[OCR с фото документа]:\n${att.recognizedText}\n\n${tail}`;
        const displayPrompt = caption
          || (att.isDemoInvoice
            ? 'Распознан счёт № 412 (ООО «РомашкаБел», 1 240,00 BYN)'
            : `Фото документа (${att.fileName})`);
        await sendUserQuery(prompt, {
          imageUrl: att.previewUrl,
          displayPrompt,
          badge: att.badge
        });
        return;
      }
    }
    if (caption) {
      await sendUserQuery(caption);
    }
  };

  const onInputChange = () => {
    syncSendButton();
  };
  const onInputKeydown = (e: KeyboardEvent) => {
    if (e.key === 'Enter' && !e.shiftKey) {
      e.preventDefault();
      void submitComposer();
    }
  };
  const onSendClick = () => {
    void submitComposer();
  };
  const onOcrClick = () => openOcrSheet();
  const onInfoClick = () => { void openInfoSheet(); };
  const onFaultClick = async () => {
    faultMode = !faultMode;
    syncFaultUi();
    try {
      await bridge.setChaosEnabled(faultMode);
    } catch {
      // Ignore
    }
    aiShowToast(faultMode ? 'Симуляция сбоя АБС включена' : 'Симуляция сбоя выключена');
  };
  const onFaultOffClick = async () => {
    faultMode = false;
    syncFaultUi();
    try {
      await bridge.setChaosEnabled(false);
    } catch {
      // Ignore
    }
  };
  const onVoiceClick = () => {
    if (voiceBtn.classList.contains('rec')) return;
    voiceBtn.classList.add('rec');
    aiShowToast('Слушаю голосовой запрос...');
    setTimeout(() => {
      voiceBtn.classList.remove('rec');
      input.value = 'Покажи документы на подпись';
      sendBtn.disabled = false;
      input.focus();
    }, 850);
  };

  const onOcrFileChange = async () => {
    const file = ocrFile.files?.[0];
    ocrFile.value = '';
    if (!file || busy) return;
    dlgOcr.close();

    const previewUrl = await new Promise<string>((resolve) => {
      const reader = new FileReader();
      reader.onload = () => resolve(String(reader.result || ''));
      reader.onerror = () => resolve('');
      reader.readAsDataURL(file);
    });

    const att: PendingAttachment = {
      fileName: file.name,
      previewUrl,
      recognizedText: '',
      badge: 'Локальный OCR · Zero-PII',
      recognizing: true,
      progress: 0
    };
    pendingAttachment = att;
    renderPendingAttachment();
    input.focus();

    try {
      const recognized = await bridge.recognizePhotoLocally(file, (pct) => {
        if (pendingAttachment !== att) return;
        att.progress = pct;
        renderPendingAttachment();
      });
      if (pendingAttachment !== att) return;
      att.recognizing = false;
      if (!recognized) {
        att.error = 'Не удалось распознать текст на фото';
      } else {
        att.recognizedText = recognized;
        att.progress = 100;
      }
      renderPendingAttachment();
    } catch (err: any) {
      if (pendingAttachment !== att) return;
      att.recognizing = false;
      att.error = err?.message || 'Ошибка локального OCR';
      renderPendingAttachment();
    }
  };

  const activateFeedTarget = async (target: HTMLElement) => {
    const starter = target.closest<HTMLElement>('[data-ai-starter]');
    if (starter?.dataset['aiStarter']) {
      await sendUserQuery(starter.dataset['aiStarter']);
      return;
    }

    const fav = target.closest<HTMLElement>('[data-ai-fav]');
    if (fav?.dataset['aiFav']) {
      const docId = Number(fav.dataset['aiFav']);
      const doc = findSliderDoc(docId);
      if (doc) {
        const nextFav = !doc.is_favorite;
        try {
          await bridge.toggleFavorite(docId, nextFav);
          doc.is_favorite = nextFav;
          syncSliderDocById(docId, { is_favorite: nextFav });
          await onDataRefresh();
          aiShowToast(nextFav ? 'Добавлено в избранное' : 'Убрано из избранного');
        } catch {
          aiShowToast('Не удалось обновить избранное');
        }
      }
      return;
    }

    const pill = target.closest<HTMLElement>('[data-ai-filter]');
    if (pill?.dataset['aiFilter'] && pill.dataset['aiSliderId']) {
      const inst = sliderInstances.find((s) => s.id === pill.dataset['aiSliderId']);
      if (inst) {
        inst.group.active_filter = pill.dataset['aiFilter'] as DocumentSliderGroup['active_filter'];
        renderDocumentGroupDom(inst);
      }
      return;
    }

    const docCard = target.closest<HTMLElement>('[data-ai-open-doc]');
    if (docCard?.dataset['aiOpenDoc']) {
      const doc = findSliderDoc(Number(docCard.dataset['aiOpenDoc']));
      if (doc) openDocSheet(doc, 'view');
      return;
    }

    const cfm = target.closest<HTMLElement>('[data-ai-hitl-confirm]');
    if (cfm?.dataset['aiHitlConfirm']) {
      const rec = hitlCards[cfm.dataset['aiHitlConfirm']];
      if (rec) openConfirmSheet(rec);
      return;
    }

    const edt = target.closest<HTMLElement>('[data-ai-hitl-edit]');
    if (edt?.dataset['aiHitlEdit']) {
      const rec = hitlCards[edt.dataset['aiHitlEdit']];
      if (rec) await openHitlEditSheet(rec);
      return;
    }

    const cnc = target.closest<HTMLElement>('[data-ai-hitl-cancel]');
    if (cnc?.dataset['aiHitlCancel']) {
      const rec = hitlCards[cnc.dataset['aiHitlCancel']];
      if (rec) {
        if (!rec.card.document_id && rec.card.action_type !== 'b2b_bank_message') {
          try {
            await bridge.cancelIntent(rec.card.intent_id);
          } catch {
            // Ignore cancel error on expired intents
          }
        }
        rec.state = 'cancelled';
        rec.rerender?.();
      }
      return;
    }

    const rtr = target.closest<HTMLElement>('[data-ai-hitl-retry]');
    if (rtr?.dataset['aiHitlRetry']) {
      const rec = hitlCards[rtr.dataset['aiHitlRetry']];
      if (rec) {
        onOpenNavForm({
          screen: rec.card.action_type === 'erip_payment' ? 'erip_payment' : 'b2b_payment',
          title: rec.card.title,
          subtitle: rec.card.purpose,
          prefill: {
            recipient: rec.card.recipient,
            bank_name: rec.card.bank_name || '',
            amount: rec.card.amount_rub > 0 ? String(rec.card.amount_rub) : '',
            purpose: rec.card.purpose || '',
            from_account: normalizeIbanDisplay(rec.card.from_account || '')
          }
        });
      }
    }
  };

  const onFeedClick = (e: Event) => {
    const target = e.target as HTMLElement | null;
    if (!target) return;
    if (target.closest('[data-ai-fav]')) e.stopPropagation();
    void activateFeedTarget(target);
  };
  const onFeedKeydown = (e: KeyboardEvent) => {
    const target = e.target as HTMLElement | null;
    if (!target || target.closest('[data-ai-fav]')) return;
    if ((e.key === 'Enter' || e.key === ' ') && target.closest('[data-ai-open-doc]')) {
      e.preventDefault();
      void activateFeedTarget(target);
    }
  };

  input.addEventListener('input', onInputChange);
  input.addEventListener('keydown', onInputKeydown);
  sendBtn.addEventListener('click', onSendClick);
  ocrBtn.addEventListener('click', onOcrClick);
  zeroPiiBtn?.addEventListener('click', onInfoClick);
  infoBtn?.addEventListener('click', onInfoClick);
  faultBtn?.addEventListener('click', onFaultClick);
  faultOff?.addEventListener('click', onFaultOffClick);
  voiceBtn.addEventListener('click', onVoiceClick);
  ocrFile.addEventListener('change', onOcrFileChange);
  feed.addEventListener('click', onFeedClick);
  feed.addEventListener('keydown', onFeedKeydown);

  cleanups.push(() => {
    abortCtrl?.abort();
    input.removeEventListener('input', onInputChange);
    input.removeEventListener('keydown', onInputKeydown);
    sendBtn.removeEventListener('click', onSendClick);
    ocrBtn.removeEventListener('click', onOcrClick);
    zeroPiiBtn?.removeEventListener('click', onInfoClick);
    infoBtn?.removeEventListener('click', onInfoClick);
    faultBtn?.removeEventListener('click', onFaultClick);
    faultOff?.removeEventListener('click', onFaultOffClick);
    voiceBtn.removeEventListener('click', onVoiceClick);
    ocrFile.removeEventListener('change', onOcrFileChange);
    feed.removeEventListener('click', onFeedClick);
    feed.removeEventListener('keydown', onFeedKeydown);
  });

  resetSession();

  return {
    syncOrg: (forceReset = false) => {
      const org = getOrg();
      const key = `${org.profile.clientId}:${org.profile.role}`;
      if (forceReset || lastSyncedKey !== key) {
        resetSession(`Активная организация: ${org.profile.displayName} (${org.profile.roleLabel})`);
      } else {
        syncHeaderContext();
      }
    },
    scrollBottom,
    destroy: () => {
      for (const fn of cleanups) fn();
    }
  };
}
