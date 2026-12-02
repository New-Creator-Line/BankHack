export type CalloutStep = 0 | 1 | 2

export interface CalloutItem {
  id: string
  step: CalloutStep
  label: string
  fontSize: number
  /** Pill center X in 1000x562 viewBox */
  x: number
  /** Pill center Y in 1000x562 viewBox */
  y: number
  /** Arrow tip X in 1000x562 viewBox */
  tx: number
  /** Arrow tip Y in 1000x562 viewBox */
  ty: number
  /** Optional quadratic Bezier curvature factor (default 0.14) */
  curve?: number
}

export const LANGFUSE_CALLOUTS: CalloutItem[] = [
  // State 0: Traces list
  {
    id: 's0-injection',
    step: 0,
    label: 'Атака на промпт → отсечена',
    fontSize: 8.2,
    x: 190,
    y: 516,
    tx: 455,
    ty: 152,
    curve: -0.18,
  },
  {
    id: 's0-audit',
    step: 0,
    label: 'Каждый диалог под аудитом',
    fontSize: 8.2,
    x: 810,
    y: 516,
    tx: 615,
    ty: 190,
    curve: 0.16,
  },

  // State 1: Trace detail
  {
    id: 's1-judge',
    step: 1,
    label: '2. Оценка судьи: 1.00 (норма)',
    fontSize: 8.2,
    x: 185,
    y: 276,
    tx: 182,
    ty: 122,
    curve: -0.32,
  },
  {
    id: 's1-tool',
    step: 1,
    label: '1. Инструмент: get_b2b_accounts_balances',
    fontSize: 8.2,
    x: 252,
    y: 472,
    tx: 128,
    ty: 175,
    curve: -0.28,
  },
  {
    id: 's1-iban',
    step: 1,
    label: '3. IBAN замаскирован в ответе',
    fontSize: 8.2,
    x: 805,
    y: 516,
    tx: 710,
    ty: 416,
    curve: -0.12,
  },

  // State 2: Zero-PII masked input trace
  {
    id: 's2-pii',
    step: 2,
    label: '1. Карта, тел. и счёт скрыты до LLM',
    fontSize: 8.2,
    x: 218,
    y: 262,
    tx: 455,
    ty: 276,
    curve: -0.06,
  },
  {
    id: 's2-policy',
    step: 2,
    label: '2. Запрос отсечён политикой',
    fontSize: 8.2,
    x: 175,
    y: 504,
    tx: 452,
    ty: 368,
    curve: -0.12,
  },
  {
    id: 's2-count',
    step: 2,
    label: '3. Скрыто данных: 3 · Судья 1.00',
    fontSize: 8.2,
    x: 765,
    y: 426,
    tx: 612,
    ty: 526,
    curve: 0.16,
  },
]

export function buildLeaderPath(item: Pick<CalloutItem, 'x' | 'y' | 'tx' | 'ty' | 'curve'>): string {
  const curve = item.curve ?? 0.14
  const mx = (item.x + item.tx) / 2
  const my = (item.y + item.ty) / 2
  const dx = item.tx - item.x
  const dy = item.ty - item.y
  const cx = Math.round(mx - dy * curve)
  const cy = Math.round(my + dx * curve)
  return `M ${item.x} ${item.y} Q ${cx} ${cy} ${item.tx} ${item.ty}`
}
