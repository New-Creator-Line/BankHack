import { Component, EventEmitter, Input, OnChanges, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { BankApiService, ConfirmationActionCard } from '../services/bank-api.service';

@Component({
  selector: 'app-confirm-popup',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './confirm-popup.component.html',
  styleUrl: './confirm-popup.component.scss'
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
