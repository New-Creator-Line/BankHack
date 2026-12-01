import { Component, OnInit, inject } from '@angular/core';
import { CommonModule, registerLocaleData } from '@angular/common';
import localeRu from '@angular/common/locales/ru';
import {
  BankAccountDto,
  BankApiService,
  BankCardDto,
  BankTransactionDto,
  ConfirmationActionCard,
  UiNavigationAction
} from './services/bank-api.service';
import { LoginScreenComponent } from './components/login-screen.component';
import { HomeTabComponent } from './components/home-tab.component';
import { PaymentsTabComponent } from './components/payments-tab.component';
import { HistoryTabComponent } from './components/history-tab.component';
import { AiAgentModalComponent } from './components/ai-agent-modal.component';
import { TransferScreenComponent } from './components/transfer-screen.component';
import { ConfirmPopupComponent } from './components/confirm-popup.component';

registerLocaleData(localeRu);

type TabId = 'home' | 'products' | 'payments' | 'history';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [
    CommonModule,
    LoginScreenComponent,
    HomeTabComponent,
    PaymentsTabComponent,
    HistoryTabComponent,
    AiAgentModalComponent,
    TransferScreenComponent,
    ConfirmPopupComponent
  ],
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss'
})
export class AppComponent implements OnInit {
  readonly api = inject(BankApiService);

  isAuthenticated = false;
  activeTab: TabId = 'home';
  aiModalOpen = false;
  activeNavScreen: UiNavigationAction | null = null;
  activeConfirmCard: ConfirmationActionCard | null = null;

  accounts: BankAccountDto[] = [];
  cards: BankCardDto[] = [];
  transactions: BankTransactionDto[] = [];

  ngOnInit(): void {
    this.loadBankData();
  }

  onLoggedIn(): void {
    this.isAuthenticated = true;
    this.activeTab = 'home';
    this.loadBankData();
  }

  loadBankData(): void {
    this.api.getAccounts().subscribe((res) => (this.accounts = res.accounts));
    this.api.getCards().subscribe((res) => (this.cards = res.cards));
    this.loadTransactions(30);
  }

  loadTransactions(days: number): void {
    this.api.getTransactions(days).subscribe((res) => (this.transactions = res.transactions));
  }

  openChat(): void {
    this.aiModalOpen = true;
  }

  onAiNavigate(nav: UiNavigationAction): void {
    this.activeNavScreen = nav;
  }

  onTransferScreenClosed(): void {
    this.activeNavScreen = null;
    if (this.api.activeFlowId) {
      this.api.notifyIntentResolved({
        flowId: this.api.activeFlowId,
        state: 'cancelled',
        message: 'Операция отменена'
      });
    }
  }

  onFormPrepared(card: ConfirmationActionCard): void {
    this.activeNavScreen = null;
    this.activeConfirmCard = card;
    this.loadBankData();
  }

  openFormFromCard(card: ConfirmationActionCard): void {
    this.activeConfirmCard = null;
    const screen = card.action_type === 'phone_transfer'
      ? 'transfer_phone'
      : card.action_type === 'erip_payment'
        ? 'erip_payment'
        : card.action_type === 'b2b_document_sign'
          ? 'b2b_payment'
          : 'transfer_card';
    this.activeNavScreen = {
      screen,
      title: card.title,
      subtitle: card.purpose,
      prefill: {
        recipient: card.recipient,
        bank_name: card.bank_name || '',
        amount: card.amount_rub > 0 ? String(card.amount_rub) : '',
        commission: String(card.commission_rub ?? 0),
        currency: card.currency || 'BYN',
        purpose: card.purpose || '',
        from_account: card.from_account || '',
        document_id: card.document_id ? String(card.document_id) : ''
      }
    };
  }
}
