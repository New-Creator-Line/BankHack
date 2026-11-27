import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { BankTransactionDto } from '../services/bank-api.service';

@Component({
  selector: 'app-history-tab',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './history-tab.component.html',
  styleUrl: './history-tab.component.scss'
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
