import { Component, EventEmitter, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';

@Component({
  selector: 'app-payments-tab',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <!-- Pastel Hero Header (matches SberBank Payments screen) -->
    <section class="pay-hero">
      <div class="top-bar">
        <button type="button" class="avatar-btn" (click)="logout.emit()">АС</button>
        <button type="button" class="ai-search-pill" (click)="openAi.emit('')">
          <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="#858A94" stroke-width="2" stroke-linecap="round">
            <circle cx="11" cy="11" r="7" />
            <path d="M20 20l-3.5-3.5" />
          </svg>
          <span>Поиск с AI-Ассистентом...</span>
        </button>
        <button type="button" class="icon-circle-btn" (click)="openAi.emit('')" aria-label="AI-чат">AI</button>
        <button type="button" class="icon-circle-btn" (click)="openDlp.emit()" aria-label="152-ФЗ">152</button>
      </div>

      <h1 class="page-title">Платежи</h1>

      <div class="hero-tiles no-scrollbar">
        <div class="mini-stack">
          <button type="button" class="mini-square" (click)="openAi.emit('Рассчитай налог УСН 6%')">
            <span class="green-sym">₽</span>
          </button>
          <button type="button" class="mini-square" (click)="openAi.emit('Оплати счёт по реквизитам')">
            <span class="green-sym">Р/С</span>
          </button>
        </div>

        <button type="button" class="big-hero-tile" (click)="openAi.emit('Рассчитай налог УСН 6% и подготовь платёж в ФНС')">
          <span class="tile-emoji">ФНС</span>
          <span class="tile-name">Налоги ЕНС</span>
        </button>

        <button type="button" class="big-hero-tile" (click)="openAi.emit('Настрой регулярную оплату аренды ООО Ромашка 45000 руб')">
          <span class="tile-emoji green-sym">АВТ</span>
          <span class="tile-name">Автооплата</span>
        </button>
      </div>
    </section>

    <!-- Transfers Card -->
    <section class="white-card">
      <div class="card-head">
        <h2>Переводы</h2>
        <button type="button" class="see-all" (click)="openAi.emit('Покажи моих контрагентов')">Все</button>
      </div>
      <p class="card-sub">Введите ИНН, название контрагента, номер счёта или карты (защищено 152-ФЗ)</p>

      <div class="req-row">
        <input
          type="text"
          [(ngModel)]="requisitesInput"
          (keyup.enter)="submitRequisites()"
          placeholder="Введите реквизиты или сумму" />
        <button
          type="button"
          class="go-btn"
          [class.ready]="requisitesInput.trim().length > 0"
          (click)="submitRequisites()">
          ›
        </button>
      </div>

      <div class="actions-scroll no-scrollbar">
        <button type="button" class="act-item" (click)="openAi.emit('Переведи 25000 руб с основного счёта в налоговую копилку')">
          <div class="act-box">⇄</div>
          <span>Между своими</span>
        </button>
        <button type="button" class="act-item" (click)="openAi.emit('Оплати аренду ООО Ромашка 45000 руб с основного счёта')">
          <div class="act-box">ООО</div>
          <span>Контрагенту</span>
        </button>
        <button type="button" class="act-item" (click)="openAi.emit('Проверь контрагента Однодневка Плюс по 115-ФЗ')">
          <div class="act-box">115</div>
          <span>Проверка 115-ФЗ</span>
        </button>
        <button type="button" class="act-item" (click)="openAi.emit('Оплати налог УСН в ФНС России')">
          <div class="act-box">ФНС</div>
          <span>В ФНС РФ</span>
        </button>
        <button type="button" class="act-item" (click)="openAi.emit('Подготовь платёж по реквизитам')">
          <div class="act-box">Р/С</div>
          <span>По реквизитам</span>
        </button>
      </div>
    </section>

    <!-- Favorites Card -->
    <section class="white-card">
      <div class="card-head">
        <h2>Избранные</h2>
        <button type="button" class="see-all" (click)="openAi.emit('Покажи список контрагентов')">Все</button>
      </div>

      <div class="actions-scroll no-scrollbar">
        <button type="button" class="act-item" (click)="openAi.emit('Оплати налог УСН 6% в ФНС России')">
          <div class="act-box solid-green">ЕНС</div>
          <span>ЕНС ФНС</span>
        </button>
        <button type="button" class="act-item" (click)="openAi.emit('Оплати аренду ООО Ромашка 45000 руб с основного счёта')">
          <div class="act-box">РМ</div>
          <span>ООО Ромашка</span>
        </button>
        <button type="button" class="act-item" (click)="openAi.emit('Пополни Яндекс Директ на 20000 руб')">
          <div class="act-box">ЯД</div>
          <span>Яндекс</span>
        </button>
        <button type="button" class="act-item" (click)="openAi.emit('Оплати облако Selectel 15000 руб')">
          <div class="act-box">SL</div>
          <span>Selectel</span>
        </button>
      </div>
    </section>

    <!-- Services Card -->
    <section class="white-card">
      <div class="card-head">
        <h2>Сервисы</h2>
      </div>
      <div class="services-grid">
        <button type="button" class="service-box" (click)="openAi.emit('Рассчитай налог УСН 6% и страховые взносы ИП')">
          <div class="srv-icon">УСН</div>
          <div class="srv-title">Налоги УСН 6%</div>
          <div class="srv-sub">Расчёт и пополнение копилки</div>
        </button>
        <button type="button" class="service-box" (click)="openDlp.emit()">
          <div class="srv-icon">152</div>
          <div class="srv-title">152-ФЗ DLP-Щит</div>
          <div class="srv-sub">Проверка защиты ПДн и карт</div>
        </button>
      </div>
    </section>
  `,
  styles: [`
    .pay-hero {
      background: #ffffff;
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
  @Output() openAi = new EventEmitter<string>();
  @Output() openDlp = new EventEmitter<void>();
  @Output() logout = new EventEmitter<void>();

  requisitesInput = '';

  submitRequisites(): void {
    const val = this.requisitesInput.trim();
    if (!val) {
      this.openAi.emit('Помоги подготовить платёж контрагенту');
      return;
    }
    this.openAi.emit(`Подготовь платёж: ${val}`);
    this.requisitesInput = '';
  }
}
