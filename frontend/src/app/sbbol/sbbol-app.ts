import { BankApiService, UiNavigationAction } from '../services/bank-api.service';
import { initSbbolAiChat, AiChatController } from './sbbol-ai-chat';
import { SbbolBackendBridge } from './sbbol-api';
import {
  DOC_STATUS_META,
  ERIP_CATEGORIES,
  ICONS,
  MAP_POINTS,
  PAY_TITLES,
  PERIOD_LABELS,
  RATES_DATA,
  RES_BASE,
  SBBOL_PROFILES,
  SbbolAppState,
  SbbolDocument,
  SbbolOrgState,
  esc,
  fmtDelta,
  fmtMaskIban,
  fmtMoney,
  fmtNum,
  fmtRateNum,
  fmtSignedMoney,
  initPolyfillsAndValidation,
  normalizeIbanDisplay,
  setFieldValidity,
  validateForm
} from './sbbol-types';

const DOC_FILTERS: [string, string][] = [
  ['all', 'Все'],
  ['completed', 'Исполненные'],
  ['for_signing', 'На подпись'],
  ['signed', 'Подписанные'],
  ['in_processing', 'В обработке'],
  ['rejected', 'Отклонённые'],
  ['draft', 'Черновики'],
  ['fav', 'Избранные']
];

export function mountSbbolApp(api: BankApiService): () => void {
  const cleanups: (() => void)[] = [];
  const bridge = new SbbolBackendBridge(api);

  cleanups.push(initPolyfillsAndValidation());

  const updateClock = () => {
    const el = document.getElementById('status-clock');
    if (!el) return;
    const now = new Date();
    el.textContent = `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`;
  };
  updateClock();
  const clockTimer = setInterval(updateClock, 30000);
  cleanups.push(() => clearInterval(clockTimer));

  for (const b of Array.from(document.querySelectorAll<HTMLElement>('.appbar-back'))) {
    b.innerHTML = ICONS.back;
  }

  const emptyOrg: SbbolOrgState = {
    profile: { ...SBBOL_PROFILES[0] },
    accounts: [],
    documents: [],
    operations: [],
    contractors: [],
    cards: [],
    letters: []
  };

  const state: SbbolAppState = {
    isAuth: false,
    activeTab: 'scr-login',
    org: emptyOrg,
    showAllSummaryCard: true,
    selectedMapId: 'm1',
    mapFilter: 'all',
    rateMode: 'cashless',
    homeOpFilter: 'all',
    opsFilter: {
      period: 'all',
      amtFrom: '',
      amtTo: '',
      cpName: '',
      unp: '',
      cpAcc: '',
      purpose: '',
      dateFrom: '',
      dateTo: ''
    },
    docFilter: 'all',
    docSearch: '',
    docCurrency: 'all',
    docMultiSelect: false,
    docBatchIds: new Set<number>(),
    activeDocId: null,
    activeReqAccId: null,
    stmtPeriod: 'today',
    stmtDateFrom: '',
    stmtDateTo: '',
    letterDir: 'in',
    pendingOtp: null
  };

  let aiChat: AiChatController | null = null;
  let toastTimer: ReturnType<typeof setTimeout> | undefined;

  const showToast = (msg: string) => {
    const el = document.getElementById('toast-banner');
    if (!el) return;
    el.textContent = msg;
    el.classList.add('visible');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => el.classList.remove('visible'), 2600);
  };

  const copyText = (txt: string, label?: string) => {
    navigator.clipboard?.writeText(txt).catch(() => {});
    showToast(label ? `${label} скопировано` : 'Скопировано в буфер');
  };

  const updateDocsBadge = () => {
    const badge = document.getElementById('nav-docs-badge');
    if (!badge) return;
    const count = state.org.documents.filter((d) => d.status === 'for_signing').length;
    badge.textContent = count > 9 ? '9+' : String(count);
    badge.hidden = count === 0;
  };

  const syncBottomNavVisibility = () => {
    const hasOpenSubscreen = Array.from(document.querySelectorAll<HTMLElement>('.subscreen')).some((s) => !s.hidden);
    const navPre = document.getElementById('nav-prelogin');
    const navAuth = document.getElementById('nav-auth');
    if (navPre) navPre.hidden = hasOpenSubscreen || state.isAuth;
    if (navAuth) navAuth.hidden = hasOpenSubscreen || !state.isAuth;
    for (const scr of Array.from(document.querySelectorAll<HTMLElement>('.screen'))) {
      (scr as HTMLElement & { inert: boolean }).inert = hasOpenSubscreen;
    }
    const fab = document.getElementById('fab-chat');
    if (fab) fab.hidden = hasOpenSubscreen || !state.isAuth || state.activeTab !== 'scr-home';
  };

  const closeAllSubscreens = () => {
    for (const s of Array.from(document.querySelectorAll<HTMLElement>('.subscreen'))) s.hidden = true;
    syncBottomNavVisibility();
  };

  const openSubscreen = (id: string) => {
    const el = document.getElementById(id);
    if (!el) return;
    el.hidden = false;
    syncBottomNavVisibility();
    const target = el.querySelector<HTMLElement>('.appbar-back, input, button, h1');
    if (target) requestAnimationFrame(() => target.focus());
  };

  const refreshActiveOrgData = async () => {
    if (!bridge.hasToken()) return;
    state.org = await bridge.loadOrganizationData(state.org.profile);
    renderHome();
    renderDocs();
    renderInfo();
    updateDocsBadge();
  };

  const switchTab = (screenId: string) => {
    closeAllSubscreens();
    state.activeTab = screenId;
    for (const scr of Array.from(document.querySelectorAll<HTMLElement>('.screen'))) {
      scr.hidden = scr.id !== screenId;
    }
    for (const btn of Array.from(document.querySelectorAll<HTMLElement>('.bottom-nav .nav-item'))) {
      btn.setAttribute('aria-selected', btn.dataset['tab'] === screenId ? 'true' : 'false');
    }
    document.getElementById('phone-shell')?.classList.toggle('aurora-active', screenId !== 'scr-login');
    syncBottomNavVisibility();
    updateDocsBadge();

    if (screenId === 'scr-map') renderMap();
    if (screenId === 'scr-rates') renderRates();
    if (screenId === 'scr-home') renderHome();
    if (screenId === 'scr-docs') renderDocs();
    if (screenId === 'scr-info') renderInfo();
  };

  const setAuthMode = (authed: boolean) => {
    state.isAuth = authed;
    syncBottomNavVisibility();
    switchTab(authed ? 'scr-home' : 'scr-login');
  };

  const performLogin = async (login: string, password: string, resetChat = true) => {
    const { profile } = await bridge.login(login, password);
    state.org = await bridge.loadOrganizationData(profile);
    state.docBatchIds.clear();
    state.docMultiSelect = false;
    document.getElementById('btn-doc-multiselect')?.setAttribute('aria-pressed', 'false');
    setAuthMode(true);
    if (resetChat && aiChat) {
      aiChat.syncOrg(true);
    }
  };

  /* ========================================================================
     LOGIN & PRE-LOGIN SCREENS
     ======================================================================== */
  const pwdBtn = document.getElementById('btn-toggle-pwd') as HTMLButtonElement | null;
  const pwdInp = document.getElementById('password-input') as HTMLInputElement | null;
  let pwdShown = false;
  if (pwdBtn && pwdInp) {
    pwdBtn.innerHTML = ICONS.eyeHide;
    const onPwdToggle = () => {
      pwdShown = !pwdShown;
      pwdInp.type = pwdShown ? 'text' : 'password';
      pwdBtn.innerHTML = pwdShown ? ICONS.eyeShow : ICONS.eyeHide;
      pwdBtn.setAttribute('aria-pressed', pwdShown ? 'true' : 'false');
      pwdBtn.setAttribute('aria-label', pwdShown ? 'Скрыть пароль' : 'Показать пароль');
    };
    pwdBtn.addEventListener('click', onPwdToggle);
    cleanups.push(() => pwdBtn.removeEventListener('click', onPwdToggle));
  }

  const loginErrBox = document.getElementById('login-server-err');
  const setLoginBusy = (busy: boolean) => {
    for (const id of ['btn-login-submit', 'btn-enter-demo', 'btn-quick-demo']) {
      const b = document.getElementById(id) as HTMLButtonElement | null;
      if (b) b.disabled = busy;
    }
  };

  const enterDemoSession = async () => {
    if (loginErrBox) loginErrBox.hidden = true;
    setLoginBusy(true);
    try {
      await performLogin('+375 (29) 100-00-01', 'Demo2026!');
      showToast(`Вход выполнен: ${state.org.profile.displayName}`);
    } catch (err: any) {
      if (loginErrBox) {
        loginErrBox.hidden = false;
        loginErrBox.textContent = err?.error?.message || err?.message || 'Сервер авторизации временно недоступен.';
      }
      showToast('Не удалось войти в демо-профиль');
    } finally {
      setLoginBusy(false);
    }
  };

  document.getElementById('btn-enter-demo')?.addEventListener('click', () => void enterDemoSession());
  document.getElementById('btn-quick-demo')?.addEventListener('click', () => void enterDemoSession());
  document.getElementById('btn-recovery-demo')?.addEventListener('click', () => {
    (document.getElementById('dlg-recovery') as HTMLDialogElement | null)?.close();
    void enterDemoSession();
  });

  document.getElementById('login-form')?.addEventListener('submit', async (e) => {
    e.preventDefault();
    const form = e.target as HTMLFormElement;
    if (loginErrBox) loginErrBox.hidden = true;
    if (!validateForm(form)) return;
    const loginVal = (document.getElementById('login-input') as HTMLInputElement).value.trim();
    const passVal = (document.getElementById('password-input') as HTMLInputElement).value;
    setLoginBusy(true);
    try {
      await performLogin(loginVal, passVal);
      showToast(`Вход выполнен: ${state.org.profile.displayName}`);
    } catch (err: any) {
      if (loginErrBox) {
        loginErrBox.hidden = false;
        loginErrBox.textContent = err?.error?.message || err?.message || 'Неверный логин или пароль (демо: Demo2026!).';
      }
    } finally {
      setLoginBusy(false);
    }
  });

  document.getElementById('btn-reserve-acc')?.addEventListener('click', async () => {
    if (!state.isAuth) await enterDemoSession();
    openProductRequest('Резервирование расчётного счёта');
  });
  document.getElementById('btn-become-client')?.addEventListener('click', async () => {
    if (!state.isAuth) await enterDemoSession();
    openProductRequest('Открытие счёта новому клиенту');
  });

  // Map
  const renderMap = () => {
    const q = ((document.getElementById('map-search-input') as HTMLInputElement | null)?.value || '').toLowerCase();
    const list = MAP_POINTS.filter((p) => {
      const okType = state.mapFilter === 'all' || p.type === state.mapFilter;
      const okQ = !q || p.title.toLowerCase().includes(q) || p.addr.toLowerCase().includes(q);
      return okType && okQ;
    });
    const canvas = document.getElementById('map-canvas');
    if (!canvas) return;
    const markerImg: Record<string, string> = {
      office: `${RES_BASE}/drawable-xxhdpi/ic_marker_icon_office.png`,
      atm: `${RES_BASE}/drawable-xxhdpi/ic_marker_icon_atm.png`,
      info: `${RES_BASE}/drawable-xxhdpi/ic_marker_icon_info.png`
    };
    canvas.innerHTML =
      `<svg width="100%" height="100%" viewBox="0 0 380 290" style="position:absolute;inset:0;opacity:0.45" aria-hidden="true">
        <path d="M0 130 Q 170 110 380 140" stroke="#9ec5e6" stroke-width="18" fill="none"/>
        <path d="M20 220 L 360 70" stroke="#ffffff" stroke-width="10" fill="none"/>
        <path d="M120 0 L 210 290" stroke="#ffffff" stroke-width="8" fill="none"/>
        <path d="M40 70 L 340 240" stroke="#ffffff" stroke-width="6" fill="none"/>
      </svg>` +
      list
        .map(
          (pt) => `
      <button type="button" class="map-marker-btn ${pt.id === state.selectedMapId ? 'selected' : ''}"
        style="left:${pt.x}%;top:${pt.y}%" data-map-select="${esc(pt.id)}" aria-label="${esc(pt.title)}">
        <img src="${markerImg[pt.type]}" alt="">
      </button>`
        )
        .join('');

    const cur = list.find((x) => x.id === state.selectedMapId) || list[0];
    const card = document.getElementById('map-detail-card');
    if (card) {
      card.innerHTML = cur
        ? `<div class="sub-card-title">${esc(cur.title)}</div>
           <div class="sub-card-meta">${esc(cur.addr)}</div>
           <div class="map-hours">Режим работы: ${esc(cur.hours)}</div>`
        : `<div class="sub-card-meta">Объекты по запросу не найдены</div>`;
    }
  };
  document.getElementById('map-search-input')?.addEventListener('input', renderMap);
  document.getElementById('map-filter-chips')?.addEventListener('click', (e) => {
    const btn = (e.target as HTMLElement).closest<HTMLElement>('[data-map-filter]');
    if (!btn) return;
    state.mapFilter = btn.dataset['mapFilter'] as SbbolAppState['mapFilter'];
    for (const b of Array.from(document.querySelectorAll<HTMLElement>('[data-map-filter]'))) {
      b.setAttribute('aria-pressed', b === btn ? 'true' : 'false');
    }
    renderMap();
  });
  document.getElementById('map-canvas')?.addEventListener('click', (e) => {
    const btn = (e.target as HTMLElement).closest<HTMLElement>('[data-map-select]');
    if (!btn) return;
    state.selectedMapId = btn.dataset['mapSelect'] || 'm1';
    renderMap();
  });

  // Currency Rates
  const updateConverter = () => {
    const inp = document.getElementById('conv-amount') as HTMLInputElement | null;
    const sel = document.getElementById('conv-currency') as HTMLSelectElement | null;
    const res = document.getElementById('conv-result');
    if (!inp || !sel || !res) return;
    const amt = parseFloat(String(inp.value).replace(',', '.')) || 0;
    const code = sel.value;
    const row = RATES_DATA[state.rateMode].find((r) => r.code === code) || RATES_DATA.cashless[0];
    const scale = code === 'RUB' ? 100 : code === 'CNY' ? 10 : 1;
    const byn = (amt / scale) * parseFloat(row.buy);
    res.textContent = `= ${fmtMoney(byn, 'BYN')} (по курсу покупки ${fmtRateNum(row.buy)})`;
  };

  const renderRates = () => {
    const rows = RATES_DATA[state.rateMode];
    const card = document.getElementById('rates-list-card');
    if (!card) return;
    card.innerHTML = `
      <div class="rates-table-head">
        <span>Валюта</span>
        <div class="rates-cols-head"><span>Покупка</span><span>Продажа</span></div>
      </div>
      ${rows
        .map(
          (r) => `
        <div class="rate-row">
          <div class="rate-cur">
            <img src="${r.img}" alt="${esc(r.code)}" loading="lazy">
            <div><div class="rate-code">${esc(r.code)}</div><div class="rate-name">${esc(r.name)}</div></div>
          </div>
          <div class="rate-vals">
            <div><div class="rate-num money">${fmtRateNum(r.buy)}</div><div class="rate-delta money ${r.up ? 'up' : 'down'}">${fmtDelta(r.delta)}</div></div>
            <div><div class="rate-num money">${fmtRateNum(r.sell)}</div><div class="rate-delta money ${r.up ? 'up' : 'down'}">${fmtDelta(r.delta)}</div></div>
          </div>
        </div>`
        )
        .join('')}
    `;
    updateConverter();
  };
  document.getElementById('rates-mode-seg')?.addEventListener('click', (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-rate-mode]');
    if (!b) return;
    state.rateMode = b.dataset['rateMode'] as SbbolAppState['rateMode'];
    for (const t of Array.from(document.querySelectorAll<HTMLElement>('[data-rate-mode]'))) {
      t.setAttribute('aria-pressed', t === b ? 'true' : 'false');
    }
    renderRates();
  });
  document.getElementById('conv-amount')?.addEventListener('input', updateConverter);
  document.getElementById('conv-currency')?.addEventListener('change', updateConverter);

  /* ========================================================================
     HOME TAB
     ======================================================================== */
  const matchesPeriod = (op: { daysAgo: number; iso: string }, per: string, dateFrom: string, dateTo: string) => {
    const d = typeof op.daysAgo === 'number' ? op.daysAgo : 0;
    if (per === 'all') return true;
    if (per === 'today') return d === 0;
    if (per === 'yesterday') return d === 1;
    if (per === 'today_yesterday') return d <= 1;
    if (per === 'week') return d <= 7;
    if (per === 'month') return d <= 31;
    if (per === 'three_months') return d <= 92;
    if (per === 'custom') {
      if (dateFrom && op.iso && op.iso < dateFrom) return false;
      if (dateTo && op.iso && op.iso > dateTo) return false;
      return true;
    }
    return true;
  };

  function renderHome(): void {
    const org = state.org;
    const monoEl = document.getElementById('home-company-monogram');
    const nameEl = document.getElementById('home-company-name');
    if (monoEl) monoEl.textContent = org.profile.monogram;
    if (nameEl) nameEl.textContent = org.profile.displayName;

    const visibleAccs = org.accounts.filter((a) => a.visible);
    const carousel = document.getElementById('hero-carousel');
    const dotsWrap = document.getElementById('carousel-dots');
    const band = document.getElementById('home-hero-band');

    if (carousel && dotsWrap && band) {
      const slidesHtml = visibleAccs.length
        ? visibleAccs.map(
            (a) => `
          <article class="hero-slide">
            <div class="hero-acc-type">
              <span>${esc(a.type)}</span>
              ${a.favorite ? `<span class="hero-fav-star" title="Основной счёт" aria-label="Основной счёт">${ICONS.starFilled}</span>` : ''}
            </div>
            ${a.note ? `<div class="hero-note">${esc(a.note)}</div>` : ''}
            <button type="button" class="copy-iban-btn" data-copy="${esc(a.iban)}" data-copy-label="Номер счёта">
              <span>${esc(a.iban)}</span>
              ${ICONS.copy16}
            </button>
            <div class="hero-balance money">${fmtNum(a.balance, 2)}<span class="hero-cur">${esc(a.currency)}</span></div>
            <div class="hero-actions">
              <button type="button" class="glass-tile-btn" data-open-req="${esc(a.id)}">${ICONS.shareWhite}<span>Реквизиты</span></button>
              <button type="button" class="glass-tile-btn" data-open-stmt="${esc(a.id)}">${ICONS.stmtWhite}<span>Выписка</span></button>
              <button type="button" class="glass-tile-btn" data-pay-kind="rb">${ICONS.payWhite}<span>Перевести</span></button>
              <button type="button" class="glass-tile-btn" data-pay-kind="card_topup">${ICONS.topupWhite}<span>Пополнить</span></button>
            </div>
          </article>`
          )
        : [
            `<article class="hero-slide">
               <div class="hero-acc-type"><span>Открытых счетов пока нет</span></div>
               <div class="hero-balance money">0,00<span class="hero-cur">BYN</span></div>
               <div class="hero-actions">
                 <button type="button" class="glass-tile-btn" data-product-req="Открытие расчётного счёта">${ICONS.topupWhite}<span>Открыть счёт</span></button>
               </div>
             </article>`
          ];

      if (state.showAllSummaryCard && visibleAccs.length > 0) {
        const sumByCur = (cur: string) => visibleAccs.filter((a) => a.currency === cur).reduce((s, a) => s + a.balance, 0);
        const curList: [string, number][] = [
          ['BYN', sumByCur('BYN')],
          ['USD', sumByCur('USD')],
          ['EUR', sumByCur('EUR')],
          ['RUB', sumByCur('RUB')]
        ];
        slidesHtml.push(`
          <article class="hero-slide theme-summary">
            <div class="hero-summary-title">Всего доступно на счетах:</div>
            <div class="summary-stack">
              ${curList
                .map(
                  ([code, val]) => `
                <div class="summary-stack-row">
                  <span class="summary-stack-val money">${fmtNum(val, 2)}</span>
                  <span class="summary-stack-cur">${code}</span>
                </div>`
                )
                .join('')}
            </div>
          </article>
        `);
      }

      carousel.innerHTML = slidesHtml.join('');
      dotsWrap.innerHTML = slidesHtml.map((_, i) => `<span class="carousel-dot ${i === 0 ? 'active' : ''}"></span>`).join('');
      band.classList.remove('summary-theme');
    }

    const signCount = org.documents.filter((d) => d.status === 'for_signing').length;
    const unreadLetters = org.letters.filter((l) => l.unread).length;
    const signCountEl = document.getElementById('home-sign-count');
    const lettersCountEl = document.getElementById('home-letters-count');
    if (signCountEl) signCountEl.textContent = String(signCount);
    if (lettersCountEl) lettersCountEl.textContent = String(unreadLetters);
    updateDocsBadge();

    const f = state.opsFilter;
    const periodEl = document.getElementById('home-ops-period-label');
    if (periodEl) periodEl.textContent = PERIOD_LABELS[f.period] || 'За всё время';

    const ops = org.operations.filter((o) => {
      if (state.homeOpFilter !== 'all' && o.dir !== state.homeOpFilter) return false;
      if (!matchesPeriod(o, f.period, f.dateFrom, f.dateTo)) return false;
      const fromN = parseFloat(String(f.amtFrom).replace(',', '.'));
      const toN = parseFloat(String(f.amtTo).replace(',', '.'));
      if (!Number.isNaN(fromN) && o.amount < fromN) return false;
      if (!Number.isNaN(toN) && o.amount > toN) return false;
      if (f.cpName && !o.title.toLowerCase().includes(f.cpName.toLowerCase())) return false;
      if (f.unp && !(o.unp || '').includes(f.unp)) return false;
      if (f.cpAcc && !(o.cpIban || '').toLowerCase().includes(f.cpAcc.toLowerCase())) return false;
      if (f.purpose && !o.sub.toLowerCase().includes(f.purpose.toLowerCase())) return false;
      return true;
    });

    const opsList = document.getElementById('home-ops-list');
    if (opsList) {
      opsList.innerHTML = ops.length
        ? ops
            .map(
              (op) => `
          <button type="button" class="op-row" data-open-stmt="${esc(op.accId)}">
            <div class="op-left">
              <div class="op-title">${esc(op.title)}</div>
              <div class="op-sub">${esc(op.date)} · ${esc(op.sub)}</div>
            </div>
            <div class="op-amount money ${op.dir}">${fmtSignedMoney(op.amount, op.dir, op.cur)}</div>
          </button>`
            )
            .join('')
        : `<div class="empty-box">
             <img src="${RES_BASE}/drawable/img_180_empty_folder.png" alt="" loading="lazy">
             <div class="empty-title">По данным фильтрам операции не найдены</div>
             <button type="button" class="sber-btn-link" id="btn-home-ops-clear">Сбросить фильтры</button>
           </div>`;
    }
  }

  document.getElementById('hero-carousel')?.addEventListener(
    'scroll',
    (e) => {
      const el = e.target as HTMLElement;
      const w = el.clientWidth;
      if (!w) return;
      const idx = Math.round(el.scrollLeft / w);
      const dots = document.querySelectorAll('#carousel-dots .carousel-dot');
      dots.forEach((d, i) => d.classList.toggle('active', i === idx));
      const band = document.getElementById('home-hero-band');
      band?.classList.toggle('summary-theme', state.showAllSummaryCard && idx === dots.length - 1);
    },
    { passive: true }
  );

  document.getElementById('home-ops-seg')?.addEventListener('click', (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-op-filter]');
    if (!b) return;
    state.homeOpFilter = b.dataset['opFilter'] as SbbolAppState['homeOpFilter'];
    for (const t of Array.from(document.querySelectorAll<HTMLElement>('[data-op-filter]'))) {
      t.setAttribute('aria-pressed', t === b ? 'true' : 'false');
    }
    renderHome();
  });
  document.getElementById('btn-home-sign')?.addEventListener('click', () => {
    state.docFilter = 'for_signing';
    switchTab('scr-docs');
  });

  // Home Operations Filter Sheet
  let draftOpsPeriod = 'all';
  const syncOpsFilterSheetUi = () => {
    for (const b of Array.from(document.querySelectorAll<HTMLElement>('[data-ops-period]'))) {
      b.setAttribute('aria-pressed', b.dataset['opsPeriod'] === draftOpsPeriod ? 'true' : 'false');
    }
    const customDates = document.getElementById('ops-custom-dates');
    if (customDates) customDates.hidden = draftOpsPeriod !== 'custom';
  };
  document.getElementById('ops-period-grid')?.addEventListener('click', (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-ops-period]');
    if (!b) return;
    draftOpsPeriod = b.dataset['opsPeriod'] || 'all';
    syncOpsFilterSheetUi();
  });
  document.getElementById('btn-ops-flt-reset')?.addEventListener('click', () => {
    draftOpsPeriod = 'all';
    state.opsFilter = { period: 'all', amtFrom: '', amtTo: '', cpName: '', unp: '', cpAcc: '', purpose: '', dateFrom: '', dateTo: '' };
    for (const id of ['ops-amt-from', 'ops-amt-to', 'ops-cp-name', 'ops-cp-unp', 'ops-cp-acc', 'ops-purpose', 'ops-date-from', 'ops-date-to']) {
      const inp = document.getElementById(id) as HTMLInputElement | null;
      if (inp) inp.value = '';
    }
    syncOpsFilterSheetUi();
    (document.getElementById('dlg-ops-filter') as HTMLDialogElement | null)?.close();
    renderHome();
  });
  document.getElementById('btn-ops-flt-apply')?.addEventListener('click', () => {
    const val = (id: string) => (document.getElementById(id) as HTMLInputElement | null)?.value.trim() || '';
    state.opsFilter = {
      period: draftOpsPeriod,
      amtFrom: val('ops-amt-from'),
      amtTo: val('ops-amt-to'),
      cpName: val('ops-cp-name'),
      unp: val('ops-cp-unp'),
      cpAcc: val('ops-cp-acc'),
      purpose: val('ops-purpose'),
      dateFrom: val('ops-date-from'),
      dateTo: val('ops-date-to')
    };
    (document.getElementById('dlg-ops-filter') as HTMLDialogElement | null)?.close();
    renderHome();
  });
  document.getElementById('home-ops-list')?.addEventListener('click', (e) => {
    if ((e.target as HTMLElement).id === 'btn-home-ops-clear') {
      document.getElementById('btn-ops-flt-reset')?.click();
    }
  });

  /* ========================================================================
     DOCUMENTS TAB & DETAILS
     ======================================================================== */
  function renderDocs(): void {
    const org = state.org;
    updateDocsBadge();
    const pillsEl = document.getElementById('doc-status-pills');
    if (pillsEl) {
      pillsEl.innerHTML = DOC_FILTERS.map(
        ([k, lbl]) =>
          `<button type="button" class="filter-pill" data-doc-status="${k}" aria-pressed="${state.docFilter === k ? 'true' : 'false'}">${lbl}</button>`
      ).join('');
    }

    const q = state.docSearch.toLowerCase();
    const list = org.documents.filter((d) => {
      if (state.docFilter === 'fav' && !d.fav) return false;
      if (state.docFilter !== 'all' && state.docFilter !== 'fav' && d.status !== state.docFilter) return false;
      if (state.docCurrency !== 'all' && d.cur !== state.docCurrency) return false;
      if (q && !(d.cp.toLowerCase().includes(q) || d.num.toLowerCase().includes(q) || d.purpose.toLowerCase().includes(q))) return false;
      return true;
    });

    const groups = new Map<string, SbbolDocument[]>();
    for (const d of list) {
      if (!groups.has(d.date)) groups.set(d.date, []);
      groups.get(d.date)!.push(d);
    }

    const container = document.getElementById('docs-list-container');
    if (container) {
      if (!list.length) {
        container.innerHTML = `
          <div class="sber-card empty-box">
            <img src="${RES_BASE}/drawable/img_180_empty_folder.png" alt="" loading="lazy">
            <div class="empty-title">Документы не найдены</div>
            <div class="empty-sub">Измените статус или параметры фильтра</div>
          </div>`;
      } else {
        let html = '';
        for (const [dt, items] of groups) {
          html += `<div class="date-divider"><span class="date-pill">${esc(dt)}</span></div>`;
          html += items
            .map((d) => {
              const stMeta = DOC_STATUS_META[d.status] || DOC_STATUS_META.draft;
              return `
                <div class="doc-card ${state.docBatchIds.has(d.documentId) ? 'selected-batch' : ''}" data-open-doc="${d.documentId}" role="button" tabindex="0">
                  <div class="doc-status-line">
                    <span class="doc-status-badge st-${esc(d.status)}"><span class="status-dot"></span>${esc(d.statusLabel || stMeta.label)}</span>
                    <button type="button" class="icon-star-btn" data-toggle-fav="${d.documentId}" aria-label="${d.fav ? 'Убрать из избранного' : 'Добавить в избранное'}" aria-pressed="${d.fav ? 'true' : 'false'}">${d.fav ? ICONS.starFilled : ICONS.starEmpty}</button>
                  </div>
                  <div class="doc-amount-row">
                    <span class="doc-amount money">${fmtMoney(d.amount, d.cur)}</span>
                    <span class="doc-num">${esc(d.num)}</span>
                  </div>
                  <div class="doc-cp">${esc(d.type)} · ${esc(d.cp)}</div>
                  <div class="doc-purpose">${esc(d.purpose)}</div>
                  ${d.status === 'rejected' && d.rejectReason ? `<div class="doc-reject-note">Причина отказа: ${esc(d.rejectReason)}</div>` : ''}
                </div>`;
            })
            .join('');
        }
        container.innerHTML = html;
      }
    }

    const batchBar = document.getElementById('doc-batch-bar');
    if (batchBar) batchBar.hidden = !state.docMultiSelect;
    const batchCnt = document.getElementById('doc-batch-count');
    if (batchCnt) batchCnt.textContent = `Выбрано: ${state.docBatchIds.size}`;
  }

  document.getElementById('doc-status-pills')?.addEventListener('click', (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-doc-status]');
    if (!b) return;
    state.docFilter = b.dataset['docStatus'] || 'all';
    renderDocs();
  });

  document.getElementById('btn-doc-multiselect')?.addEventListener('click', (e) => {
    state.docMultiSelect = !state.docMultiSelect;
    if (!state.docMultiSelect) state.docBatchIds.clear();
    (e.currentTarget as HTMLElement).setAttribute('aria-pressed', state.docMultiSelect ? 'true' : 'false');
    renderDocs();
  });

  document.getElementById('btn-batch-sign')?.addEventListener('click', () => {
    const org = state.org;
    if (!org.profile.canSign) {
      showToast('Подписание доступно только руководителю или владельцу ИП');
      return;
    }
    if (!state.docBatchIds.size) {
      showToast('Выберите хотя бы один документ');
      return;
    }
    const ids = Array.from(state.docBatchIds);
    requestOtp({
      kind: 'batch_docs',
      documentIds: ids,
      description: `Подписание документов (${ids.length} шт.)`,
      onSuccess: async () => {
        state.docMultiSelect = false;
        state.docBatchIds.clear();
        document.getElementById('btn-doc-multiselect')?.setAttribute('aria-pressed', 'false');
        await refreshActiveOrgData();
        showToast('Выбранные документы подписаны');
      }
    });
  });

  const docsListEl = document.getElementById('docs-list-container');
  const activateDocCard = async (target: HTMLElement) => {
    const org = state.org;
    const favBtn = target.closest<HTMLElement>('[data-toggle-fav]');
    if (favBtn?.dataset['toggleFav']) {
      const docId = Number(favBtn.dataset['toggleFav']);
      const d = org.documents.find((x) => x.documentId === docId);
      if (d) {
        const next = !d.fav;
        try {
          await bridge.toggleFavorite(docId, next);
          d.fav = next;
          renderDocs();
          showToast(next ? 'Добавлено в избранное' : 'Убрано из избранного');
        } catch {
          showToast('Не удалось обновить избранное');
        }
      }
      return;
    }
    const card = target.closest<HTMLElement>('[data-open-doc]');
    if (!card?.dataset['openDoc']) return;
    const docId = Number(card.dataset['openDoc']);
    if (state.docMultiSelect) {
      if (state.docBatchIds.has(docId)) state.docBatchIds.delete(docId);
      else state.docBatchIds.add(docId);
      renderDocs();
    } else {
      openDocDetails(docId);
    }
  };
  docsListEl?.addEventListener('click', (e) => {
    const t = e.target as HTMLElement | null;
    if (!t) return;
    if (t.closest('[data-toggle-fav]')) e.stopPropagation();
    void activateDocCard(t);
  });
  docsListEl?.addEventListener('keydown', (e) => {
    const t = e.target as HTMLElement | null;
    if (!t || t.closest('[data-toggle-fav]')) return;
    if ((e.key === 'Enter' || e.key === ' ') && t.closest('[data-open-doc]')) {
      e.preventDefault();
      void activateDocCard(t);
    }
  });

  document.getElementById('btn-flt-apply')?.addEventListener('click', () => {
    state.docSearch = (document.getElementById('flt-search') as HTMLInputElement | null)?.value || '';
    state.docCurrency = (document.getElementById('flt-curr') as HTMLSelectElement | null)?.value || 'all';
    (document.getElementById('dlg-doc-filter') as HTMLDialogElement | null)?.close();
    renderDocs();
  });
  document.getElementById('btn-flt-reset')?.addEventListener('click', () => {
    state.docSearch = '';
    state.docCurrency = 'all';
    const fs = document.getElementById('flt-search') as HTMLInputElement | null;
    const fc = document.getElementById('flt-curr') as HTMLSelectElement | null;
    if (fs) fs.value = '';
    if (fc) fc.value = 'all';
    (document.getElementById('dlg-doc-filter') as HTMLDialogElement | null)?.close();
    renderDocs();
  });

  function openDocDetails(docId: number): void {
    const org = state.org;
    state.activeDocId = docId;
    const d = org.documents.find((x) => x.documentId === docId) || org.documents[0];
    if (!d) return;
    const payerAcc = org.accounts[0] || { iban: '' };
    const statusImg =
      (
        {
          for_signing: `${RES_BASE}/drawable/img_status_for_signing.png`,
          completed: `${RES_BASE}/drawable/img_status_completed.png`,
          signed: `${RES_BASE}/drawable/img_status_signed.png`,
          in_processing: `${RES_BASE}/drawable/img_status_in_processing.png`,
          rejected: `${RES_BASE}/drawable/img_status_rejected.png`,
          draft: `${RES_BASE}/drawable/img_status_draft.png`
        } as Record<string, string>
      )[d.status] || `${RES_BASE}/drawable/img_status_for_signing.png`;

    const stMeta = DOC_STATUS_META[d.status] || DOC_STATUS_META.draft;
    const isRejected = d.status === 'rejected';
    const isCompleted = d.status === 'completed';
    const canSign = d.status === 'for_signing' || d.status === 'draft';

    const ddFooter = document.getElementById('dd-footer')!;
    ddFooter.hidden = false;
    const actEdit = document.getElementById('act-doc-edit');
    if (actEdit) actEdit.hidden = !canSign;

    document.getElementById('dd-title')!.textContent = isRejected ? 'Отклонён' : d.statusLabel || stMeta.label;
    document.getElementById('dd-subtitle')!.textContent = `${d.num} от ${d.shortDate}`;
    const favBtn = document.getElementById('dd-fav-btn') as HTMLButtonElement;
    favBtn.hidden = isRejected;
    favBtn.innerHTML = d.fav ? ICONS.starFilled : ICONS.starEmpty;
    favBtn.setAttribute('aria-pressed', d.fav ? 'true' : 'false');
    favBtn.setAttribute('aria-label', d.fav ? 'Убрать из избранного' : 'Добавить в избранное');
    favBtn.onclick = async () => {
      try {
        const next = !d.fav;
        await bridge.toggleFavorite(d.documentId, next);
        d.fav = next;
        openDocDetails(docId);
        renderDocs();
        showToast(next ? 'Добавлено в избранное' : 'Убрано из избранного');
      } catch {
        showToast('Ошибка обновления избранного');
      }
    };

    const ddBody = document.getElementById('dd-body')!;
    if (isRejected) {
      ddBody.innerHTML = `
        <div class="dd-white-sheet dd-sheet-full">
          <div class="dd-rejected-head">
            <div class="row-between dd-rejected-meta">
              <span>${esc(d.num)}</span>
              <span>${esc(d.shortDate)}</span>
            </div>
            <div class="dd-rejected-type">${esc(d.type)}</div>
            ${d.rejectReason ? `<div class="doc-reject-note">Причина отказа: ${esc(d.rejectReason)}</div>` : ''}
          </div>
          <div class="dd-field-row"><div class="kv-label">Сумма</div><div class="kv-val money">${fmtMoney(d.amount, d.cur)}</div></div>
          <div class="dd-field-row"><div class="kv-label">Получатель</div><div class="kv-val">${esc(d.cp)}</div></div>
          <div class="dd-field-row"><div class="kv-label">Счёт получателя</div><div class="kv-val money">${esc(d.iban)}</div></div>
          <div class="dd-field-pair">
            <div><div class="kv-label">УНП</div><div class="kv-val money">${esc(d.unp)}</div></div>
            <div><div class="kv-label">Код банка</div><div class="kv-val money">${esc(d.bic)}</div></div>
          </div>
          <div class="dd-field-row dd-row-last"><div class="kv-label">Назначение платежа</div><div class="kv-val">${esc(d.purpose)}</div></div>
        </div>
      `;
      ddFooter.innerHTML = `<button type="button" class="sber-btn-primary pill-cta" id="dd-repeat-cta">Повторить платёж</button>`;
      document.getElementById('dd-repeat-cta')?.addEventListener('click', () => {
        closeAllSubscreens();
        openPaymentForm('rb', { cp: d.cp, unp: d.unp, iban: d.iban, bic: d.bic, bank: d.cpBank, amount: String(d.amount), purpose: d.purpose });
      });
      openSubscreen('sub-doc-details');
      return;
    }

    const actionTilesHtml = isCompleted
      ? ''
      : canSign
        ? `<div class="details-action-grid">
             <button type="button" class="details-action-tile" id="dd-edit-tile">
               <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="#0e7683" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 20h9"/><path d="M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z"/></svg>
               <span>Редактировать</span>
             </button>
             <button type="button" class="details-action-tile" data-open-dialog="dlg-reject">
               <svg width="22" height="22" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="10" fill="#c41e3a"/><path d="M15 9l-6 6M9 9l6 6" stroke="#ffffff" stroke-width="2" stroke-linecap="round"/></svg>
               <span>Отклонить</span>
             </button>
             <button type="button" class="details-action-tile" data-open-dialog="dlg-doc-actions">
               <svg width="20" height="20" viewBox="0 0 24 24" fill="#0e7683" aria-hidden="true"><circle cx="12" cy="5" r="1.8"/><circle cx="12" cy="12" r="1.8"/><circle cx="12" cy="19" r="1.8"/></svg>
               <span>Действия</span>
             </button>
           </div>`
        : `<div class="details-action-grid details-action-grid-2">
             <button type="button" class="details-action-tile" data-open-dialog="dlg-reject">
               <svg width="22" height="22" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="10" fill="#c41e3a"/><path d="M15 9l-6 6M9 9l6 6" stroke="#ffffff" stroke-width="2" stroke-linecap="round"/></svg>
               <span>Отозвать</span>
             </button>
             <button type="button" class="details-action-tile" data-open-dialog="dlg-doc-actions">
               <svg width="20" height="20" viewBox="0 0 24 24" fill="#0e7683" aria-hidden="true"><circle cx="12" cy="5" r="1.8"/><circle cx="12" cy="12" r="1.8"/><circle cx="12" cy="19" r="1.8"/></svg>
               <span>Действия</span>
             </button>
           </div>`;

    ddBody.innerHTML = `
      <div class="details-hero">
        <img class="details-status-img" src="${statusImg}" alt="${esc(d.statusLabel || stMeta.label)}">
        <div class="details-hero-amt money">${fmtNum(d.amount, 2)}<span class="details-hero-cur">${esc(d.cur)}</span></div>
        <div class="details-hero-org">${esc(org.profile.displayName)}</div>
      </div>

      ${actionTilesHtml}

      <div class="dd-white-sheet">
        ${
          isCompleted
            ? ''
            : `<div class="doc-hours-card">
                 ${ICONS.infoBlue}
                 <div>
                   <div class="doc-hours-title">Время приёма документов</div>
                   <button type="button" class="doc-hours-link" data-open-dialog="dlg-doc-hours">Подробнее</button>
                 </div>
               </div>`
        }
        <div class="dd-field-row dd-row-first"><div class="kv-label">Назначение платежа</div><div class="kv-val dd-purpose-val">${esc(d.purpose)}</div></div>
        <div class="dd-section-title">Получатель</div>
        <div class="dd-field-row"><div class="kv-label">Наименование</div><div class="kv-val">${esc(d.cp)}</div></div>
        <div class="dd-field-row"><div class="kv-label">Счёт получателя</div><div class="kv-val money">${esc(d.iban)}</div></div>
        <div class="dd-field-row"><div class="kv-label">Статус</div><div class="kv-val">${esc(d.cpStatus || 'Юридическое лицо')}</div></div>
        <div class="dd-field-pair">
          <div><div class="kv-label">УНП</div><div class="kv-val money">${esc(d.unp)}</div></div>
          <div><div class="kv-label">Код банка</div><div class="kv-val money">${esc(d.bic)}</div></div>
        </div>
        <div class="dd-field-row"><div class="kv-label">Банк</div><div class="kv-val">${esc(d.cpBank || 'ОАО «Сбер Банк», г. Минск')}</div></div>

        <div class="dd-section-title">Плательщик</div>
        <div class="dd-field-row"><div class="kv-label">Наименование</div><div class="kv-val">${esc(org.profile.displayName)}</div></div>
        <div class="dd-field-row"><div class="kv-label">Счёт плательщика</div><div class="kv-val money">${esc(d.fromIban || payerAcc.iban)}</div></div>
        <div class="dd-field-pair">
          <div><div class="kv-label">УНП</div><div class="kv-val money">${esc(org.profile.unp)}</div></div>
          <div><div class="kv-label">Код банка</div><div class="kv-val money">BPSBBY2X</div></div>
        </div>
        <div class="dd-field-row"><div class="kv-label">Банк</div><div class="kv-val">ОАО «Сбер Банк», г. Минск</div></div>
        <div class="dd-field-row"><div class="kv-label">Признак назначения платежа</div><div class="kv-val">${esc(d.paySign || 'Прямой платёж')}</div></div>
        <div class="dd-field-row"><div class="kv-label">Код назначения платежа</div><div class="kv-val money">${esc(d.payCode || '40101')}</div></div>
        <div class="dd-field-row dd-row-last"><div class="kv-label">Очередность платежа</div><div class="kv-val money">${esc(d.payQueue || '21')}</div></div>
      </div>
    `;

    ddFooter.innerHTML = isCompleted
      ? `<div class="grid-2">
           <button type="button" class="sber-btn-secondary pill-cta" data-toast="Печатная форма документа ${esc(d.num)} сформирована (PDF)">Печатная форма</button>
           <button type="button" class="sber-btn-primary pill-cta" id="dd-completed-repeat">Повторить</button>
         </div>`
      : canSign
        ? org.profile.canSign
          ? `<button type="button" class="sber-btn-primary pill-cta" id="dd-sign-cta">Подписать и отправить</button>`
          : `<div class="role-warn-stack">
               <div class="role-warn-note">Роль «Бухгалтер»: подписание доступно только руководителю или владельцу ИП</div>
               <button type="button" class="sber-btn-secondary pill-cta" data-toast="Печатная форма документа ${esc(d.num)} сформирована (PDF)">Печатная форма</button>
             </div>`
        : `<button type="button" class="sber-btn-primary pill-cta" data-toast="Печатная форма документа ${esc(d.num)} сформирована (PDF)">Печатная форма</button>`;

    document.getElementById('dd-sign-cta')?.addEventListener('click', () => {
      requestOtp({
        kind: 'document',
        documentId: d.documentId,
        description: `Подписание ${d.num} (${fmtMoney(d.amount, d.cur)})`,
        onSuccess: async () => {
          await refreshActiveOrgData();
          openDocDetails(d.documentId);
          showToast(`${d.num} подписан и отправлен`);
        }
      });
    });

    document.getElementById('dd-edit-tile')?.addEventListener('click', () => {
      closeAllSubscreens();
      openPaymentForm('rb', { documentId: d.documentId, fromAccount: d.fromIban, cp: d.cp, unp: d.unp, iban: d.iban, bic: d.bic, bank: d.cpBank, amount: String(d.amount), purpose: d.purpose });
    });
    document.getElementById('dd-completed-repeat')?.addEventListener('click', () => {
      closeAllSubscreens();
      openPaymentForm('rb', { cp: d.cp, unp: d.unp, iban: d.iban, bic: d.bic, bank: d.cpBank, amount: String(d.amount), purpose: d.purpose });
    });

    openSubscreen('sub-doc-details');
  }

  document.getElementById('act-doc-edit')?.addEventListener('click', () => {
    const d = state.org.documents.find((x) => x.documentId === state.activeDocId);
    (document.getElementById('dlg-doc-actions') as HTMLDialogElement).close();
    if (!d) return;
    closeAllSubscreens();
    openPaymentForm('rb', { documentId: d.documentId, fromAccount: d.fromIban, cp: d.cp, unp: d.unp, iban: d.iban, bic: d.bic, bank: d.cpBank, amount: String(d.amount), purpose: d.purpose });
  });
  document.getElementById('act-doc-repeat')?.addEventListener('click', () => {
    const d = state.org.documents.find((x) => x.documentId === state.activeDocId);
    (document.getElementById('dlg-doc-actions') as HTMLDialogElement).close();
    if (!d) return;
    closeAllSubscreens();
    openPaymentForm('rb', { cp: d.cp, unp: d.unp, iban: d.iban, bic: d.bic, bank: d.cpBank, amount: String(d.amount), purpose: d.purpose });
  });
  document.getElementById('act-doc-print')?.addEventListener('click', () => {
    const d = state.org.documents.find((x) => x.documentId === state.activeDocId);
    (document.getElementById('dlg-doc-actions') as HTMLDialogElement).close();
    showToast(`Печатная форма документа ${d ? d.num : ''} сформирована (PDF)`);
  });
  document.getElementById('act-doc-delete')?.addEventListener('click', async () => {
    (document.getElementById('dlg-doc-actions') as HTMLDialogElement).close();
    if (!state.activeDocId) return;
    try {
      await bridge.rejectDocument(state.activeDocId, 'Удалён пользователем');
    } catch {
      // Ignore if status forbids reject; remove from UI anyway
    }
    closeAllSubscreens();
    await refreshActiveOrgData();
    showToast('Документ отклонён/удалён');
  });

  document.getElementById('reject-form')?.addEventListener('submit', async (e) => {
    e.preventDefault();
    const form = e.target as HTMLFormElement;
    if (!validateForm(form) || !state.activeDocId) return;
    const reasonEl = document.getElementById('reject-reason') as HTMLInputElement;
    try {
      await bridge.rejectDocument(state.activeDocId, reasonEl.value.trim());
      (document.getElementById('dlg-reject') as HTMLDialogElement).close();
      reasonEl.value = '';
      await refreshActiveOrgData();
      openDocDetails(state.activeDocId);
      showToast('Документ отклонён');
    } catch (err: any) {
      showToast(err?.error?.message || 'Не удалось отклонить документ');
    }
  });

  /* ========================================================================
     REQUISITES, STATEMENT, ACCOUNT SETTINGS
     ======================================================================== */
  const openRequisites = (accId: string) => {
    const org = state.org;
    const a = org.accounts.find((x) => x.id === accId) || org.accounts[0];
    if (!a) return;
    const rows: [string, string][] = [
      ['Счёт', a.iban],
      ['Вид счёта', a.type],
      ['Наименование клиента', org.profile.displayName],
      ['УНП', org.profile.unp],
      ['БИК банка', 'BPSBBY2X'],
      ['Наименование банка', 'ОАО «Сбер Банк», г. Минск'],
      ['Юридический адрес', org.profile.address]
    ];
    document.getElementById('req-body')!.innerHTML = `
      <div class="req-sheet-card">
        ${rows
          .map(
            ([label, val]) => `
          <button type="button" class="req-row" data-copy="${esc(val)}" data-copy-label="${esc(label)}">
            <div class="kv-label">${esc(label)}</div>
            <div class="kv-val">${esc(val)}</div>
          </button>`
          )
          .join('')}
      </div>
    `;
    document.getElementById('req-footer')!.innerHTML = `
      <button type="button" class="sber-btn-primary pill-cta" data-copy="${esc(rows.map(([k, v]) => `${k}: ${v}`).join('\n'))}" data-copy-label="Реквизиты счёта">Поделиться</button>
    `;
    openSubscreen('sub-requisites');
  };

  let draftStmtPeriod = 'today';
  const syncStmtPeriodSheetUi = () => {
    for (const b of Array.from(document.querySelectorAll<HTMLElement>('[data-stmt-per-opt]'))) {
      b.setAttribute('aria-pressed', b.dataset['stmtPerOpt'] === draftStmtPeriod ? 'true' : 'false');
    }
    const cd = document.getElementById('stmt-custom-dates');
    if (cd) cd.hidden = draftStmtPeriod !== 'custom';
  };

  const renderStatement = () => {
    const org = state.org;
    const a = org.accounts.find((x) => x.id === state.activeReqAccId) || org.accounts[0];
    if (!a) return;
    document.getElementById('stmt-subtitle')!.textContent = `${a.type} · ${fmtMaskIban(a.iban)}`;
    const perLabel = PERIOD_LABELS[state.stmtPeriod] || 'Сегодня';

    const list = org.operations.filter((op) => {
      if (op.accId !== a.id && org.accounts.length > 1) return false;
      return matchesPeriod(op, state.stmtPeriod, state.stmtDateFrom, state.stmtDateTo);
    });

    const totalIn = list.filter((x) => x.dir === 'in').reduce((s, x) => s + x.amount, 0);
    const totalOut = list.filter((x) => x.dir === 'out').reduce((s, x) => s + x.amount, 0);

    const contentCard = list.length
      ? `<div class="sber-card card-pad stmt-totals-card">
           <div class="kv-grid">
             <div><div class="kv-label">Поступления</div><div class="kv-val money stmt-in">+${fmtMoney(totalIn, a.currency)}</div></div>
             <div><div class="kv-label">Списания</div><div class="kv-val money">${totalOut > 0 ? '\u2212' : ''}${fmtMoney(totalOut, a.currency)}</div></div>
           </div>
         </div>
         <div class="sber-card card-list">
           ${list
             .map(
               (op) => `
             <div class="op-row">
               <div class="op-left"><div class="op-title">${esc(op.title)}</div><div class="op-sub">${esc(op.date)} · ${esc(op.sub)}</div></div>
               <div class="op-amount money ${op.dir}">${fmtSignedMoney(op.amount, op.dir, op.cur)}</div>
             </div>`
             )
             .join('')}
         </div>`
      : `<div class="sber-card empty-box stmt-empty">
           <img src="${RES_BASE}/drawable/img_180_empty_folder.png" alt="" loading="lazy">
           <div class="empty-title">По данным фильтрам операции не найдены</div>
           <button type="button" class="sber-btn-link" id="btn-stmt-empty-reset">Показать за три месяца</button>
         </div>`;

    document.getElementById('stmt-body')!.innerHTML = `
      <div class="period-wrap">
        <button type="button" class="stmt-period-pill" id="btn-stmt-open-period">${esc(perLabel)}</button>
      </div>
      ${contentCard}
    `;
    document.getElementById('stmt-footer')!.innerHTML = `
      <button type="button" class="sber-btn-primary pill-cta" data-toast="Печатная форма выписки по счёту сформирована (PDF)">Печатная форма</button>
    `;
  };
  document.getElementById('stmt-body')?.addEventListener('click', (e) => {
    const t = e.target as HTMLElement;
    if (t.id === 'btn-stmt-open-period') {
      draftStmtPeriod = state.stmtPeriod;
      syncStmtPeriodSheetUi();
      (document.getElementById('dlg-stmt-period') as HTMLDialogElement).showModal();
    } else if (t.id === 'btn-stmt-empty-reset') {
      state.stmtPeriod = 'three_months';
      draftStmtPeriod = 'three_months';
      renderStatement();
    }
  });
  document.getElementById('stmt-period-chips')?.addEventListener('click', (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-stmt-per-opt]');
    if (!b) return;
    draftStmtPeriod = b.dataset['stmtPerOpt'] || 'today';
    syncStmtPeriodSheetUi();
  });
  document.getElementById('btn-stmt-per-reset')?.addEventListener('click', () => {
    draftStmtPeriod = 'today';
    state.stmtPeriod = 'today';
    state.stmtDateFrom = '';
    state.stmtDateTo = '';
    (document.getElementById('stmt-date-from') as HTMLInputElement).value = '';
    (document.getElementById('stmt-date-to') as HTMLInputElement).value = '';
    syncStmtPeriodSheetUi();
    (document.getElementById('dlg-stmt-period') as HTMLDialogElement).close();
    renderStatement();
  });
  document.getElementById('btn-stmt-per-apply')?.addEventListener('click', () => {
    state.stmtPeriod = draftStmtPeriod;
    state.stmtDateFrom = (document.getElementById('stmt-date-from') as HTMLInputElement).value;
    state.stmtDateTo = (document.getElementById('stmt-date-to') as HTMLInputElement).value;
    (document.getElementById('dlg-stmt-period') as HTMLDialogElement).close();
    renderStatement();
  });

  const renderAccountSettings = () => {
    const org = state.org;
    document.getElementById('acc-settings-body')!.innerHTML = `
      <div class="sber-card card-pad row-between">
        <div>
          <div id="lbl-all-summary" class="acc-summary-title">Остаток на всех счетах</div>
          <div class="acc-summary-sub">Сводная карточка в карусели Главной</div>
        </div>
        <button type="button" class="toggle-pill" role="switch" aria-checked="${state.showAllSummaryCard ? 'true' : 'false'}" aria-labelledby="lbl-all-summary" id="toggle-all-summary"></button>
      </div>
      <div class="sber-card card-list">
        ${org.accounts
          .map(
            (a, idx) => `
          <div class="acc-setting-row">
            <button type="button" class="acc-vis-btn" data-toggle-vis="${esc(a.id)}" aria-pressed="${a.visible ? 'true' : 'false'}" aria-label="${a.visible ? 'Скрыть счёт с главной' : 'Показать счёт на главной'}">${a.visible ? ICONS.eyeShow : ICONS.eyeHide}</button>
            <div class="acc-row-main">
              <div class="acc-row-top">
                <span class="acc-row-bal money">${fmtMoney(a.balance, a.currency)}</span>
                <button type="button" class="fav-badge-outline ${a.favorite ? 'active' : ''}" data-set-fav-acc="${esc(a.id)}" aria-pressed="${a.favorite ? 'true' : 'false'}">
                  ${a.favorite ? 'Любимый' : 'Сделать любимым'}
                </button>
              </div>
              <div class="acc-row-meta">${esc(a.type)} · ${fmtMaskIban(a.iban)}</div>
              <input type="text" class="outlined-input acc-note-input" placeholder="Добавить заметку" value="${esc(a.note)}" data-acc-note="${esc(a.id)}" aria-label="Заметка к счёту ${esc(a.type)}">
            </div>
            <div class="acc-move-col">
              <button type="button" class="acc-move-btn" data-move-dir="-1" data-move-idx="${idx}" ${idx === 0 ? 'disabled' : ''} aria-label="Поднять счёт выше">${ICONS.up}</button>
              <button type="button" class="acc-move-btn" data-move-dir="1" data-move-idx="${idx}" ${idx === org.accounts.length - 1 ? 'disabled' : ''} aria-label="Опустить счёт ниже">${ICONS.down}</button>
            </div>
          </div>`
          )
          .join('')}
      </div>
    `;
    document.getElementById('acc-settings-footer')!.innerHTML = `
      <button type="button" class="sber-btn-primary pill-cta" id="btn-save-acc-settings">Сохранить настройки</button>
    `;
  };
  document.getElementById('acc-settings-body')?.addEventListener('click', (e) => {
    const org = state.org;
    const t = e.target as HTMLElement;
    if (t.id === 'toggle-all-summary') {
      state.showAllSummaryCard = !state.showAllSummaryCard;
      renderAccountSettings();
      return;
    }
    const vis = t.closest<HTMLElement>('[data-toggle-vis]');
    if (vis) {
      const a = org.accounts.find((x) => x.id === vis.dataset['toggleVis']);
      if (a) {
        a.visible = !a.visible;
        renderAccountSettings();
      }
      return;
    }
    const fav = t.closest<HTMLElement>('[data-set-fav-acc]');
    if (fav) {
      for (const a of org.accounts) a.favorite = a.id === fav.dataset['setFavAcc'];
      renderAccountSettings();
      return;
    }
    const mv = t.closest<HTMLElement>('[data-move-idx]');
    if (mv) {
      const i = parseInt(mv.dataset['moveIdx'] || '-1', 10);
      const dir = parseInt(mv.dataset['moveDir'] || '0', 10);
      const j = i + dir;
      if (j >= 0 && j < org.accounts.length) {
        [org.accounts[i], org.accounts[j]] = [org.accounts[j], org.accounts[i]];
        renderAccountSettings();
      }
    }
  });
  document.getElementById('acc-settings-footer')?.addEventListener('click', (e) => {
    if ((e.target as HTMLElement).id !== 'btn-save-acc-settings') return;
    const org = state.org;
    for (const inp of Array.from(document.querySelectorAll<HTMLInputElement>('[data-acc-note]'))) {
      const a = org.accounts.find((x) => x.id === inp.dataset['accNote']);
      if (a) a.note = inp.value.trim();
    }
    bridge.saveAccountPrefs(org.profile.clientId, org.accounts);
    closeAllSubscreens();
    renderHome();
    showToast('Настройки счетов сохранены');
  });

  /* ========================================================================
     CREATE TAB, PAYMENT FORM & ERIP TREE
     ======================================================================== */
  document.getElementById('create-curr-seg')?.addEventListener('click', (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-create-tab]');
    if (!b) return;
    const isRub = b.dataset['createTab'] === 'rub';
    for (const t of Array.from(document.querySelectorAll<HTMLElement>('[data-create-tab]'))) {
      const active = t === b;
      t.setAttribute('aria-selected', active ? 'true' : 'false');
      t.setAttribute('tabindex', active ? '0' : '-1');
    }
    document.getElementById('create-rub-list')!.hidden = !isRub;
    document.getElementById('create-fx-list')!.hidden = isRub;
  });

  function openPaymentForm(
    kind: string,
    prefill: { documentId?: number; fromAccount?: string; cp?: string; unp?: string; iban?: string; bic?: string; bank?: string; amount?: string; purpose?: string } | null = null
  ): void {
    const org = state.org;
    const isEditingDraft = Boolean(prefill?.documentId);
    const isErip = kind === 'erip' || kind === 'erip_payment';
    document.getElementById('pay-form-title')!.textContent = isEditingDraft
      ? 'Редактирование черновика'
      : PAY_TITLES[kind] || 'Новый платёж';
    const cur = kind === 'fx' ? 'USD' : kind === 'rub_rf' ? 'RUB' : 'BYN';
    const firstCp = org.contractors[0] || {
      id: 'cp_default',
      name: 'ООО «РомашкаБел»',
      unp: '192345112',
      iban: 'BY44 ALFA 3012 0009 8100 1000 0000',
      bic: 'ALFABY2X',
      bank: 'ЗАО «Альфа-Банк»'
    };
    const defCp = {
      cp: prefill?.cp ?? (kind === 'ie_income' ? `${org.profile.displayName} (личная карта)` : firstCp.name),
      unp: prefill?.unp ?? (kind === 'ie_income' ? org.profile.unp : firstCp.unp),
      iban: prefill?.iban ?? (kind === 'ie_income' ? 'BY55 BPSB 3014 0000 4242 0000 0000' : firstCp.iban),
      bic: prefill?.bic ?? (kind === 'ie_income' ? 'BPSBBY2X' : firstCp.bic),
      bank: prefill?.bank ?? (kind === 'ie_income' ? 'ОАО «Сбер Банк»' : firstCp.bank || 'ОАО «Сбер Банк»'),
      amount: prefill?.amount ?? '',
      purpose: prefill?.purpose ?? (kind === 'ie_income' ? 'Перечисление личного дохода ИП' : 'Оплата за товары и услуги')
    };

    const selectedCp = prefill || kind === 'ie_income' ? null : firstCp;
    const manualEdit = Boolean(prefill || kind === 'ie_income' || !org.contractors.length);
    const prefillFromClean = (prefill?.fromAccount || '').replace(/\s+/g, '').toUpperCase();

    document.getElementById('pay-form-body')!.innerHTML = `
      <form class="pay-form-wrap" id="make-payment-form" novalidate>
        <div class="sber-card card-pad">
          <div class="doc-hours-card">
            ${ICONS.infoBlue}
            <div>
              <div class="doc-hours-title">Время приёма документов</div>
              <button type="button" class="doc-hours-link" data-open-dialog="dlg-doc-hours">Подробнее</button>
            </div>
          </div>

          ${
            org.contractors.length
              ? `<div class="field-group" id="pf-cp-picker">
                   <label class="field-label" for="pf-cp-search">Контрагент</label>
                   <input type="search" id="pf-cp-search" class="outlined-input pf-cp-search" placeholder="Поиск по названию или УНП...">
                   <div class="filter-chips-row pf-cp-chips" id="pf-cp-chips">
                     ${org.contractors
                       .map(
                         (c) =>
                           `<button type="button" class="filter-chip" data-pf-cp="${esc(c.id)}" aria-pressed="${selectedCp && selectedCp.id === c.id ? 'true' : 'false'}">${esc(c.name)}</button>`
                       )
                       .join('')}
                   </div>
                 </div>`
              : ''
          }

          <div class="cp-summary-card" id="pf-cp-summary" ${manualEdit ? 'hidden' : ''}>
            <div class="row-between">
              <div>
                <div class="cp-sum-name" id="pf-sum-name">${esc(defCp.cp)}</div>
                <div class="cp-sum-meta" id="pf-sum-meta">УНП ${esc(defCp.unp)} · ${esc(defCp.bank || 'Банк РБ')} · ${fmtMaskIban(defCp.iban)}</div>
              </div>
              <button type="button" class="sber-btn-link cp-edit-btn" id="pf-toggle-manual">Изменить</button>
            </div>
          </div>

          <div id="pf-manual-fields" ${manualEdit ? '' : 'hidden'}>
            ${
              manualEdit && org.contractors.length
                ? `<div class="pf-manual-head"><span class="field-label">Реквизиты получателя</span></div>`
                : ''
            }
            <div class="field-group">
              <label class="field-label" for="pf-cp-name">Наименование получателя</label>
              <input type="text" id="pf-cp-name" class="outlined-input" value="${esc(defCp.cp)}" required minlength="2" data-error="pf-name-err">
              <div id="pf-name-err" class="error-msg">Укажите наименование получателя.</div>
            </div>
            <div class="field-group">
              <label class="field-label" for="pf-unp">УНП (9 цифр для РБ${isErip ? ', опционально для ЕРИП' : ''})</label>
              <input type="text" id="pf-unp" class="outlined-input" inputmode="numeric" maxlength="9" value="${esc(defCp.unp)}" ${isErip ? '' : 'pattern="\\d{9}" required'} data-error="pf-unp-err">
              <div id="pf-unp-err" class="error-msg">УНП должен состоять из 9 цифр.</div>
            </div>
            <div class="field-group">
              <label class="field-label" for="pf-iban">Счёт получателя (IBAN${isErip ? ', опционально для ЕРИП' : ''})</label>
              <input type="text" id="pf-iban" class="outlined-input" value="${esc(normalizeIbanDisplay(defCp.iban))}" ${isErip ? '' : 'required minlength="20"'} data-error="pf-iban-err">
              <div id="pf-iban-err" class="error-msg">Укажите корректный счёт получателя (28 символов BY...).</div>
            </div>
            <div class="field-group">
              <label class="field-label" for="pf-bic">БИК банка получателя</label>
              <input type="text" id="pf-bic" class="outlined-input" value="${esc(defCp.bic)}">
            </div>
            <div class="field-group">
              <label class="field-label" for="pf-bank">Банк получателя</label>
              <input type="text" id="pf-bank" class="outlined-input" value="${esc(defCp.bank)}">
            </div>
          </div>

          <div class="field-group">
            <label class="field-label" for="pf-acc-from">Счёт списания</label>
            <select id="pf-acc-from" class="outlined-input">
              ${
                org.accounts.length
                  ? org.accounts
                      .map((a) => {
                        const cleanRef = a.accountRef.replace(/\s+/g, '').toUpperCase();
                        const sel = prefillFromClean && (cleanRef === prefillFromClean || prefillFromClean.includes(cleanRef)) ? 'selected' : '';
                        return `<option value="${esc(a.accountRef)}" ${sel}>${esc(a.type)} (${esc(normalizeIbanDisplay(a.accountRef))}) · ${fmtMoney(a.balance, a.currency)}</option>`;
                      })
                      .join('')
                  : '<option value="acc_main">Основной расчётный счёт</option>'
              }
            </select>
          </div>

          <div class="field-group">
            <label class="field-label" for="pf-amount">Сумма платежа (${esc(cur)})</label>
            <input type="number" id="pf-amount" class="outlined-input money" min="0.01" step="0.01" value="${esc(defCp.amount)}" placeholder="0,00" required data-error="pf-amt-err">
            <div id="pf-amt-err" class="error-msg">Введите сумму больше 0.</div>
            <div class="filter-chips-row pf-amt-chips">
              ${[100, 250, 500, 1000].map((v) => `<button type="button" class="filter-chip" data-pf-amt="${v}">${fmtNum(v, 0)} ${esc(cur)}</button>`).join('')}
            </div>
          </div>

          <div class="field-group pf-last-group">
            <label class="field-label" for="pf-purpose">Назначение платежа</label>
            <textarea id="pf-purpose" class="outlined-input" rows="2" required minlength="3" data-error="pf-purp-err">${esc(defCp.purpose)}</textarea>
            <div id="pf-purp-err" class="error-msg">Укажите назначение платежа.</div>
          </div>
        </div>
      </form>
    `;

    const draftSaveOnlyHtml = isEditingDraft && org.profile.canSign
      ? `<button type="submit" form="make-payment-form" class="sber-btn-secondary" id="pf-save-draft-only" style="margin-top:8px;width:100%;">Сохранить без подписания</button>`
      : '';
    document.getElementById('pay-form-footer')!.innerHTML = `
      <button type="submit" form="make-payment-form" class="sber-btn-primary pill-cta" id="pf-submit-cta">
        ${isEditingDraft ? (org.profile.canSign ? 'Сохранить и подписать' : 'Сохранить черновик') : (org.profile.canSign ? 'Создать и подписать' : 'Сохранить черновик')}
      </button>
      ${draftSaveOnlyHtml}
    `;

    const amtInp = document.getElementById('pf-amount') as HTMLInputElement;
    const submitCta = document.getElementById('pf-submit-cta') as HTMLButtonElement;
    let draftSaveOnlyMode = false;
    document.getElementById('pf-save-draft-only')?.addEventListener('click', () => {
      draftSaveOnlyMode = true;
    });
    submitCta.addEventListener('click', () => {
      draftSaveOnlyMode = false;
    });
    const syncPayCta = () => {
      const val = parseFloat(String(amtInp.value).replace(',', '.'));
      const verb = isEditingDraft
        ? (org.profile.canSign ? 'Сохранить и подписать' : 'Сохранить черновик')
        : (org.profile.canSign ? 'Создать и подписать' : 'Сохранить черновик');
      submitCta.textContent = val > 0 ? `${verb} · ${fmtMoney(val, cur)}` : verb;
    };
    syncPayCta();
    amtInp.addEventListener('input', syncPayCta);

    document.querySelectorAll<HTMLButtonElement>('[data-pf-amt]').forEach((btn) => {
      btn.addEventListener('click', () => {
        amtInp.value = btn.dataset['pfAmt'] || '';
        setFieldValidity(amtInp, true);
        syncPayCta();
      });
    });

    const cpSearch = document.getElementById('pf-cp-search') as HTMLInputElement | null;
    const cpChipsWrap = document.getElementById('pf-cp-chips');
    if (cpSearch && cpChipsWrap) {
      cpSearch.addEventListener('input', () => {
        const q = cpSearch.value.trim().toLowerCase();
        for (const btn of Array.from(cpChipsWrap.querySelectorAll<HTMLButtonElement>('[data-pf-cp]'))) {
          const cp = org.contractors.find((x) => x.id === btn.dataset['pfCp']);
          const match = !q || (cp && (cp.name.toLowerCase().includes(q) || cp.unp.includes(q)));
          btn.hidden = !match;
        }
      });
      cpChipsWrap.addEventListener('click', (e) => {
        const b = (e.target as HTMLElement).closest<HTMLElement>('[data-pf-cp]');
        if (!b) return;
        const cp = org.contractors.find((x) => x.id === b.dataset['pfCp']);
        if (!cp) return;
        for (const chip of Array.from(cpChipsWrap.querySelectorAll<HTMLElement>('[data-pf-cp]'))) {
          chip.setAttribute('aria-pressed', chip === b ? 'true' : 'false');
        }
        (document.getElementById('pf-cp-name') as HTMLInputElement).value = cp.name;
        (document.getElementById('pf-unp') as HTMLInputElement).value = cp.unp;
        (document.getElementById('pf-iban') as HTMLInputElement).value = cp.iban;
        (document.getElementById('pf-bic') as HTMLInputElement).value = cp.bic || 'BPSBBY2X';
        (document.getElementById('pf-bank') as HTMLInputElement).value = cp.bank || "ОАО 'СБЕР БАНК' Г.МИНСК";
        document.getElementById('pf-sum-name')!.textContent = cp.name;
        document.getElementById('pf-sum-meta')!.textContent = `УНП ${cp.unp} · ${cp.bank} · ${fmtMaskIban(cp.iban)}`;
        document.getElementById('pf-cp-summary')!.hidden = false;
        document.getElementById('pf-manual-fields')!.hidden = true;
      });
    }

    document.getElementById('pf-toggle-manual')?.addEventListener('click', () => {
      document.getElementById('pf-cp-summary')!.hidden = true;
      document.getElementById('pf-manual-fields')!.hidden = false;
      (document.getElementById('pf-cp-name') as HTMLInputElement).focus();
    });

    document.getElementById('make-payment-form')?.addEventListener('submit', async (e) => {
      e.preventDefault();
      const form = e.target as HTMLFormElement;
      if (!validateForm(form)) {
        draftSaveOnlyMode = false;
        return;
      }
      const amt = parseFloat(String(amtInp.value).replace(',', '.'));
      const cpName = (document.getElementById('pf-cp-name') as HTMLInputElement).value.trim();
      const fromRef = (document.getElementById('pf-acc-from') as HTMLSelectElement).value || 'acc_main';
      const unp = (document.getElementById('pf-unp') as HTMLInputElement).value.replace(/\s+/g, '').trim();
      const iban = (document.getElementById('pf-iban') as HTMLInputElement).value.replace(/\s+/g, '').trim().toUpperCase();
      const bic = (document.getElementById('pf-bic') as HTMLInputElement).value.trim().toUpperCase();
      const bankName = (document.getElementById('pf-bank') as HTMLInputElement).value.trim();
      const purpose = (document.getElementById('pf-purpose') as HTMLTextAreaElement).value.trim();

      submitCta.disabled = true;
      submitCta.textContent = 'Подготавливаю...';
      try {
        if (prefill?.documentId) {
          await bridge.updateDocument(prefill.documentId, {
            amount: amt,
            purpose,
            fromAccount: fromRef.replace(/\s+/g, ''),
            counterpartyName: cpName,
            counterpartyUnp: !isErip || /^\d{9}$/.test(unp) ? unp || undefined : undefined,
            counterpartyAccount: !isErip || /^BY\d{2}[A-Z0-9]{4}\d{20}$/i.test(iban) ? iban || undefined : undefined,
            bankBic: bic || undefined,
            bankName: bankName || undefined
          });
          await refreshActiveOrgData();

          if (!org.profile.canSign || draftSaveOnlyMode) {
            closeAllSubscreens();
            switchTab('scr-docs');
            showToast(org.profile.canSign ? 'Изменения в черновике сохранены' : 'Черновик обновлён на подпись руководителю');
            return;
          }

          requestOtp({
            kind: 'document' as const,
            documentId: prefill.documentId,
            description: `${cpName} (${fmtMoney(amt, cur)})`,
            onSuccess: async () => {
              closeAllSubscreens();
              await refreshActiveOrgData();
              switchTab('scr-docs');
              showToast('Платёж подписан и отправлен');
            }
          });
          return;
        }

        const actionType = isErip ? 'erip_payment' : kind === 'transfer_phone' ? 'phone_transfer' : 'b2b_document_sign';
        const card = await bridge.prepareDirectPayment({
          action_type: actionType,
          from_account_ref: fromRef,
          recipient: cpName,
          bank_name: bankName || defCp.bank,
          amount_rub: amt,
          purpose,
          recipient_unp: unp,
          recipient_account: iban,
          bank_bic: bic || defCp.bic || 'BPSBBY2X'
        });

        await refreshActiveOrgData();

        if (!org.profile.canSign) {
          closeAllSubscreens();
          switchTab('scr-docs');
          showToast('Черновик сохранён на подпись руководителю');
          return;
        }

        const otpAction = card.document_id
          ? {
              kind: 'document' as const,
              documentId: card.document_id,
              description: `${card.title} (${fmtMoney(amt, cur)})`,
              onSuccess: async () => {
                closeAllSubscreens();
                await refreshActiveOrgData();
                switchTab('scr-docs');
                showToast('Платёж подписан и отправлен');
              }
            }
          : {
              kind: 'intent' as const,
              intentId: card.intent_id,
              description: `${card.title} (${fmtMoney(amt, cur)})`,
              onSuccess: async () => {
                closeAllSubscreens();
                await refreshActiveOrgData();
                switchTab('scr-docs');
                showToast('Платёж исполнен');
              }
            };
        requestOtp(otpAction);
      } catch (err: any) {
        showToast(err?.error?.message || err?.message || 'Ошибка подготовки платежа');
      } finally {
        syncPayCta();
        submitCta.disabled = false;
      }
    });

    openSubscreen('sub-payment');
  }

  const renderEripList = (q = '') => {
    const query = q.trim().toLowerCase();
    const items = ERIP_CATEGORIES.filter((c) => !query || c.name.toLowerCase().includes(query) || c.code.includes(query) || c.hint.toLowerCase().includes(query));
    const listEl = document.getElementById('erip-cat-list');
    if (!listEl) return;
    listEl.innerHTML = items.length
      ? items
          .map(
            (c) => `
          <button type="button" class="menu-list-row" data-erip-cat="${esc(c.code)}">
            <div>
              <div class="erip-item-title">${esc(c.name)}</div>
              <div class="erip-item-sub">Код ЕРИП ${esc(c.code)} · ${esc(c.hint)}</div>
            </div>
            <span class="row-chev" aria-hidden="true">&rsaquo;</span>
          </button>`
          )
          .join('')
      : `<div class="empty-box erip-empty"><div class="empty-sub">Услуги ЕРИП по запросу не найдены</div></div>`;
  };

  const renderErip = () => {
    document.getElementById('erip-body')!.innerHTML = `
      <div class="sber-card card-pad">
        <div class="erip-head-title">АИС «Расчёт» (ЕРИП)</div>
        <div class="blue-info-banner">Выберите категорию дерева ЕРИП. БИК и IBAN получателя заполняются автоматически — проверьте код услуги и лицевой счёт.</div>
        <div class="field-group erip-search-grp">
          <label class="visually-hidden" for="erip-search-input">Поиск услуги в ЕРИП</label>
          <input type="search" id="erip-search-input" class="outlined-input" placeholder="Поиск услуги или кода ЕРИП...">
        </div>
      </div>
      <div class="sber-card card-list" id="erip-cat-list"></div>
    `;
    renderEripList('');
    document.getElementById('erip-search-input')?.addEventListener('input', (e) => renderEripList((e.target as HTMLInputElement).value));
  };
  document.getElementById('erip-body')?.addEventListener('click', (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-erip-cat]');
    if (!b) return;
    const cat = ERIP_CATEGORIES.find((x) => x.code === b.dataset['eripCat']);
    if (!cat) return;
    openPaymentForm('erip', {
      cp: `ЕРИП · ${cat.name}`,
      unp: '100061548',
      iban: `ЕРИП ${cat.code}`,
      bic: 'BPSBBY2X',
      bank: 'АИС «Расчёт» (ЕРИП)',
      amount: '45.00',
      purpose: `Оплата услуги ЕРИП (${cat.name})`
    });
  });

  /* ========================================================================
     LETTERS, CARDS, CONTRACTORS, INFO, PRODUCT REQUEST
     ======================================================================== */
  const renderLetters = () => {
    const org = state.org;
    const items = org.letters.filter((l) => l.dir === state.letterDir);
    document.getElementById('letters-body')!.innerHTML = `
      <div class="ltr-seg-wrap">
        <div class="segmented" id="ltr-seg" role="group" aria-label="Направление писем">
          <button type="button" data-ltr-dir="in" aria-pressed="${state.letterDir === 'in' ? 'true' : 'false'}">Входящие</button>
          <button type="button" data-ltr-dir="out" aria-pressed="${state.letterDir === 'out' ? 'true' : 'false'}">Исходящие</button>
        </div>
      </div>
      ${
        items.length
          ? items
              .map(
                (l) => `
          <div class="doc-card ltr-card">
            <div class="doc-status-line">
              <span class="doc-status-badge ${l.unread ? 'st-in_processing' : 'st-draft'}"><span class="status-dot"></span>${esc(l.status)}</span>
              <span class="ltr-date">${esc(l.date)}</span>
            </div>
            <div class="ltr-subject">${esc(l.subject)}</div>
            <div class="doc-purpose">${esc(l.preview)}</div>
          </div>`
              )
              .join('')
          : `<div class="sber-card empty-box">
               <img src="${RES_BASE}/drawable/img_180_empty_folder.png" alt="" loading="lazy">
               <div class="empty-title">Писем в этом разделе нет</div>
             </div>`
      }
    `;
  };
  document.getElementById('letters-body')?.addEventListener('click', (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-ltr-dir]');
    if (!b) return;
    state.letterDir = (b.dataset['ltrDir'] as 'in' | 'out') || 'in';
    renderLetters();
  });
  document.getElementById('letter-form')?.addEventListener('submit', async (e) => {
    e.preventDefault();
    const form = e.target as HTMLFormElement;
    if (!validateForm(form)) return;
    const subject = (document.getElementById('ltr-subject') as HTMLInputElement).value.trim();
    const body = (document.getElementById('ltr-body') as HTMLTextAreaElement).value.trim();
    try {
      const sent = await bridge.sendCorrespondence(subject, body);
      state.org.letters.unshift({
        id: sent.message_id || 'l' + Date.now(),
        dir: 'out',
        status: 'Доставлен',
        date: sent.sent_date || '01 декабря 2026',
        subject,
        preview: body,
        unread: false,
        fav: false
      });
      (document.getElementById('dlg-compose-letter') as HTMLDialogElement).close();
      form.reset();
      state.letterDir = 'out';
      renderLetters();
      renderHome();
      showToast('Письмо отправлено в банк');
    } catch (err: any) {
      showToast(err?.error?.message || 'Не удалось отправить письмо');
    }
  });

  const renderCards = () => {
    const org = state.org;
    document.getElementById('cards-body')!.innerHTML = org.cards.length
      ? org.cards
          .map(
            (c) => `
        <div class="sber-card card-pad">
          <div class="card-item-row">
            <img src="${c.img}" alt="${esc(c.name)}" class="card-thumb">
            <div>
              <div class="sub-card-title">${esc(c.name)} ${esc(c.masked)}</div>
              <div class="sub-card-meta">${esc(c.cur)} · Лимит: ${esc(c.limit)}</div>
              <div class="doc-status-badge ${c.frozen ? 'st-rejected' : 'st-completed'} card-status-pill"><span class="status-dot"></span>${c.frozen ? 'Заблокирована' : 'Активна'}</div>
            </div>
          </div>
          <div class="grid-2">
            <button type="button" class="sber-btn-secondary card-act-btn" data-toggle-card="${esc(c.id)}">${c.frozen ? 'Разблокировать' : 'Заблокировать'}</button>
            <button type="button" class="sber-btn-primary card-act-btn" data-pay-kind="card_topup">Пополнить</button>
          </div>
        </div>`
          )
          .join('')
      : `<div class="sber-card empty-box">
           <img src="${RES_BASE}/drawable/img_180_empty_folder.png" alt="" loading="lazy">
           <div class="empty-title">Корпоративные карты не оформлены</div>
           <button type="button" class="sber-btn-primary pill-cta" data-product-req="Выпуск корпоративной карты">Заказать карту</button>
         </div>`;
  };
  document.getElementById('cards-body')?.addEventListener('click', (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-toggle-card]');
    if (!b) return;
    const c = state.org.cards.find((x) => x.id === b.dataset['toggleCard']);
    if (c) {
      c.frozen = !c.frozen;
      renderCards();
      showToast(c.frozen ? 'Карта заблокирована' : 'Карта разблокирована');
    }
  });

  const renderContractors = () => {
    const org = state.org;
    document.getElementById('contractors-body')!.innerHTML = org.contractors.length
      ? `<div class="sber-card card-list">
           ${org.contractors
             .map(
               (cp) => `
             <div class="acc-setting-row row-between">
               <div>
                 <div class="sub-card-title">${esc(cp.name)}</div>
                 <div class="sub-card-meta">УНП ${esc(cp.unp)} · ${esc(cp.bank)}</div>
                 <div class="cp-iban-meta money">${fmtMaskIban(cp.iban)}</div>
               </div>
               <button type="button" class="sber-btn-link cp-pay-btn" data-pay-cp="${esc(cp.id)}">Оплатить</button>
             </div>`
             )
             .join('')}
         </div>`
      : `<div class="sber-card empty-box">
           <img src="${RES_BASE}/drawable/img_180_empty_folder.png" alt="" loading="lazy">
           <div class="empty-title">Контрагенты пока не добавлены</div>
         </div>`;
  };
  document.getElementById('contractors-body')?.addEventListener('click', (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-pay-cp]');
    if (!b) return;
    const cp = state.org.contractors.find((x) => x.id === b.dataset['payCp']);
    if (cp) {
      closeAllSubscreens();
      openPaymentForm('rb', { cp: cp.name, unp: cp.unp, iban: cp.iban, bic: cp.bic, bank: cp.bank, amount: '', purpose: '' });
    }
  });

  function renderInfo(): void {
    const org = state.org;
    document.getElementById('info-company-monogram')!.textContent = org.profile.monogram;
    document.getElementById('info-company-name')!.textContent = org.profile.displayName;
    document.getElementById('info-company-role')!.textContent = `УНП ${org.profile.unp} · ${org.profile.roleLabel}`;
  }
  document.getElementById('btn-logout')?.addEventListener('click', () => {
    bridge.clearAuth();
    setAuthMode(false);
    showToast('Вы вышли из профиля');
  });

  const openProductRequest = (title: string) => {
    const pr = document.getElementById('pr-type') as HTMLInputElement | null;
    if (pr) pr.value = title;
    openSubscreen('sub-product-req');
  };
  document.getElementById('product-req-form')?.addEventListener('submit', async (e) => {
    e.preventDefault();
    const form = e.target as HTMLFormElement;
    if (!validateForm(form)) return;
    const prod = (document.getElementById('pr-type') as HTMLInputElement).value.trim();
    const phone = (document.getElementById('pr-phone') as HTMLInputElement).value.trim();
    try {
      await bridge.sendCorrespondence(`Заявка на продукт: ${prod}`, `Контактный телефон: ${phone}`);
    } catch {
      // Non-fatal if user is in prelogin demo flow
    }
    closeAllSubscreens();
    showToast('Заявка отправлена персональному менеджеру');
  });

  /* ========================================================================
     SMS OTP DIALOG
     ======================================================================== */
  const dlgOtp = document.getElementById('dlg-otp') as HTMLDialogElement;
  const otpForm = document.getElementById('otp-form') as HTMLFormElement;
  const otpInput = document.getElementById('otp-input') as HTMLInputElement;
  let otpAbortController: AbortController | null = null;

  const stopSmsOtpListener = () => {
    if (otpAbortController) {
      otpAbortController.abort();
      otpAbortController = null;
    }
  };
  const startSmsOtpListener = async () => {
    const creds = navigator.credentials as CredentialsContainer & { get?: (o: unknown) => Promise<{ code: string } | null> };
    if (!otpInput || !('OTPCredential' in window) || !creds?.get) return;
    stopSmsOtpListener();
    const ac = new AbortController();
    otpAbortController = ac;
    try {
      const otp = await creds.get({ otp: { transport: ['sms'] }, signal: ac.signal });
      if (!otp) return;
      otpInput.value = otp.code;
      otpForm.requestSubmit();
    } catch {
      // Ignore abort or unsupported WebOTP
    }
  };

  function requestOtp(action: NonNullable<SbbolAppState['pendingOtp']>): void {
    state.pendingOtp = action;
    document.getElementById('otp-desc')!.textContent = action.description;
    otpInput.value = '';
    otpInput.setCustomValidity('');
    setFieldValidity(otpInput, true);
    dlgOtp.showModal();
    requestAnimationFrame(() => otpInput.focus());
    void startSmsOtpListener();
  }

  otpInput?.addEventListener('input', () => otpInput.setCustomValidity(''));

  const cancelPendingOtp = async () => {
    stopSmsOtpListener();
    const act = state.pendingOtp;
    state.pendingOtp = null;
    dlgOtp.close('cancel');
    if (act?.kind === 'intent') {
      try {
        await bridge.cancelIntent(act.intentId);
      } catch {
        // Ignore cancel failure
      }
    }
  };
  document.getElementById('btn-otp-cancel')?.addEventListener('click', () => void cancelPendingOtp());
  dlgOtp.addEventListener('cancel', (e) => {
    e.preventDefault();
    void cancelPendingOtp();
  });

  document.getElementById('btn-otp-resend')?.addEventListener('click', async () => {
    const act = state.pendingOtp;
    if (!act) return;
    try {
      let code = '';
      if (act.kind === 'intent') code = await bridge.getIntentDemoSms(act.intentId);
      else if (act.kind === 'document') code = await bridge.getDocumentDemoOtp(act.documentId);
      else if (act.kind === 'batch_docs' && act.documentIds.length) code = await bridge.getDocumentDemoOtp(act.documentIds[0]);
      if (code) {
        otpInput.value = code;
        otpInput.setCustomValidity('');
        setFieldValidity(otpInput, true);
        showToast(`Демо SMS-код подставлен: ${code}`);
        otpInput.focus();
      }
    } catch (err: any) {
      showToast(err?.error?.message || err?.message || 'Не удалось получить SMS-код');
    }
  });

  otpForm.addEventListener('submit', async (e) => {
    e.preventDefault();
    stopSmsOtpListener();
    otpInput.setCustomValidity('');
    if (!validateForm(otpForm) || !state.pendingOtp) return;

    const act = state.pendingOtp;
    const code = otpInput.value.trim();
    const submitBtn = otpForm.querySelector<HTMLButtonElement>('button[type="submit"]');
    if (submitBtn) submitBtn.disabled = true;

    try {
      if (act.kind === 'intent') {
        const res = await bridge.confirmIntent(act.intentId, code);
        if (!res.ok) throw new Error(res.message || 'Неверный SMS-код.');
      } else if (act.kind === 'document') {
        await bridge.signDocument(act.documentId, 'OTP_SMS', code);
      } else if (act.kind === 'batch_docs') {
        for (const docId of act.documentIds) {
          await bridge.signDocument(docId, 'OTP_SMS', code);
        }
      }
      state.pendingOtp = null;
      dlgOtp.close('confirm');
      await act.onSuccess();
    } catch (err: any) {
      const msg = err?.error?.message || err?.message || 'Неверный код или недостаточно прав подписи.';
      otpInput.setCustomValidity(msg);
      setFieldValidity(otpInput, false);
      otpInput.focus();
      showToast(msg);
    } finally {
      if (submitBtn) submitBtn.disabled = false;
    }
  });

  /* ========================================================================
     SHARED ORGANIZATION SWITCHER
     ======================================================================== */
  const renderCompaniesDialog = () => {
    const active = state.org.profile;
    document.getElementById('company-list-body')!.innerHTML = SBBOL_PROFILES.map((prof) => {
      const isCurrent = prof.clientId === active.clientId && prof.role === active.role;
      return `
        <button type="button" class="prof-card ${isCurrent ? 'active' : ''}" data-pick-prof="${esc(prof.id)}">
          <div class="prof-top">
            <span class="prof-name-wrap">
              <span class="company-monogram prof-monogram">${esc(prof.monogram)}</span>
              <span class="prof-name">${esc(prof.displayName)}</span>
            </span>
            <span class="role-tag ${prof.canSign ? 'owner' : 'acc'}">${esc(prof.roleLabel)}</span>
          </div>
          <div class="prof-meta money">УНП ${esc(prof.unp)} · ${esc(prof.login)}</div>
          <div class="prof-sub">${esc(prof.subtitle)}</div>
        </button>
      `;
    }).join('');
  };

  document.getElementById('company-list-body')?.addEventListener('click', async (e) => {
    const b = (e.target as HTMLElement).closest<HTMLElement>('[data-pick-prof]');
    if (!b) return;
    const nextProf = SBBOL_PROFILES.find((p) => p.id === b.dataset['pickProf']);
    if (!nextProf) return;
    try {
      b.setAttribute('disabled', 'true');
      await performLogin(nextProf.login, 'Demo2026!', true);
      (document.getElementById('dlg-company') as HTMLDialogElement).close();
      showToast(`Активная организация: ${state.org.profile.displayName}`);
    } catch (err: any) {
      b.removeAttribute('disabled');
      showToast(err?.error?.message || err?.message || 'Ошибка переключения организации');
    }
  });

  /* ========================================================================
     AI CHAT MODULE INIT
     ======================================================================== */
  const ensureAiChat = () => {
    if (!aiChat) {
      aiChat = initSbbolAiChat({
        bridge,
        getOrg: () => state.org,
        onDataRefresh: refreshActiveOrgData,
        onOpenNavForm: (nav: UiNavigationAction) => {
          closeAllSubscreens();
          const p = nav.prefill || {};
          openPaymentForm(nav.screen || 'b2b_payment', {
            documentId: p['document_id'] ? Number(p['document_id']) : undefined,
            fromAccount: p['from_account'] || '',
            cp: p['recipient'] || '',
            unp: p['recipient_unp'] || '',
            iban: p['recipient_account'] || '',
            bic: p['bank_bic'] || '',
            bank: p['bank_name'] || '',
            amount: p['amount'] || '',
            purpose: p['purpose'] || ''
          });
        }
      });
    }
    return aiChat;
  };

  /* ========================================================================
     GLOBAL EVENT DELEGATION & PREVIEW MODE TOGGLE
     ======================================================================== */
  const onGlobalClick = (e: Event) => {
    const target = e.target as HTMLElement | null;
    if (!target) return;

    const navBtn = target.closest<HTMLElement>('.bottom-nav .nav-item');
    if (navBtn?.dataset['tab']) {
      switchTab(navBtn.dataset['tab']);
      return;
    }

    const backBtn = target.closest<HTMLElement>('[data-close-subscreen]');
    if (backBtn) {
      const sub = backBtn.closest<HTMLElement>('.subscreen');
      if (sub) sub.hidden = true;
      syncBottomNavVisibility();
      return;
    }

    const subBtn = target.closest<HTMLElement>('[data-subscreen]');
    if (subBtn?.dataset['subscreen']) {
      const id = subBtn.dataset['subscreen'];
      if (id === 'sub-account-settings') renderAccountSettings();
      if (id === 'sub-erip') renderErip();
      if (id === 'sub-letters') renderLetters();
      if (id === 'sub-cards') renderCards();
      if (id === 'sub-contractors') renderContractors();
      if (id === 'sub-statement') renderStatement();
      if (id === 'sub-ai-chat') {
        const chat = ensureAiChat();
        chat.syncOrg(false);
        requestAnimationFrame(() => chat.scrollBottom());
      }
      openSubscreen(id);
      return;
    }

    const dlgBtn = target.closest<HTMLElement>('[data-open-dialog]');
    if (dlgBtn?.dataset['openDialog']) {
      const id = dlgBtn.dataset['openDialog'];
      if (id === 'dlg-company') renderCompaniesDialog();
      if (id === 'dlg-ops-filter') {
        draftOpsPeriod = state.opsFilter.period;
        syncOpsFilterSheetUi();
      }
      if (id === 'dlg-stmt-period') {
        draftStmtPeriod = state.stmtPeriod;
        syncStmtPeriodSheetUi();
      }
      const dlg = document.getElementById(id) as HTMLDialogElement | null;
      if (dlg) dlg.showModal();
      return;
    }

    const reqBtn = target.closest<HTMLElement>('[data-open-req]');
    if (reqBtn?.dataset['openReq']) {
      openRequisites(reqBtn.dataset['openReq']);
      return;
    }

    const stmtBtn = target.closest<HTMLElement>('[data-open-stmt]');
    if (stmtBtn?.dataset['openStmt']) {
      state.activeReqAccId = stmtBtn.dataset['openStmt'];
      renderStatement();
      openSubscreen('sub-statement');
      return;
    }

    const payBtn = target.closest<HTMLElement>('[data-pay-kind]');
    if (payBtn?.dataset['payKind']) {
      openPaymentForm(payBtn.dataset['payKind']);
      return;
    }

    const prBtn = target.closest<HTMLElement>('[data-product-req]');
    if (prBtn?.dataset['productReq']) {
      openProductRequest(prBtn.dataset['productReq']);
      return;
    }

    const jumpBtn = target.closest<HTMLElement>('[data-jump-tab]');
    if (jumpBtn?.dataset['jumpTab']) {
      switchTab(jumpBtn.dataset['jumpTab']);
      return;
    }

    const copyBtn = target.closest<HTMLElement>('[data-copy]');
    if (copyBtn?.dataset['copy']) {
      copyText(copyBtn.dataset['copy'], copyBtn.dataset['copyLabel']);
      return;
    }

    const toastBtn = target.closest<HTMLElement>('[data-toast]');
    if (toastBtn?.dataset['toast']) {
      showToast(toastBtn.dataset['toast']);
      return;
    }

    const sw = target.closest<HTMLElement>('[data-toggle-switch]');
    if (sw) {
      const next = sw.getAttribute('aria-checked') !== 'true';
      sw.setAttribute('aria-checked', next ? 'true' : 'false');
    }
  };

  document.addEventListener('click', onGlobalClick);
  cleanups.push(() => document.removeEventListener('click', onGlobalClick));

  const btnMob = document.getElementById('btn-mode-mobile');
  const btnFull = document.getElementById('btn-mode-full');
  const onMob = () => {
    document.body.classList.remove('full-viewport');
    btnMob?.setAttribute('aria-pressed', 'true');
    btnFull?.setAttribute('aria-pressed', 'false');
  };
  const onFull = () => {
    document.body.classList.add('full-viewport');
    btnMob?.setAttribute('aria-pressed', 'false');
    btnFull?.setAttribute('aria-pressed', 'true');
  };
  btnMob?.addEventListener('click', onMob);
  btnFull?.addEventListener('click', onFull);
  cleanups.push(() => {
    btnMob?.removeEventListener('click', onMob);
    btnFull?.removeEventListener('click', onFull);
  });

  switchTab('scr-login');

  return () => {
    stopSmsOtpListener();
    aiChat?.destroy();
    for (const fn of cleanups) fn();
  };
}
