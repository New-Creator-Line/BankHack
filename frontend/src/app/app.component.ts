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
  template: `
    <div class="phone-frame">
      <!-- Screen 1: Login -->
      <app-login-screen *ngIf="!isAuthenticated" (loggedIn)="onLoggedIn()" />

      <!-- Main Authenticated App -->
      <ng-container *ngIf="isAuthenticated">
        <div class="tab-content">
          <app-home-tab
            *ngIf="activeTab === 'home'"
            [clientName]="api.clientName"
            [accounts]="accounts"
            [cards]="cards"
            (openAi)="openChat()"
            (goPayments)="activeTab = 'payments'"
            (goProducts)="activeTab = 'products'"
            (goHistory)="activeTab = 'history'"
            (openTransfer)="onAiNavigate($event)"
            (refresh)="loadBankData()"
            (logout)="isAuthenticated = false" />

          <!-- Products Tab (Accounts & Business Cards) -->
          <section class="products-page" *ngIf="activeTab === 'products'">
            <div class="top-bar-simple">
              <h1 class="prod-title">Продукты ИП</h1>
              <button type="button" class="top-chat-btn" (click)="openChat()" aria-label="Чат с ИИ">
                <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                  <path d="M21 11.5a8.38 8.38 0 0 1-.9 3.8 8.5 8.5 0 0 1-7.6 4.7 8.38 8.38 0 0 1-3.8-.9L3 21l1.9-5.7a8.38 8.38 0 0 1-.9-3.8 8.5 8.5 0 0 1 4.7-7.6 8.38 8.38 0 0 1 3.8-.9h.5a8.48 8.48 0 0 1 8 8v.5z" />
                </svg>
              </button>
            </div>
            <div class="prod-card" *ngFor="let a of accounts">
              <div class="prod-head">
                <span class="prod-name">{{ a.title }}</span>
                <span class="prod-badge">{{ a.type === 'tax_reserve' ? 'УСН' : 'Р/С' }}</span>
              </div>
              <div class="prod-bal">{{ a.balance_rub | number:'1.2-2':'ru-RU' }} ₽</div>
              <div class="prod-num">{{ a.masked_number }}</div>
            </div>

            <h2 class="prod-sub">Корпоративные карты</h2>
            <div class="prod-card" *ngFor="let c of cards">
              <div class="prod-head">
                <span class="prod-name">{{ c.payment_system }}</span>
                <span class="prod-badge" [class.frozen]="c.status !== 'active'">
                  {{ c.status === 'active' ? 'Активна' : 'Заблокирована' }}
                </span>
              </div>
              <div class="prod-bal">{{ c.masked_pan }}</div>
              <div class="prod-num">
                Потрачено {{ c.spent_this_month_rub | number:'1.0-0':'ru-RU' }} ₽ из {{ c.monthly_limit_rub | number:'1.0-0':'ru-RU' }} ₽
              </div>
            </div>
          </section>

          <app-payments-tab
            *ngIf="activeTab === 'payments'"
            (openAi)="openChat()"
            (openTransfer)="onAiNavigate($event)"
            (logout)="isAuthenticated = false" />

          <app-history-tab
            *ngIf="activeTab === 'history'"
            [transactions]="transactions"
            (openAi)="openChat()"
            (refresh)="loadBankData()"
            (periodChanged)="loadTransactions($event)"
            (logout)="isAuthenticated = false" />
        </div>

        <!-- Fixed Sber-style 4-tab Bottom Navigation Bar (Чат открывается только сверху) -->
        <nav class="bottom-nav">
          <button type="button" class="nav-btn" [class.active]="activeTab === 'home'" (click)="activeTab = 'home'">
            <svg viewBox="0 0 24 24" width="22" height="22" fill="currentColor">
              <path d="M12 3l9 7.5V20a1 1 0 0 1-1 1h-5.5v-6h-5v6H4a1 1 0 0 1-1-1v-9.5L12 3z" />
            </svg>
            <span>Главная</span>
          </button>

          <button type="button" class="nav-btn" [class.active]="activeTab === 'products'" (click)="activeTab = 'products'">
            <svg viewBox="0 0 24 24" width="22" height="22" fill="currentColor">
              <rect x="4" y="10" width="4" height="10" rx="1.2" />
              <rect x="10" y="6" width="4" height="14" rx="1.2" />
              <rect x="16" y="13" width="4" height="7" rx="1.2" />
            </svg>
            <span>Продукты</span>
          </button>

          <button type="button" class="nav-btn" [class.active]="activeTab === 'payments'" (click)="activeTab = 'payments'">
            <svg viewBox="0 0 24 24" width="22" height="22" fill="currentColor">
              <rect x="3" y="5" width="18" height="14" rx="3" />
              <path d="M11 9l3 3-3 3M8 12h6" stroke="#FFFFFF" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" fill="none" />
            </svg>
            <span>Платежи</span>
          </button>

          <button type="button" class="nav-btn" [class.active]="activeTab === 'history'" (click)="activeTab = 'history'">
            <svg viewBox="0 0 24 24" width="22" height="22" fill="currentColor">
              <circle cx="12" cy="12" r="9" />
              <path d="M12 7v5l3 2" stroke="#FFFFFF" stroke-width="2" stroke-linecap="round" fill="none" />
            </svg>
            <span>История</span>
          </button>
        </nav>

        <!-- Full-Screen AI Assistant Sheet (всегда одинаковый, сохраняет историю и открывается только кнопкой чата сверху) -->
        <app-ai-agent-modal
          [hidden]="!aiModalOpen"
          (close)="aiModalOpen = false"
          (bankStateUpdated)="loadBankData()"
          (confirmationRequested)="activeConfirmCard = $event"
          (navigationRequested)="onAiNavigate($event)" />

        <!-- Native Sber-style Transfer / ERIP Form Screen (for complex ops) -->
        <app-transfer-screen
          *ngIf="activeNavScreen"
          [navAction]="activeNavScreen"
          [accounts]="accounts"
          [cards]="cards"
          (close)="onTransferScreenClosed()"
          (prepared)="onFormPrepared($event)" />

        <!-- Floating Sber-style Confirmation Popup Sheet -->
        <app-confirm-popup
          *ngIf="activeConfirmCard"
          [card]="activeConfirmCard"
          (close)="activeConfirmCard = null"
          (confirmed)="loadBankData()"
          (openForm)="openFormFromCard($event)" />
      </ng-container>
    </div>
  `,
  styles: [`
    .phone-frame {
      width: 100%;
      max-width: 440px;
      min-height: 100dvh;
      margin: 0 auto;
      background: var(--bg-page);
      position: relative;
      border-left: 1px solid var(--border-strong);
      border-right: 1px solid var(--border-strong);
      overflow-x: hidden;
    }

    @media (max-width: 480px) {
      .phone-frame {
        max-width: 100%;
        border: none;
      }
    }

    .tab-content {
      padding-bottom: calc(68px + var(--safe-bottom));
      min-height: 100dvh;
    }

    .products-page {
      padding: 20px 16px;
      display: flex;
      flex-direction: column;
      gap: 10px;
    }

    .top-bar-simple {
      display: flex;
      align-items: center;
      justify-content: space-between;
      margin-bottom: 6px;
    }

    .top-chat-btn {
      width: 38px;
      height: 38px;
      border-radius: 13px;
      border: none;
      background: var(--sber-green-soft);
      color: var(--sber-green);
      display: flex;
      align-items: center;
      justify-content: center;
      cursor: pointer;
    }

    .prod-title {
      margin: 0;
      font-size: 22px;
      font-weight: 800;
      letter-spacing: -0.02em;
    }

    .prod-sub {
      margin: 10px 0 2px;
      font-size: 12px;
      font-weight: 600;
      text-transform: uppercase;
      letter-spacing: 0.05em;
      color: var(--text-muted);
    }

    .prod-card {
      background: var(--bg-surface);
      border: 1px solid var(--border-subtle);
      border-radius: var(--radius-card);
      padding: 14px 16px;
    }

    .prod-head {
      display: flex;
      justify-content: space-between;
      align-items: center;
      margin-bottom: 6px;
    }

    .prod-name {
      font-size: 13.5px;
      font-weight: 500;
      color: var(--text-secondary);
    }

    .prod-badge {
      background: var(--sber-green-soft);
      color: var(--text-primary);
      border: 1px solid var(--border-subtle);
      padding: 2px 8px;
      border-radius: 4px;
      font-size: 11px;
      font-weight: 600;
      letter-spacing: 0.02em;
    }

    .prod-badge.frozen {
      background: #fef2f2;
      color: #b91c1c;
      border-color: #fecaca;
    }

    .prod-bal {
      font-size: 20px;
      font-weight: 700;
      letter-spacing: -0.02em;
      margin-bottom: 4px;
    }

    .prod-num {
      font-size: 12.5px;
      color: var(--text-secondary);
    }

    .bottom-nav {
      position: fixed;
      bottom: 0;
      left: 50%;
      transform: translateX(-50%);
      width: 100%;
      max-width: 430px;
      background: rgba(255, 255, 255, 0.96);
      backdrop-filter: blur(12px);
      border-top: 1px solid var(--border-subtle);
      display: grid;
      grid-template-columns: repeat(4, 1fr);
      padding: 8px 4px calc(8px + var(--safe-bottom));
      z-index: 20;
    }

    @media (max-width: 480px) {
      .bottom-nav {
        max-width: 100%;
      }
    }

    .nav-btn {
      border: none;
      background: transparent;
      color: #848991;
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 4px;
      font-size: 10.5px;
      font-weight: 600;
      cursor: pointer;
      padding: 2px 0;
    }

    .nav-btn.active {
      color: var(--sber-green);
    }

    .ai-center-btn {
      color: var(--sber-green-dark);
    }

    .ai-dot {
      width: 26px;
      height: 22px;
      border-radius: 9px;
      background: linear-gradient(135deg, #21a038, #0ea5e9);
      color: #fff;
      font-size: 11px;
      font-weight: 800;
      display: flex;
      align-items: center;
      justify-content: center;
    }
  `]
})
export class AppComponent implements OnInit {
  readonly api = inject(BankApiService);

  isAuthenticated = false;
  activeTab: TabId = 'home';
  aiModalOpen = false;
  aiPrompt = '';
  aiOpenDlp = false;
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
  }

  openFormFromCard(card: ConfirmationActionCard): void {
    this.activeConfirmCard = null;
    const screen = card.action_type === 'phone_transfer'
      ? 'transfer_phone'
      : card.action_type === 'erip_payment'
        ? 'erip_payment'
        : 'transfer_card';
    this.activeNavScreen = {
      screen,
      title: card.title,
      subtitle: card.purpose,
      prefill: {
        recipient: card.recipient,
        bank_name: card.bank_name || '',
        amount: card.amount_rub > 0 ? String(card.amount_rub) : ''
      }
    };
  }
}
