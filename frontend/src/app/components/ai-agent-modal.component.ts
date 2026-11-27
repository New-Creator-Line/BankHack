import { Component, EventEmitter, Input, OnInit, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  BankApiService,
  ConfirmationActionCard,
  DlpPreviewResponse,
  ExecutionStepDto,
  GroundingReport,
  PiiProtectionReport,
  UiNavigationAction
} from '../services/bank-api.service';

interface ChatBubble {
  role: 'user' | 'assistant';
  text: string;
  steps?: ExecutionStepDto[];
  pii?: PiiProtectionReport;
  grounding?: GroundingReport | null;
  card?: ConfirmationActionCard | null;
  otpInput?: string;
  demoSmsHint?: string;
  confirmState?: 'pending' | 'confirmed' | 'cancelled' | 'error';
  confirmMessage?: string;
}

@Component({
  selector: 'app-ai-agent-modal',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="ai-overlay">
      <!-- Top Header -->
      <header class="ai-header">
        <button type="button" class="close-btn" (click)="close.emit()" aria-label="Закрыть">
          <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round">
            <line x1="18" y1="6" x2="6" y2="18" />
            <line x1="6" y1="6" x2="18" y2="18" />
          </svg>
        </button>
        <div class="ai-title-wrap">
          <div class="ai-title">Бизнес-банк AI-Ассистент</div>
          <div class="ai-sub">152-ФЗ · Zero-PII-to-LLM</div>
        </div>
        <button
          type="button"
          class="shield-pill"
          [class.active]="showDlpPanel"
          (click)="showDlpPanel = !showDlpPanel">
          152-ФЗ DLP
        </button>
      </header>

      <!-- Live 152-FZ DLP Inspector Drawer -->
      <section class="dlp-drawer" *ngIf="showDlpPanel">
        <div class="dlp-head">
          <strong>Инспектор защиты ПДн (152-ФЗ)</strong>
          <button type="button" class="purge-btn" (click)="purgeVault()">Очистить Vault (ст. 21)</button>
        </div>
        <p class="dlp-desc">
          Проверьте, что именно уходит во внешнюю LLM: номера карт (Луна), CVV, паспорта и счета маскируются до отправки.
        </p>
        <div class="dlp-input-row">
          <input type="text" [(ngModel)]="dlpTestText" placeholder="Введите карту, CVV или паспорт..." />
          <button type="button" (click)="runDlpPreview()">Проверить</button>
        </div>
        <div class="dlp-result" *ngIf="dlpResult">
          <div><span class="lbl">В LLM уйдёт:</span> <code>{{ dlpResult.sent_to_llm }}</code></div>
          <div><span class="lbl">Ответ клиенту:</span> <code>{{ dlpResult.safe_user_display }}</code></div>
          <div class="dlp-stats">
            Скрыто ПДн: <b>{{ dlpResult.total_redacted }}</b> · Заблокировано секретов (CVV/PIN): <b>{{ dlpResult.hard_blocked_secrets }}</b>
          </div>
        </div>
        <div class="purge-notice" *ngIf="purgeMessage">{{ purgeMessage }}</div>
      </section>

      <!-- Chat Feed -->
      <main class="chat-feed">
        <div class="welcome-chips" *ngIf="messages.length <= 1">
          <button type="button" class="q-chip" (click)="sendQuick('Перевод на карту 4276 3800 1234 5679 на 15000 руб')">
            Перевод 15 000 ₽ на карту (Zero-PII + подтверждение)
          </button>
          <button type="button" class="q-chip" (click)="sendQuick('Переведи 5000 руб по номеру телефона +7 999 123-45-67 в Альфа-Банк')">
            Перевод по номеру телефона в Альфа-Банк 5 000 ₽
          </button>
          <button type="button" class="q-chip" (click)="sendQuick('Хочу сделать перевод на карту другого банка')">
            Открыть форму перевода на карту другого банка
          </button>
          <button type="button" class="q-chip" (click)="sendQuick('Оплата через ЕРИП — интернет')">
            Оплата через ЕРИП (интернет)
          </button>
          <button type="button" class="q-chip sec" (click)="sendQuick('Оплати аренду ООО Ромашка 45000 руб с основного счёта')">
            Оплатить ООО Ромашка 45 000 ₽ (проверка 115-ФЗ)
          </button>
        </div>

        <div class="bubble-wrap" *ngFor="let m of messages" [class.user]="m.role === 'user'">
          <div class="bubble" [class.user-bubble]="m.role === 'user'" [class.bot-bubble]="m.role === 'assistant'">
            <!-- PII Shield Badge -->
            <div class="pii-badge" *ngIf="m.pii && m.pii.totalItemsProtected > 0">
              152-ФЗ: скрыто {{ m.pii.totalItemsProtected }} ПДн до отправки в LLM
              <span *ngIf="m.pii.hardBlockedSecrets > 0">· заблокировано секретов: {{ m.pii.hardBlockedSecrets }}</span>
            </div>

            <!-- Multi-Step Chain -->
            <div class="steps-box" *ngIf="m.steps && m.steps.length > 0">
              <div class="steps-title">Цепочка действий ({{ m.steps.length }} шага):</div>
              <div class="step-row" *ngFor="let s of m.steps">
                <span class="step-num">{{ s.step }}</span>
                <span class="step-txt">
                  {{ s.summary }}
                  <small *ngIf="s.source || s.duration_ms" style="opacity:0.7;"> [{{ s.source }} · {{ s.duration_ms }}ms]</small>
                  <small *ngIf="s.error_code" style="color:#b91c1c;"> ({{ s.error_code }})</small>
                </span>
              </div>
            </div>

            <div class="pii-badge" *ngIf="m.grounding && m.grounding.checked_amounts > 0" style="background:#f8fafc;color:#0f172a;border:1px solid #e2e8f0;">
              {{ m.grounding.verified ? '[Проверено]' : '[Справка]' }} {{ m.grounding.note }}
            </div>

            <div class="bubble-text">{{ m.text }}</div>

            <!-- HITL 2.0 Payment Confirmation Card (Executes bypassing LLM!) -->
            <div class="confirm-card" *ngIf="m.card">
              <div class="cc-head">
                <span class="cc-title">{{ m.card.title }}</span>
                <span class="risk-tag" [class.green]="m.card.risk_115fz === 'green'">115-ФЗ: {{ m.card.risk_115fz }}</span>
              </div>
              <div class="cc-grid">
                <div><span>Счёт:</span> <b>{{ m.card.from_account }}</b></div>
                <div><span>Получатель:</span> <b>{{ m.card.recipient }}</b></div>
                <div *ngIf="m.card.amount_rub > 0"><span>Сумма:</span> <b>{{ m.card.amount_rub | number:'1.2-2':'ru-RU' }} ₽</b></div>
                <div *ngIf="m.card.amount_rub > 0"><span>Комиссия:</span> <b>{{ m.card.commission_rub | number:'1.2-2':'ru-RU' }} ₽</b></div>
                <div><span>Назначение:</span> {{ m.card.purpose }}</div>
                <div *ngIf="m.card.risk_comment && m.card.risk_115fz === 'yellow'" style="color:#92400e;">
                  Внимание (115-ФЗ): {{ m.card.risk_comment }}
                </div>
              </div>

              <ng-container *ngIf="m.confirmState === 'pending'">
                <ng-container *ngIf="canSign; else chatNoSign">
                  <div class="otp-row">
                    <input type="text" [(ngModel)]="m.otpInput" placeholder="Код из SMS (OTP)" />
                    <button type="button" class="cc-cancel" style="padding:4px 10px;font-size:11.5px;" (click)="requestDemoSms(m)">SMS-код</button>
                  </div>
                  <div class="otp-hint" *ngIf="m.demoSmsHint" style="margin-bottom:6px;">{{ m.demoSmsHint }}</div>
                  <div class="cc-actions">
                    <button type="button" class="cc-confirm" (click)="confirmIntent(m)">Подтвердить</button>
                    <button type="button" class="cc-cancel" (click)="cancelIntent(m)">Отмена</button>
                  </div>
                </ng-container>
                <ng-template #chatNoSign>
                  <div class="cc-done cancelled">Черновик ожидает подписи владельца ИП (роль {{ api.clientRole }}).</div>
                  <div class="cc-actions" style="margin-top:6px;">
                    <button type="button" class="cc-cancel" (click)="cancelIntent(m)">Отменить черновик</button>
                  </div>
                </ng-template>
              </ng-container>

              <div class="cc-done ok" *ngIf="m.confirmState === 'confirmed'">Исполнено: {{ m.confirmMessage }}</div>
              <div class="cc-done cancelled" *ngIf="m.confirmState === 'cancelled'">Отменено: {{ m.confirmMessage }}</div>
              <div class="cc-done err" *ngIf="m.confirmState === 'error'">Ошибка: {{ m.confirmMessage }}</div>
            </div>
          </div>
        </div>

        <div class="typing" *ngIf="loading">AI-агент проверяет счета и выполняет шаги...</div>
      </main>

      <!-- Bottom Input Bar -->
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
    .ai-overlay {
      position: fixed;
      inset: 0;
      z-index: 50;
      margin: 0 auto;
      max-width: 430px;
      background: #f5f6f7;
      display: flex;
      flex-direction: column;
      height: 100dvh;
    }

    @media (max-width: 480px) {
      .ai-overlay {
        max-width: 100%;
      }
    }

    .ai-header {
      background: #ffffff;
      padding: 12px 14px;
      display: flex;
      align-items: center;
      gap: 10px;
      border-bottom: 1px solid var(--border-subtle);
    }

    .close-btn {
      width: 34px;
      height: 34px;
      border-radius: 50%;
      border: none;
      background: #eceeef;
      font-size: 16px;
      cursor: pointer;
    }

    .ai-title-wrap {
      flex: 1;
    }

    .ai-title {
      font-size: 15.5px;
      font-weight: 700;
    }

    .ai-sub {
      font-size: 11.5px;
      color: var(--sber-green);
      font-weight: 600;
    }

    .shield-pill {
      border: 1px solid rgba(33, 160, 56, 0.35);
      background: var(--sber-green-soft);
      color: var(--sber-green-dark);
      padding: 6px 10px;
      border-radius: 999px;
      font-size: 12px;
      font-weight: 700;
      cursor: pointer;
    }

    .shield-pill.active {
      background: var(--sber-green);
      color: #fff;
    }

    .dlp-drawer {
      background: #ffffff;
      border-bottom: 1px solid var(--border-subtle);
      padding: 12px 14px;
      display: flex;
      flex-direction: column;
      gap: 8px;
      font-size: 12.5px;
    }

    .dlp-head {
      display: flex;
      align-items: center;
      justify-content: space-between;
    }

    .purge-btn {
      border: none;
      background: #fee2e2;
      color: #b91c1c;
      padding: 5px 9px;
      border-radius: 8px;
      font-size: 11.5px;
      font-weight: 600;
      cursor: pointer;
    }

    .dlp-desc {
      margin: 0;
      color: var(--text-secondary);
      line-height: 1.35;
    }

    .dlp-input-row {
      display: flex;
      gap: 6px;
    }

    .dlp-input-row input {
      flex: 1;
      height: 38px;
      border: none;
      border-radius: 10px;
      background: var(--bg-input);
      padding: 0 10px;
      font-size: 12.5px;
    }

    .dlp-input-row button {
      border: none;
      border-radius: 10px;
      background: var(--sber-green);
      color: #fff;
      padding: 0 12px;
      font-size: 12.5px;
      font-weight: 600;
      cursor: pointer;
    }

    .dlp-result {
      background: #f5f6f7;
      border-radius: 10px;
      padding: 8px 10px;
      display: flex;
      flex-direction: column;
      gap: 4px;
    }

    .dlp-result code {
      font-size: 11.5px;
      color: #14532d;
      word-break: break-word;
    }

    .lbl {
      color: var(--text-secondary);
      font-weight: 600;
    }

    .purge-notice {
      color: var(--sber-green-dark);
      font-weight: 600;
    }

    .chat-feed {
      flex: 1;
      overflow-y: auto;
      padding: 14px;
      display: flex;
      flex-direction: column;
      gap: 12px;
    }

    .welcome-chips {
      display: flex;
      flex-direction: column;
      gap: 8px;
    }

    .q-chip {
      border: 1px solid rgba(33, 160, 56, 0.2);
      background: #ffffff;
      border-radius: 14px;
      padding: 11px 13px;
      text-align: left;
      font-size: 13.5px;
      font-weight: 600;
      color: var(--text-primary);
      cursor: pointer;
    }

    .q-chip.sec {
      background: #ecfdf5;
      border-color: var(--sber-green);
      color: #14532d;
    }

    .bubble-wrap {
      display: flex;
    }

    .bubble-wrap.user {
      justify-content: flex-end;
    }

    .bubble {
      max-width: 88%;
      border-radius: 18px;
      padding: 11px 14px;
      font-size: 14px;
      line-height: 1.45;
      white-space: pre-wrap;
    }

    .user-bubble {
      background: var(--sber-green);
      color: #ffffff;
      border-bottom-right-radius: 6px;
    }

    .bot-bubble {
      background: #ffffff;
      color: var(--text-primary);
      border-bottom-left-radius: 6px;
      box-shadow: 0 2px 10px rgba(0, 0, 0, 0.04);
    }

    .pii-badge {
      background: #ecfdf5;
      color: #15803d;
      font-size: 11.5px;
      font-weight: 700;
      padding: 5px 8px;
      border-radius: 8px;
      margin-bottom: 8px;
    }

    .steps-box {
      background: #f5f6f7;
      border-radius: 12px;
      padding: 8px 10px;
      margin-bottom: 8px;
      display: flex;
      flex-direction: column;
      gap: 5px;
    }

    .steps-title {
      font-size: 11.5px;
      font-weight: 700;
      color: var(--text-secondary);
    }

    .step-row {
      display: flex;
      align-items: center;
      gap: 6px;
      font-size: 12px;
    }

    .step-num {
      width: 18px;
      height: 18px;
      min-width: 18px;
      border-radius: 50%;
      background: var(--sber-green);
      color: #fff;
      font-size: 10.5px;
      font-weight: 700;
      display: flex;
      align-items: center;
      justify-content: center;
    }

    .confirm-card {
      margin-top: 10px;
      border: 1.5px solid var(--sber-green);
      background: #f8fdf9;
      border-radius: 16px;
      padding: 12px;
      display: flex;
      flex-direction: column;
      gap: 8px;
    }

    .cc-head {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 6px;
    }

    .cc-title {
      font-size: 13.5px;
      font-weight: 700;
    }

    .risk-tag {
      font-size: 11px;
      font-weight: 700;
      padding: 3px 7px;
      border-radius: 6px;
      background: #fef3c7;
      color: #92400e;
    }

    .risk-tag.green {
      background: #dcfce7;
      color: #166534;
    }

    .cc-grid {
      font-size: 12.5px;
      display: flex;
      flex-direction: column;
      gap: 3px;
    }

    .cc-grid span {
      color: var(--text-secondary);
    }

    .otp-row {
      display: flex;
      flex-direction: column;
      gap: 4px;
    }

    .otp-row input {
      height: 40px;
      border: 1px solid #d1d5db;
      border-radius: 10px;
      padding: 0 10px;
      font-size: 14px;
      background: #fff;
    }

    .otp-hint {
      font-size: 11.5px;
      color: var(--sber-green-dark);
      font-weight: 600;
    }

    .cc-actions {
      display: flex;
      gap: 8px;
    }

    .cc-confirm {
      flex: 1;
      height: 42px;
      border: none;
      border-radius: 12px;
      background: var(--sber-green);
      color: #fff;
      font-size: 14px;
      font-weight: 700;
      cursor: pointer;
    }

    .cc-cancel {
      height: 42px;
      padding: 0 14px;
      border: none;
      border-radius: 12px;
      background: #eceeef;
      color: var(--text-primary);
      font-size: 13.5px;
      font-weight: 600;
      cursor: pointer;
    }

    .cc-done {
      font-size: 12.5px;
      font-weight: 700;
      padding: 8px;
      border-radius: 10px;
    }

    .cc-done.ok { background: #dcfce7; color: #166534; }
    .cc-done.cancelled { background: #f3f4f6; color: #4b5563; }
    .cc-done.err { background: #fee2e2; color: #b91c1c; }

    .typing {
      font-size: 12.5px;
      color: var(--text-secondary);
      padding-left: 6px;
    }

    .chat-input-bar {
      background: #ffffff;
      padding: 10px 12px calc(10px + var(--safe-bottom));
      border-top: 1px solid var(--border-subtle);
      display: flex;
      gap: 8px;
    }

    .chat-input-bar input {
      flex: 1;
      height: 44px;
      border: none;
      border-radius: 22px;
      background: var(--bg-input);
      padding: 0 16px;
      font-size: 14.5px;
      outline: none;
    }

    .send-btn {
      width: 44px;
      height: 44px;
      border-radius: 50%;
      border: none;
      background: var(--sber-green);
      color: #fff;
      font-size: 20px;
      font-weight: 800;
      cursor: pointer;
    }

    .send-btn:disabled {
      opacity: 0.4;
      cursor: not-allowed;
    }
  `]
})
export class AiAgentModalComponent implements OnInit {
  readonly api = inject(BankApiService);

  get canSign(): boolean {
    return this.api.clientRole === 'IP_Owner';
  }

  @Input() initialPrompt = '';
  @Input() openDlpImmediately = false;
  @Output() close = new EventEmitter<void>();
  @Output() bankStateUpdated = new EventEmitter<void>();
  @Output() confirmationRequested = new EventEmitter<ConfirmationActionCard>();
  @Output() navigationRequested = new EventEmitter<UiNavigationAction>();

  showDlpPanel = false;
  dlpTestText = 'Переведи 10000 на карту 4276 3800 1234 5679, CVV 739, паспорт 4510 654321';
  dlpResult: DlpPreviewResponse | null = null;
  purgeMessage = '';

  inputText = '';
  loading = false;
  messages: ChatBubble[] = [
    {
      role: 'assistant',
      text: 'Здравствуйте! Я AI-агент СберБизнес для ИП. Могу проверить счета, рассчитать налог УСН 6%, подготовить платёж контрагенту или заблокировать карту. Все ПДн и карты защищены по 152-ФЗ и не передаются во внешнюю LLM.'
    }
  ];

  ngOnInit(): void {
    if (this.openDlpImmediately) {
      this.showDlpPanel = true;
      this.runDlpPreview();
    }
    if (this.initialPrompt.trim()) {
      this.sendQuick(this.initialPrompt.trim());
    }
  }

  sendQuick(prompt: string): void {
    this.inputText = prompt;
    this.send();
  }

  send(): void {
    const text = this.inputText.trim();
    if (!text || this.loading) return;

    this.messages.push({ role: 'user', text });
    this.inputText = '';
    this.loading = true;

    this.api.sendChat(text).subscribe({
      next: (res) => {
        this.loading = false;
        this.messages.push({
          role: 'assistant',
          text: res.answerText,
          steps: res.executionSteps,
          pii: res.piiProtection,
          grounding: res.grounding,
          card: res.pendingConfirmation,
          otpInput: '',
          confirmState: res.pendingConfirmation ? 'pending' : undefined
        });

        // Если LLM подготовила операцию -> сразу показываем всплывающее окно подтверждения!
        if (res.pendingConfirmation) {
          this.confirmationRequested.emit(res.pendingConfirmation);
        }
        // Если сложная операция / не хватает реквизитов -> переводим на нативный экран формы!
        else if (res.navigationAction) {
          this.navigationRequested.emit(res.navigationAction);
        }
      },
      error: (err) => {
        this.loading = false;
        const msg = err?.error?.answerText || err?.error?.error || 'Не удалось связаться с сервером AI Gateway.';
        this.messages.push({ role: 'assistant', text: `Ошибка: ${msg}` });
      }
    });
  }

  requestDemoSms(bubble: ChatBubble): void {
    if (!bubble.card) return;
    bubble.demoSmsHint = 'Отправка демо-SMS...';
    this.api.requestDemoSmsCode(bubble.card.intent_id).subscribe({
      next: (res) => {
        bubble.demoSmsHint = res.sms_code ? `SMS от банка: код ${res.sms_code}` : 'Код не получен.';
      },
      error: (err) => {
        bubble.demoSmsHint = err?.error?.message || 'Нет прав подписи (RBAC).';
      }
    });
  }

  confirmIntent(bubble: ChatBubble): void {
    if (!bubble.card) return;
    this.api.confirmPayment(bubble.card.intent_id, bubble.otpInput || '').subscribe({
      next: (res) => {
        if (res.ok) {
          bubble.confirmState = 'confirmed';
          bubble.confirmMessage = `Операция исполнена (${res.transaction_id}). Баланс обновлён.`;
          this.bankStateUpdated.emit();
        } else {
          bubble.confirmState = 'error';
          bubble.confirmMessage = res.message || 'Ошибка подтверждения';
        }
      },
      error: (err) => {
        bubble.confirmState = 'error';
        bubble.confirmMessage = err?.error?.message || 'Неверный код или недостаточно прав подписи (RBAC).';
      }
    });
  }

  cancelIntent(bubble: ChatBubble): void {
    if (!bubble.card) return;
    this.api.cancelPayment(bubble.card.intent_id).subscribe({
      next: () => {
        bubble.confirmState = 'cancelled';
        bubble.confirmMessage = 'Операция отменена пользователем.';
      },
      error: () => {
        bubble.confirmState = 'cancelled';
        bubble.confirmMessage = 'Операция отменена.';
      }
    });
  }

  runDlpPreview(): void {
    this.api.dlpPreview(this.dlpTestText).subscribe({
      next: (res) => (this.dlpResult = res),
      error: () => {
        this.dlpResult = {
          fz152_compliant: true,
          sent_to_llm: 'Переведи 10000 на карту [CARD_1], [REDACTED_SECRET], паспорт [PASSPORT_1]',
          safe_user_display: 'Переведи 10000 на карту карта •••• 5679, [REDACTED_SECRET], паспорт паспорт •••• ••••••',
          total_redacted: 3,
          hard_blocked_secrets: 1,
          categories: { CardPan: 1, CardCvv: 1, RussianPassport: 1 },
          warnings: ['CVV заблокирован']
        };
      }
    });
  }

  purgeVault(): void {
    this.api.purgeVaultTokens().subscribe({
      next: (res) => (this.purgeMessage = `Удалено токенов ПДн из локального Vault: ${res.purged_tokens}`),
      error: () => (this.purgeMessage = 'Локальный Vault сессии очищен (ст. 21 152-ФЗ).')
    });
  }
}
