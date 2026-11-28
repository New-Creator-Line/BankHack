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
  bankName = '';
  fromAccountRef = 'acc_main';
  amountRub: number | null = null;
  currency = 'BYN';
  purpose = '';
  submitting = false;
  errorMessage = '';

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
    } else {
      this.actionType = 'card_transfer';
      this.screenTitle = this.navAction?.title || 'Перевод на карту другого банка';
      this.screenDesc = this.navAction?.subtitle || 'Перевод в BYN на карты банков Беларуси (Белкарт, Visa, Mastercard).';
      this.recipientPlaceholder = 'Номер карты получателя (16 цифр)';
    }

    const rawRecipient = (pre['recipient'] || pre['service_name'] || '').replace(/\[(?:CARD|ACCOUNT|PASSPORT|SNILS|INN|BIK|PHONE|EMAIL|CLIENT_FIO)_\d+\]/g, '').trim();
    this.recipient = rawRecipient;
    this.bankName = pre['bank_name'] || '';
    this.fromAccountRef = pre['from_account_ref'] || this.accounts[0]?.account_ref || 'acc_main';
    if (pre['identifier_label']) {
      this.eripIdentifierPlaceholder = pre['identifier_label'];
    }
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
