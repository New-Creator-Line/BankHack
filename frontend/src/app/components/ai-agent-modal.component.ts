import { Component, ElementRef, EventEmitter, Input, OnDestroy, OnInit, Output, ViewChild, ViewEncapsulation, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { Subscription } from 'rxjs';
import {
  AccountRequisitesCard,
  BankApiService,
  ConfirmationActionCard,
  DocumentActionKey,
  DocumentSliderGroup,
  DocumentSliderItem,
  ExecutionStepDto,
  QuickReplyGroup,
  QuickReplyOption,
  StatementCard,
  UiNavigationAction
} from '../services/bank-api.service';
import { DocumentDetailSheetComponent } from './document-detail-sheet.component';
import { renderChatMarkdown } from '../utils/markdown.util';

export interface ChatBubble {
  flowId?: string;
  role: 'user' | 'assistant';
  text: string;
  imageUrl?: string;
  ocrBadge?: string;
  html?: SafeHtml;
  steps?: ExecutionStepDto[];
  card?: ConfirmationActionCard | null;
  nav?: UiNavigationAction | null;
  quickReplies?: QuickReplyGroup[] | null;
  documentSliders?: DocumentSliderGroup[] | null;
  requisitesCards?: AccountRequisitesCard[] | null;
  statementCards?: StatementCard[] | null;
  selectedSlots?: Record<string, QuickReplyOption>;
  quickRepliesSubmitted?: boolean;
  confirming?: boolean;
  confirmState?: 'pending' | 'confirmed' | 'cancelled' | 'error';
  confirmMessage?: string;
}

@Component({
  selector: 'app-ai-agent-modal',
  standalone: true,
  imports: [CommonModule, FormsModule, DocumentDetailSheetComponent],
  templateUrl: './ai-agent-modal.component.html',
  styleUrl: './ai-agent-modal.component.scss',
  encapsulation: ViewEncapsulation.None
})
export class AiAgentModalComponent implements OnInit, OnDestroy {
  readonly api = inject(BankApiService);
  private readonly sanitizer = inject(DomSanitizer);
  private intentSub?: Subscription;
  private docSub?: Subscription;

  get canSign(): boolean {
    return ['IP_Owner', 'Owner', 'Director', 'SecondSigner'].includes(this.api.clientRole);
  }

  readonly docFilterPills: { key: DocumentSliderGroup['active_filter']; label: string }[] = [
    { key: 'all', label: 'Все' },
    { key: 'pending_sign', label: 'На подпись' },
    { key: 'draft', label: 'Черновики' },
    { key: 'in_progress', label: 'В обработке' },
    { key: 'executed', label: 'Исполненные' },
    { key: 'favorites', label: 'Избранные' },
    { key: 'rejected', label: 'Отклоненные' }
  ];

  readonly b2bProfiles = [
    { login: 'vasin@ip.by', label: 'ИП Васин · Владелец' },
    { login: 'bely@ip.by', label: 'ИП Белый · Дефицит 18 BYN' },
    { login: 'hmury@ip.by', label: 'ИП Хмурый · Пустой поиск' },
    { login: 'krasnov@ip.by', label: 'ИП Краснов · Нет счетов' },
    { login: 'director@neftehim.by', label: 'ОАО НЕФТЕХИМ · Директор' },
    { login: 'accountant@neftehim.by', label: 'ОАО НЕФТЕХИМ · Бухгалтер' },
    { login: 'cfo@neftehim.by', label: 'ОАО НЕФТЕХИМ · Фин. дир.' }
  ];
  selectedProfileLogin = '';
  selectedDocument: DocumentSliderItem | null = null;

  @ViewChild('chatFeed') private chatFeedRef?: ElementRef<HTMLElement>;

  @Input() initialPrompt = '';
  @Output() close = new EventEmitter<void>();
  @Output() bankStateUpdated = new EventEmitter<void>();
  @Output() confirmationRequested = new EventEmitter<ConfirmationActionCard>();
  @Output() navigationRequested = new EventEmitter<UiNavigationAction>();

  inputText = '';
  loading = false;
  ocrRunning = false;
  loadingStatus = '';
  messages: ChatBubble[] = [
    {
      role: 'assistant',
      text: 'Здравствуйте! Я AI-ассистент СберБизнес Беларусь для ИП и компаний. Помогу проверить остатки и ограничения по счетам (АИС ИДО, ИМНС), отследить входящие поступления, найти и повторить платежи, подготовить документы на подпись и оплаты ЕРИП, проверить контрагента на риски, поработать с перепиской от банка, заказать PDF-справки, подключить бизнес-продукты и составить финансовый прогноз с объяснением решения.'
    }
  ];

  ngOnInit(): void {
    this.intentSub = this.api.intentResolved$.subscribe((ev) => {
      for (const m of this.messages) {
        const matchByIntent = ev.intentId && m.card?.intent_id === ev.intentId;
        const matchByFlow = ev.flowId && m.flowId === ev.flowId;
        if (matchByIntent || matchByFlow) {
          if (ev.card) m.card = ev.card;
          m.confirmState = ev.state;
          m.confirmMessage = ev.message;
          m.confirming = false;
          this.scrollToBottom();
        }
      }
    });

    this.docSub = this.api.documentUpdated$.subscribe((ev) => {
      for (const m of this.messages) {
        if (!m.documentSliders) continue;
        for (const grp of m.documentSliders) {
          for (let i = 0; i < grp.documents.length; i++) {
            const doc = grp.documents[i];
            if (doc.document_id !== ev.documentId) continue;
            const updated: DocumentSliderItem = {
              ...doc,
              status_id: ev.statusId,
              status_name: ev.statusName,
              status_color: ev.statusColor,
              filter_bucket: this.mapBucket(ev.statusId),
              is_favorite: ev.isFavorite,
              business_description: ev.businessDescription ?? doc.business_description,
              amount: ev.amount ?? doc.amount,
              purpose: ev.purpose ?? doc.purpose,
              allowed_actions: this.computeAllowedActions(ev.statusId)
            };
            grp.documents[i] = updated;
            if (this.selectedDocument?.document_id === ev.documentId) {
              this.selectedDocument = updated;
            }
          }
          grp.total_count = this.getFilteredDocs(grp).length;
        }
      }
      if (ev.action === 'sign') {
        const refPart = ev.docReference ? ` (${ev.docReference})` : '';
        this.messages.push({
          role: 'assistant',
          text: `Документ № ${ev.documentId} переведён в статус «${ev.statusName}»${refPart}.`
        });
        this.scrollToBottom();
      }
    });

    if (this.initialPrompt.trim()) {
      this.inputText = this.initialPrompt.trim();
      this.send();
    }
  }

  ngOnDestroy(): void {
    this.intentSub?.unsubscribe();
    this.docSub?.unsubscribe();
  }

  private scrollToBottom(): void {
    requestAnimationFrame(() => {
      const el = this.chatFeedRef?.nativeElement;
      if (el) {
        el.scrollTop = el.scrollHeight;
      }
    });
  }

  send(): void {
    const text = this.inputText.trim();
    if (!text || this.loading || this.ocrRunning) return;

    this.messages.push({ role: 'user', text });
    this.inputText = '';
    this.sendPromptToAgent(text);
  }

  async onPhotoSelected(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file || this.loading || this.ocrRunning) return;

    const caption = this.inputText.trim();
    this.inputText = '';

    const imageUrl = await new Promise<string>((resolve) => {
      const reader = new FileReader();
      reader.onload = () => resolve(String(reader.result || ''));
      reader.onerror = () => resolve('');
      reader.readAsDataURL(file);
    });

    this.messages.push({
      role: 'user',
      text: caption || 'Фото дерева ЕРИП / квитанции',
      imageUrl,
      ocrBadge: 'Локальный OCR · Zero-PII'
    });
    this.ocrRunning = true;
    this.loadingStatus = 'Распознаю текст на фото (Zero-PII)...';
    this.scrollToBottom();

    try {
      const tesseractMod: any = await import('tesseract.js');
      const createWorker = tesseractMod.createWorker || tesseractMod.default?.createWorker;
      if (typeof createWorker !== 'function') {
        throw new Error('Модуль OCR (createWorker) не загружен.');
      }
      const worker = await createWorker('rus+eng', 1, {
        workerPath: '/assets/tesseract/worker.min.js',
        corePath: '/assets/tesseract',
        langPath: '/assets/tesseract/lang',
        workerBlobURL: false,
        logger: (m: any) => {
          if (m.status === 'recognizing text' && typeof m.progress === 'number') {
            const pct = Math.round(m.progress * 100);
            this.loadingStatus = `Распознаю текст на фото (${pct}%)...`;
          }
        }
      });
      const { data } = await worker.recognize(file);
      await worker.terminate();

      const recognized = (data?.text || '').replace(/\r/g, '').replace(/\n{3,}/g, '\n\n').trim();
      this.ocrRunning = false;

      if (!recognized) {
        this.loadingStatus = '';
        this.messages.push({
          role: 'assistant',
          text: 'Не удалось распознать текст на изображении. Попробуйте сделать более чёткое фото или напишите данные текстом.'
        });
        this.scrollToBottom();
        return;
      }

      const prompt = caption
        ? `[OCR с фото документа]:\n${recognized}\n\nКомментарий пользователя: ${caption}`
        : `[OCR с фото документа]:\n${recognized}\n\nОпредели тип банковской операции (ЕРИП, платёж контрагенту по УНП/IBAN, налог в ИМНС/ФСЗН, перевод по карте/телефону). Если счёт списания не указан — обязательно вызови ask_user_choice(slots: ["account"]) для выбора счёта. Если на фото нет платёжных реквизитов — сообщи об этом.`;

      this.sendPromptToAgent(prompt);
    } catch (err: any) {
      console.error('OCR error:', err);
      this.ocrRunning = false;
      this.loadingStatus = '';
      const details = err?.message ? ` (${err.message})` : '';
      this.messages.push({
        role: 'assistant',
        text: `Ошибка при локальном распознавании фото${details}. Попробуйте другое изображение или введите реквизиты текстом.`
      });
      this.scrollToBottom();
    }
  }

  private sendPromptToAgent(text: string): void {
    this.loading = true;
    this.loadingStatus = 'AI-агент обрабатывает запрос...';

    const flowId = `flow-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
    const bubble: ChatBubble = { flowId, role: 'assistant', text: '', steps: [] };
    this.messages.push(bubble);
    this.scrollToBottom();

    this.api
      .sendChatStream(text, {
        onStepStart: (s) => {
          this.loadingStatus = `${this.getToolLabel(s.tool, s.arguments)}...`;
          this.scrollToBottom();
        },
        onStep: (s) => {
          bubble.steps = [...(bubble.steps ?? []), s];
          this.loadingStatus = `${this.getToolLabel(s.tool, s.arguments)}...`;
          this.scrollToBottom();
        },
        onDelta: (t) => {
          if (!bubble.text) {
            this.loadingStatus = 'Формулирую ответ...';
          }
          bubble.text += t;
          bubble.html = this.formatMarkdown(bubble.text);
          this.scrollToBottom();
        },
        onReset: () => {
          bubble.text = '';
          bubble.html = undefined;
        }
      })
      .then((res) => {
        this.loading = false;
        this.loadingStatus = '';
        if (res.pendingConfirmation || res.navigationAction) {
          this.api.activeFlowId = flowId;
        }
        const resolved =
          (res.pendingConfirmation ? this.api.getIntentResolution(res.pendingConfirmation.intent_id) : undefined) ||
          this.api.getFlowResolution(flowId);

        Object.assign(bubble, {
          text: res.answerText,
          html: this.formatMarkdown(res.answerText),
          steps: res.executionSteps,
          card: resolved?.card || res.pendingConfirmation,
          nav: res.navigationAction,
          quickReplies: res.quickReplyGroups,
          documentSliders: res.documentSliders,
          requisitesCards: res.requisitesCards,
          statementCards: res.statementCards,
          selectedSlots: {},
          confirmState: resolved ? resolved.state : res.pendingConfirmation || res.navigationAction ? 'pending' : undefined,
          confirmMessage: resolved?.message
        });
        this.scrollToBottom();

        if (!res.pendingConfirmation && res.navigationAction) {
          this.navigationRequested.emit(res.navigationAction);
        }
      })
      .catch((err) => {
        this.loading = false;
        this.loadingStatus = '';
        const msg = err?.error?.answerText || err?.error?.error || 'Не удалось связаться с сервером AI Gateway.';
        bubble.text = `Ошибка: ${msg}`;
        bubble.html = this.formatMarkdown(bubble.text);
        bubble.steps = [];
      });
  }

  openConfirmPopup(bubble: ChatBubble): void {
    if (!bubble.card || bubble.confirmState !== 'pending') return;
    this.api.activeFlowId = bubble.flowId;
    const resolved = this.api.getIntentResolution(bubble.card.intent_id);
    if (resolved) {
      bubble.confirmState = resolved.state;
      bubble.confirmMessage = resolved.message;
      return;
    }
    this.confirmationRequested.emit(bubble.card);
  }

  openNavFromBubble(bubble: ChatBubble): void {
    if (!bubble.nav) return;
    this.api.activeFlowId = bubble.flowId;
    this.navigationRequested.emit(bubble.nav);
  }

  retryOperation(bubble: ChatBubble): void {
    this.api.activeFlowId = bubble.flowId;
    if (bubble.nav) {
      this.navigationRequested.emit(bubble.nav);
      return;
    }
    if (bubble.card) {
      const screen =
        bubble.card.action_type === 'phone_transfer'
          ? 'transfer_phone'
          : bubble.card.action_type === 'erip_payment'
            ? 'erip_payment'
            : bubble.card.action_type === 'b2b_document_sign'
              ? 'b2b_payment'
              : 'transfer_card';
      this.navigationRequested.emit({
        screen,
        title: bubble.card.title,
        subtitle: bubble.card.purpose,
        prefill: {
          recipient: bubble.card.recipient,
          bank_name: bubble.card.bank_name || '',
          amount: bubble.card.amount_rub > 0 ? String(bubble.card.amount_rub) : '',
          purpose: bubble.card.purpose || '',
          from_account: bubble.card.from_account || '',
          document_id: bubble.card.document_id ? String(bubble.card.document_id) : ''
        }
      });
    }
  }

  cancelIntent(bubble: ChatBubble): void {
    if (!bubble.card || bubble.confirming) return;
    this.api.activeFlowId = bubble.flowId;
    if (bubble.card.document_id || bubble.card.action_type === 'b2b_bank_message') {
      bubble.confirmState = 'cancelled';
      bubble.confirmMessage = bubble.card.action_type === 'b2b_bank_message'
        ? 'Отправка обращения отменена пользователем.'
        : 'Подписание отменено пользователем.';
      return;
    }
    bubble.confirming = true;
    this.api.cancelPayment(bubble.card.intent_id).subscribe({
      next: () => {
        bubble.confirming = false;
        bubble.confirmState = 'cancelled';
        bubble.confirmMessage = 'Операция отменена пользователем.';
      },
      error: () => {
        bubble.confirming = false;
        bubble.confirmState = 'cancelled';
        bubble.confirmMessage = 'Операция отменена.';
      }
    });
  }

  selectQuickReply(bubble: ChatBubble, group: QuickReplyGroup, opt: QuickReplyOption): void {
    if (this.loading || bubble.quickRepliesSubmitted) return;
    if (!bubble.selectedSlots) bubble.selectedSlots = {};
    bubble.selectedSlots[group.slot_id] = opt;

    const groups = bubble.quickReplies ?? [];
    // Если все предложенные слайдеры в сообщении выбраны (или слайдер всего один) — сразу отправляем ответ в 1 тап!
    const allSelected = groups.every((g) => !!bubble.selectedSlots?.[g.slot_id]);
    if (allSelected) {
      this.submitQuickReplies(bubble);
    }
  }

  submitQuickReplies(bubble: ChatBubble): void {
    if (this.loading || bubble.quickRepliesSubmitted || !bubble.selectedSlots) return;
    const values = Object.values(bubble.selectedSlots).map((o) => o.value);
    if (values.length === 0) return;
    bubble.quickRepliesSubmitted = true;
    this.inputText = values.join(', ');
    this.send();
  }

  hasAnySelectedSlot(bubble: ChatBubble): boolean {
    return !!bubble.selectedSlots && Object.keys(bubble.selectedSlots).length > 0;
  }

  switchB2bProfile(login: string): void {
    if (!login || this.loading) return;
    this.api.login(login, 'Demo2026!').subscribe({
      next: (res) => {
        if (res.ok) {
          this.api.applyAuth(res);
          this.selectedDocument = null;
          this.messages = [
            {
              role: 'assistant',
              text: `Активный профиль переключён: ${this.api.clientName} (роль: ${this.api.clientRole}). Задайте вопрос по платежам, счетам или прогнозу.`
            }
          ];
          this.bankStateUpdated.emit();
        }
      }
    });
  }

  setDocFilter(group: DocumentSliderGroup, filter: DocumentSliderGroup['active_filter']): void {
    group.active_filter = filter;
    group.total_count = this.getFilteredDocs(group).length;
  }

  getFilteredDocs(group: DocumentSliderGroup): DocumentSliderItem[] {
    const f = group.active_filter;
    if (!f || f === 'all') return group.documents;
    if (f === 'favorites') return group.documents.filter((d) => d.is_favorite);
    return group.documents.filter((d) => d.filter_bucket === f);
  }

  openDocSheet(doc: DocumentSliderItem): void {
    this.selectedDocument = doc;
  }

  toggleDocFavorite(event: Event, doc: DocumentSliderItem): void {
    event.stopPropagation();
    this.api.patchB2bDocument(doc.document_id, { isFavorite: !doc.is_favorite }, 'favorite').subscribe();
  }

  onSheetSignRequested(card: ConfirmationActionCard): void {
    this.selectedDocument = null;
    this.confirmationRequested.emit(card);
  }

  repeatDocInChat(doc: DocumentSliderItem): void {
    this.selectedDocument = null;
    this.inputText = `Повтори платёж по документу № ${doc.document_id} для ${doc.counterparty_name} на ${doc.amount} BYN`;
    this.send();
  }

  private mapBucket(statusId: number): DocumentSliderItem['filter_bucket'] {
    if (statusId === 17000) return 'draft';
    if (statusId === 17010 || statusId === 17015) return 'pending_sign';
    if (statusId === 17020) return 'in_progress';
    if (statusId === 17041) return 'executed';
    return 'rejected';
  }

  private computeAllowedActions(statusId: number): DocumentActionKey[] {
    if (statusId === 17000) return ['edit', 'reject', 'toggle_favorite'];
    if (statusId === 17010) {
      return this.canSign
        ? ['sign_and_send', 'edit', 'reject', 'print_form', 'toggle_favorite']
        : ['edit', 'reject', 'print_form', 'toggle_favorite'];
    }
    if (statusId === 17015) {
      return this.canSign
        ? ['sign_and_send', 'sign', 'reject', 'print_form', 'toggle_favorite']
        : ['print_form', 'toggle_favorite'];
    }
    if (statusId === 17020) {
      return this.canSign ? ['recall', 'print_form', 'toggle_favorite'] : ['print_form', 'toggle_favorite'];
    }
    if (statusId === 17041) return ['repeat', 'print_form', 'toggle_favorite'];
    return ['edit', 'print_form', 'toggle_favorite'];
  }

  private getToolLabel(tool: string, argsJson?: string | null): string {
    if (tool === 'get_client_documents') {
      let statusFilter = '';
      if (argsJson) {
        try {
          const parsed = JSON.parse(argsJson);
          statusFilter = String(parsed?.status_filter || '').toLowerCase();
        } catch { }
      }
      const docStatusLabels: Record<string, string> = {
        pending_sign: 'Ищу документы на подпись',
        draft: 'Ищу черновики платежей',
        in_progress: 'Проверяю платежи в обработке',
        executed: 'Ищу исполненные платежи',
        rejected: 'Ищу отклонённые документы',
        favorites: 'Ищу избранные документы'
      };
      return docStatusLabels[statusFilter] || 'Ищу платёжные документы';
    }

    const labels: Record<string, string> = {
      search_erip_tree: 'Ищу в дереве ЕРИП',
      pay_erip: 'Подготавливаю оплату ЕРИП',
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
      explain_last_decision: 'Подготавливаю простое объяснение',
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
      manage_card_tokens: 'Проверяю подписки и токены карты',
      set_card_limits: 'Настраиваю лимиты по карте',
      manage_card_security: 'Проверяю настройки безопасности карты',
      toggle_online_loan_ban: 'Настраиваю запрет онлайн-кредитов',
      change_notification_channel: 'Настраиваю способ уведомлений',
      manage_tariff_plan: 'Проверяю тарифный план',
      set_default_incoming_account: 'Настраиваю счёт для поступлений',
      initiate_chargeback: 'Готовлю обращение по операции',
      order_cash_pickup: 'Готовлю заявку на наличные',
      toggle_account_visibility: 'Меняю отображение счёта',
      pay_budget_tax: 'Готовлю платёж в бюджет (ИМНС/ФСЗН)',
      recall_payment_order: 'Готовлю отзыв платёжного поручения',
      transfer_ie_personal_income: 'Готовлю перевод личного дохода',
      submit_currency_control_docs: 'Проверяю документы валютного контроля',
      open_operation_screen: 'Открываю форму платежа'
    };
    return labels[tool] || 'Выполняю банковскую операцию';
  }

  requisitesFeedback: Record<string, string> = {};

  formatRequisitesText(card: AccountRequisitesCard): string {
    const lines = [
      `Получатель: ${card.recipient_name}`,
      `УНП: ${card.unp}`,
      `Счёт (IBAN): ${card.iban} (${card.currency})`,
      `Банк: ${card.bank_name}`,
      `БИК: ${card.bic}`
    ];
    if (card.address) {
      lines.push(`Адрес: ${card.address}`);
    }
    return lines.join('\n');
  }

  private async writeClipboard(text: string): Promise<boolean> {
    try {
      if (navigator.clipboard?.writeText) {
        await navigator.clipboard.writeText(text);
        return true;
      }
    } catch {
      // Fallback ниже для HTTP-контекста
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
  }

  private flashRequisitesFeedback(iban: string, msg: string): void {
    this.requisitesFeedback[iban] = msg;
    setTimeout(() => {
      if (this.requisitesFeedback[iban] === msg) {
        delete this.requisitesFeedback[iban];
      }
    }, 2400);
  }

  async copyRequisites(card: AccountRequisitesCard): Promise<void> {
    const ok = await this.writeClipboard(this.formatRequisitesText(card));
    this.flashRequisitesFeedback(card.iban, ok ? 'Реквизиты скопированы' : 'Не удалось скопировать');
  }

  async shareRequisites(card: AccountRequisitesCard): Promise<void> {
    const text = this.formatRequisitesText(card);
    const nav = navigator as Navigator & { share?: (data: { title?: string; text?: string }) => Promise<void> };
    if (typeof nav.share === 'function') {
      try {
        await nav.share({
          title: `Реквизиты счёта — ${card.recipient_name}`,
          text
        });
        this.flashRequisitesFeedback(card.iban, 'Реквизиты отправлены');
        return;
      } catch (err: any) {
        if (err?.name === 'AbortError') return;
      }
    }
    const ok = await this.writeClipboard(text);
    this.flashRequisitesFeedback(card.iban, ok ? 'Скопировано — можно вставить в мессенджер' : 'Не удалось поделиться');
  }

  async openRequisitesPdf(card: AccountRequisitesCard): Promise<void> {
    if (!card.pdf_url) return;
    try {
      await this.api.downloadProtectedPdf(card.pdf_url, `requisites-${card.iban}.pdf`);
      this.flashRequisitesFeedback(card.iban, 'PDF скачан');
    } catch {
      this.flashRequisitesFeedback(card.iban, 'Ошибка загрузки PDF');
    }
  }

  statementFeedback: Record<string, string> = {};

  private flashStatementFeedback(id: string, msg: string): void {
    this.statementFeedback[id] = msg;
    setTimeout(() => {
      if (this.statementFeedback[id] === msg) {
        delete this.statementFeedback[id];
      }
    }, 2600);
  }

  formatStatementSummaryText(card: StatementCard): string {
    const header = card.is_consolidated
      ? `${card.title} (${card.accounts.length} сч.)`
      : card.title;
    const lines = [
      header,
      `Организация: ${card.organization} (УНП ${card.unp})`,
      `Период: ${card.date_from} — ${card.date_to}`,
      `Счета: ${card.accounts.join(', ')}`,
      `Поступления: +${card.total_credit.toFixed(2)} ${card.currency} | Списания: -${card.total_debit.toFixed(2)} ${card.currency} | Операций: ${card.operations_count}`,
      `Текущий остаток: ${card.total_balance.toFixed(2)} ${card.currency}`
    ];
    return lines.join('\n');
  }

  async downloadStatementPdf(card: StatementCard): Promise<void> {
    try {
      await this.api.downloadProtectedPdf(card.pdf_url, card.file_name || `${card.statement_id}.pdf`);
      this.flashStatementFeedback(card.statement_id, 'PDF сохранён');
    } catch {
      this.flashStatementFeedback(card.statement_id, 'Ошибка загрузки PDF');
    }
  }

  async shareStatement(card: StatementCard): Promise<void> {
    const text = this.formatStatementSummaryText(card);
    const nav = navigator as Navigator & {
      canShare?: (data: { files?: File[]; text?: string; title?: string }) => boolean;
      share?: (data: { files?: File[]; text?: string; title?: string }) => Promise<void>;
    };

    if (typeof nav.share === 'function') {
      try {
        const blob = await this.api.fetchProtectedPdfBlob(card.pdf_url);
        const file = new File([blob], card.file_name || `${card.statement_id}.pdf`, { type: 'application/pdf' });
        if (typeof nav.canShare === 'function' && nav.canShare({ files: [file] })) {
          await nav.share({ title: card.title, text, files: [file] });
          this.flashStatementFeedback(card.statement_id, 'PDF отправлен');
          return;
        }
        await nav.share({ title: card.title, text });
        this.flashStatementFeedback(card.statement_id, 'Выписка отправлена');
        return;
      } catch (err: any) {
        if (err?.name === 'AbortError') return;
      }
    }

    const ok = await this.writeClipboard(text);
    this.flashStatementFeedback(card.statement_id, ok ? 'Сводка скопирована — можно отправить' : 'Не удалось поделиться');
  }

  async copyStatementSummary(card: StatementCard): Promise<void> {
    const ok = await this.writeClipboard(this.formatStatementSummaryText(card));
    this.flashStatementFeedback(card.statement_id, ok ? 'Сводка выписки скопирована' : 'Не удалось скопировать');
  }

  formatMarkdown(raw: string): SafeHtml {
    return renderChatMarkdown(this.sanitizer, raw);
  }
}
