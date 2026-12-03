import { registerLocaleData } from '@angular/common';
import ar from '@angular/common/locales/ar';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { finalize } from 'rxjs';
import { ProductCard } from './product-card';
import { ReservationsApi, type Product, type Profile, type Session } from './reservations-api';

registerLocaleData(ar);

type Feedback = { tone: 'success' | 'error'; text: string };
const anonymous: Session = { name: null, role: null, subject: null };
const pendingStorage = 'course.reservations.pending.v1';

function loadPending(): Record<string, string> {
  try {
    const saved: unknown = JSON.parse(sessionStorage.getItem(pendingStorage) ?? '{}');
    if (typeof saved === 'object' && saved !== null && !Array.isArray(saved)) {
      return Object.fromEntries(Object.entries(saved).filter(([, value]) => typeof value === 'string'));
    }
  } catch {
    // A browser can disable session storage. Pending attempts still work in memory.
  }
  return {};
}

@Component({
  selector: 'app-root',
  imports: [ProductCard],
  templateUrl: './app.component.html',
})
export class ReservationsApp {
  private readonly api = inject(ReservationsApi);
  private readonly attempts = signal(loadPending());

  readonly products = signal<Product[]>([]);
  readonly nextAfter = signal<number | null>(null);
  readonly session = signal<Session>(anonymous);
  readonly sessionReady = signal(false);
  readonly feedback = signal<Feedback | null>(null);
  readonly pending = signal<number | null>(null);
  readonly loading = signal(true);
  readonly catalogFailed = signal(false);
  readonly signingIn = signal(false);

  constructor() {
    this.api.session().pipe(finalize(() => this.sessionReady.set(true))).subscribe({
      next: result => this.session.set(result),
      error: () => this.feedback.set({ tone: 'error', text: 'الحساب الحالي ما ظهرش. اختار حساب تجريبي.' }),
    });
    this.loadProducts();
  }

  loadProducts(after = 0) {
    this.loading.set(true);
    this.catalogFailed.set(false);
    this.api.products(after).pipe(finalize(() => this.loading.set(false))).subscribe({
      next: page => {
        this.products.update(items => after ? [...items, ...page.items] : page.items);
        this.nextAfter.set(page.nextAfter);
      },
      error: () => this.catalogFailed.set(true),
    });
  }

  selectProfile(profile: Profile) {
    this.signingIn.set(true);
    this.api.signIn(profile).pipe(finalize(() => this.signingIn.set(false))).subscribe({
      next: result => {
        this.session.set(result);
        this.feedback.set(null);
      },
      error: () => this.feedback.set({ tone: 'error', text: 'الحساب التجريبي مش متاح دلوقتي. جرّب مرة تانية.' }),
    });
  }

  hasPendingAttempt(productId: number) {
    const subject = this.session().subject;
    return subject !== null && Boolean(this.attempts()[subject + ':' + productId]);
  }

  private saveAttempt(key: string, attempt: string | null) {
    const next = { ...this.attempts() };
    if (attempt === null) delete next[key];
    else next[key] = attempt;
    this.attempts.set(next);
    try {
      sessionStorage.setItem(pendingStorage, JSON.stringify(next));
    } catch {
      // A browser can disable session storage. Pending attempts still work in memory.
    }
  }

  reserve(productId: number) {
    const subject = this.session().subject;
    if (this.pending() !== null || subject === null) return;
    const key = subject + ':' + productId;
    const attemptId = this.attempts()[key] ?? crypto.randomUUID();
    this.saveAttempt(key, attemptId);
    this.pending.set(productId);
    this.feedback.set(null);
    this.api.reserve(productId, attemptId, subject).pipe(finalize(() => this.pending.set(null))).subscribe({
      next: reservation => {
        this.saveAttempt(key, null);
        this.feedback.set({ tone: 'success', text: `تم الحجز. رقم الحجز ${reservation.id}.` });
        this.loadProducts();
      },
      error: (error: HttpErrorResponse) => {
        if (error.status === 0 || error.status >= 500) {
          this.feedback.set({ tone: 'error', text: 'الرد ما وصلش. أعد المحاولة عشان تتأكد من نفس الطلب.' });
          return;
        }

        if (error.status === 401 || error.status === 403 || error.error?.title === 'session_changed') {
          this.session.set(anonymous);
          this.feedback.set({ tone: 'error', text: 'الحساب اتغيّر أو تسجيل الدخول انتهى. اختار حسابك تاني.' });
          return;
        }

        this.saveAttempt(key, null);
        this.feedback.set({
          tone: 'error',
          text: error.error?.title === 'sold_out'
            ? 'الكمية خلصت قبل ما الحجز يتم.'
            : 'الحجز ما تمش. راجع بيانات المنتج.',
        });
        if (error.status === 409 || error.status === 404) this.loadProducts();
      },
    });
  }
}
