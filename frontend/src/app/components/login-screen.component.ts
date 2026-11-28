import { Component, EventEmitter, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { BankApiService } from '../services/bank-api.service';

@Component({
  selector: 'app-login-screen',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './login-screen.component.html',
  styleUrl: './login-screen.component.scss'
})
export class LoginScreenComponent {
  private readonly api = inject(BankApiService);
  @Output() loggedIn = new EventEmitter<void>();

  selectedClientId = 100001;
  loginValue = '+375 (29) 100-00-01';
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
      this.loginValue = '+375 (29) 100-00-01';
    } else {
      this.loginValue = 'accountant@ip-smirnov.by';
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
