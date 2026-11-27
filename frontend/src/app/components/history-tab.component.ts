import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { BankTransactionDto } from '../services/bank-api.service';

@Component({
  selector: 'app-history-tab',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="history-page">
      <div class="top-bar">
        <button type="button" class="avatar-btn" (click)="logout.emit()">АС</button>
        <div class="ai-search-pill">
          <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="#858A94" stroke-width="2" stroke-linecap="round">
            <circle cx="11" cy="11" r="7" />
            <path d="M20 20l-3.5-3.5" />
          </svg>
          <span>История операций</span>
        </div>
        <button type="button" class="icon-circle-btn" (click)="openAi.emit()" aria-label="Чат с ИИ">
          <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="#21A038" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round">
            <path d="M21 11.5a8.38 8.38 0 0 1-.9 3.8 8.5 8.5 0 0 1-7.6 4.7 8.38 8.38 0 0 1-3.8-.9L3 21l1.9-5.7a8.38 8.38 0 0 1-.9-3.8 8.5 8.5 0 0 1 4.7-7.6 8.38 8.38 0 0 1 3.8-.9h.5a8.48 8.48 0 0 1 8 8v.5z" />
          </svg>
        </button>
      </div>

      <h1 class="page-title">История</h1>

      <!-- Filter Card (matches SberBank History screenshot) -->
      <div class="filter-card">
        <div class="dropdown-row">
          <select [(ngModel)]="directionFilter" class="clean-select">
            <option value="all">По всем картам и счетам</option>
            <option value="acc_main">Основной Р/С</option>
            <option value="card">Только по картам</option>
          </select>

          <select [(ngModel)]="typeFilter" class="clean-select">
            <option value="all">Все операции</option>
            <option value="credit">Поступления</option>
            <option value="debit">Списания</option>
          </select>
        </div>

        <div class="search-box">
          <input type="text" [(ngModel)]="searchText" placeholder="Поиск" />
          <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="#1C1D1F" stroke-width="2" stroke-linecap="round">
            <circle cx="11" cy="11" r="7" />
            <path d="M20 20l-3.5-3.5" />
          </svg>
        </div>

        <div class="date-input">{{ dateFrom }}</div>
        <div class="date-input">{{ dateTo }}</div>

        <button type="button" class="green-cal-btn" (click)="refresh.emit()">
          <svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="#FFFFFF" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
            <rect x="3" y="4" width="18" height="18" rx="3" />
            <line x1="16" y1="2" x2="16" y2="6" />
            <line x1="8" y1="2" x2="8" y2="6" />
            <line x1="3" y1="10" x2="21" y2="10" />
          </svg>
        </button>

        <div class="period-chips no-scrollbar">
          <button type="button" class="chip" [class.active]="periodDays === 30" (click)="setPeriod(30)">
            Последние 30 дней
          </button>
          <button type="button" class="chip" [class.active]="periodDays === 7" (click)="setPeriod(7)">
            Текущая неделя
          </button>
          <button type="button" class="chip" [class.active]="periodDays === 90" (click)="setPeriod(90)">
            Квартал (УСН)
          </button>
        </div>

        <!-- Transactions List -->
        <div class="tx-list">
          <div class="tx-item" *ngFor="let tx of filteredTransactions">
            <div class="tx-date-head">
              <span>{{ formatDate(tx.occurredAtUtc) }}</span>
              <span class="tx-time">{{ formatTime(tx.occurredAtUtc) }}</span>
            </div>
            <div class="tx-body">
              <div class="tx-left">
                <div class="tx-cp">{{ tx.counterpartyName }}</div>
                <div class="tx-purpose">{{ tx.purpose }} · {{ tx.category }}</div>
              </div>
              <div class="tx-amount" [class.credit]="tx.direction === 'credit'">
                {{ tx.direction === 'credit' ? '+' : '−' }}{{ tx.amount | number:'1.2-2':'ru-RU' }} ₽
              </div>
            </div>
          </div>

          <div class="empty-state" *ngIf="filteredTransactions.length === 0">
            Операций по выбранному фильтру не найдено
          </div>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .history-page {
      padding: 14px 16px 24px;
    }

    .top-bar {
      display: flex;
      align-items: center;
      gap: 8px;
      margin-bottom: 14px;
    }

    .avatar-btn {
      width: 38px;
      height: 38px;
      min-width: 38px;
      border-radius: 50%;
      border: 2px solid #fff;
      background: linear-gradient(135deg, #21a038, #0f766e);
      color: #fff;
      font-size: 13px;
      font-weight: 700;
      cursor: pointer;
    }

    .ai-search-pill {
      flex: 1;
      height: 38px;
      border: none;
      border-radius: 14px;
      background: #eceeef;
      display: flex;
      align-items: center;
      gap: 8px;
      padding: 0 12px;
      color: #6b7078;
      font-size: 13.5px;
      font-weight: 500;
      cursor: pointer;
      white-space: nowrap;
      overflow: hidden;
    }

    .icon-circle-btn {
      width: 38px;
      height: 38px;
      min-width: 38px;
      border-radius: 13px;
      border: none;
      background: #eceeef;
      font-size: 16px;
      cursor: pointer;
    }

    .page-title {
      margin: 4px 0 14px;
      font-size: 26px;
      font-weight: 800;
      letter-spacing: -0.4px;
    }

    .filter-card {
      background: #ffffff;
      border-radius: 22px;
      padding: 16px;
      box-shadow: 0 2px 12px rgba(0, 0, 0, 0.03);
      display: flex;
      flex-direction: column;
      gap: 12px;
    }

    .dropdown-row {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 8px;
    }

    .clean-select {
      border: none;
      background: transparent;
      font-size: 14px;
      font-weight: 600;
      color: var(--text-primary);
      outline: none;
      padding: 4px 0;
    }

    .search-box {
      height: 48px;
      background: var(--bg-input);
      border-radius: 14px;
      padding: 0 14px;
      display: flex;
      align-items: center;
      gap: 8px;
    }

    .search-box input {
      flex: 1;
      border: none;
      background: transparent;
      outline: none;
      font-size: 15px;
    }

    .date-input {
      height: 48px;
      background: var(--bg-input);
      border-radius: 14px;
      padding: 0 14px;
      display: flex;
      align-items: center;
      font-size: 15px;
      color: #5c6066;
    }

    .green-cal-btn {
      height: 48px;
      border: none;
      border-radius: 14px;
      background: var(--sber-green);
      display: flex;
      align-items: center;
      justify-content: center;
      cursor: pointer;
    }

    .period-chips {
      display: flex;
      gap: 8px;
      overflow-x: auto;
      padding: 4px 0;
    }

    .chip {
      border: none;
      border-radius: 999px;
      padding: 9px 14px;
      font-size: 13px;
      font-weight: 600;
      background: #f0f2f4;
      color: var(--text-primary);
      white-space: nowrap;
      cursor: pointer;
    }

    .chip.active {
      background: #2f3237;
      color: #ffffff;
    }

    .tx-list {
      display: flex;
      flex-direction: column;
      gap: 14px;
      margin-top: 6px;
    }

    .tx-item {
      border-top: 1px solid #f0f1f3;
      padding-top: 12px;
    }

    .tx-date-head {
      display: flex;
      align-items: center;
      justify-content: space-between;
      font-size: 12.5px;
      color: var(--text-secondary);
      margin-bottom: 6px;
    }

    .tx-body {
      display: flex;
      align-items: flex-start;
      justify-content: space-between;
      gap: 12px;
    }

    .tx-cp {
      font-size: 14.5px;
      font-weight: 700;
      color: var(--text-primary);
    }

    .tx-purpose {
      font-size: 12.5px;
      color: var(--text-secondary);
      margin-top: 2px;
      line-height: 1.3;
    }

    .tx-amount {
      font-size: 15px;
      font-weight: 700;
      color: var(--text-primary);
      white-space: nowrap;
    }

    .tx-amount.credit {
      color: var(--sber-green);
    }

    .empty-state {
      text-align: center;
      padding: 20px;
      color: var(--text-secondary);
      font-size: 14px;
    }
  `]
})
export class HistoryTabComponent {
  @Input() transactions: BankTransactionDto[] = [];
  @Output() openAi = new EventEmitter<void>();
  @Output() refresh = new EventEmitter<void>();
  @Output() periodChanged = new EventEmitter<number>();
  @Output() logout = new EventEmitter<void>();

  directionFilter = 'all';
  typeFilter = 'all';
  searchText = '';
  periodDays = 30;
  dateFrom = '';
  dateTo = '';

  constructor() {
    this.updateDateLabels(30);
  }

  setPeriod(days: number): void {
    this.periodDays = days;
    this.updateDateLabels(days);
    this.periodChanged.emit(days);
  }

  private updateDateLabels(days: number): void {
    const now = new Date();
    const from = new Date(now.getTime() - days * 86400000);
    this.dateTo = now.toLocaleDateString('ru-RU');
    this.dateFrom = from.toLocaleDateString('ru-RU');
  }

  get filteredTransactions(): BankTransactionDto[] {
    const q = this.searchText.trim().toLowerCase();
    return this.transactions.filter((tx) => {
      if (this.typeFilter !== 'all' && tx.direction !== this.typeFilter) return false;
      if (this.directionFilter === 'card' && !tx.cardRef) return false;
      if (this.directionFilter === 'acc_main' && tx.accountRef !== 'acc_main') return false;
      if (q && !`${tx.counterpartyName} ${tx.purpose} ${tx.category}`.toLowerCase().includes(q)) return false;
      return true;
    });
  }

  formatDate(iso: string): string {
    const d = new Date(iso);
    return d.toLocaleDateString('ru-RU', { day: 'numeric', month: 'long' });
  }

  formatTime(iso: string): string {
    const d = new Date(iso);
    return d.toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' });
  }
}
