export interface SbbolProfileMeta {
  id: string;
  login: string;
  displayName: string;
  monogram: string;
  clientId: number;
  b2bClientId: number;
  unp: string;
  address: string;
  role: string;
  roleLabel: string;
  canSign: boolean;
  subtitle: string;
}

export interface SbbolAccount {
  id: string;
  accountRef: string;
  type: string;
  iban: string;
  maskedIban: string;
  balance: number;
  currency: string;
  favorite: boolean;
  visible: boolean;
  note: string;
}

export type SbbolDocStatusKey = 'for_signing' | 'draft' | 'in_processing' | 'signed' | 'completed' | 'rejected';

export interface SbbolDocument {
  id: string;
  documentId: number;
  num: string;
  date: string;
  shortDate: string;
  statusId: number;
  status: SbbolDocStatusKey;
  statusLabel: string;
  amount: number;
  cur: string;
  type: string;
  cp: string;
  cpStatus: string;
  unp: string;
  iban: string;
  bic: string;
  cpBank: string;
  fromIban: string;
  paySign: string;
  payCode: string;
  payQueue: string;
  purpose: string;
  rejectReason?: string;
  fav: boolean;
}

export interface SbbolOperation {
  id: string;
  accId: string;
  date: string;
  iso: string;
  daysAgo: number;
  title: string;
  unp: string;
  cpIban: string;
  sub: string;
  amount: number;
  cur: string;
  dir: 'in' | 'out';
}

export interface SbbolContractor {
  id: string;
  name: string;
  unp: string;
  iban: string;
  bic: string;
  bank: string;
}

export interface SbbolCard {
  id: string;
  name: string;
  masked: string;
  cur: string;
  limit: string;
  frozen: boolean;
  img: string;
}

export interface SbbolLetter {
  id: string;
  dir: 'in' | 'out';
  status: string;
  date: string;
  subject: string;
  preview: string;
  unread: boolean;
  fav: boolean;
}

export interface SbbolOrgState {
  profile: SbbolProfileMeta;
  accounts: SbbolAccount[];
  documents: SbbolDocument[];
  operations: SbbolOperation[];
  contractors: SbbolContractor[];
  cards: SbbolCard[];
  letters: SbbolLetter[];
}

export type PendingOtpAction =
  | { kind: 'intent'; intentId: string; description: string; onSuccess: () => Promise<void> | void }
  | { kind: 'document'; documentId: number; description: string; onSuccess: () => Promise<void> | void }
  | { kind: 'batch_docs'; documentIds: number[]; description: string; onSuccess: () => Promise<void> | void };

export interface SbbolAppState {
  isAuth: boolean;
  activeTab: string;
  org: SbbolOrgState;
  showAllSummaryCard: boolean;
  selectedMapId: string;
  mapFilter: 'all' | 'office' | 'atm' | 'info';
  rateMode: 'cashless' | 'cash' | 'nbrb';
  homeOpFilter: 'all' | 'in' | 'out';
  opsFilter: {
    period: string;
    amtFrom: string;
    amtTo: string;
    cpName: string;
    unp: string;
    cpAcc: string;
    purpose: string;
    dateFrom: string;
    dateTo: string;
  };
  docFilter: string;
  docSearch: string;
  docCurrency: string;
  docMultiSelect: boolean;
  docBatchIds: Set<number>;
  activeDocId: number | null;
  activeReqAccId: string | null;
  stmtPeriod: string;
  stmtDateFrom: string;
  stmtDateTo: string;
  letterDir: 'in' | 'out';
  pendingOtp: PendingOtpAction | null;
}

export const RES_BASE = '/assets/sbbol/res';

export const SBBOL_PROFILES: SbbolProfileMeta[] = [
  {
    id: 'ip_smirnov',
    login: '+375 (29) 100-00-01',
    displayName: 'ИП Смирнов А.С.',
    monogram: 'ИС',
    clientId: 100001,
    b2bClientId: 2000000020,
    unp: '791006979',
    address: 'г. Минск, ул. Немига, д. 12, оф. 4',
    role: 'IP_Owner',
    roleLabel: 'Руководитель',
    canSign: true,
    subtitle: 'Основной бизнес-профиль ИП · счета и карты'
  },
  {
    id: 'ip_vasin',
    login: 'vasin@ip.by',
    displayName: 'ИП Васин А.С.',
    monogram: 'ВА',
    clientId: 2000000020,
    b2bClientId: 2000000020,
    unp: '791006979',
    address: 'г. Минск, ул. Немига, д. 12, оф. 4',
    role: 'Owner',
    roleLabel: 'Руководитель',
    canSign: true,
    subtitle: 'B2B-профиль ИП · расчёты и документы'
  },
  {
    id: 'neftehim_dir',
    login: 'director@neftehim.by',
    displayName: 'ОАО «Нефтехим»',
    monogram: 'НХ',
    clientId: 2000000030,
    b2bClientId: 2000000030,
    unp: '776504749',
    address: 'г. Новополоцк, ул. Промышленная, д. 2',
    role: 'Owner',
    roleLabel: 'Руководитель',
    canSign: true,
    subtitle: 'Корпоративный профиль · право 1-й подписи'
  },
  {
    id: 'neftehim_acc',
    login: 'accountant@neftehim.by',
    displayName: 'ОАО «Нефтехим»',
    monogram: 'НХ',
    clientId: 2000000030,
    b2bClientId: 2000000030,
    unp: '776504749',
    address: 'г. Новополоцк, ул. Промышленная, д. 2',
    role: 'Accountant',
    roleLabel: 'Бухгалтер (без 1-й подписи)',
    canSign: false,
    subtitle: 'Ролевое ограничение · только черновики'
  },
  {
    id: 'neftehim_cfo',
    login: 'cfo@neftehim.by',
    displayName: 'ОАО «Нефтехим»',
    monogram: 'НХ',
    clientId: 2000000030,
    b2bClientId: 2000000030,
    unp: '776504749',
    address: 'г. Новополоцк, ул. Промышленная, д. 2',
    role: 'SecondSigner',
    roleLabel: 'Фин. директор (2-я подпись)',
    canSign: true,
    subtitle: 'Корпоративный профиль · вторая подпись'
  },
  {
    id: 'ip_bely',
    login: 'bely@ip.by',
    displayName: 'ИП Белый А.А.',
    monogram: 'БА',
    clientId: 2000000022,
    b2bClientId: 2000000022,
    unp: '915081561',
    address: 'г. Брест, ул. Советская, д. 45',
    role: 'Owner',
    roleLabel: 'Руководитель',
    canSign: true,
    subtitle: 'Низкий остаток · контроль ликвидности'
  },
  {
    id: 'ip_hmury',
    login: 'hmury@ip.by',
    displayName: 'ИП Хмурый В.А.',
    monogram: 'ХВ',
    clientId: 2000000023,
    b2bClientId: 2000000023,
    unp: '915054588',
    address: 'г. Гродно, ул. Ожешко, д. 8',
    role: 'Owner',
    roleLabel: 'Руководитель',
    canSign: true,
    subtitle: 'Пустой реестр документов'
  },
  {
    id: 'ip_krasnov',
    login: 'krasnov@ip.by',
    displayName: 'ИП Краснов С.И.',
    monogram: 'КС',
    clientId: 2000000024,
    b2bClientId: 2000000024,
    unp: '922117914',
    address: 'г. Витебск, ул. Ленина, д. 26',
    role: 'Owner',
    roleLabel: 'Руководитель',
    canSign: true,
    subtitle: 'Новый клиент · без открытых счетов'
  }
];

export const PERIOD_LABELS: Record<string, string> = {
  all: 'За всё время',
  today: 'Сегодня',
  yesterday: 'Вчера',
  today_yesterday: 'Сегодня и вчера',
  week: 'Неделя',
  month: 'Месяц',
  three_months: 'Три месяца',
  custom: 'Выбранный период'
};

export const DOC_STATUS_META: Record<SbbolDocStatusKey, { label: string; dotColor: string }> = {
  for_signing: { label: 'На подпись', dotColor: '#b45309' },
  draft: { label: 'Черновик', dotColor: '#596068' },
  in_processing: { label: 'В обработке', dotColor: '#005e7f' },
  signed: { label: 'Подписан', dotColor: '#0e7683' },
  completed: { label: 'Исполнен', dotColor: '#0b7a43' },
  rejected: { label: 'Отклонён', dotColor: '#c41e3a' }
};

export const PAY_TITLES: Record<string, string> = {
  rb: 'Платёж внутри РБ',
  own: 'Между своими счетами',
  instant: 'Мгновенный платёж 24/7',
  fx: 'Валютный перевод SWIFT',
  fx_exchange: 'Покупка / продажа валюты',
  rub_rf: 'Платёж в РФ (RUB)',
  salary: 'Зарплатный реестр',
  ie_income: 'Личный доход ИП',
  card_topup: 'Пополнение карты',
  erip: 'Оплата услуги ЕРИП',
  transfer_card: 'Перевод на карту',
  transfer_phone: 'Перевод по номеру телефона',
  erip_payment: 'Оплата в ЕРИП',
  b2b_payment: 'Платёжное поручение'
};

export const RATES_DATA = {
  cashless: [
    { code: 'USD', name: 'Доллар США', buy: '3.2950', sell: '3.3210', delta: '+0.008', up: true, img: `${RES_BASE}/drawable/img_40_curr_usd.png` },
    { code: 'EUR', name: 'Евро', buy: '3.4820', sell: '3.5150', delta: '-0.012', up: false, img: `${RES_BASE}/drawable/img_40_curr_eur.png` },
    { code: 'RUB', name: '100 Рос. рублей', buy: '3.3400', sell: '3.3720', delta: '+0.015', up: true, img: `${RES_BASE}/drawable/img_40_curr_rub.png` },
    { code: 'CNY', name: '10 Кит. юаней', buy: '4.5200', sell: '4.5850', delta: '+0.004', up: true, img: `${RES_BASE}/drawable/img_40_curr_cny.png` }
  ],
  cash: [
    { code: 'USD', name: 'Доллар США', buy: '3.2850', sell: '3.3300', delta: '+0.008', up: true, img: `${RES_BASE}/drawable/img_40_curr_usd.png` },
    { code: 'EUR', name: 'Евро', buy: '3.4700', sell: '3.5250', delta: '-0.012', up: false, img: `${RES_BASE}/drawable/img_40_curr_eur.png` },
    { code: 'RUB', name: '100 Рос. рублей', buy: '3.3200', sell: '3.3850', delta: '+0.015', up: true, img: `${RES_BASE}/drawable/img_40_curr_rub.png` },
    { code: 'CNY', name: '10 Кит. юаней', buy: '4.4900', sell: '4.6100', delta: '+0.004', up: true, img: `${RES_BASE}/drawable/img_40_curr_cny.png` }
  ],
  nbrb: [
    { code: 'USD', name: 'Доллар США', buy: '3.3084', sell: '3.3084', delta: '+0.004', up: true, img: `${RES_BASE}/drawable/img_40_curr_usd.png` },
    { code: 'EUR', name: 'Евро', buy: '3.4962', sell: '3.4962', delta: '-0.009', up: false, img: `${RES_BASE}/drawable/img_40_curr_eur.png` },
    { code: 'RUB', name: '100 Рос. рублей', buy: '3.3560', sell: '3.3560', delta: '+0.011', up: true, img: `${RES_BASE}/drawable/img_40_curr_rub.png` },
    { code: 'CNY', name: '10 Кит. юаней', buy: '4.5520', sell: '4.5520', delta: '+0.002', up: true, img: `${RES_BASE}/drawable/img_40_curr_cny.png` }
  ]
};

export const MAP_POINTS = [
  { id: 'm1', type: 'office', title: 'ОАО «Сбер Банк» — ЦБУ №701', addr: 'пр-т Независимости, 32А', hours: 'Пн–Пт 09:00–19:00', x: 54, y: 42 },
  { id: 'm2', type: 'office', title: 'Бизнес-центр на Кальварийской', addr: 'ул. Кальварийская, 21', hours: 'Пн–Пт 09:00–18:00', x: 32, y: 46 },
  { id: 'm3', type: 'atm', title: 'Банкомат (ТЦ Столица)', addr: 'пр-т Независимости, 3-2', hours: 'Круглосуточно 24/7', x: 46, y: 58 },
  { id: 'm4', type: 'info', title: 'Инфокиоск (ст. м. Немига)', addr: 'ул. Немига, 12', hours: '06:00–00:30', x: 40, y: 34 },
  { id: 'm5', type: 'atm', title: 'Банкомат (ТРЦ Dana Mall)', addr: 'ул. Петра Мстиславца, 11', hours: '09:00–22:00', x: 76, y: 28 }
];

export const ERIP_CATEGORIES = [
  { code: '4312', name: 'Коммунальные платежи', hint: 'Электроэнергия, вода, ЖКУ' },
  { code: '4428', name: 'Интернет, ТВ, телефония', hint: 'Белтелеком, А1, МТС, life:)' },
  { code: '4501', name: 'Налоги (ИМНС РБ)', hint: 'Подоходный налог, УСН, земельный' },
  { code: '4520', name: 'ФСЗН (Страховые взносы)', hint: 'Уплата взносов ИП и работодателей' },
  { code: '4610', name: 'Таможенные платежи (ГТК)', hint: 'Пошлины и сборы' },
  { code: '4705', name: 'Банковские и финансовые услуги', hint: 'Погашение кредитов и комиссий' },
  { code: '4880', name: 'Образование и госпошлины', hint: 'Суды, ЗАГС, ГАИ, БТИ' }
];

export const TOOL_LABELS: Record<string, string> = {
  search_erip_tree: 'Ищу в дереве ЕРИП',
  pay_erip: 'Подготавливаю оплату ЕРИП',
  get_client_documents: 'Проверяю платёжные документы',
  get_document_details: 'Открываю реквизиты документа',
  get_b2b_accounts_balances: 'Проверяю остатки по счетам',
  get_incoming_payments: 'Проверяю входящие поступления',
  get_account_restrictions: 'Проверяю ограничения по счетам',
  search_b2b_counterparties: 'Ищу контрагента в справочнике',
  check_counterparty_risk: 'Проверяю контрагента на риски',
  get_bank_correspondence: 'Проверяю переписку с банком',
  send_bank_correspondence: 'Подготавливаю обращение в банк',
  create_payment_document: 'Подготавливаю черновик платежа',
  fill_payment_document: 'Заполняю реквизиты черновика',
  prepare_document_sign: 'Проверяю документ перед подписанием',
  reject_or_recall_document: 'Готовлю отзыв или отклонение документа',
  toggle_document_favorite: 'Обновляю избранные документы',
  apply_business_product: 'Оформляю заявление на банковский продукт',
  forecast_cashflow: 'Рассчитываю финансовый прогноз',
  explain_last_decision: 'Подготавливаю пояснение ответа',
  resolve_user_products: 'Ищу ваши счета и карты',
  resolve_transaction: 'Ищу нужную операцию',
  ask_user_choice: 'Подготавливаю варианты для выбора',
  get_accounts: 'Проверяю ваши счета',
  get_cards: 'Проверяю ваши карты',
  get_transactions: 'Ищу операции в истории',
  get_spending_analytics: 'Анализирую расходы',
  find_counterparty: 'Ищу контрагента',
  calculate_tax_usn: 'Рассчитываю налог УСН',
  transfer_own_accounts: 'Готовлю перевод между счетами',
  transfer_p2p: 'Готовлю перевод по карте или телефону',
  transfer_counterparty: 'Готовлю платёж контрагенту',
  exchange_currency: 'Рассчитываю обмен валюты',
  manage_autopayment: 'Настраиваю автоплатёж ЕРИП',
  get_account_details: 'Получаю реквизиты счёта',
  order_certificate: 'Готовлю справку или выписку',
  get_transaction_receipt: 'Формирую квитанцию об операции',
  search_transactions: 'Ищу операции в истории',
  pay_budget_tax: 'Готовлю платёж в бюджет (ИМНС/ФСЗН)',
  recall_payment_order: 'Готовлю отзыв платёжного поручения',
  transfer_ie_personal_income: 'Готовлю перевод личного дохода',
  open_operation_screen: 'Открываю форму платежа'
};

export const ICONS = {
  back: `<svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M9.862,6L4,12M4,12L9.862,18M4,12L21,12"/></svg>`,
  eyeShow: `<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#0e7683" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M2 12s3.6-7 10-7 10 7 10 7-3.6 7-10 7-10-7-10-7Z"/><circle cx="12" cy="12" r="3"/></svg>`,
  eyeHide: `<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#6f7a85" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M17.94 17.94A10.07 10.07 0 0 1 12 19c-6.4 0-10-7-10-7a18.45 18.45 0 0 1 5.06-5.94"/><path d="M9.9 4.24A9.12 9.12 0 0 1 12 4c6.4 0 10 7 10 7a18.5 18.5 0 0 1-2.16 3.19"/><path d="M14.12 14.12a3 3 0 1 1-4.24-4.24"/><line x1="2" y1="2" x2="22" y2="22"/></svg>`,
  copy16: `<svg width="14" height="14" viewBox="0 0 16 16" fill="currentColor" aria-hidden="true"><path d="M6.546,4.4C6.722,4.4 6.891,4.436 7.048,4.501C7.262,4.589 7.45,4.732 7.587,4.92L8.725,6.493C8.87,6.693 8.947,6.93 8.947,7.173V12.8C8.947,13.463 8.382,14 7.684,14H3.263C2.566,14 2,13.463 2,12.8V5.6C2,4.937 2.566,4.4 3.263,4.4H6.546Z"/><path d="M11.599,2C12.015,2 12.404,2.195 12.639,2.52L13.778,4.093C13.923,4.293 14,4.53 14,4.773V10.4C14,11.063 13.434,11.6 12.737,11.6H9.895V7.173C9.895,6.748 9.759,6.333 9.506,5.983L8.368,4.411C8.053,3.976 7.582,3.675 7.053,3.556V3.2C7.053,2.537 7.618,2 8.316,2H11.599Z"/></svg>`,
  starEmpty: `<svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="#8c959f" stroke-width="1.8" aria-hidden="true"><path d="M7.329,15.097L5.854,20.262C5.728,20.701 6.208,21.064 6.597,20.825L11.476,17.823C11.797,17.625 12.203,17.625 12.524,17.823L17.403,20.825C17.792,21.064 18.272,20.701 18.146,20.262L16.671,15.097C16.566,14.731 16.678,14.338 16.959,14.082L21.043,10.37C21.381,10.063 21.164,9.5 20.707,9.5H15.659C15.259,9.5 14.898,9.262 14.74,8.894L12.502,3.671C12.323,3.253 11.724,3.272 11.571,3.7L9.737,8.836C9.595,9.234 9.218,9.5 8.795,9.5H3.293C2.836,9 2.619,10.063 2.957,10.37L7.041,14.082C7.322,14.338 7.434,14.731 7.329,15.097Z"/></svg>`,
  starFilled: `<svg width="20" height="20" viewBox="0 0 24 24" fill="#d97706" aria-hidden="true"><path d="M7.329,14.597L5.854,19.762C5.728,20.201 6.208,20.564 6.597,20.325L11.476,17.323C11.797,17.125 12.203,17.125 12.524,17.323L17.403,20.325C17.792,20.564 18.272,20.201 18.146,19.762L16.671,14.597C16.566,14.231 16.678,13.838 16.959,13.582L21.043,9.87C21.381,9.563 21.164,9 20.707,9H15.659C15.259,9 14.898,8.762 14.74,8.394L12.502,3.171C12.323,2.753 11.724,2.772 11.571,3.2L9.737,8.336C9.595,8.734 9.218,9 8.795,9H3.293C2.836,9 2.619,9.563 2.957,9.87L7.041,13.582C7.322,13.838 7.434,14.231 7.329,14.597Z"/></svg>`,
  shareWhite: `<svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="#ffffff" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7.5,8H6C4.895,8 4,8.895 4,10V19C4,20.105 4.895,21 6,21H18C19.105,21 20,20.105 20,19V10C20,8.895 19.105,8 18,8H16.5"/><path d="M12,16.5V2.5M12,2.5L9,4.5H15L12,2.5Z"/></svg>`,
  stmtWhite: `<svg width="20" height="20" viewBox="0 0 24 24" fill="#ffffff" aria-hidden="true"><path d="M15 5h3c1.1 0 2 0.9 2 2v13c0 1.1-0.9 2-2 2H6c-1.1 0-2-0.9-2-2V7c0-1.1 0.9-2 2-2h3c0-1.66 1.34-3 3-3s3 1.34 3 3Zm-2 0c0 0.55-0.45 1-1 1s-1-0.45-1-1 0.45-1 1-1 1 0.45 1 1ZM6.5 9C6.22 9 6 9.22 6 9.5v1C6 10.78 6.22 11 6.5 11h11c0.28 0 0.5-0.22 0.5-0.5v-1C18 9.22 17.78 9 17.5 9h-11ZM6 13.5C6 13.22 6.22 13 6.5 13h8c0.28 0 0.5 0.22 0.5 0.5v1c0 0.28-0.22 0.5-0.5 0.5h-8C6.22 15 6 14.78 6 14.5v-1ZM6.5 17C6.22 17 6 17.22 6 17.5v1C6 18.78 6.22 19 6.5 19h4c0.28 0 0.5-0.22 0.5-0.5v-1c0-0.28-0.22-0.5-0.5-0.5h-4Z"/></svg>`,
  payWhite: `<svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="#ffffff" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M5 12h14"/><path d="m13 6 6 6-6 6"/></svg>`,
  topupWhite: `<svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="#ffffff" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 5v14"/><path d="M5 12h14"/></svg>`,
  infoBlue: `<svg width="18" height="18" viewBox="0 0 24 24" style="flex-shrink:0;margin-top:1px" aria-hidden="true"><circle cx="12" cy="12" r="10" fill="currentColor"/><rect x="11" y="10" width="2" height="7" rx="1" fill="#ffffff"/><circle cx="12" cy="7" r="1.2" fill="#ffffff"/></svg>`,
  up: `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m18 15-6-6-6 6"/></svg>`,
  down: `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m6 9 6 6 6-6"/></svg>`
};

export function esc(s: unknown): string {
  const map: Record<string, string> = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
  return String(s ?? '').replace(/[&<>"']/g, (m) => map[m]);
}

export function fmtNum(n: unknown, dec = 2): string {
  const fixed = Number(n || 0).toFixed(dec);
  const parts = fixed.split('.');
  const intPart = parts[0].replace(/\B(?=(\d{3})+(?!\d))/g, ' ');
  return parts[1] !== undefined ? `${intPart},${parts[1]}` : intPart;
}

export function fmtMoney(n: unknown, cur = 'BYN'): string {
  return `${fmtNum(n, 2)} ${cur}`;
}

export function fmtSignedMoney(n: unknown, dir: 'in' | 'out', cur = 'BYN'): string {
  return `${dir === 'in' ? '+' : '\u2212'}${fmtNum(Math.abs(Number(n || 0)), 2)} ${cur}`;
}

export function fmtRateNum(s: unknown): string {
  return String(s || '').replace('.', ',');
}

export function fmtDelta(s: unknown): string {
  return String(s || '').replace('.', ',').replace(/^-/, '\u2212');
}

export function normalizeIbanDisplay(iban: unknown): string {
  const raw = String(iban || '').trim();
  if (!raw || raw.includes('•') || raw.includes('*')) return raw;
  const compact = raw.replace(/\s+/g, '');
  if (/^[A-Z]{2}\d{2}[A-Z0-9]{10,30}$/.test(compact)) {
    return compact.replace(/(.{4})/g, '$1 ').trim();
  }
  return raw;
}

export function fmtMaskIban(iban: unknown): string {
  const clean = String(iban || '').replace(/\s+/g, '');
  if (clean.length < 10) return clean;
  return `${clean.slice(0, 4)} •• ${clean.slice(-4)}`;
}

export function mapB2bStatusId(statusId: number): SbbolDocStatusKey {
  if (statusId === 17000) return 'draft';
  if (statusId === 17010 || statusId === 17015) return 'for_signing';
  if (statusId === 17020) return 'in_processing';
  if (statusId === 17041) return 'completed';
  if (statusId === 17050 || statusId === 17060) return 'rejected';
  return 'draft';
}

/* ========================================================================
   VALIDATION, ARIA & DIALOG POLYFILL HELPERS
   ======================================================================== */
const dirtyFields = new WeakMap<HTMLElement, { i: boolean; b: boolean }>();
let announcerEl: HTMLElement | null = null;
let announceTimer: ReturnType<typeof setTimeout> | undefined;

function ensureAnnouncer(): HTMLElement {
  if (!announcerEl) {
    announcerEl = document.createElement('div');
    announcerEl.setAttribute('aria-live', 'polite');
    announcerEl.classList.add('visually-hidden');
    document.body.append(announcerEl);
  }
  return announcerEl;
}

function linkError(el: HTMLElement, shown: boolean): void {
  const errorId = el.dataset['error'];
  if (!errorId) return;
  const ids = (el.getAttribute('aria-describedby') || '').split(/\s+/).filter((id) => id && id !== errorId);
  if (shown) ids.push(errorId);
  if (ids.length) el.setAttribute('aria-describedby', ids.join(' '));
  else el.removeAttribute('aria-describedby');
}

export function syncAria(el: HTMLElement | null, announce = false): void {
  if (!el || !el.matches?.('input, select, textarea')) return;
  const invalid =
    el.classList.contains('is-invalid') ||
    el.classList.contains('user-invalid-fallback') ||
    (typeof CSS !== 'undefined' && CSS.supports?.('selector(:user-invalid)') && el.matches(':user-invalid'));
  el.setAttribute('aria-invalid', invalid ? 'true' : 'false');
  linkError(el, invalid);
  if (invalid && announce && el.dataset['error']) {
    const errEl = document.getElementById(el.dataset['error']);
    if (errEl) {
      const live = ensureAnnouncer();
      clearTimeout(announceTimer);
      live.textContent = '';
      announceTimer = setTimeout(() => {
        live.textContent = errEl.textContent?.trim() || '';
      }, 350);
    }
  }
}

export function setFieldValidity(el: HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement, valid: boolean): void {
  el.classList.toggle('is-invalid', !valid);
  el.classList.toggle('user-invalid-fallback', !valid);
  el.classList.toggle('user-valid-fallback', valid);
  syncAria(el, !valid);
}

export function validateForm(form: HTMLFormElement): boolean {
  const fields = Array.from(form.querySelectorAll<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>('input, select, textarea')).filter(
    (el) => !el.disabled && el.offsetParent !== null
  );
  let firstInvalid: HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement | null = null;
  for (const el of fields) {
    const ok = el.checkValidity();
    setFieldValidity(el, ok);
    if (!ok && !firstInvalid) firstInvalid = el;
  }
  if (firstInvalid) {
    firstInvalid.focus();
    syncAria(firstInvalid, true);
    return false;
  }
  return true;
}

export function initPolyfillsAndValidation(): () => void {
  const cleanups: (() => void)[] = [];

  if (!('closedBy' in HTMLDialogElement.prototype)) {
    const outside = (e: PointerEvent, dialog: HTMLDialogElement) => {
      const r = dialog.getBoundingClientRect();
      return e.clientX < r.left || e.clientX > r.right || e.clientY < r.top || e.clientY > r.bottom;
    };
    for (const dialog of Array.from(document.querySelectorAll<HTMLDialogElement>('dialog[closedby="any"]'))) {
      let pressedOutside = false;
      const onDown = (e: PointerEvent) => {
        pressedOutside = outside(e, dialog);
      };
      const onUp = (e: PointerEvent) => {
        if (pressedOutside && outside(e, dialog)) dialog.close();
      };
      dialog.addEventListener('pointerdown', onDown);
      dialog.addEventListener('pointerup', onUp);
      cleanups.push(() => {
        dialog.removeEventListener('pointerdown', onDown);
        dialog.removeEventListener('pointerup', onUp);
      });
    }
  }

  if (!('commandForElement' in HTMLButtonElement.prototype)) {
    const onCmdClick = (e: Event) => {
      const btn = (e.target as HTMLElement | null)?.closest<HTMLButtonElement>('button[command="close"][commandfor]');
      if (btn) {
        const targetId = btn.getAttribute('commandfor');
        const dlg = targetId ? (document.getElementById(targetId) as HTMLDialogElement | null) : null;
        if (dlg?.open) dlg.close();
      }
    };
    document.addEventListener('click', onCmdClick);
    cleanups.push(() => document.removeEventListener('click', onCmdClick));
  }

  for (const dlg of Array.from(document.querySelectorAll<HTMLDialogElement>('dialog'))) {
    const onClose = () => {
      dlg.returnValue = '';
    };
    dlg.addEventListener('close', onClose);
    cleanups.push(() => dlg.removeEventListener('close', onClose));
  }

  const onBlur = (e: Event) => {
    const el = e.target as HTMLInputElement | null;
    if (!el || typeof el.checkValidity !== 'function') return;
    const st = dirtyFields.get(el) || { i: false, b: false };
    st.b = true;
    dirtyFields.set(el, st);
    if (st.i || el.classList.contains('is-invalid')) setFieldValidity(el, el.validity.valid);
  };
  const onInput = (e: Event) => {
    const el = e.target as HTMLInputElement | null;
    if (!el || typeof el.checkValidity !== 'function') return;
    const st = dirtyFields.get(el) || { i: false, b: false };
    st.i = true;
    dirtyFields.set(el, st);
    if (st.b || el.classList.contains('is-invalid')) setFieldValidity(el, el.validity.valid);
  };
  const onKeydown = (e: KeyboardEvent) => {
    const tab = (e.target as HTMLElement | null)?.closest<HTMLElement>('[role="tablist"] [role="tab"]');
    if (!tab) return;
    const list = tab.closest('[role="tablist"]');
    if (!list) return;
    const tabs = Array.from(list.querySelectorAll<HTMLButtonElement>('[role="tab"]')).filter((t) => !t.disabled);
    const idx = tabs.indexOf(tab as HTMLButtonElement);
    if (idx < 0) return;
    let nextIdx = -1;
    if (e.key === 'ArrowRight') nextIdx = (idx + 1) % tabs.length;
    else if (e.key === 'ArrowLeft') nextIdx = (idx - 1 + tabs.length) % tabs.length;
    else if (e.key === 'Home') nextIdx = 0;
    else if (e.key === 'End') nextIdx = tabs.length - 1;
    if (nextIdx >= 0) {
      e.preventDefault();
      tabs[nextIdx].focus();
      tabs[nextIdx].click();
    }
  };

  document.addEventListener('blur', onBlur, true);
  document.addEventListener('input', onInput);
  document.addEventListener('keydown', onKeydown);
  cleanups.push(() => {
    document.removeEventListener('blur', onBlur, true);
    document.removeEventListener('input', onInput);
    document.removeEventListener('keydown', onKeydown);
  });

  return () => {
    for (const fn of cleanups) fn();
  };
}
