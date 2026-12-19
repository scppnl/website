import { Component, input } from '@angular/core';
import { Quote } from '../../booking/price';
import { bookingPage, formatEuro } from '../../content/site-content';
import { Icon } from '../../shared/icon/icon';

/** The rows of a price calculation: the tariff, the day rate, the commercial surcharge and the headline amount. */
@Component({
  selector: 'app-price-breakdown',
  imports: [Icon],
  styleUrl: './price-breakdown.scss',
  template: `
    @let q = quote();
    @if (q) {
      <p
        class="tariff-badge"
        [class.tariff-badge--commercial]="q.commercial"
        data-testid="tariff-badge"
      >
        {{ q.commercial ? content.commercialBadge : content.nonCommercialBadge }}
      </p>
      <div class="price-row">
        <span class="price-row__label">
          <strong>{{ q.option.label }}</strong>
          <span>{{ content.dayLabel }}</span>
        </span>
        <span class="price-row__amount">{{ formatEuro(q.base, true) }}</span>
      </div>
      @if (q.commercial) {
        <div class="price-row price-row--surcharge">
          <span class="price-row__label">
            <strong>{{ content.surchargeLabel }}</strong>
          </span>
          <span class="price-row__amount">+ {{ formatEuro(q.surcharge, true) }}</span>
        </div>
      }
      <div class="price-row price-row--muted">
        <span>{{ content.includedLabel }}</span>
        <span>{{ content.includedValue }}</span>
      </div>

      <div class="price-total">
        <strong>{{ content.rentTitle }}</strong>
        <span class="price-total__amount">{{ formatEuro(q.rent, true) }}</span>
      </div>
      <p class="price-note">
        <app-icon name="shield" [size]="18" />
        <span>{{ content.fullAmountNote }}</span>
      </p>
    } @else {
      <div class="price-total">
        <strong>{{ content.rentTitle }}</strong>
        <span class="price-total__amount price-total__amount--empty">€ –</span>
      </div>
      <p class="price-hint">{{ emptyHint() }}</p>
    }
  `,
})
export class PriceBreakdown {
  /** `null` until a building and a group type are chosen. */
  readonly quote = input<Quote | null>(null);
  readonly emptyHint = input('');

  protected readonly content = bookingPage.price;
  protected readonly formatEuro = formatEuro;
}
