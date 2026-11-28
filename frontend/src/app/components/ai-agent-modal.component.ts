import { Component, ElementRef, EventEmitter, Input, OnDestroy, OnInit, Output, ViewChild, ViewEncapsulation, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { Subscription } from 'rxjs';
import {
  BankApiService,
  ConfirmationActionCard,
  ExecutionStepDto,
  QuickReplyGroup,
  QuickReplyOption,
  UiNavigationAction
} from '../services/bank-api.service';
import { renderChatMarkdown } from '../utils/markdown.util';

export interface ChatBubble {
  flowId?: string;
  role: 'user' | 'assistant';
  text: string;
  html?: SafeHtml;
  steps?: ExecutionStepDto[];
  card?: ConfirmationActionCard | null;
  nav?: UiNavigationAction | null;
  quickReplies?: QuickReplyGroup[] | null;
  selectedSlots?: Record<string, QuickReplyOption>;
  quickRepliesSubmitted?: boolean;
  confirming?: boolean;
  confirmState?: 'pending' | 'confirmed' | 'cancelled' | 'error';
  confirmMessage?: string;
}

@Component({
  selector: 'app-ai-agent-modal',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './ai-agent-modal.component.html',
  styleUrl: './ai-agent-modal.component.scss',
  encapsulation: ViewEncapsulation.None
})
export class AiAgentModalComponent implements OnInit, OnDestroy {
  readonly api = inject(BankApiService);
  private readonly sanitizer = inject(DomSanitizer);
  private intentSub?: Subscription;

  get canSign(): boolean {
    return this.api.clientRole === 'IP_Owner';
  }

  @ViewChild('chatFeed') private chatFeedRef?: ElementRef<HTMLElement>;

  @Input() initialPrompt = '';
  @Output() close = new EventEmitter<void>();
  @Output() bankStateUpdated = new EventEmitter<void>();
  @Output() confirmationRequested = new EventEmitter<ConfirmationActionCard>();
  @Output() navigationRequested = new EventEmitter<UiNavigationAction>();

  inputText = '';
  loading = false;
  loadingStatus = '';
  messages: ChatBubble[] = [
    {
      role: 'assistant',
      text: 'Здравствуйте! Я AI-ассистент СберБизнес Беларусь для ИП. Помогу с переводами в BYN, платежами в ЕРИП и бюджет (ИМНС/ФСЗН), реквизитами IBAN, справками, лимитами карт и валютным контролем.'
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

    if (this.initialPrompt.trim()) {
      this.inputText = this.initialPrompt.trim();
      this.send();
    }
  }

  ngOnDestroy(): void {
    this.intentSub?.unsubscribe();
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
    if (!text || this.loading) return;

    this.messages.push({ role: 'user', text });
    this.inputText = '';
    this.loading = true;
    this.loadingStatus = 'AI-агент обрабатывает запрос...';

    const flowId = `flow-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
    const bubble: ChatBubble = { flowId, role: 'assistant', text: '', steps: [] };
    this.messages.push(bubble);
    this.scrollToBottom();

    this.api
      .sendChatStream(text, {
        onStep: (s) => {
          bubble.steps = [...(bubble.steps ?? []), s];
          this.loadingStatus = `${this.getToolLabel(s.tool)}...`;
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
            : 'transfer_card';
      this.navigationRequested.emit({
        screen,
        title: bubble.card.title,
        subtitle: bubble.card.purpose,
        prefill: {
          recipient: bubble.card.recipient,
          bank_name: bubble.card.bank_name || '',
          amount: bubble.card.amount_rub > 0 ? String(bubble.card.amount_rub) : ''
        }
      });
    }
  }

  cancelIntent(bubble: ChatBubble): void {
    if (!bubble.card || bubble.confirming) return;
    this.api.activeFlowId = bubble.flowId;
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

  private getToolLabel(tool: string): string {
    const labels: Record<string, string> = {
      resolve_user_products: 'Поиск счетов и карт',
      resolve_transaction: 'Поиск транзакции',
      ask_user_choice: 'Уточнение параметров',
      transfer_own_accounts: 'Перевод между счетами',
      transfer_p2p: 'Перевод по карте / телефону',
      transfer_counterparty: 'Платёж контрагенту',
      exchange_currency: 'Обмен валюты',
      pay_erip: 'Оплата ЕРИП',
      manage_autopayment: 'Автоплатёж ЕРИП',
      get_account_details: 'Реквизиты счёта',
      order_certificate: 'Заказ справки / выписки',
      get_transaction_receipt: 'Квитанция с ЭЦП',
      search_transactions: 'История операций',
      manage_card_tokens: 'Подписки и токены карт',
      set_card_limits: 'Лимиты карты',
      manage_card_security: 'Безопасность карты',
      toggle_online_loan_ban: 'Запрет онлайн-кредитов',
      change_notification_channel: 'Канал уведомлений',
      manage_tariff_plan: 'Тарифный план',
      set_default_incoming_account: 'Счёт для входящих',
      initiate_chargeback: 'Оспаривание операции',
      order_cash_pickup: 'Заказ наличных',
      toggle_account_visibility: 'Видимость счёта',
      pay_budget_tax: 'Налог в бюджет (ИМНС/ФСЗН)',
      recall_payment_order: 'Отзыв платёжного поручения',
      transfer_ie_personal_income: 'Вывод дохода ИП',
      submit_currency_control_docs: 'Валютный контроль',
      open_operation_screen: 'Переход к форме'
    };
    return labels[tool] || tool;
  }

  formatMarkdown(raw: string): SafeHtml {
    return renderChatMarkdown(this.sanitizer, raw);
  }
}
