import { Component, EventEmitter, Input, OnChanges, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { BankApiService, ConfirmationActionCard } from '../services/bank-api.service';

@Component({
  selector: 'app-confirm-popup',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="popup-backdrop" (click)="close.emit()">
      <div class="popup-sheet" (click)="$event.stopPropagation()">
        <div class="sheet-handle"></div>

        <!-- Pending State -->
        <ng-container *ngIf="state === 'pending'">
          <div class="sheet-top">
            <div class="sber-check-badge">₽</div>
            <div>
              <h2 class="sheet-title">{{ card.title }}</h2>
            </div>
          </div>

          <div class="summary-box">
            <div class="sum-row">
              <span>Счёт списания</span>
              <b>{{ card.from_account }}</b>
            </div>
            <div class="sum-row">
              <span>Получатель</span>
              <b>{{ card.recipient }}</b>
            </div>
            <div class="sum-row" *ngIf="card.bank_name">
              <span>Банк / канал</span>
              <b>{{ card.bank_name }}</b>
            </div>
            <div class="sum-row" *ngIf="card.amount_rub > 0">
              <span>Сумма операции</span>
              <b class="big-amt">{{ card.amount_rub | number:'1.2-2':'ru-RU' }} ₽</b>
            </div>
            <div class="sum-row" *ngIf="card.amount_rub > 0">
              <span>Комиссия</span>
              <b>{{ card.commission_rub | number:'1.2-2':'ru-RU' }} ₽</b>
            </div>
            <div class="sum-row">
              <span>Назначение</span>
              <span class="purpose-val">{{ card.purpose }}</span>
            </div>
          </div>

          <ng-container *ngIf="canSign; else noSignRights">
            <div class="otp-box">
              <label>Одноразовый код подтверждения (OTP)</label>
              <input type="text" [(ngModel)]="otpCode" placeholder="Введите 6-значный код из SMS" />
              <button type="button" class="sec-btn" style="margin-top:6px;padding:7px 10px;font-size:12px;" (click)="requestDemoSms()">
                Получить SMS-код (демо-канал)
              </button>
              <span class="otp-hint" *ngIf="demoSmsBanner">{{ demoSmsBanner }}</span>
            </div>

            <div class="err-box" *ngIf="errorMessage">{{ errorMessage }}</div>

            <button type="button" class="confirm-btn" [disabled]="loading || !otpCode.trim()" (click)="confirm()">
              {{ loading ? 'Выполняем...' : 'Подтвердить операцию' }}
            </button>
          </ng-container>

          <ng-template #noSignRights>
            <div class="err-box" style="background:#f8fafc;color:#334155;border:1px solid #cbd5e1;">
              Черновик операции создан. Для подписания и списания средств требуется роль владельца ИП (RBAC).
            </div>
          </ng-template>

          <div class="secondary-row">
            <button type="button" class="sec-btn" (click)="openForm.emit(card)">Открыть форму</button>
            <button type="button" class="sec-btn" (click)="cancel()">Отмена</button>
          </div>
        </ng-container>

        <!-- Success State -->
        <ng-container *ngIf="state === 'confirmed'">
          <div class="success-wrap">
            <div class="success-circle">
            <svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round">
              <polyline points="20 6 9 17 4 12" />
            </svg>
          </div>
            <h2>Операция выполнена!</h2>
            <p class="success-amount" *ngIf="card.amount_rub > 0">
              {{ card.amount_rub | number:'1.2-2':'ru-RU' }} ₽
            </p>
            <p class="success-sub">{{ card.recipient }} · {{ executedTxId }}</p>
            <button type="button" class="confirm-btn" (click)="close.emit()">Готово</button>
          </div>
        </ng-container>
      </div>
    </div>
  `,
  styles: [`
    .popup-backdrop {
      position: fixed;
      inset: 0;
      z-index: 80;
      background: rgba(18, 22, 28, 0.5);
      backdrop-filter: blur(4px);
      display: flex;
      align-items: flex-end;
      justify-content: center;
    }

    .popup-sheet {
      width: 100%;
      max-width: 430px;
      background: #ffffff;
      border-top-left-radius: 26px;
      border-top-right-radius: 26px;
      padding: 10px 18px calc(20px + var(--safe-bottom));
      box-shadow: 0 -10px 34px rgba(0, 0, 0, 0.16);
      display: flex;
      flex-direction: column;
      gap: 14px;
      animation: slideUp 0.2s ease-out;
    }

    @keyframes slideUp {
      from { transform: translateY(40px); opacity: 0.6; }
      to { transform: translateY(0); opacity: 1; }
    }

    .sheet-handle {
      width: 40px;
      height: 4px;
      border-radius: 99px;
      background: #d5d8dc;
      margin: 0 auto 4px;
    }

    .sheet-top {
      display: flex;
      align-items: center;
      gap: 12px;
    }

    .sber-check-badge {
      width: 44px;
      height: 44px;
      min-width: 44px;
      border-radius: 14px;
      background: var(--sber-green-soft);
      color: var(--sber-green);
      font-size: 22px;
      font-weight: 800;
      display: flex;
      align-items: center;
      justify-content: center;
    }

    .sheet-title {
      margin: 0 0 4px;
      font-size: 18px;
      font-weight: 800;
    }

    .sheet-badges {
      display: flex;
      gap: 6px;
      flex-wrap: wrap;
    }

    .b-green {
      background: var(--sber-green-soft);
      color: var(--sber-green-dark);
      font-size: 11px;
      font-weight: 700;
      padding: 3px 8px;
      border-radius: 6px;
    }

    .summary-box {
      background: #f5f6f7;
      border-radius: 18px;
      padding: 14px;
      display: flex;
      flex-direction: column;
      gap: 9px;
      font-size: 13.5px;
    }

    .sum-row {
      display: flex;
      justify-content: space-between;
      gap: 10px;
      align-items: baseline;
    }

    .sum-row span:first-child {
      color: var(--text-secondary);
    }

    .big-amt {
      font-size: 18px;
      color: var(--text-primary);
    }

    .purpose-val {
      text-align: right;
      font-weight: 500;
    }

    .otp-box {
      display: flex;
      flex-direction: column;
      gap: 6px;
    }

    .otp-box label {
      font-size: 12.5px;
      font-weight: 600;
      color: var(--text-secondary);
    }

    .otp-box input {
      height: 48px;
      border: none;
      border-radius: 14px;
      background: var(--bg-input);
      padding: 0 14px;
      font-size: 16px;
      font-weight: 700;
      letter-spacing: 2px;
      outline: none;
    }

    .otp-hint {
      font-size: 12px;
      color: var(--sber-green-dark);
    }

    .err-box {
      background: #fee2e2;
      color: #b91c1c;
      padding: 10px 12px;
      border-radius: 12px;
      font-size: 13px;
      font-weight: 600;
    }

    .confirm-btn {
      width: 100%;
      height: 52px;
      border: none;
      border-radius: 16px;
      background: var(--sber-green);
      color: #ffffff;
      font-size: 16.5px;
      font-weight: 700;
      cursor: pointer;
    }

    .confirm-btn:disabled {
      opacity: 0.55;
    }

    .secondary-row {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 10px;
    }

    .sec-btn {
      height: 44px;
      border: none;
      border-radius: 14px;
      background: #eceeef;
      color: var(--text-primary);
      font-size: 14px;
      font-weight: 600;
      cursor: pointer;
    }

    .success-wrap {
      text-align: center;
      padding: 12px 0;
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 10px;
    }

    .success-circle {
      width: 64px;
      height: 64px;
      border-radius: 50%;
      background: var(--sber-green);
      color: #fff;
      font-size: 32px;
      font-weight: 800;
      display: flex;
      align-items: center;
      justify-content: center;
    }

    .success-wrap h2 {
      margin: 0;
      font-size: 21px;
      font-weight: 800;
    }

    .success-amount {
      margin: 0;
      font-size: 26px;
      font-weight: 800;
      color: var(--sber-green);
    }

    .success-sub {
      margin: 0 0 8px;
      font-size: 13.5px;
      color: var(--text-secondary);
    }
  `]
})
export class ConfirmPopupComponent implements OnChanges {
  private readonly api = inject(BankApiService);

  @Input({ required: true }) card!: ConfirmationActionCard;
  @Output() close = new EventEmitter<void>();
  @Output() confirmed = new EventEmitter<void>();
  @Output() openForm = new EventEmitter<ConfirmationActionCard>();

  otpCode = '';
  demoSmsBanner = '';
  loading = false;
  state: 'pending' | 'confirmed' = 'pending';
  executedTxId = '';
  errorMessage = '';

  get canSign(): boolean {
    return this.api.clientRole === 'IP_Owner';
  }

  ngOnChanges(): void {
    this.otpCode = '';
    this.demoSmsBanner = '';
    this.state = 'pending';
    this.errorMessage = '';
  }

  requestDemoSms(): void {
    this.demoSmsBanner = 'Запрос SMS-кода...';
    this.api.requestDemoSmsCode(this.card.intent_id).subscribe({
      next: (res) => {
        this.demoSmsBanner = res.sms_code ? `SMS от банка: код подтверждения ${res.sms_code}` : 'Код не получен.';
      },
      error: (err) => {
        this.demoSmsBanner = err?.error?.message || 'Нет прав на получение SMS-кода (RBAC).';
      }
    });
  }

  confirm(): void {
    if (this.loading || !this.otpCode.trim()) return;
    this.errorMessage = '';
    this.loading = true;
    this.api.confirmPayment(this.card.intent_id, this.otpCode).subscribe({
      next: (res) => {
        this.loading = false;
        if (res.ok) {
          this.state = 'confirmed';
          this.executedTxId = res.transaction_id || 'OK';
          this.api.notifyIntentResolved({
            intentId: this.card.intent_id,
            state: 'confirmed',
            transactionId: this.executedTxId,
            message: `Операция выполнена (${this.executedTxId})`,
            card: this.card
          });
          this.confirmed.emit();
        } else {
          this.errorMessage = res.message || 'Ошибка подтверждения.';
        }
      },
      error: (err) => {
        this.loading = false;
        this.errorMessage = err?.error?.message || 'Неверный код или недостаточно прав подписи (RBAC).';
      }
    });
  }

  cancel(): void {
    this.api.cancelPayment(this.card.intent_id).subscribe({
      next: () => this.close.emit(),
      error: () => {
        this.api.notifyIntentResolved({
          intentId: this.card.intent_id,
          state: 'cancelled',
          message: 'Операция отменена пользователем.'
        });
        this.close.emit();
      }
    });
  }
}
