import { Component, EventEmitter, Input, OnDestroy, OnInit, Output, inject } from '@angular/core';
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

interface ChatBubble {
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
  template: `
    <div class="ai-overlay">
      <header class="ai-header">
        <button type="button" class="close-btn" (click)="close.emit()" aria-label="Закрыть">
          <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round">
            <line x1="18" y1="6" x2="6" y2="18" />
            <line x1="6" y1="6" x2="18" y2="18" />
          </svg>
        </button>
        <div class="ai-title-wrap">
          <div class="ai-title">Бизнес-банк AI-Ассистент</div>
          <div class="ai-sub">Онлайн-помощник для ИП</div>
        </div>
      </header>

      <main class="chat-feed">
        <div class="bubble-wrap" *ngFor="let m of messages" [class.user]="m.role === 'user'">
          <div class="bubble" [class.user-bubble]="m.role === 'user'" [class.bot-bubble]="m.role === 'assistant'" [class.action-only-bubble]="m.role === 'assistant' && !!(m.card || m.nav)">
            <div class="bubble-text" *ngIf="m.role === 'user'">{{ m.text }}</div>
            <div class="bubble-text md-content" *ngIf="m.role === 'assistant' && !m.card && !m.nav && m.text" [innerHTML]="m.html || formatMarkdown(m.text)"></div>

            <!-- Компактная карточка перехода на форму -->
            <div
              class="confirm-card compact-action"
              *ngIf="m.nav && !m.card"
              [class.state-confirmed]="m.confirmState === 'confirmed'"
              [class.state-cancelled]="m.confirmState === 'cancelled' || m.confirmState === 'error'">
              <div class="action-card-row">
                <div
                  class="action-icon-box"
                  [class.icon-confirmed]="m.confirmState === 'confirmed'"
                  [class.icon-cancelled]="m.confirmState === 'cancelled' || m.confirmState === 'error'">
                  <svg *ngIf="m.confirmState === 'confirmed'" viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round">
                    <polyline points="20 6 9 17 4 12" />
                  </svg>
                  <svg *ngIf="m.confirmState === 'cancelled' || m.confirmState === 'error'" viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round">
                    <line x1="18" y1="6" x2="6" y2="18" />
                    <line x1="6" y1="6" x2="18" y2="18" />
                  </svg>
                  <svg *ngIf="!m.confirmState || m.confirmState === 'pending'" viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                    <rect x="2" y="5" width="20" height="14" rx="2" />
                    <line x1="2" y1="10" x2="22" y2="10" />
                  </svg>
                </div>
                <div class="action-info">
                  <div class="cc-title">{{ m.nav.title }}</div>
                  <div class="action-sub">{{ m.nav.subtitle }}</div>
                </div>
              </div>

              <button
                type="button"
                class="cc-confirm"
                *ngIf="!m.confirmState || m.confirmState === 'pending'"
                (click)="openNavFromBubble(m)">
                Открыть форму
              </button>

              <div class="cc-done ok" *ngIf="m.confirmState === 'confirmed'">
                ✓ {{ m.confirmMessage || 'Операция выполнена' }}
              </div>

              <ng-container *ngIf="m.confirmState === 'cancelled' || m.confirmState === 'error'">
                <div class="cc-done err">✕ {{ m.confirmMessage || 'Операция отменена' }}</div>
                <button type="button" class="cc-retry" (click)="retryOperation(m)">Повторить операцию</button>
              </ng-container>
            </div>

            <!-- Компактная карточка действия -->
            <div
              class="confirm-card compact-action"
              *ngIf="m.card"
              [class.state-confirmed]="m.confirmState === 'confirmed'"
              [class.state-cancelled]="m.confirmState === 'cancelled' || m.confirmState === 'error'">
              <div class="action-card-row">
                <div
                  class="action-icon-box"
                  [class.warn]="m.card.risk_115fz === 'yellow' && m.confirmState === 'pending'"
                  [class.icon-confirmed]="m.confirmState === 'confirmed'"
                  [class.icon-cancelled]="m.confirmState === 'cancelled' || m.confirmState === 'error'">
                  <svg *ngIf="m.confirmState === 'confirmed'" viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round">
                    <polyline points="20 6 9 17 4 12" />
                  </svg>
                  <svg *ngIf="m.confirmState === 'cancelled' || m.confirmState === 'error'" viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round">
                    <line x1="18" y1="6" x2="6" y2="18" />
                    <line x1="6" y1="6" x2="18" y2="18" />
                  </svg>
                  <ng-container *ngIf="!m.confirmState || m.confirmState === 'pending'">
                    <svg *ngIf="m.card.action_type === 'phone_transfer'" viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                      <rect x="5" y="2" width="14" height="20" rx="2" ry="2" />
                      <line x1="12" y1="18" x2="12.01" y2="18" />
                    </svg>
                    <svg *ngIf="m.card.action_type === 'card_freeze'" viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                      <rect x="3" y="11" width="18" height="11" rx="2" ry="2" />
                      <path d="M7 11V7a5 5 0 0 1 10 0v4" />
                    </svg>
                    <svg *ngIf="m.card.action_type !== 'phone_transfer' && m.card.action_type !== 'card_freeze'" viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                      <rect x="2" y="5" width="20" height="14" rx="2" />
                      <line x1="2" y1="10" x2="22" y2="10" />
                    </svg>
                  </ng-container>
                </div>
                <div class="action-info">
                  <div class="cc-head">
                    <span class="cc-title">{{ m.card.title }}</span>
                  </div>
                  <div class="action-amount" *ngIf="m.card.amount_rub > 0">
                    {{ m.card.amount_rub | number:'1.2-2':'ru-RU' }} ₽
                    <span class="action-comm" *ngIf="m.card.commission_rub > 0">(комиссия {{ m.card.commission_rub | number:'1.0-2':'ru-RU' }} ₽)</span>
                  </div>
                  <div class="action-sub">{{ m.card.recipient }}<span *ngIf="m.card.bank_name"> · {{ m.card.bank_name }}</span></div>
                  <div class="action-sub muted">Со счёта: {{ m.card.from_account }}</div>
                </div>
              </div>

              <div *ngIf="m.card.risk_comment && m.card.risk_115fz === 'yellow' && m.confirmState === 'pending'" class="risk-alert">
                {{ m.card.risk_comment }}
              </div>

              <ng-container *ngIf="m.confirmState === 'pending'">
                <ng-container *ngIf="canSign; else chatNoSign">
                  <div class="cc-actions">
                    <button type="button" class="cc-confirm" [disabled]="m.confirming" (click)="openConfirmPopup(m)">
                      Подтвердить
                    </button>
                    <button type="button" class="cc-cancel" [disabled]="m.confirming" (click)="cancelIntent(m)">
                      Отмена
                    </button>
                  </div>
                </ng-container>
                <ng-template #chatNoSign>
                  <div class="cc-done cancelled">Ожидает подписи владельца ИП ({{ api.clientRole }}).</div>
                  <div class="cc-actions" style="margin-top:4px;">
                    <button type="button" class="cc-cancel" (click)="cancelIntent(m)">Отменить черновик</button>
                  </div>
                </ng-template>
              </ng-container>

              <div class="cc-done ok" *ngIf="m.confirmState === 'confirmed'">
                ✓ {{ m.confirmMessage || 'Операция выполнена' }}
              </div>

              <ng-container *ngIf="m.confirmState === 'cancelled' || m.confirmState === 'error'">
                <div class="cc-done err">✕ {{ m.confirmMessage || 'Операция отменена' }}</div>
                <button type="button" class="cc-retry" (click)="retryOperation(m)">Повторить операцию</button>
              </ng-container>
            </div>
          </div>
        </div>

        <div class="typing" *ngIf="loading">AI-агент обрабатывает запрос...</div>
      </main>

      <footer class="chat-input-bar">
        <input
          type="text"
          [(ngModel)]="inputText"
          (keyup.enter)="send()"
          placeholder="Спросите про счета, налоги или оплату..." />
        <button type="button" class="send-btn" [disabled]="loading || !inputText.trim()" (click)="send()">
          ↑
        </button>
      </footer>
    </div>
  `,
  styles: [`
    .ai-overlay { position: fixed; inset: 0; z-index: 50; margin: 0 auto; max-width: 430px; background: #f5f6f7; display: flex; flex-direction: column; height: 100dvh; }
    @media (max-width: 480px) { .ai-overlay { max-width: 100%; } }
    .ai-header { background: linear-gradient(135deg, #21a038 0%, #06a85c 55%, #0095b6 100%); color: #fff; padding: 12px 14px; display: flex; align-items: center; gap: 10px; box-shadow: 0 2px 10px rgba(33, 160, 56, 0.18); }
    .close-btn { width: 34px; height: 34px; border-radius: 50%; border: none; background: rgba(255, 255, 255, 0.22); color: #fff; font-size: 16px; cursor: pointer; display: flex; align-items: center; justify-content: center; }
    .ai-title-wrap { flex: 1; }
    .ai-title { font-size: 15.5px; font-weight: 700; color: #fff; }
    .ai-sub { font-size: 11.5px; color: rgba(255, 255, 255, 0.88); font-weight: 500; }
    .chat-feed { flex: 1; overflow-y: auto; padding: 14px; display: flex; flex-direction: column; gap: 12px; }
    .bubble-wrap { display: flex; }
    .bubble-wrap.user { justify-content: flex-end; }
    .bubble { max-width: 88%; border-radius: 18px; padding: 11px 14px; font-size: 14px; line-height: 1.45; white-space: pre-wrap; }
    .bubble.action-only-bubble { padding: 6px; background: transparent; box-shadow: none; max-width: 94%; }
    .user-bubble { background: var(--sber-green); color: #fff; border-bottom-right-radius: 6px; }
    .bot-bubble { background: #fff; color: var(--text-primary); border-bottom-left-radius: 6px; box-shadow: 0 2px 10px rgba(0, 0, 0, 0.04); }
    .md-content { white-space: normal; word-break: break-word; }
    .md-content p { margin: 0 0 6px; }
    .md-content p:last-child { margin-bottom: 0; }
    .md-content ul, .md-content ol { margin: 4px 0 6px; padding-left: 18px; }
    .md-content li { margin-bottom: 3px; }
    .md-content h1, .md-content h2, .md-content h3, .md-content h4 { margin: 6px 0 4px; font-size: 14.5px; font-weight: 700; }
    .md-content code { background: #f1f5f9; padding: 1px 5px; border-radius: 5px; font-size: 12.5px; color: #0f172a; }
    .md-content pre { background: #0f172a; color: #f8fafc; padding: 8px 10px; border-radius: 10px; overflow-x: auto; font-size: 12px; margin: 6px 0; }
    .md-content pre code { background: transparent; color: inherit; padding: 0; }
    .action-card-row { display: flex; align-items: flex-start; gap: 10px; }
    .action-icon-box { width: 40px; height: 40px; min-width: 40px; border-radius: 12px; background: var(--sber-green-soft); color: var(--sber-green); display: flex; align-items: center; justify-content: center; }
    .action-icon-box.warn { background: #fef3c7; color: #b45309; }
    .action-icon-box.icon-confirmed { background: #dcfce7; color: #16a34a; border: 2px solid #22c55e; }
    .action-icon-box.icon-cancelled { background: #fee2e2; color: #dc2626; border: 2px solid #ef4444; }
    .action-info { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
    .action-amount { font-size: 17px; font-weight: 800; color: var(--text-primary); letter-spacing: -0.3px; }
    .action-comm { font-size: 11.5px; font-weight: 500; color: var(--text-secondary); margin-left: 4px; }
    .action-sub { font-size: 12.5px; font-weight: 600; color: var(--text-primary); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .action-sub.muted { font-size: 11.5px; font-weight: 500; color: var(--text-secondary); }
    .risk-alert { font-size: 11.5px; background: #fef3c7; color: #92400e; padding: 6px 8px; border-radius: 8px; font-weight: 600; }
    .confirm-card { border: 1.5px solid var(--sber-green); border-radius: 16px; padding: 12px; display: flex; flex-direction: column; gap: 8px; background: #fff; box-shadow: 0 3px 12px rgba(0, 0, 0, 0.06); }
    .confirm-card.compact-action.state-confirmed { border: 2px solid #22c55e; background: #f0fdf4; }
    .confirm-card.compact-action.state-cancelled { border: 2px solid #ef4444; background: #fef2f2; }
    .cc-head { display: flex; align-items: center; justify-content: space-between; gap: 6px; }
    .cc-title { font-size: 13.5px; font-weight: 700; }
    .cc-actions { display: flex; gap: 8px; }
    .cc-confirm { flex: 1; height: 42px; border: none; border-radius: 12px; background: var(--sber-green); color: #fff; font-size: 14px; font-weight: 700; cursor: pointer; }
    .cc-cancel { height: 42px; padding: 0 14px; border: none; border-radius: 12px; background: #eceeef; color: var(--text-primary); font-size: 13.5px; font-weight: 600; cursor: pointer; }
    .cc-retry { width: 100%; height: 40px; border: 1.5px solid #ef4444; border-radius: 12px; background: #fff; color: #dc2626; font-size: 13.5px; font-weight: 700; cursor: pointer; }
    .cc-retry:hover { background: #fee2e2; }
    .cc-done { font-size: 12.5px; font-weight: 700; padding: 8px; border-radius: 10px; }
    .cc-done.ok { background: #dcfce7; color: #166534; }
    .cc-done.cancelled { background: #f3f4f6; color: #4b5563; }
    .cc-done.err { background: #fee2e2; color: #b91c1c; }
    .typing { font-size: 12.5px; color: var(--text-secondary); padding-left: 6px; }
    .chat-input-bar { background: #fff; padding: 10px 12px calc(10px + var(--safe-bottom)); border-top: 1px solid var(--border-subtle); display: flex; gap: 8px; }
    .chat-input-bar input { flex: 1; height: 44px; border: none; border-radius: 22px; background: var(--bg-input); padding: 0 16px; font-size: 14.5px; outline: none; }
    .send-btn { width: 44px; height: 44px; border-radius: 50%; border: none; background: var(--sber-green); color: #fff; font-size: 20px; font-weight: 800; cursor: pointer; }
    .send-btn:disabled { opacity: 0.4; cursor: not-allowed; }
  `]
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
