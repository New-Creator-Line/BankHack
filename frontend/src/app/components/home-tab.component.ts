import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { BankAccountDto, BankCardDto } from '../services/bank-api.service';

@Component({
  selector: 'app-home-tab',
  standalone: true,
  imports: [CommonModule],
  template: `
    <!-- Pastel Hero Header (matches SberBank mobile screenshot) -->
    <section class="hero-card">
      <div class="top-bar">
        <button type="button" class="avatar-btn" (click)="logout.emit()" title="Сменить профиль">
          <span class="avatar-inner">АС</span>
        </button>

        <button type="button" class="ai-search-pill" (click)="openAi.emit('')">
          <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="#858A94" stroke-width="2" stroke-linecap="round">
            <circle cx="11" cy="11" r="7" />
            <path d="M20 20l-3.5-3.5" />
          </svg>
          <span>Поиск с AI-Ассистентом...</span>
        </button>

        <button type="button" class="icon-circle-btn" (click)="openAi.emit('')" aria-label="Чат с ИИ">
          <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="#1C1D1F" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round">
            <path d="M21 11.5a8.38 8.38 0 0 1-.9 3.8 8.5 8.5 0 0 1-7.6 4.7 8.38 8.38 0 0 1-3.8-.9L3 21l1.9-5.7a8.38 8.38 0 0 1-.9-3.8 8.5 8.5 0 0 1 4.7-7.6 8.38 8.38 0 0 1 3.8-.9h.5a8.48 8.48 0 0 1 8 8v.5z" />
          </svg>
        </button>

        <button type="button" class="icon-circle-btn" (click)="openDlp.emit()" aria-label="152-ФЗ Защита">
          <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="#1C1D1F" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round">
            <rect x="3" y="3" width="7" height="7" rx="1.5" />
            <rect x="14" y="3" width="7" height="7" rx="1.5" />
            <rect x="3" y="14" width="7" height="7" rx="1.5" />
            <rect x="14" y="14" width="7" height="7" rx="1.5" />
          </svg>
        </button>
      </div>

      <!-- Balance Row -->
      <div class="wallet-block">
        <div class="wallet-label">На счетах ИП · {{ clientName }}</div>
        <div class="balance-row">
          <div class="balance-amount">
            <ng-container *ngIf="!hideBalance; else maskedBal">
              {{ totalBalance | number:'1.2-2':'ru-RU' }} <span class="currency">₽</span>
            </ng-container>
            <ng-template #maskedBal>••• ••• <span class="currency">₽</span></ng-template>
            <span class="chevron">›</span>
          </div>

          <div class="balance-actions">
            <button type="button" class="mini-icon" (click)="refresh.emit()" aria-label="Обновить">
              <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="#1C1D1F" stroke-width="2" stroke-linecap="round">
                <path d="M21 12a9 9 0 1 1-2.64-6.36" />
                <polyline points="21 3 21 9 15 9" />
              </svg>
            </button>
            <button type="button" class="mini-icon" (click)="hideBalance = !hideBalance" aria-label="Скрыть баланс">
              <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="#1C1D1F" stroke-width="2" stroke-linecap="round">
                <path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z" />
                <circle cx="12" cy="12" r="3" />
              </svg>
            </button>
            <button type="button" class="mini-icon bell-btn" (click)="openDlp.emit()" aria-label="Уведомления ИБ">
              <svg viewBox="0 0 24 24" width="20" height="20" fill="#1C1D1F">
                <path d="M18 8A6 6 0 0 0 6 8c0 7-3 9-3 9h18s-3-2-3-9" />
                <path d="M13.73 21a2 2 0 0 1-3.46 0" />
              </svg>
              <span class="badge">3</span>
            </button>
          </div>
        </div>
      </div>

      <!-- Horizontal Cards & Accounts Carousel (Zero-PII masked!) -->
      <div class="carousel no-scrollbar">
        <div class="quick-stack">
          <button type="button" class="quick-mini-tile" (click)="openAi.emit('Покажи баланс и расходы по категориям за месяц')">
            <span class="purple-badge">AI</span>
          </button>
          <button type="button" class="quick-mini-tile" (click)="openDlp.emit()">
            <svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="#21A038" stroke-width="2.2">
              <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z" />
            </svg>
          </button>
        </div>

        <button
          type="button"
          class="account-tile"
          *ngFor="let acc of accounts"
          (click)="openAi.emit('Покажи операции по счёту ' + acc.title)">
          <div class="tile-top-label">{{ acc.title }}</div>
          <div class="tile-bottom">
            <div class="tile-balance">
              {{ hideBalance ? '••• •••' : (acc.balance_rub | number:'1.2-2':'ru-RU') }} ₽
            </div>
            <div class="tile-meta">
              <span>{{ acc.masked_number.slice(-6) }}</span>
              <span class="pill-tag">{{ acc.type === 'tax_reserve' ? 'УСН' : 'Р/С' }}</span>
            </div>
          </div>
        </button>

        <button
          type="button"
          class="account-tile card-tile"
          *ngFor="let c of cards"
          (click)="openAi.emit('Проверь операции по карте ' + c.masked_pan)">
          <div class="tile-top-label">{{ c.payment_system }}</div>
          <div class="tile-bottom">
            <div class="tile-balance">{{ c.masked_pan }}</div>
            <div class="tile-meta">
              <span>Лимит {{ (c.monthly_limit_rub / 1000) | number:'1.0-0' }}к ₽</span>
              <span [class.frozen]="c.status !== 'active'">{{ c.status === 'active' ? 'Активна' : 'Заблок.' }}</span>
            </div>
          </div>
        </button>
      </div>
    </section>

    <!-- 3 Square Feature Cards Row -->
    <section class="promo-row">
      <button type="button" class="promo-card" (click)="openAi.emit('Хватит ли денег на УСН 6% за квартал?')">
        <div class="promo-icon green-icon">₽</div>
        <div class="promo-title">Расчёт налога УСН 6%</div>
      </button>

      <button type="button" class="promo-card" (click)="openAi.emit('Оплати аренду ООО Ромашка 45000 руб с основного счёта')">
        <div class="promo-icon blue-icon">⇄</div>
        <div class="promo-title">AI-Оплата контрагенту</div>
      </button>

      <button type="button" class="promo-card" (click)="openDlp.emit()">
        <div class="promo-icon shield-icon">152</div>
        <div class="promo-title">152-ФЗ DLP-Щит</div>
      </button>
    </section>

    <!-- Banner Strip -->
    <section class="banner-strip" (click)="goPayments.emit()">
      <div class="banner-icon">
        <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round">
          <polyline points="17 1 21 5 17 9" />
          <path d="M3 11V9a4 4 0 0 1 4-4h14" />
          <polyline points="7 23 3 19 7 15" />
          <path d="M21 13v2a4 4 0 0 1-4 4H3" />
        </svg>
      </div>
      <div class="banner-text">
        <div class="banner-title">Платежи и переводы ИП</div>
        <div class="banner-sub">С проверкой 115-ФЗ и OTP-подтверждением</div>
      </div>
      <span class="banner-arrow">›</span>
    </section>

    <!-- Favorites Section -->
    <section class="section-card">
      <div class="section-head">
        <h2>Избранные</h2>
        <button type="button" class="see-all" (click)="goPayments.emit()">Все</button>
      </div>

      <div class="fav-row no-scrollbar">
        <button type="button" class="fav-item" (click)="openAi.emit('Оплати аренду ООО Ромашка 45000 руб с основного счёта')">
          <div class="fav-box green-solid">ООО</div>
          <span>ООО Ромашка</span>
        </button>
        <button type="button" class="fav-item" (click)="openAi.emit('Рассчитай налог УСН 6% и пополни налоговую копилку')">
          <div class="fav-box green-solid">ФНС</div>
          <span>ФНС (УСН)</span>
        </button>
        <button type="button" class="fav-item" (click)="openAi.emit('Сколько я потратил на маркетинг и рекламу?')">
          <div class="fav-box light-tile">ЯД</div>
          <span>Яндекс</span>
        </button>
        <button type="button" class="fav-item" (click)="openAi.emit('Я потерял карту 4242, проверь операции и заблокируй её')">
          <div class="fav-box light-tile">БЛК</div>
          <span>Блок карты</span>
        </button>
      </div>
    </section>
  `,
  styles: [`
    .hero-card {
      background: #ffffff;
      padding: 14px 16px 18px;
      border-bottom: 1px solid var(--border-subtle);
    }

    .top-bar {
      display: flex;
      align-items: center;
      gap: 8px;
      margin-bottom: 18px;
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
      display: flex;
      align-items: center;
      justify-content: center;
      cursor: pointer;
    }

    .ai-search-pill {
      flex: 1;
      height: 38px;
      border: none;
      border-radius: 14px;
      background: rgba(255, 255, 255, 0.65);
      backdrop-filter: blur(8px);
      display: flex;
      align-items: center;
      gap: 8px;
      padding: 0 12px;
      color: #6b7078;
      font-size: 13.5px;
      font-weight: 500;
      cursor: pointer;
      text-align: left;
      overflow: hidden;
      white-space: nowrap;
      text-overflow: ellipsis;
    }

    .icon-circle-btn {
      width: 38px;
      height: 38px;
      min-width: 38px;
      border-radius: 13px;
      border: none;
      background: rgba(255, 255, 255, 0.65);
      display: flex;
      align-items: center;
      justify-content: center;
      cursor: pointer;
    }

    .wallet-label {
      font-size: 13.5px;
      color: #666c75;
      font-weight: 500;
      margin-bottom: 4px;
    }

    .balance-row {
      display: flex;
      align-items: center;
      justify-content: space-between;
      margin-bottom: 16px;
    }

    .balance-amount {
      font-size: 25px;
      font-weight: 800;
      letter-spacing: -0.6px;
      color: var(--text-primary);
      display: flex;
      align-items: baseline;
      gap: 4px;
    }

    .currency {
      color: #5c6066;
      font-weight: 700;
    }

    .chevron {
      color: #9ba0a6;
      font-size: 22px;
      font-weight: 400;
      margin-left: 2px;
    }

    .balance-actions {
      display: flex;
      align-items: center;
      gap: 10px;
    }

    .mini-icon {
      position: relative;
      border: none;
      background: transparent;
      padding: 4px;
      cursor: pointer;
      display: flex;
      align-items: center;
    }

    .bell-btn .badge {
      position: absolute;
      top: 0;
      right: -2px;
      min-width: 16px;
      height: 16px;
      border-radius: 99px;
      background: var(--sber-green);
      color: #fff;
      font-size: 10px;
      font-weight: 700;
      display: flex;
      align-items: center;
      justify-content: center;
    }

    .carousel {
      display: flex;
      gap: 10px;
      overflow-x: auto;
      padding-bottom: 2px;
    }

    .quick-stack {
      display: flex;
      flex-direction: column;
      gap: 8px;
    }

    .quick-mini-tile {
      width: 58px;
      height: 58px;
      border: none;
      border-radius: 18px;
      background: #ffffff;
      box-shadow: 0 4px 12px rgba(24, 30, 50, 0.05);
      display: flex;
      align-items: center;
      justify-content: center;
      cursor: pointer;
    }

    .purple-badge {
      font-size: 15px;
      font-weight: 800;
      color: #6b38fb;
    }

    .account-tile {
      min-width: 158px;
      height: 124px;
      border: none;
      border-radius: 20px;
      background: #ffffff;
      box-shadow: 0 4px 14px rgba(24, 30, 50, 0.05);
      padding: 14px;
      display: flex;
      flex-direction: column;
      justify-content: space-between;
      text-align: left;
      cursor: pointer;
    }

    .tile-top-label {
      font-size: 13px;
      color: #6f747c;
      font-weight: 500;
      line-height: 1.25;
      display: -webkit-box;
      -webkit-line-clamp: 2;
      -webkit-box-orient: vertical;
      overflow: hidden;
    }

    .tile-balance {
      font-size: 16px;
      font-weight: 700;
      color: var(--text-primary);
      margin-bottom: 4px;
    }

    .tile-meta {
      display: flex;
      align-items: center;
      justify-content: space-between;
      font-size: 12px;
      color: #828790;
    }

    .pill-tag {
      background: var(--sber-green-soft);
      color: var(--sber-green-dark);
      padding: 2px 6px;
      border-radius: 6px;
      font-size: 10.5px;
      font-weight: 700;
    }

    .frozen {
      color: #dc2626;
      font-weight: 600;
    }

    .promo-row {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      gap: 10px;
      padding: 14px 16px 10px;
    }

    .promo-card {
      border: none;
      border-radius: 18px;
      background: #ffffff;
      padding: 12px;
      min-height: 112px;
      display: flex;
      flex-direction: column;
      justify-content: space-between;
      text-align: left;
      box-shadow: 0 2px 10px rgba(0, 0, 0, 0.03);
      cursor: pointer;
    }

    .promo-icon {
      width: 36px;
      height: 36px;
      border-radius: 12px;
      display: flex;
      align-items: center;
      justify-content: center;
      font-size: 18px;
      font-weight: 800;
    }

    .green-icon { background: #e3f9e8; color: #21a038; }
    .blue-icon { background: #e5f3ff; color: #0284c7; }
    .shield-icon { background: #eef2ff; color: #4338ca; }

    .promo-title {
      font-size: 12.5px;
      font-weight: 600;
      line-height: 1.25;
      color: var(--text-primary);
    }

    .banner-strip {
      margin: 4px 16px 12px;
      background: #ffffff;
      border-radius: 18px;
      padding: 14px 16px;
      display: flex;
      align-items: center;
      gap: 12px;
      box-shadow: 0 2px 10px rgba(0, 0, 0, 0.03);
      cursor: pointer;
    }

    .banner-text {
      flex: 1;
    }

    .banner-title {
      font-size: 14.5px;
      font-weight: 700;
      color: var(--text-primary);
    }

    .banner-sub {
      font-size: 12.5px;
      color: var(--text-secondary);
      margin-top: 2px;
    }

    .banner-arrow {
      font-size: 22px;
      color: #a0a5ac;
    }

    .section-card {
      margin: 0 16px 16px;
      background: #ffffff;
      border-radius: 22px;
      padding: 16px;
      box-shadow: 0 2px 10px rgba(0, 0, 0, 0.03);
    }

    .section-head {
      display: flex;
      align-items: center;
      justify-content: space-between;
      margin-bottom: 14px;
    }

    .section-head h2 {
      margin: 0;
      font-size: 19px;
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

    .fav-row {
      display: flex;
      gap: 12px;
      overflow-x: auto;
    }

    .fav-item {
      border: none;
      background: transparent;
      width: 72px;
      min-width: 72px;
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 7px;
      cursor: pointer;
      padding: 0;
    }

    .fav-box {
      width: 58px;
      height: 58px;
      border-radius: 18px;
      display: flex;
      align-items: center;
      justify-content: center;
      font-size: 22px;
    }

    .green-solid {
      background: var(--sber-green);
      color: #fff;
    }

    .light-tile {
      background: #f2f4f6;
    }

    .fav-item span {
      font-size: 11.5px;
      font-weight: 500;
      color: var(--text-primary);
      text-align: center;
      line-height: 1.2;
    }
  `]
})
export class HomeTabComponent {
  @Input() clientName = 'ИП Смирнов А.С.';
  @Input() accounts: BankAccountDto[] = [];
  @Input() cards: BankCardDto[] = [];
  @Output() openAi = new EventEmitter<string>();
  @Output() openDlp = new EventEmitter<void>();
  @Output() goPayments = new EventEmitter<void>();
  @Output() refresh = new EventEmitter<void>();
  @Output() logout = new EventEmitter<void>();

  hideBalance = false;

  get totalBalance(): number {
    return this.accounts.reduce((sum, a) => sum + (a.balance_rub || 0), 0);
  }
}
