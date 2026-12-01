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
    return ['IP_Owner', 'Owner', 'Director', 'SecondSigner'].includes(this.api.clientRole);
  }

  get requiresOtp(): boolean {
    return this.card.action_type !== 'b2b_bank_message';
  }

  get canConfirmCard(): boolean {
    return !this.requiresOtp || this.canSign;
  }

  ngOnChanges(): void {
    this.otpCode = '';
    this.demoSmsBanner = '';
    this.state = 'pending';
    this.errorMessage = '';
  }

  requestDemoSms(): void {
    this.demoSmsBanner = 'Запрос SMS-кода...';
    const req$ = this.card.document_id
      ? this.api.getB2bDemoOtp(this.card.document_id)
      : this.api.requestDemoSmsCode(this.card.intent_id);

    req$.subscribe({
      next: (res) => {
        this.demoSmsBanner = res.sms_code ? `SMS от банка: код подтверждения ${res.sms_code}` : 'Код не получен.';
      },
      error: (err) => {
        this.demoSmsBanner = err?.error?.message || 'Нет прав на получение SMS-кода (RBAC).';
      }
    });
  }

  confirm(): void {
    if (this.loading || (this.requiresOtp && !this.otpCode.trim())) return;
    this.errorMessage = '';
    this.loading = true;

    if (this.card.action_type === 'b2b_bank_message') {
      this.api.sendB2bCorrespondence(this.card.title, this.card.purpose).subscribe({
        next: (res) => {
          this.loading = false;
          this.state = 'confirmed';
          this.executedTxId = res.message_id || 'MSG-SENT';
          this.api.notifyIntentResolved({
            intentId: this.card.intent_id,
            state: 'confirmed',
            transactionId: this.executedTxId,
            message: `Обращение отправлено в банк (${this.executedTxId})`,
            card: this.card
          });
          this.confirmed.emit();
        },
        error: (err) => {
          this.loading = false;
          this.errorMessage = err?.error?.message || 'Ошибка отправки обращения в банк.';
        }
      });
      return;
    }

    if (this.card.document_id) {
      const docId = this.card.document_id;
      const obs$ = this.card.action_type === 'b2b_document_reject'
        ? this.api.rejectB2bDocument(docId, this.card.purpose || 'Отклонено пользователем')
        : this.api.signB2bDocument(docId, 'OTP_SMS', this.otpCode.trim());

      obs$.subscribe({
        next: (doc) => {
          this.loading = false;
          this.state = 'confirmed';
          const docRef = doc.attributes.find((a) => a.enumName === 'COMMON_COLUMNS_DOC_REFERENCE')?.value;
          this.executedTxId = docRef || `DOC-${doc.id}`;
          this.api.notifyIntentResolved({
            intentId: this.card.intent_id,
            state: 'confirmed',
            transactionId: this.executedTxId,
            message: `Статус документа: ${doc.status.name} (${this.executedTxId})`,
            card: this.card
          });
          this.confirmed.emit();
        },
        error: (err) => {
          this.loading = false;
          this.errorMessage = err?.error?.message || 'Ошибка подписания платёжного документа.';
        }
      });
      return;
    }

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
    if (this.card.document_id || this.card.action_type === 'b2b_bank_message') {
      this.api.notifyIntentResolved({
        intentId: this.card.intent_id,
        state: 'cancelled',
        message: this.card.action_type === 'b2b_bank_message'
          ? 'Отправка обращения отменена пользователем.'
          : 'Подписание отменено пользователем.'
      });
      this.close.emit();
      return;
    }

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
