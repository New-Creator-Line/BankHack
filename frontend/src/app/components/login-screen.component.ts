import { Component, EventEmitter, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { BankApiService } from '../services/bank-api.service';

@Component({
  selector: 'app-login-screen',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="login-page">
      <!-- Brand Header -->
      <div class="brand-header">
        <span class="sber-logo-circle" aria-hidden="true">
          <svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="#0F172A" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
            <rect x="3" y="4" width="18" height="16" rx="2" />
            <line x1="3" y1="10" x2="21" y2="10" />
            <line x1="7" y1="15" x2="11" y2="15" />
          </svg>
        </span>
        <span class="brand-title">БИЗНЕС-БАНК ИП</span>
      </div>

      <!-- Back pill -->
      <button type="button" class="back-pill" (click)="selectProfile(100001)">
        <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round">
          <path d="M15 18l-6-6 6-6" />
        </svg>
        <span>Назад</span>
      </button>

      <!-- Main heading -->
      <h1 class="welcome-title">С возвращением!</h1>
      <p class="welcome-sub">
        Введите номер телефона или логин и пароль, которые вы устанавливали при регистрации
      </p>

      <!-- Demo Profile Chips (for quick hackathon switch) -->
      <div class="role-pills">
        <button
          type="button"
          class="role-pill"
          [class.active]="selectedClientId === 100001"
          (click)="selectProfile(100001)">
          ИП Смирнов (Владелец)
        </button>
        <button
          type="button"
          class="role-pill"
          [class.active]="selectedClientId === 100004"
          (click)="selectProfile(100004)">
          Бухгалтер (лимит 150к)
        </button>
      </div>

      <!-- Form -->
      <form (ngSubmit)="submitLogin()" class="login-form">
        <div class="input-box">
          <input
            type="text"
            name="login"
            [(ngModel)]="loginValue"
            placeholder="Номер телефона или логин"
            autocomplete="username" />
        </div>

        <div class="input-box password-box">
          <input
            [type]="showPassword ? 'text' : 'password'"
            name="password"
            [(ngModel)]="passwordValue"
            placeholder="Пароль"
            autocomplete="current-password" />
          <button type="button" class="eye-btn" (click)="showPassword = !showPassword" aria-label="Показать пароль">
            <svg *ngIf="!showPassword" viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="#21A038" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
              <path d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94" />
              <path d="M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19" />
              <line x1="1" y1="1" x2="23" y2="23" />
            </svg>
            <svg *ngIf="showPassword" viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="#21A038" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
              <path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z" />
              <circle cx="12" cy="12" r="3" />
            </svg>
          </button>
        </div>

        <label class="check-row">
          <input type="checkbox" [(ngModel)]="alienDevice" name="alienDevice" />
          <span class="custom-check"></span>
          <span>Вхожу с чужого устройства</span>
        </label>

        <label class="check-row consent-row">
          <input type="checkbox" [(ngModel)]="fz152Consent" name="fz152Consent" />
          <span class="custom-check"></span>
          <span>Согласие на обработку данных по 152-ФЗ (Zero-PII-to-LLM)</span>
        </label>

        <button type="submit" class="sber-primary-btn" [disabled]="!fz152Consent || loading">
          {{ loading ? 'Вход...' : 'Войти' }}
        </button>

        <div class="hint-banner" *ngIf="loginError" style="color:#c62828;background:#ffebee;">
          {{ loginError }}
        </div>

        <button type="button" class="forgot-link" (click)="forgotNotice = !forgotNotice">
          Не помню логин или пароль
        </button>

        <div class="hint-banner" *ngIf="forgotNotice">
          Демо-вход: выберите профиль ИП выше и нажмите «Войти». Пароль и ПДн защищены контуром 152-ФЗ.
        </div>
      </form>

      <div class="login-footer">
        <span class="version-tag">26.11.4 · 152-ФЗ Zero-PII</span>
      </div>
    </div>
  `,
  styles: [`
    .login-page {
      min-height: 100dvh;
      background: #f7f8f9;
      padding: 20px 18px calc(24px + var(--safe-bottom));
      display: flex;
      flex-direction: column;
    }

    .brand-header {
      display: flex;
      align-items: center;
      justify-content: center;
      gap: 9px;
      margin-top: 10px;
      margin-bottom: 24px;
    }

    .brand-title {
      font-size: 21px;
      font-weight: 800;
      letter-spacing: 0.4px;
      color: var(--sber-green);
    }

    .back-pill {
      align-self: flex-start;
      display: inline-flex;
      align-items: center;
      gap: 5px;
      padding: 8px 14px;
      border-radius: 12px;
      border: none;
      background: #e8eaed;
      color: var(--text-primary);
      font-size: 14px;
      font-weight: 600;
      cursor: pointer;
      margin-bottom: 22px;
    }

    .welcome-title {
      margin: 0 0 10px;
      font-size: 29px;
      font-weight: 700;
      letter-spacing: -0.5px;
      color: var(--text-primary);
    }

    .welcome-sub {
      margin: 0 0 18px;
      font-size: 15px;
      line-height: 1.45;
      color: #5c6066;
    }

    .role-pills {
      display: flex;
      gap: 8px;
      margin-bottom: 16px;
      flex-wrap: wrap;
    }

    .role-pill {
      border: 1px solid rgba(33, 160, 56, 0.25);
      background: #ffffff;
      color: var(--text-primary);
      padding: 7px 12px;
      border-radius: 999px;
      font-size: 12.5px;
      font-weight: 600;
      cursor: pointer;
      transition: all 0.15s ease;
    }

    .role-pill.active {
      background: var(--sber-green-soft);
      border-color: var(--sber-green);
      color: var(--sber-green-dark);
    }

    .login-form {
      display: flex;
      flex-direction: column;
      gap: 12px;
    }

    .input-box {
      position: relative;
      background: var(--bg-input);
      border-radius: var(--radius-input);
      height: 54px;
      display: flex;
      align-items: center;
      padding: 0 16px;
    }

    .input-box input {
      width: 100%;
      border: none;
      background: transparent;
      outline: none;
      font-size: 16px;
      color: var(--text-primary);
    }

    .input-box input::placeholder {
      color: #767a7f;
    }

    .eye-btn {
      border: none;
      background: transparent;
      padding: 6px;
      cursor: pointer;
      display: flex;
      align-items: center;
    }

    .check-row {
      display: flex;
      align-items: center;
      gap: 12px;
      margin-top: 6px;
      font-size: 15px;
      color: var(--text-primary);
      cursor: pointer;
      user-select: none;
    }

    .consent-row {
      font-size: 13px;
      color: #4f545b;
      margin-top: 0;
    }

    .check-row input {
      display: none;
    }

    .custom-check {
      width: 22px;
      height: 22px;
      min-width: 22px;
      border-radius: 6px;
      border: 1.8px solid #b5bac0;
      background: #fff;
      display: inline-flex;
      align-items: center;
      justify-content: center;
      transition: all 0.15s ease;
    }

    .check-row input:checked + .custom-check {
      background: var(--sber-green);
      border-color: var(--sber-green);
      background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' fill='none' stroke='white' stroke-width='3' stroke-linecap='round' stroke-linejoin='round'%3E%3Cpolyline points='20 6 9 17 4 12'/%3E%3C/svg%3E");
      background-size: 14px;
      background-repeat: no-repeat;
      background-position: center;
    }

    .sber-primary-btn {
      margin-top: 12px;
      width: 100%;
      height: 54px;
      border: none;
      border-radius: var(--radius-btn);
      background: var(--sber-green);
      color: #ffffff;
      font-size: 17px;
      font-weight: 600;
      cursor: pointer;
      transition: background 0.15s ease, transform 0.1s ease;
    }

    .sber-primary-btn:active {
      transform: scale(0.99);
      background: var(--sber-green-dark);
    }

    .sber-primary-btn:disabled {
      opacity: 0.45;
      cursor: not-allowed;
    }

    .forgot-link {
      margin-top: 10px;
      border: none;
      background: transparent;
      color: var(--text-primary);
      font-size: 15px;
      font-weight: 600;
      cursor: pointer;
    }

    .hint-banner {
      background: var(--sber-green-soft);
      color: var(--sber-green-dark);
      padding: 12px 14px;
      border-radius: 14px;
      font-size: 13px;
      line-height: 1.4;
    }

    .login-footer {
      margin-top: auto;
      padding-top: 28px;
      display: flex;
      align-items: flex-end;
      justify-content: space-between;
    }

    .version-tag {
      font-size: 12px;
      color: #9ba0a6;
    }

    .fab-chat {
      width: 54px;
      height: 54px;
      border-radius: 50%;
      border: none;
      background: #1bbf57;
      box-shadow: 0 8px 20px rgba(27, 191, 87, 0.35);
      display: flex;
      align-items: center;
      justify-content: center;
      cursor: pointer;
    }
  `]
})
export class LoginScreenComponent {
  private readonly api = inject(BankApiService);
  @Output() loggedIn = new EventEmitter<void>();

  selectedClientId = 100001;
  loginValue = '+7 (999) 100-00-01';
  passwordValue = 'Demo2026!';
  showPassword = false;
  alienDevice = false;
  fz152Consent = true;
  forgotNotice = false;
  loading = false;
  loginError = '';

  selectProfile(clientId: number): void {
    this.selectedClientId = clientId;
    this.loginError = '';
    if (clientId === 100001) {
      this.loginValue = '+7 (999) 100-00-01';
    } else {
      this.loginValue = 'accountant@ip-smirnov.ru';
    }
    this.passwordValue = 'Demo2026!';
  }

  submitLogin(): void {
    if (this.loading || !this.fz152Consent) return;
    this.loading = true;
    this.loginError = '';
    this.api.login(this.loginValue, this.passwordValue).subscribe({
      next: (res) => {
        this.api.applyAuth(res);
        this.api.setFz152Consent(this.fz152Consent).subscribe({
          next: () => {
            this.loading = false;
            this.loggedIn.emit();
          },
          error: () => {
            this.loading = false;
            this.loggedIn.emit();
          }
        });
      },
      error: (err) => {
        this.loading = false;
        this.loginError = err?.error?.message || 'Ошибка входа. Проверьте логин и пароль (демо: Demo2026!).';
      }
    });
  }
}
