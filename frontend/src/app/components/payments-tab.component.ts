import { Component, EventEmitter, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { UiNavigationAction } from '../services/bank-api.service';

@Component({
  selector: 'app-payments-tab',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './payments-tab.component.html',
  styleUrl: './payments-tab.component.scss'
})
export class PaymentsTabComponent {
  @Output() openAi = new EventEmitter<void>();
  @Output() openTransfer = new EventEmitter<UiNavigationAction>();
  @Output() logout = new EventEmitter<void>();

  requisitesInput = '';

  startTransfer(screen: string, title: string, recipient: string, amount = ''): void {
    this.openTransfer.emit({
      screen,
      title,
      subtitle: 'Укажите реквизиты и сумму операции.',
      prefill: { recipient, amount }
    });
  }

  submitRequisites(): void {
    const val = this.requisitesInput.trim();
    this.startTransfer('transfer_card', 'Перевод по реквизитам', val);
    this.requisitesInput = '';
  }
}
