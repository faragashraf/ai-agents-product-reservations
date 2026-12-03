import { DecimalPipe } from '@angular/common';
import { Component, input, output } from '@angular/core';
import type { Product } from './reservations-api';

@Component({
  selector: 'app-product-card',
  imports: [DecimalPipe],
  template: `
    <article class="product-row">
      <div class="product-copy">
        <h2>{{ product().name }}</h2>
        <p>{{ product().description }}</p>
      </div>
      <div class="stock" [attr.data-available]="product().available > 0">
        @if (product().available > 0) {
          <span>متاح</span> <strong>{{ product().available | number:'1.0-0':'ar' }}</strong>
        } @else {
          <span>خلص المخزون</span>
        }
      </div>
      <button type="button" class="reserve" [attr.aria-label]="(pending() ? 'جاري حجز ' : retry() ? 'أعد المحاولة لحجز ' : 'احجز ') + product().name"
        [disabled]="disabled() || (product().available === 0 && !retry())" (click)="reserve.emit(product().id)">
        {{ pending() ? 'جاري الحجز…' : retry() ? 'أعد المحاولة' : 'احجز' }}
      </button>
    </article>
  `,
})
export class ProductCard {
  readonly product = input.required<Product>();
  readonly pending = input(false);
  readonly retry = input(false);
  readonly disabled = input(false);
  readonly reserve = output<number>();
}
