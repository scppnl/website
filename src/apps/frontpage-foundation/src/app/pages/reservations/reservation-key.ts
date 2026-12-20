import { Component, computed, input, output, signal } from '@angular/core';
import { formatPeriod } from '../../access-requests/access-request-format';
import { ReservationWebKey, webKeyLabels } from '../../reservations/reservation-web-key';

@Component({
  selector: 'app-reservation-key',
  styleUrl: './reservation-key.scss',
  template: `
    <section aria-labelledby="reservation-key-title">
      <div class="key-header">
        <h3 id="reservation-key-title">Digitale sleutel</h3>
        <span class="key-status" role="status">{{ label() }}</span>
      </div>
      @if (key().doors?.length) {
        <ul class="key-doors">
          @for (door of key().doors; track door) {
            <li>{{ door === 'large-front-door' ? 'Voordeur groot gebouw' : 'Voordeur klein gebouw' }}</li>
          }
        </ul>
      }
      @if (times().length && key().url) {
        <p class="hint">Geldig tijdens de huur (Nederlandse tijd)</p>
        <ul>
          @for (time of times(); track time) {
            <li>{{ time }}</li>
          }
        </ul>
      }
      @if (key().url; as url) {
        <div class="key-link">
          <a [href]="url" target="_blank" rel="noopener noreferrer">{{ url }}</a>
          <button type="button" class="btn btn--outline" (click)="copy(url)">Kopieer link</button>
        </div>
        <p class="hint">Iedereen met de link kan de genoemde deuren openen tijdens de huur. Deel de link alleen met de huurder.</p>
        @if (copyResult()?.url === url) {
          <p class="hint" role="status">{{ copyResult()?.text }}</p>
        }
        @switch (key().emailStatus) {
          @case ('sent') {
            <p class="hint">Link gemaild naar {{ renterEmail() }}.</p>
          }
          @case ('pending') {
            <p class="hint">De link is nog niet gemaild naar {{ renterEmail() }}.</p>
          }
          @case ('review') {
            <p class="hint" role="status">Niet bevestigd of de e-mail is verstuurd. Controleer dit voordat je de link opnieuw verstuurt naar {{ renterEmail() }}.</p>
          }
          @default {
            <p class="hint">De link wordt gemaild naar {{ renterEmail() }}.</p>
          }
        }
        @if (!off() && (key().emailStatus === 'review' || key().emailStatus === 'sent')) {
          <button type="button" class="btn btn--outline" [disabled]="disabled()" (click)="requested.emit(true)">
            Link opnieuw mailen
          </button>
        } @else if (!off() && key().emailStatus === 'pending') {
          <button type="button" class="btn btn--outline" [disabled]="disabled()" (click)="requested.emit(true)">
            Link mailen
          </button>
        }
      }
      @if (offHint(); as hint) {
        <p class="hint">{{ hint }}</p>
      }
      @if (retryLabel(); as action) {
        @if (key().status === 'failed') {
          <p class="hint">De sleutel kon niet worden aangemaakt. Probeer het opnieuw, of regel de toegang voor deze huur zelf in Bold.</p>
        }
        @if (key().status === 'missing') {
          <p class="hint">Na het aanmaken wordt de link gemaild naar {{ renterEmail() }}.</p>
        }
        <button type="button" class="btn btn--outline" [disabled]="disabled()" (click)="requested.emit(false)">
          {{ action }}
        </button>
      }
    </section>
  `,
})
export class ReservationKey {
  readonly key = input.required<ReservationWebKey>();
  readonly renterEmail = input.required<string>();
  readonly disabled = input(false);
  readonly requested = output<boolean>();

  protected readonly copyResult = signal<{ url: string; text: string } | null>(null);
  protected readonly label = computed(() => webKeyLabels[this.key().status]);
  protected readonly times = computed(() =>
    (this.key().periods ?? []).map(({ start, end }) => formatPeriod(start, end)),
  );
  protected readonly off = computed(() => this.key().enabled === false);
  protected readonly offHint = computed(() => {
    if (!this.off()) {
      return null;
    }

    switch (this.key().status) {
      case 'disabled':
        return 'Digitale sleutels staan uit. Regel de toegang voor deze huur zelf in Bold.';
      case 'revoking':
      case 'revocation-failed':
        return 'Digitale sleutels staan uit. De oude sleutel is nog niet ingetrokken: trek de share voor deze huur zelf in via Bold.';
      default:
        return 'Digitale sleutels staan uit.';
    }
  });
  protected readonly retryLabel = computed(() => {
    if (this.off()) {
      return null;
    }

    switch (this.key().status) {
      case 'missing':
        return 'Sleutel aanmaken';
      case 'failed':
        return 'Opnieuw proberen';
      case 'revocation-failed':
        return 'Intrekken opnieuw proberen';
      default:
        return null;
    }
  });

  protected async copy(url: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(url);
      this.copyResult.set({ url, text: 'Link gekopieerd.' });
    } catch {
      this.copyResult.set({ url, text: 'Kopiëren is mislukt. Selecteer de link om deze te kopiëren.' });
    }
  }
}
