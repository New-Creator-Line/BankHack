import { Component, EventEmitter, Input, OnDestroy, OnInit, Output, ViewEncapsulation, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { Subscription } from 'rxjs';
import {
  BankApiService,
  ConfirmationActionCard,
  ExecutionStepDto,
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

  @Input() initialPrompt = '';
  @Output() close = new EventEmitter<void>();
  @Output() bankStateUpdated = new EventEmitter<void>();
  @Output() confirmationRequested = new EventEmitter<ConfirmationActionCard>();
  @Output() navigationRequested = new EventEmitter<UiNavigationAction>();

  inputText = '';
  loading = false;
  messages: ChatBubble[] = [
    {
      role: 'assistant',
      text: 'Здравствуйте! Я AI-агент СберБизнес для ИП. Могу проверить счета, рассчитать налог УСН 6%, подготовить платёж или перевод.'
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

  send(): void {
    const text = this.inputText.trim();
    if (!text || this.loading) return;

    this.messages.push({ role: 'user', text });
    this.inputText = '';
    this.loading = true;

    const flowId = `flow-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
    const bubble: ChatBubble = { flowId, role: 'assistant', text: '', steps: [] };
    this.messages.push(bubble);

    this.api
      .sendChatStream(text, {
        onStep: (s) => (bubble.steps = [...(bubble.steps ?? []), s]),
        onDelta: (t) => {
          bubble.text += t;
          bubble.html = this.formatMarkdown(bubble.text);
        },
        onReset: () => {
          bubble.text = '';
          bubble.html = undefined;
        }
      })
      .then((res) => {
        this.loading = false;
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
          confirmState: resolved ? resolved.state : res.pendingConfirmation || res.navigationAction ? 'pending' : undefined,
          confirmMessage: resolved?.message
        });

        if (!res.pendingConfirmation && res.navigationAction) {
          this.navigationRequested.emit(res.navigationAction);
        }
      })
      .catch((err) => {
        this.loading = false;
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

  formatMarkdown(raw: string): SafeHtml {
    return renderChatMarkdown(this.sanitizer, raw);
  }
}
