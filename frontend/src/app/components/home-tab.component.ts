import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { BankAccountDto, BankCardDto, UiNavigationAction } from '../services/bank-api.service';

@Component({
  selector: 'app-home-tab',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './home-tab.component.html',
  styleUrl: './home-tab.component.scss'
})
export class HomeTabComponent {
  @Input() clientName = 'ИП Смирнов А.С.';
  @Input() accounts: BankAccountDto[] = [];
  @Input() cards: BankCardDto[] = [];
  @Output() openAi = new EventEmitter<void>();
  @Output() goPayments = new EventEmitter<void>();
  @Output() goProducts = new EventEmitter<void>();
  @Output() goHistory = new EventEmitter<void>();
  @Output() openTransfer = new EventEmitter<UiNavigationAction>();
  @Output() refresh = new EventEmitter<void>();
  @Output() logout = new EventEmitter<void>();

  hideBalance = false;

  get totalBalance(): number {
    return this.accounts
      .filter((a) => !a.currency || a.currency === 'BYN')
      .reduce((sum, a) => sum + (a.balance_rub || 0), 0);
  }

  startTransfer(screen: string, title: string, recipient: string, amount = ''): void {
    this.openTransfer.emit({
      screen,
      title,
      subtitle: 'Заполните реквизиты и сумму перевода.',
      prefill: { recipient, amount }
    });
  }
}
