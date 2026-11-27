import { Component, EventEmitter, Input, OnInit, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  BankAccountDto,
  BankApiService,
  BankCardDto,
  ConfirmationActionCard,
  UiNavigationAction
} from '../services/bank-api.service';

@Component({
  selector: 'app-transfer-screen',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="transfer-overlay">
      <!-- Top Back Arrow (exact match to SberBank transfer screenshot) -->
      <header class="t-header">
        <button type="button" class="back-arrow" (click)="close.emit()" aria-label="Назад">
          <svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="#1C1D1F" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round">
            <line x1="19" y1="12" x2="5" y2="12" />
            <polyline points="12 19 5 12 12 5" />
          </svg>
        </button>
      </header>

      <h1 class="t-title">{{ screenTitle }}</h1>

      <!-- White Rounded Sber Card -->
      <div class="t-card">
        <p class="t-desc">{{ screenDesc }}</p>
        <p class="t-desc muted">За перевод денежных средств может взиматься комиссия.</p>

        <!-- Recipient Field (Card / Phone / ERIP Service) -->
        <div class="t-field">
          <input
            type="text"
            [(ngModel)]="recipient"
            [placeholder]="recipientPlaceholder" />
        </div>

        <!-- Bank Selector (for phone / card transfers) -->
        <div class="t-field" *ngIf="actionType !== 'erip_payment'">
          <select [(ngModel)]="bankName">
            <option value="">Банк получателя (необязательно)</option>
            <option value="Альфа-Банк">Альфа-Банк</option>
            <option value="СберБанк">СберБанк</option>
            <option value="ВТБ">ВТБ</option>
            <option value="Т-Банк">Т-Банк</option>
            <option value="Беларусбанк">Беларусбанк</option>
          </select>
        </div>

        <!-- Service / Contract for ERIP -->
        <div class="t-field" *ngIf="actionType === 'erip_payment'">
          <input
            type="text"
            [(ngModel)]="purpose"
            placeholder="Номер договора / лицевого счёта ЕРИП" />
        </div>

        <!-- Source Card / Account Selector -->
        <div class="t-field select-field">
          <label class="field-caption">С карты / счёта</label>
          <select [(ngModel)]="fromAccountRef">
            <option *ngFor="let a of accounts" [value]="a.account_ref">
              {{ a.title }} ({{ a.balance_rub | number:'1.0-0':'ru-RU' }} ₽)
            </option>
            <option *ngFor="let c of cards" [value]="c.account_ref">
              {{ c.payment_system }} {{ c.masked_pan }}
            </option>
          </select>
        </div>

        <!-- Amount + Currency Row (exact match to screenshot) -->
        <div class="amount-box">
          <input
            type="number"
            min="1"
            step="100"
            [(ngModel)]="amountRub"
            placeholder="Сумма перевода" />
          <select [(ngModel)]="currency" class="currency-pill">
            <option value="RUB">RUB</option>
            <option value="BYN">BYN</option>
          </select>
        </div>

        <div class="error-msg" *ngIf="errorMessage">{{ errorMessage }}</div>

        <button
          type="button"
          class="continue-btn"
          [disabled]="submitting"
          (click)="submit()">
          {{ submitting ? 'Проверка...' : 'Продолжить' }}
        </button>
      </div>
    </div>
  `,
  styles: [`
    .transfer-overlay {
      position: fixed;
      inset: 0;
      z-index: 55;
      margin: 0 auto;
      max-width: 430px;
      background: #f5f6f7;
      padding: 14px 16px calc(24px + var(--safe-bottom));
      overflow-y: auto;
      height: 100dvh;
    }

    @media (max-width: 480px) {
      .transfer-overlay {
        max-width: 100%;
      }
    }

    .t-header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      margin-bottom: 12px;
    }

    .back-arrow {
      border: none;
      background: transparent;
      padding: 6px 6px 6px 0;
      cursor: pointer;
      display: flex;
      align-items: center;
    }

    .fz-tag {
      background: var(--sber-green-soft);
      color: var(--sber-green-dark);
      font-size: 12px;
      font-weight: 700;
      padding: 5px 10px;
      border-radius: 999px;
    }

    .t-title {
      margin: 0 0 18px;
      font-size: 27px;
      font-weight: 800;
      line-height: 1.18;
      letter-spacing: -0.5px;
      color: var(--text-primary);
    }

    .t-card {
      background: #ffffff;
      border-radius: 24px;
      padding: 20px 16px;
      box-shadow: 0 4px 18px rgba(0, 0, 0, 0.04);
      display: flex;
      flex-direction: column;
      gap: 14px;
    }

    .t-desc {
      margin: 0;
      font-size: 15px;
      line-height: 1.45;
      color: var(--text-primary);
    }

    .t-desc.muted {
      color: #4f545b;
      margin-bottom: 4px;
    }

    .t-field {
      background: var(--bg-input);
      border-radius: 16px;
      min-height: 54px;
      padding: 0 16px;
      display: flex;
      flex-direction: column;
      justify-content: center;
    }

    .select-field {
      padding-top: 6px;
      padding-bottom: 6px;
    }

    .field-caption {
      font-size: 11.5px;
      color: var(--text-secondary);
      margin-bottom: 2px;
    }

    .t-field input,
    .t-field select {
      width: 100%;
      border: none;
      background: transparent;
      outline: none;
      font-size: 15.5px;
      color: var(--text-primary);
    }

    .t-field input::placeholder {
      color: #767a7f;
    }

    .amount-box {
      background: var(--bg-input);
      border-radius: 16px;
      height: 56px;
      padding: 0 10px 0 16px;
      display: flex;
      align-items: center;
      gap: 10px;
    }

    .amount-box input {
      flex: 1;
      border: none;
      background: transparent;
      outline: none;
      font-size: 16px;
      font-weight: 600;
      color: var(--text-primary);
    }

    .currency-pill {
      height: 38px;
      border: none;
      border-radius: 12px;
      background: #e1e4e8;
      padding: 0 12px;
      font-size: 14.5px;
      font-weight: 700;
      color: var(--text-primary);
      outline: none;
    }

    .error-msg {
      background: #fee2e2;
      color: #b91c1c;
      padding: 10px 12px;
      border-radius: 12px;
      font-size: 13px;
      font-weight: 600;
    }

    .continue-btn {
      margin-top: 6px;
      width: 100%;
      height: 54px;
      border: none;
      border-radius: 16px;
      background: var(--sber-green);
      color: #ffffff;
      font-size: 17px;
      font-weight: 600;
      cursor: pointer;
    }

    .continue-btn:disabled {
      opacity: 0.55;
      cursor: not-allowed;
    }
  `]
})
export class TransferScreenComponent implements OnInit {
  private readonly api = inject(BankApiService);

  @Input() navAction: UiNavigationAction | null = null;
  @Input() accounts: BankAccountDto[] = [];
  @Input() cards: BankCardDto[] = [];
  @Output() close = new EventEmitter<void>();
  @Output() prepared = new EventEmitter<ConfirmationActionCard>();

  actionType = 'card_transfer';
  screenTitle = 'Перевод на карту другого банка';
  screenDesc = 'Вы можете перевести деньги на карты других банков (Visa, Mastercard, Белкарт и МИР).';
  recipientPlaceholder = 'Номер карты получателя (16 цифр)';

  recipient = '';
  bankName = '';
  fromAccountRef = 'acc_main';
  amountRub: number | null = null;
  currency = 'RUB';
  purpose = '';
  submitting = false;
  errorMessage = '';

  ngOnInit(): void {
    const screen = this.navAction?.screen || 'transfer_card';
    const pre = this.navAction?.prefill || {};

    if (screen === 'transfer_phone') {
      this.actionType = 'phone_transfer';
      this.screenTitle = this.navAction?.title || 'Перевод по номеру телефона';
      this.screenDesc = this.navAction?.subtitle || 'Быстрый перевод по номеру телефона (СБП / межбанк) в любой банк.';
      this.recipientPlaceholder = 'Номер телефона получателя (+7 / +375)';
    } else if (screen === 'erip_payment') {
      this.actionType = 'erip_payment';
      this.screenTitle = this.navAction?.title || 'Оплата через ЕРИП';
      this.screenDesc = this.navAction?.subtitle || 'Оплата услуг через ЕРИП: интернет, связь, коммунальные услуги и налоги.';
      this.recipientPlaceholder = 'Название услуги ЕРИП';
    } else {
      this.actionType = 'card_transfer';
      this.screenTitle = this.navAction?.title || 'Перевод на карту другого банка';
      this.screenDesc = this.navAction?.subtitle || 'Вы можете перевести деньги на карты других банков (Visa, Mastercard, Белкарт и МИР).';
      this.recipientPlaceholder = 'Номер карты получателя (16 цифр)';
    }

    const rawRecipient = (pre['recipient'] || pre['service_name'] || '').replace(/\[(?:CARD|ACCOUNT|PASSPORT|SNILS|INN|BIK|PHONE|EMAIL|CLIENT_FIO)_\d+\]/g, '').trim();
    this.recipient = rawRecipient;
    this.bankName = pre['bank_name'] || '';
    this.fromAccountRef = pre['from_account_ref'] || this.accounts[0]?.account_ref || 'acc_main';
    if (pre['amount']) {
      const parsed = Number(pre['amount']);
      if (!Number.isNaN(parsed) && parsed > 0) this.amountRub = parsed;
    }
  }

  submit(): void {
    this.errorMessage = '';
    if (!this.recipient.trim()) {
      this.errorMessage = 'Укажите получателя (карту, телефон или услугу ЕРИП).';
      return;
    }
    if (!this.amountRub || this.amountRub <= 0) {
      this.errorMessage = 'Укажите сумму перевода больше 0.';
      return;
    }

    this.submitting = true;
    this.api
      .prepareDirectTransfer({
        action_type: this.actionType,
        from_account_ref: this.fromAccountRef,
        recipient: this.recipient.trim(),
        bank_name: this.bankName || undefined,
        amount_rub: this.amountRub,
        purpose: this.purpose || undefined
      })
      .subscribe({
        next: (res) => {
          this.submitting = false;
          if (res.ok && res.confirmation_card) {
            this.prepared.emit(res.confirmation_card);
          }
        },
        error: (err) => {
          this.submitting = false;
          this.errorMessage = err?.error?.message || err?.error?.error || 'Не удалось подготовить перевод. Проверьте бэкенд (:8088).';
        }
      });
  }
}
