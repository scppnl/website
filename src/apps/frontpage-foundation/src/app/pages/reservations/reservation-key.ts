import { Component, computed, DestroyRef, inject, input, output, signal } from '@angular/core';
import { formatPeriod } from '../../access-requests/access-request-format';
import { ReservationStatus } from '../../reservations/reservation';
import { ReservationWebKey, webKeyLabels } from '../../reservations/reservation-web-key';
import { Icon } from '../../shared/icon/icon';

type Tone = 'ok' | 'bad' | 'neutral';

const COPIED_FOR = 2500;

const doorLabels = {
  'large-front-door': 'Groot gebouw',
  'small-front-door': 'Klein gebouw',
} as const;

@Component({
  selector: 'app-reservation-key',
  imports: [Icon],
  styleUrl: './reservation-key.scss',
  template: `
    <section class="key" aria-labelledby="reservation-key-title">
      <div class="key-header">
        <h2 id="reservation-key-title">Digitale sleutel</h2>
        <span class="key-status" [class]="'key-status--' + tone()" role="status">
          @if (tone() === 'ok') {
            <app-icon name="check" [size]="14" [strokeWidth]="2.4" />
          } @else if (tone() === 'bad') {
            <app-icon name="alert-circle" [size]="14" [strokeWidth]="2.4" />
          }
          {{ label() }}
        </span>
      </div>
      <div class="key-body">
        @if (doors().length || showTimes()) {
          <dl class="key-facts">
            @if (doors().length) {
              <dt>Deuren</dt>
              <dd class="key-doors">
                @for (door of doors(); track door) {
                  <span class="key-chip">{{ door }}</span>
                }
              </dd>
            }
            @if (showTimes()) {
              <dt>Geldig</dt>
              <dd>
                @for (time of times(); track time) {
                  <span class="key-period">{{ time }}</span>
                }
              </dd>
            }
          </dl>
        }

        @if (key().url; as url) {
          <div class="key-link">
            <span class="key-label" id="reservation-key-link-label">Link voor de huurder</span>
            <div class="key-url" [title]="url">
              <svg
                aria-hidden="true"
                width="16"
                height="16"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-width="2"
                stroke-linecap="round"
                stroke-linejoin="round"
              >
                <path d="M10 13a5 5 0 0 0 7.5.5l3-3a5 5 0 0 0-7-7l-1.7 1.7" />
                <path d="M14 11a5 5 0 0 0-7.5-.5l-3 3a5 5 0 0 0 7 7l1.7-1.7" />
              </svg>
              <span class="key-url__text" aria-labelledby="reservation-key-link-label">{{ shown() }}</span>
            </div>
            <div class="key-actions">
              <button type="button" class="btn key-copy" (click)="copy(url)">
                @if (copied() === url) {
                  <app-icon name="check" [size]="16" [strokeWidth]="2.6" />
                  Gekopieerd
                } @else {
                  <app-icon name="copy" [size]="16" [strokeWidth]="2.2" />
                  Kopieer link
                }
              </button>
              <a class="btn btn--outline key-open" [href]="url" target="_blank" rel="noopener noreferrer">
                Bekijk
                <svg
                  aria-hidden="true"
                  width="15"
                  height="15"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <path d="M15 3h6v6" />
                  <path d="M10 14 21 3" />
                  <path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6" />
                </svg>
                <span class="visually-hidden">(opent in een nieuw tabblad)</span>
              </a>
            </div>
            <span class="visually-hidden" role="status">{{ announcement() }}</span>
            @if (copyFailed() === url) {
              <p class="key-error">Kopiëren is mislukt. Selecteer de link om deze te kopiëren.</p>
            }
          </div>

          @if (mail(); as note) {
            <div class="notice" [class]="'notice notice--' + note.tone" [class.notice--row]="!!note.action" [attr.role]="note.live ? 'status' : null">
              <p class="notice__text">
                <app-icon name="mail" [size]="18" [strokeWidth]="2.2" />
                <span>
                  @if (note.lead) {
                    <strong>{{ note.lead }}</strong>
                  }
                  {{ note.text }}
                </span>
              </p>
              @if (note.action) {
                <button type="button" class="key-text-button" [disabled]="disabled()" (click)="requested.emit(true)">
                  {{ note.action }}
                </button>
              }
            </div>
          }

          <p class="key-footnote">
            <app-icon name="lock" [size]="15" [strokeWidth]="2.2" />
            Iedereen met deze link kan de deuren openen tijdens de huur. Deel hem alleen met de huurder.
          </p>
        }

        @if (offHint(); as hint) {
          <div class="notice notice--neutral">
            <p class="notice__text">{{ hint }}</p>
          </div>
        }

        @if (retryLabel(); as action) {
          <div class="notice" [class]="'notice notice--' + (key().status === 'missing' ? 'neutral' : 'bad')">
            @switch (key().status) {
              @case ('failed') {
                <p class="notice__text">
                  <span>
                    <strong>De sleutel kon niet worden aangemaakt.</strong>
                    Probeer het opnieuw, of regel de toegang voor deze huur zelf in Bold.
                  </span>
                </p>
              }
              @case ('missing') {
                <p class="notice__text">
                  <span>
                    <strong>Er is nog geen sleutel aangemaakt.</strong>
                    {{ approved() ? 'Na het aanmaken kun je de link bekijken. Hij wordt gemaild naar ' + renterEmail() + ' zodra je de reservering afrondt.' : 'Na het aanmaken wordt de link gemaild naar ' + renterEmail() + '.' }}
                  </span>
                </p>
              }
              @default {
                <p class="notice__text">
                  <span>
                    <strong>De oude sleutel is nog niet ingetrokken.</strong>
                    Probeer het intrekken opnieuw.
                  </span>
                </p>
              }
            }
            <button type="button" class="btn btn--outline key-retry" [disabled]="disabled()" (click)="requested.emit(false)">
              {{ action }}
            </button>
          </div>
          @if (key().status === 'failed' && approved()) {
            <p class="key-footnote">
              Je kunt de reservering ook zo afronden: bij afronden wordt de sleutel nog een keer aangemaakt en daarna gemaild.
            </p>
          }
        }
      </div>
    </section>
  `,
})
export class ReservationKey {
  readonly key = input.required<ReservationWebKey>();
  readonly renterEmail = input.required<string>();
  /** The link is only mailed when the reservation is completed: until then a manager can preview it. */
  readonly reservationStatus = input.required<ReservationStatus>();
  readonly disabled = input(false);
  readonly requested = output<boolean>();

  private copyTimer: ReturnType<typeof setTimeout> | undefined;
  /** The link that was copied a moment ago, for the label of the button and for the screen reader. */
  protected readonly copied = signal<string | null>(null);
  protected readonly copyFailed = signal<string | null>(null);
  protected readonly announcement = computed(() => (this.copied() ? 'Link gekopieerd' : ''));

  protected readonly approved = computed(() => this.reservationStatus() === 'approved');
  protected readonly doors = computed(() => (this.key().doors ?? []).map((door) => doorLabels[door]));
  protected readonly times = computed(() =>
    (this.key().periods ?? []).map(({ start, end }) => formatPeriod(start, end)),
  );
  protected readonly showTimes = computed(
    () => this.times().length > 0 && (!!this.key().url || this.key().status === 'failed'),
  );
  protected readonly shown = computed(() => (this.key().url ?? '').replace(/^https:\/\//, ''));
  protected readonly off = computed(() => this.key().enabled === false);
  protected readonly tone = computed<Tone>(() => {
    switch (this.key().status) {
      case 'ready':
        return 'ok';
      case 'failed':
      case 'revocation-failed':
        return 'bad';
      default:
        return 'neutral';
    }
  });
  protected readonly label = computed(() => {
    const { status, emailStatus } = this.key();
    if (status === 'failed') return 'Mislukt';
    if (status === 'ready') return emailStatus === 'sent' && !this.approved() ? 'Gedeeld' : 'Klaar';
    return webKeyLabels[status];
  });

  /** One row about the mail, by what the reservation and the mail are. */
  protected readonly mail = computed<{
    tone: 'amber' | 'neutral';
    lead?: string;
    text: string;
    action?: string;
    live?: boolean;
  } | null>(() => {
    const email = this.renterEmail();
    const action = (text: string) => (this.off() ? undefined : text);
    if (this.approved()) {
      // A completion that was undone: the renter may already have the link, and completing again sends the same one again.
      const { emailStatus } = this.key();
      if (emailStatus === 'sent') {
        return {
          tone: 'neutral',
          lead: 'Al gemaild.',
          text: `De link is al gemaild naar ${email}. Als je de reservering opnieuw afrondt, wordt dezelfde link nog een keer gemaild.`,
        };
      }
      if (emailStatus === 'review' || emailStatus === 'sending') {
        return {
          tone: 'amber',
          lead: 'Niet bevestigd of de link is gemaild.',
          text: `Controleer of ${email} de link heeft gekregen. Als je de reservering opnieuw afrondt, wordt dezelfde link nog een keer gemaild.`,
        };
      }
      return {
        tone: 'amber',
        lead: 'Nog niet gemaild.',
        text: `De link gaat automatisch naar ${email} zodra je de reservering afrondt.`,
      };
    }

    switch (this.key().emailStatus) {
      case 'sent':
        return { tone: 'neutral', text: `Gemaild naar ${email}`, action: action('Opnieuw mailen') };
      case 'pending':
        return { tone: 'amber', text: `Nog niet gemaild naar ${email}`, action: action('Link mailen') };
      case 'review':
        return {
          tone: 'amber',
          text: `Niet bevestigd of de e-mail is verstuurd. Controleer dit voordat je de link opnieuw verstuurt naar ${email}.`,
          action: action('Opnieuw mailen'),
          live: true,
        };
      default:
        return { tone: 'neutral', text: `De link wordt gemaild naar ${email}.` };
    }
  });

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

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.copyTimer));
  }

  protected async copy(url: string): Promise<void> {
    clearTimeout(this.copyTimer);
    try {
      await navigator.clipboard.writeText(url);
      this.copyFailed.set(null);
      this.copied.set(url);
      this.copyTimer = setTimeout(() => this.copied.set(null), COPIED_FOR);
    } catch {
      this.copied.set(null);
      this.copyFailed.set(url);
    }
  }
}
