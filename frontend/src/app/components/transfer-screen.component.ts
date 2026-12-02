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
  templateUrl: './transfer-screen.component.html',
  styleUrl: './transfer-screen.component.scss'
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
  eripIdentifierPlaceholder = 'Номер телефона / договора / студ. билета в ЕРИП';

  recipient = '';
  recipientUnp = '';
  recipientAccount = '';
  bankName = '';
  bankBic = '';
  fromAccountRef = 'acc_main';
  amountRub: number | null = null;
  commissionRub = 0;
  currency = 'BYN';
  purpose = '';
  documentId?: number;
  isEditingDraft = false;
  loadingDoc = false;
  submitting = false;
  errorMessage = '';

  private targetFromAccountHint = '';

  readonly belarusBanks = ['Беларусбанк', 'Альфа-Банк Беларусь', 'Сбер Банк (Беларусь)', 'Приорбанк', 'МТБанк', 'Белгазпромбанк'];
  readonly eripQuickServices = [
    { label: 'А1', value: 'А1 мобильная связь' },
    { label: 'МТС', value: 'МТС мобильная связь' },
    { label: 'life:)', value: 'life:) мобильная связь' },
    { label: 'Белтелеком', value: 'Белтелеком (ByFly)' },
    { label: 'БГУИР', value: 'БГУИР (Обучение)' },
    { label: 'ЖКХ Минск', value: 'ЖКХ г. Минск' },
    { label: 'ФСЗН / ИМНС', value: 'ФСЗН / ИМНС РБ' }
  ];
  readonly quickAmounts = [20, 50, 100, 200, 500, 1000];

  ngOnInit(): void {
    const screen = this.navAction?.screen || 'transfer_card';
    const pre = this.navAction?.prefill || {};

    if (screen === 'transfer_phone') {
      this.actionType = 'phone_transfer';
      this.screenTitle = this.navAction?.title || 'Перевод по номеру телефона';
      this.screenDesc = this.navAction?.subtitle || 'Быстрый перевод по номеру телефона (+375) в любой банк Беларуси.';
      this.recipientPlaceholder = 'Номер телефона получателя (+375 XX XXX-XX-XX)';
    } else if (screen === 'erip_payment') {
      this.actionType = 'erip_payment';
      this.screenTitle = this.navAction?.title || 'Оплата в системе «Расчёт» (ЕРИП)';
      this.screenDesc = this.navAction?.subtitle || 'Оплата услуг через ЕРИП: интернет, связь А1/МТС, коммунальные услуги и налоги.';
      this.recipientPlaceholder = 'Код или название услуги ЕРИП';
    } else if (screen === 'b2b_payment') {
      this.actionType = 'b2b_document_sign';
      this.screenTitle = this.navAction?.title || 'Платёжное поручение';
      this.screenDesc = 'Проверьте и при необходимости отредактируйте реквизиты платёжного поручения.';
      this.recipientPlaceholder = 'Получатель (название организации или ИП)';
    } else {
      this.actionType = 'card_transfer';
      this.screenTitle = this.navAction?.title || 'Перевод на карту другого банка';
      this.screenDesc = this.navAction?.subtitle || 'Перевод в BYN на карты банков Беларуси (Белкарт, Visa, Mastercard).';
      this.recipientPlaceholder = 'Номер карты получателя (16 цифр)';
    }

    const rawRecipient = (pre['recipient'] || pre['service_name'] || '')
      .replace(/\[(?:CARD|ACCOUNT|PASSPORT|SNILS|INN|BIK|PHONE|EMAIL|CLIENT_FIO)_\d+\]/g, '')
      .trim();

    const unpMatch = rawRecipient.match(/УНП\s*(\d{9})/i) || rawRecipient.match(/\b(\d{9})\b/);
    if (unpMatch) {
      this.recipientUnp = unpMatch[1];
    }
    const ibanMatch = rawRecipient.match(/\b(BY\d{2}[A-Z0-9]{4}\d{20})\b/i);
    if (ibanMatch) {
      this.recipientAccount = ibanMatch[1].toUpperCase();
    }

    this.recipient = rawRecipient.replace(/\s*\([^)]*\)\s*$/, '').trim() || rawRecipient;
    this.bankName = pre['bank_name'] || '';
    this.purpose = pre['purpose'] || (screen === 'b2b_payment' ? '' : (this.navAction?.subtitle || ''));
    this.commissionRub = Number(pre['commission'] || 0) || 0;
    this.currency = pre['currency'] || 'BYN';

    if (pre['identifier_label']) {
      this.eripIdentifierPlaceholder = pre['identifier_label'];
    }
    if (pre['amount']) {
      const parsed = Number(pre['amount']);
      if (!Number.isNaN(parsed) && parsed > 0) this.amountRub = parsed;
    }
    if (pre['document_id']) {
      const docNum = Number(pre['document_id']);
      if (!Number.isNaN(docNum) && docNum > 0) this.documentId = docNum;
    }

    this.isEditingDraft = !!this.documentId || !!this.recipient;
    if (this.actionType === 'erip_payment' && this.isEditingDraft) {
      this.screenDesc = 'Проверьте и при необходимости отредактируйте реквизиты оплаты ЕРИП.';
    }

    this.targetFromAccountHint = pre['from_account_ref'] || pre['from_account'] || '';
    this.syncSelectedAccount(this.targetFromAccountHint);

    // Актуализируем список счетов с сервера, если он пуст или от другого профиля
    this.api.getAccounts().subscribe((res) => {
      if (res.accounts) {
        this.accounts = res.accounts;
        this.syncSelectedAccount(this.targetFromAccountHint);
      }
    });

    if (this.documentId) {
      this.loadingDoc = true;
      this.api.getB2bDocumentDetails(this.documentId).subscribe({
        next: (doc) => {
          this.loadingDoc = false;
          const attr = (name: string) => doc.attributes.find((a) => a.enumName === name)?.value?.trim() || '';
          const custAcc = attr('COMMON_COLUMNS_CUSTOMER_ACCOUNT');
          const cpName = attr('COMMON_COLUMNS_CONTRAGENT');
          const cpUnp = attr('COMMON_COLUMNS_CONTRAGENT_IDENTIFICATION_NUMBER');
          const cpAcc = attr('COMMON_COLUMNS_CONTRAGENT_ACCOUNT');
          const bName = attr('CONTRAGENT_BANK_NAME');
          const bBic = attr('COMMON_COLUMNS_CONTRAGENT_BANK_BIC');
          const amtRaw = attr('COMMON_COLUMNS_AMOUNT');
          const purp = attr('PAYMENT_PURPOSE');

          if (custAcc) {
            this.targetFromAccountHint = custAcc;
            this.syncSelectedAccount(custAcc);
          }
          if (cpName) this.recipient = cpName;
          if (cpUnp) this.recipientUnp = cpUnp;
          if (cpAcc) this.recipientAccount = cpAcc;
          if (bName) this.bankName = bName;
          if (bBic) this.bankBic = bBic;
          if (amtRaw) {
            const parsedAmt = Number(amtRaw.replace(',', '.'));
            if (!Number.isNaN(parsedAmt) && parsedAmt > 0) this.amountRub = parsedAmt;
          }
          if (purp) this.purpose = purp;
        },
        error: () => {
          this.loadingDoc = false;
        }
      });
    }
  }

  private syncSelectedAccount(hint: string): void {
    if (!this.accounts.length) return;
    if (hint) {
      const exact = this.accounts.find(
        (a) =>
          a.account_ref.toLowerCase() === hint.toLowerCase() ||
          a.masked_number.toLowerCase() === hint.toLowerCase() ||
          hint.toLowerCase().includes(a.account_ref.toLowerCase()) ||
          hint.toLowerCase().includes(a.masked_number.toLowerCase())
      );
      if (exact) {
        this.fromAccountRef = exact.account_ref;
        return;
      }
    }
    const stillExists = this.accounts.some((a) => a.account_ref === this.fromAccountRef);
    if (!stillExists) {
      this.fromAccountRef = this.accounts[0].account_ref;
    }
  }

  submit(): void {
    this.errorMessage = '';
    if (!this.recipient.trim()) {
      this.errorMessage = 'Укажите получателя (контрагента, карту, телефон или услугу ЕРИП).';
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
        bank_name: this.bankName.trim() || undefined,
        amount_rub: this.amountRub,
        purpose: this.purpose.trim() || undefined,
        document_id: this.documentId,
        recipient_unp: this.recipientUnp.trim() || undefined,
        recipient_account: this.recipientAccount.trim() || undefined,
        bank_bic: this.bankBic.trim() || undefined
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
