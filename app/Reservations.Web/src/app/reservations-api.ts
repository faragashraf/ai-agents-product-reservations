import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';

export interface Product { id: number; name: string; description: string; available: number; }
export interface Reservation { id: number; productId: number; createdUtc: string; }
export interface ProductPage { items: Product[]; nextAfter: number | null; }
export interface Session { name: string | null; role: string | null; subject: string | null; }
export type Profile = 'student-a' | 'student-b' | 'operator';

@Injectable({ providedIn: 'root' })
export class ReservationsApi {
  private readonly http = inject(HttpClient);

  products(after = 0) {
    return this.http.get<ProductPage>('/api/products', { params: { after, limit: 12 } });
  }

  session() {
    return this.http.get<Session>('/api/session');
  }

  signIn(profile: Profile) {
    return this.http.post<Session>('/api/demo/session', { profile });
  }

  reserve(productId: number, attemptId: string, expectedSubject: string) {
    return this.http.post<Reservation>('/api/reservations', { productId, attemptId, expectedSubject });
  }
}
