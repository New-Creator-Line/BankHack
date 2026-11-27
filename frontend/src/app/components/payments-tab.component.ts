import { Component, EventEmitter, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { UiNavigationAction } from '../services/bank-api.service';

@Component({
  selector: 'app-payments-tab',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <!-- Pastel Hero Header (matches SberBank Payments screen) -->
    <section class="pay-hero">
      <div class="top-bar">
        <button type="button" class="avatar-btn" (click)="logout.emit()">АС</button>
        <div class="ai-search-pill">
          <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="#858A94" stroke-width="2" stroke-linecap="round">
            <circle cx="11" cy="11" r="7" />
            <path d="M20 20l-3.5-3.5" />
          </svg>
          <span>Поиск по платежам</span>
        </div>
        <button type="button" class="icon-circle-btn" (click)="openAi.emit()" aria-label="Чат с ИИ">
          <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="#21A038" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round">
            <path d="M21 11.5a8.38 8.38 0 0 1-.9 3.8 8.5 8.5 0 0 1-7.6 4.7 8.38 8.38 0 0 1-3.8-.9L3 21l1.9-5.7a8.38 8.38 0 0 1-.9-3.8 8.5 8.5 0 0 1 4.7-7.6 8.38 8.38 0 0 1 3.8-.9h.5a8.48 8.48 0 0 1 8 8v.5z" />
          </svg>
        </button>
      </div>

      <h1 class="page-title">Платежи</h1>

      <div class="hero-tiles no-scrollbar">
        <div class="mini-stack">
          <button type="button" class="mini-square" (click)="startTransfer('transfer_card', 'Перевод на карту другого банка', '')">
            <span class="green-sym">₽</span>
          </button>
          <button type="button" class="mini-square" (click)="startTransfer('transfer_phone', 'Перевод по номеру телефона', '')">
            <span class="green-sym">СБП</span>
          </button>
        </div>

        <button type="button" class="big-hero-tile" (click)="startTransfer('erip_payment', 'Оплата налогов', 'ФНС России (ЕНС)')">
          <span class="tile-emoji green-sym">ФНС</span>
          <span class="tile-name">Налоги ЕНС</span>
        </button>

        <button type="button" class="big-hero-tile" (click)="startTransfer('erip_payment', 'Оплата через ЕРИП', '')">
          <span class="tile-emoji green-sym">ЕРИП</span>
          <span class="tile-name">Оплата ЕРИП</span>
        </button>
      </div>
    </section>

    <!-- Transfers Card -->
    <section class="white-card">
      <div class="card-head">
        <h2>Переводы</h2>
      </div>
      <p class="card-sub">Введите ИНН, название контрагента, номер счёта или карты</p>

      <div class="req-row">
        <input
          type="text"
          [(ngModel)]="requisitesInput"
          (keyup.enter)="submitRequisites()"
          placeholder="Введите реквизиты или номер" />
        <button
          type="button"
          class="go-btn"
          [class.ready]="requisitesInput.trim().length > 0"
          (click)="submitRequisites()">
          ›
        </button>
      </div>

      <div class="actions-scroll no-scrollbar">
        <button type="button" class="act-item" (click)="startTransfer('transfer_card', 'Перевод на карту другого банка', '')">
          <div class="act-box">⇄</div>
          <span>На карту</span>
        </button>
        <button type="button" class="act-item" (click)="startTransfer('transfer_phone', 'Перевод по номеру телефона', '')">
          <div class="act-box">СБП</div>
          <span>По номеру</span>
        </button>
        <button type="button" class="act-item" (click)="startTransfer('transfer_card', 'Оплата контрагенту', 'ООО «Ромашка»', '45000')">
          <div class="act-box">ООО</div>
          <span>Контрагенту</span>
        </button>
        <button type="button" class="act-item" (click)="startTransfer('erip_payment', 'Оплата налогов', 'ФНС России')">
          <div class="act-box">ФНС</div>
          <span>В ФНС РФ</span>
        </button>
        <button type="button" class="act-item" (click)="startTransfer('erip_payment', 'Оплата через ЕРИП', '')">
          <div class="act-box">ЕРИП</div>
          <span>По ЕРИП</span>
        </button>
      </div>
    </section>

    <!-- Favorites Card -->
    <section class="white-card">
      <div class="card-head">
        <h2>Избранные</h2>
      </div>

      <div class="actions-scroll no-scrollbar">
        <button type="button" class="act-item" (click)="startTransfer('erip_payment', 'Оплата налогов', 'ФНС России (ЕНС)')">
          <div class="act-box solid-green">ЕНС</div>
          <span>ЕНС ФНС</span>
        </button>
        <button type="button" class="act-item" (click)="startTransfer('transfer_card', 'Оплата контрагенту', 'ООО «Ромашка»', '45000')">
          <div class="act-box">РМ</div>
          <span>ООО Ромашка</span>
        </button>
        <button type="button" class="act-item" (click)="startTransfer('erip_payment', 'Пополнение рекламы', 'Яндекс.Директ', '20000')">
          <div class="act-box">ЯД</div>
          <span>Яндекс</span>
        </button>
        <button type="button" class="act-item" (click)="startTransfer('erip_payment', 'Оплата хостинга', 'Selectel', '15000')">
          <div class="act-box">SL</div>
          <span>Selectel</span>
        </button>
      </div>
    </section>
  `,
  styles: [`
    .pay-hero {
      background: var(--sber-hero-bg);
      padding: 14px 16px 18px;
      border-bottom: 1px solid var(--border-subtle);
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
      background: rgba(255, 255, 255, 0.7);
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
      background: rgba(255, 255, 255, 0.7);
      font-size: 16px;
      cursor: pointer;
    }

    .page-title {
      margin: 0 0 14px;
      font-size: 26px;
      font-weight: 800;
      letter-spacing: -0.4px;
    }

    .hero-tiles {
      display: flex;
      gap: 10px;
      overflow-x: auto;
    }

    .mini-stack {
      display: flex;
      flex-direction: column;
      gap: 8px;
    }

    .mini-square {
      width: 56px;
      height: 56px;
      border: none;
      border-radius: 16px;
      background: #fff;
      box-shadow: 0 4px 10px rgba(0, 0, 0, 0.04);
      cursor: pointer;
      font-size: 20px;
    }

    .green-sym {
      color: var(--sber-green);
      font-weight: 800;
    }

    .big-hero-tile {
      min-width: 136px;
      height: 120px;
      border: none;
      border-radius: 20px;
      background: #fff;
      box-shadow: 0 4px 12px rgba(0, 0, 0, 0.04);
      padding: 14px;
      display: flex;
      flex-direction: column;
      justify-content: space-between;
      text-align: left;
      cursor: pointer;
    }

    .tile-emoji {
      font-size: 24px;
    }

    .tile-name {
      font-size: 14.5px;
      font-weight: 600;
      color: var(--text-primary);
    }

    .white-card {
      margin: 12px 16px;
      background: #ffffff;
      border-radius: 22px;
      padding: 16px;
      box-shadow: 0 2px 10px rgba(0, 0, 0, 0.03);
    }

    .card-head {
      display: flex;
      align-items: center;
      justify-content: space-between;
      margin-bottom: 6px;
    }

    .card-head h2 {
      margin: 0;
      font-size: 20px;
      font-weight: 700;
    }

    .see-all {
      border: none;
      background: transparent;
      color: var(--sber-green);
      font-size: 14.5px;
      font-weight: 600;
      cursor: pointer;
    }

    .card-sub {
      margin: 0 0 12px;
      font-size: 13.5px;
      line-height: 1.35;
      color: var(--text-secondary);
    }

    .req-row {
      display: flex;
      gap: 10px;
      margin-bottom: 16px;
    }

    .req-row input {
      flex: 1;
      height: 48px;
      border: none;
      border-radius: 14px;
      background: var(--bg-input);
      padding: 0 14px;
      font-size: 15px;
      outline: none;
    }

    .go-btn {
      width: 48px;
      height: 48px;
      border: none;
      border-radius: 14px;
      background: #c5c9ce;
      color: #fff;
      font-size: 24px;
      font-weight: 700;
      cursor: pointer;
      transition: background 0.15s ease;
    }

    .go-btn.ready {
      background: var(--sber-green);
    }

    .actions-scroll {
      display: flex;
      gap: 12px;
      overflow-x: auto;
      padding-bottom: 2px;
    }

    .act-item {
      border: none;
      background: transparent;
      width: 72px;
      min-width: 72px;
      padding: 0;
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 7px;
      cursor: pointer;
    }

    .act-box {
      width: 58px;
      height: 58px;
      border-radius: 18px;
      background: #f2f4f6;
      color: var(--sber-green);
      font-size: 22px;
      font-weight: 700;
      display: flex;
      align-items: center;
      justify-content: center;
    }

    .act-box.solid-green {
      background: var(--sber-green);
      color: #fff;
    }

    .act-item span {
      font-size: 11.5px;
      font-weight: 500;
      color: var(--text-primary);
      text-align: center;
      line-height: 1.2;
    }

    .services-grid {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 10px;
      margin-top: 10px;
    }

    .service-box {
      border: none;
      border-radius: 18px;
      background: #f5f6f7;
      padding: 14px;
      text-align: left;
      cursor: pointer;
      display: flex;
      flex-direction: column;
      gap: 6px;
    }

    .srv-icon {
      font-size: 22px;
      color: var(--sber-green);
      font-weight: 800;
    }

    .srv-title {
      font-size: 14.5px;
      font-weight: 700;
      color: var(--text-primary);
    }

    .srv-sub {
      font-size: 12px;
      color: var(--text-secondary);
      line-height: 1.3;
    }
  `]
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
