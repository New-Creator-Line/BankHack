import { Component, EventEmitter, Input, OnChanges, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  B2bDocumentDetailDto,
  BankApiService,
  ConfirmationActionCard,
  DocumentActionKey,
  DocumentSliderItem
} from '../services/bank-api.service';

@Component({
  selector: 'app-document-detail-sheet',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './document-detail-sheet.component.html',
  styleUrl: './document-detail-sheet.component.scss'
})
export class DocumentDetailSheetComponent implements OnChanges {
  readonly api = inject(BankApiService);

  @Input({ required: true }) item!: DocumentSliderItem;
  @Output() close = new EventEmitter<void>();
  @Output() signRequested = new EventEmitter<ConfirmationActionCard>();
  @Output() repeatRequested = new EventEmitter<DocumentSliderItem>();

  detail: B2bDocumentDetailDto | null = null;
  loading = false;
  actionError = '';
  actionNotice = '';

  editMode = false;
  editAmount = 0;
  editPurpose = '';

  rejectMode = false;
  rejectReason = '';

  ngOnChanges(): void {
    this.detail = null;
    this.editMode = false;
    this.rejectMode = false;
    this.actionError = '';
    this.actionNotice = '';
    this.editAmount = this.item.amount;
    this.editPurpose = this.item.purpose;
    this.loadDetails();
  }

  private loadDetails(): void {
    this.loading = true;
    this.api.getB2bDocumentDetails(this.item.document_id).subscribe({
      next: (doc) => {
        this.loading = false;
        this.detail = doc;
        const amt = Number(this.attr('COMMON_COLUMNS_AMOUNT') || this.item.amount);
        this.editAmount = Number.isFinite(amt) ? amt : this.item.amount;
        this.editPurpose = this.attr('PAYMENT_PURPOSE') || this.item.purpose;
      },
      error: () => {
        this.loading = false;
      }
    });
  }

  attr(name: string): string {
    return this.detail?.attributes.find((a) => a.enumName === name)?.value ?? '';
  }

  hasAction(action: DocumentActionKey): boolean {
    return this.item.allowed_actions.includes(action);
  }

  triggerSign(): void {
    const cid = this.api.getB2bClientId();
    const card: ConfirmationActionCard = {
      intent_id: `doc-${this.item.document_id}-${Date.now()}`,
      action_type: 'b2b_document_sign',
      title: `Платёжное поручение № ${this.item.doc_number}`,
      from_account: this.attr('COMMON_COLUMNS_CUSTOMER_ACCOUNT') || this.item.customer_account_masked,
      recipient: this.item.counterparty_name,
      amount_rub: this.item.amount,
      commission_rub: 0,
      total_debit_rub: this.item.amount,
      purpose: this.item.purpose || 'Оплата по договору',
      risk_115fz: 'green',
      expires_at_utc: new Date(Date.now() + 15 * 60000).toISOString(),
      confirm_endpoint: `/api/v1/clients/${cid}/documents/${this.item.document_id}/sign`,
      bank_name: this.attr('CONTRAGENT_BANK_NAME') || undefined,
      channel: 'OTP_SMS / ЭЦП',
      currency: this.item.currency || 'BYN',
      document_id: this.item.document_id
    };
    this.signRequested.emit(card);
  }

  openEdit(): void {
    this.rejectMode = false;
    this.actionError = '';
    this.editMode = !this.editMode;
  }

  saveEdit(): void {
    if (this.loading) return;
    if (!this.editAmount || this.editAmount <= 0 || !this.editPurpose.trim()) {
      this.actionError = 'Укажите положительную сумму и назначение платежа.';
      return;
    }
    this.loading = true;
    this.actionError = '';
    this.api
      .patchB2bDocument(
        this.item.document_id,
        {
          attributes: [
            { enumName: 'COMMON_COLUMNS_AMOUNT', value: this.editAmount.toFixed(2) },
            { enumName: 'PAYMENT_PURPOSE', value: this.editPurpose.trim() }
          ]
        },
        'edit'
      )
      .subscribe({
        next: (doc) => {
          this.loading = false;
          this.detail = doc;
          this.editMode = false;
          this.actionNotice = `Документ обновлён. Статус: ${doc.status.name}`;
        },
        error: (err) => {
          this.loading = false;
          this.actionError = err?.error?.message || 'Не удалось сохранить изменения документа.';
        }
      });
  }

  openReject(): void {
    this.editMode = false;
    this.actionError = '';
    this.rejectMode = !this.rejectMode;
  }

  submitReject(): void {
    if (this.loading || !this.rejectReason.trim()) {
      this.actionError = 'Укажите причину отклонения/отзыва.';
      return;
    }
    this.loading = true;
    this.actionError = '';
    this.api.rejectB2bDocument(this.item.document_id, this.rejectReason.trim()).subscribe({
      next: (doc) => {
        this.loading = false;
        this.detail = doc;
        this.rejectMode = false;
        this.actionNotice = 'Документ отклонён/отозван.';
      },
      error: (err) => {
        this.loading = false;
        this.actionError = err?.error?.message || 'Не удалось отклонить документ.';
      }
    });
  }

  toggleFavorite(): void {
    if (this.loading) return;
    this.loading = true;
    const target = !this.item.is_favorite;
    this.api.patchB2bDocument(this.item.document_id, { isFavorite: target }, 'favorite').subscribe({
      next: (doc) => {
        this.loading = false;
        this.detail = doc;
        this.actionNotice = target ? 'Добавлено в избранное.' : 'Убрано из избранного.';
      },
      error: (err) => {
        this.loading = false;
        this.actionError = err?.error?.message || 'Ошибка обновления избранного.';
      }
    });
  }

  printForm(): void {
    const ref = this.attr('COMMON_COLUMNS_DOC_REFERENCE') || `PAYDOCBY-${this.item.doc_number}`;
    const payerAcc = this.attr('COMMON_COLUMNS_CUSTOMER_ACCOUNT') || this.item.customer_account_masked;
    const payerUnp = this.attr('COMMON_COLUMNS_CUSTOMER_UNP') || '—';
    const cpAcc = this.attr('COMMON_COLUMNS_CONTRAGENT_ACCOUNT') || this.item.counterparty_account_masked;
    const bankName = this.attr('CONTRAGENT_BANK_NAME') || 'ОАО Сбер Банк';
    const bic = this.attr('COMMON_COLUMNS_CONTRAGENT_BANK_BIC') || 'BPSBBY2X';
    const text = [
      `ПЛАТЁЖНОЕ ПОРУЧЕНИЕ № ${this.item.doc_number} (${this.item.doc_date})`,
      `Референс: ${ref}`,
      `Статус: ${this.item.status_name}`,
      `Сумма: ${this.item.amount.toFixed(2)} ${this.item.currency}`,
      `Плательщик УНП: ${payerUnp}, счёт: ${payerAcc}`,
      `Получатель: ${this.item.counterparty_name}, УНП: ${this.item.counterparty_unp}`,
      `Счёт получателя: ${cpAcc}, Банк: ${bankName} (${bic})`,
      `Назначение платежа: ${this.item.purpose}`
    ].join('\n');

    const blob = new Blob([text], { type: 'text/plain;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `PAYDOCBY_${this.item.doc_number}.txt`;
    a.click();
    URL.revokeObjectURL(url);
    this.actionNotice = `Печатная форма PAYDOCBY_${this.item.doc_number} сформирована.`;
  }
}
