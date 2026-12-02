import { AfterViewInit, Component, OnDestroy, ViewEncapsulation, inject } from '@angular/core';
import { BankApiService } from './services/bank-api.service';
import { mountSbbolApp } from './sbbol/sbbol-app';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [],
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss',
  encapsulation: ViewEncapsulation.None
})
export class AppComponent implements AfterViewInit, OnDestroy {
  private readonly api = inject(BankApiService);
  private cleanup?: () => void;

  ngAfterViewInit(): void {
    this.cleanup = mountSbbolApp(this.api);
  }

  ngOnDestroy(): void {
    this.cleanup?.();
  }
}
