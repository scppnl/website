import { categoryLabel } from '../../lock-access/access-request-category';
import { Location } from '@angular/common';
import {
  afterRenderEffect,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  input,
  output,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AccessDecisionDraft, AccessRequest } from '../../access-requests/access-request';
import {
  ACCESS_REQUESTS_PATH,
  accessRequestLink,
  accessRequestPath,
} from '../../access-requests/access-request-links';
import {
  formatDateTime,
  formatLength,
  formatMoment,
  formatPeriod,
  historyLabel,
} from '../../access-requests/access-request-format';
import {
  AccessOverlap,
  displayName,
  hasAllLocks,
  lockAccessDisplayState,
  lockAccessOutOfLine,
  SeriesMember,
} from '../../access-requests/access-request-queries';
import { accessRequestsPage } from '../../content/site-content';
import { reservationLink } from '../../reservations/reservation-links';
import { Icon } from '../../shared/icon/icon';
import { AccessDecisionForm, DecisionError, ReversalPrefill } from './access-decision-form';
import { AccessStatusBadge } from './access-status-badge';
import { openedFromList } from './list-navigation';

/** The details of one request, with the decision form while it is open, or the decision once made. */
/** The longest a timer can wait; a period that ends later than this is not waited for. */
const MAX_TIMER_MS = 2 ** 31 - 1;

@Component({
  selector: 'app-access-request-panel',
  imports: [RouterLink, Icon, AccessStatusBadge, AccessDecisionForm],
  styleUrl: './access-request-panel.scss',
  template: `
    <aside class="panel" aria-labelledby="panel-title">
      <a class="panel__back" [href]="listUrl" (click)="backToList($event)">
        <app-icon name="chevron-left" [size]="22" [strokeWidth]="2.2" />
        Aanvragen
      </a>

      <div class="panel__head">
        <p class="eyebrow">{{ eyebrow() }}</p>
        <app-access-status-badge [status]="request().status" />
      </div>
      <h2 id="panel-title" #title tabindex="-1">{{ name() }}</h2>
      @if (request().name) {
        <a class="panel__mail" [href]="'mailto:' + request().email">
          <app-icon name="mail" [size]="16" [strokeWidth]="2" />
          {{ request().email }}
        </a>
      } @else {
        <p class="panel__note">Bij dit e-mailadres is geen naam gevonden.</p>
      }
      <p class="panel__note">Ingediend {{ submitted() }} via het formulier</p>
      <div class="panel__share">
        <button type="button" class="panel__copy" (click)="copyLink()">
          <app-icon [name]="copied() ? 'check' : 'copy'" [size]="16" [strokeWidth]="2.2" />
          {{ copyContent.label }}
        </button>
        <span class="panel__copied" role="status">
          @if (copyState() === 'copied') {
            {{ copyContent.done }}
          } @else if (copyState() === 'failed') {
            {{ copyContent.failed }}
          }
        </span>
      </div>

      <dl class="facts">
        <div>
          <dt>{{ allLocks() ? 'Sloten · alle vier' : 'Sloten' }}</dt>
          <dd class="facts__locks">
            @for (lock of request().locks; track lock) {
              <span class="lock">
                <app-icon name="lock" [size]="15" [strokeWidth]="2.2" />
                {{ lock }}
              </span>
            }
          </dd>
        </div>
        <div class="facts__times">
          <div>
            <dt>Starttijd</dt>
            <dd>{{ start() }}</dd>
          </div>
          <div>
            <dt>Eindtijd</dt>
            <dd>{{ end() }}</dd>
          </div>
        </div>
        <div>
          <dt>Duur</dt>
          <dd class="facts__plain">{{ length() }}</dd>
        </div>
        <div>
          <dt>Categorie</dt>
          <dd class="facts__plain">{{ categoryLabel(request().category) }}</dd>
        </div>
        <div>
          <dt>Reden</dt>
          <dd class="facts__plain">{{ request().reason }}</dd>
        </div>
      </dl>

      @if (request().reservedPeriods; as reserved) {
        <div class="reserved" role="note">
          <p class="reserved__title">
            <app-icon name="alert-circle" [size]="18" [strokeWidth]="2.2" />
            {{ reservedContent.title }}
          </p>
          <p>{{ reservedContent.text }}</p>
          <p class="reserved__label">{{ reservedContent.periods }}</p>
          <ul class="reserved__list">
            @for (item of reserved; track item.start + item.end) {
              <li>
                {{ formatPeriod(item.start, item.end) }}
                @if (canOpenReservations()) {
                  @for (id of item.bookingIds; track id; let index = $index) {
                    ·
                    <a [routerLink]="reservationLink(id)">{{
                      item.bookingIds.length > 1
                        ? reservedContent.open + ' ' + (index + 1)
                        : reservedContent.open
                    }}</a>
                  }
                }
              </li>
            }
          </ul>
        </div>
      }

      @if (request().reservedPeriodsUnavailable) {
        <p class="panel__note reserved-unavailable" role="note">
          {{ reservedContent.unavailable }}
        </p>
      }

      @if (overlaps().length > 0) {
        <div class="overlaps">
          <p class="overlaps__title">
            <app-icon name="users" [size]="18" [strokeWidth]="2" />
            Ook toegang in deze periode
          </p>
          @for (overlap of overlaps(); track overlap.request.id) {
            <p>
              <strong>{{ displayName(overlap.request) }}</strong> · {{ period(overlap.request) }} ·
              {{ overlap.locks.join(', ') }}
            </p>
          }
        </div>
      }

      @if (showLockAccess()) {
        <div class="lockaccess" [class.lockaccess--failed]="lockAccessFailed()">
          <p class="lockaccess__title">{{ lockAccessContent.title }}</p>
          <ul class="lockaccess__list">
            @for (item of lockAccessRows(); track item.lock) {
              <li class="lockaccess__item lockaccess__item--{{ item.state }}">
                <app-icon
                  [name]="
                    item.state === 'granted'
                      ? 'check'
                      : item.state === 'expired'
                        ? 'clock'
                        : item.state === 'failed' ||
                            (item.state === 'missing' && lockAccessFailed())
                          ? 'alert-circle'
                          : 'close'
                  "
                  [size]="16"
                  [strokeWidth]="2.4"
                />
                <span>{{ item.lock }}: {{ lockAccessContent.states[item.state] }}</span>
              </li>
            }
          </ul>
          @if (lockAccessFailed()) {
            <p class="panel__note">{{ lockAccessContent.failedNote }}</p>
            @if (!own()) {
              <button
                type="button"
                class="btn btn--outline"
                [disabled]="saving() || blocked()"
                (click)="retryLockAccess.emit()"
              >
                {{ lockAccessContent.retry }}
              </button>
            }
          }
        </div>
      }

      <div class="decision">
        @if (editing()) {
          <app-access-decision-form
            [request]="request()"
            [siblings]="siblings()"
            [reconsidering]="reconsidering()"
            [reversal]="reversal()"
            [saving]="saving()"
            [error]="error()"
            [blocked]="blocked()"
            (decided)="decided.emit($event)"
            (cancelled)="cancelled.emit()"
          />
        } @else {
          @if (own()) {
            <p class="own">
              <app-icon name="info" [size]="20" [strokeWidth]="2" />
              <span
                ><strong>{{ ownText.title }}</strong> {{ ownText.text }}</span
              >
            </p>
          }

          @if (request().status !== 'pending') {
            <div class="record record--{{ request().status }}">
              <p class="record__title">
                <app-icon
                  [name]="request().status === 'approved' ? 'check' : 'close'"
                  [size]="20"
                  [strokeWidth]="2.6"
                />
                {{ statusLabel() }} door {{ request().decidedBy }}
              </p>
              <p class="record__at">{{ decidedAt() }}</p>
            </div>

            <div>
              <p class="decision__label">Toelichting voor de aanvrager</p>
              @if (request().comment) {
                <blockquote>{{ request().comment }}</blockquote>
              } @else {
                <p class="panel__note">Geen toelichting gegeven.</p>
              }
            </div>

            <div>
              <p class="decision__label">Geschiedenis</p>
              <ol class="history">
                @for (entry of request().history; track entry.at + entry.event) {
                  <li>
                    <span class="history__dot" aria-hidden="true"></span>
                    <span class="history__text">
                      <span class="history__label">{{ historyLabel(entry) }}</span>
                      <span class="history__at">{{ moment(entry.at) }}</span>
                    </span>
                  </li>
                }
              </ol>
            </div>
          }

          @if (canReopen() || nextId()) {
            <div class="decision__actions">
              @if (canReopen()) {
                <button type="button" class="btn btn--outline" (click)="reopen.emit()">
                  Besluit herzien
                </button>
              }
              @if (nextId(); as next) {
                <a
                  class="btn btn--accent"
                  [routerLink]="link(next)"
                  replaceUrl
                  [state]="{ fromList: fromList() }"
                >
                  Volgende openstaande
                  <app-icon name="arrow-right" [size]="18" [strokeWidth]="2.2" />
                </a>
              }
            </div>
          }
        }
      </div>
    </aside>
  `,
})
export class AccessRequestPanel {
  protected readonly categoryLabel = categoryLabel;
  readonly request = input.required<AccessRequest>();
  /** The person's other open requests. */
  readonly siblings = input<readonly SeriesMember[]>([]);
  readonly overlaps = input<readonly AccessOverlap[]>([]);
  /** The open request to continue with, if there is one. */
  readonly nextId = input<string | undefined>();
  /** The admin is changing a decision that was already made. */
  readonly reconsidering = input(false);
  /** The admin is taking back the decision that was just saved: the form starts on its opposite. */
  readonly reversal = input<ReversalPrefill | null>(null);
  readonly now = input.required<Date>();
  /** The signed-in manager made this request, so somebody else has to decide it. */
  readonly own = input(false);
  /** The decision is being sent. */
  readonly saving = input(false);
  /** Why the last attempt to save failed. */
  readonly error = input<DecisionError | null>(null);
  /** The list may be out of date: nothing is saved until it was read again. */
  readonly blocked = input(false);
  /** The manager may also manage reservations, so a reserved period links to them. */
  readonly canOpenReservations = input(false);
  protected readonly reservationLink = reservationLink;

  readonly decided = output<AccessDecisionDraft>();
  readonly reopen = output<void>();
  readonly cancelled = output<void>();
  /** Asks for the access in Bold to be brought in line with the decision again. */
  readonly retryLockAccess = output<void>();

  protected readonly lockAccessContent = accessRequestsPage.lockAccess;
  protected readonly ownText = accessRequestsPage.own;
  protected readonly reservedContent = accessRequestsPage.reserved;
  protected readonly formatPeriod = formatPeriod;
  protected readonly displayName = displayName;
  protected readonly historyLabel = historyLabel;
  protected readonly moment = formatMoment;
  protected readonly period = (request: AccessRequest) => formatPeriod(request.start, request.end);

  private readonly title = viewChild<ElementRef<HTMLElement>>('title');
  private readonly router = inject(Router);
  private readonly location = inject(Location);

  /** The list without a request open; also the back link's address for a new tab. */
  protected readonly listUrl = ACCESS_REQUESTS_PATH;
  protected readonly link = accessRequestLink;
  protected readonly copyContent = accessRequestsPage.copyLink;
  /** What copying the link to this request led to. Forgotten as soon as another request is opened. */
  protected readonly copyState = signal<'idle' | 'copied' | 'failed'>('idle');
  protected readonly copied = computed(() => this.copyState() === 'copied');
  protected readonly fromList = () => openedFromList(this.location);

  protected readonly name = computed(() => displayName(this.request()));
  protected readonly editing = computed(
    () =>
      !this.own() &&
      (this.request().status === 'pending' || this.reconsidering() || !!this.reversal()),
  );
  protected readonly canReopen = computed(() => !this.own() && this.request().status !== 'pending');
  protected readonly eyebrow = computed(() => {
    if (this.reversal()) return accessRequestsPage.reversal.eyebrow;
    if (this.request().status === 'pending') return 'Aanvraag beoordelen';
    return this.reconsidering() ? 'Besluit herzien' : 'Aanvraag';
  });
  /** The access in Bold is not (or may not be) as the decision says: the retry is offered, whatever the rows say. */
  /**
   * The page's `now` is from when the list was last read, so a request opened later, or one whose period ends while it is open,
   * would show access that has run out as ready. The panel reads the clock itself when a request is opened and when its period ends.
   */
  private readonly clock = signal(new Date());
  private readonly lockNow = computed(
    () => new Date(Math.max(this.now().getTime(), this.clock().getTime())),
  );
  protected readonly lockAccessFailed = computed(() =>
    lockAccessOutOfLine(this.request(), this.lockNow()),
  );
  protected readonly showLockAccess = computed(
    () => this.request().lockAccess !== undefined || this.lockAccessFailed(),
  );
  /** Each requested lock with what is recorded for it; a lock without a record is shown as not set up yet. */
  protected readonly lockAccessRows = computed(() => {
    const rows = this.request().lockAccess ?? [];
    return this.request().locks.map((lock) => ({
      lock,
      state: lockAccessDisplayState(
        this.request(),
        rows.find((row) => row.lock === lock)?.state ?? 'missing',
        this.lockNow(),
      ),
    }));
  });
  protected readonly allLocks = computed(() => hasAllLocks(this.request()));
  protected readonly submitted = computed(() => formatMoment(this.request().submittedAt));
  protected readonly start = computed(() => formatDateTime(this.request().start));
  protected readonly end = computed(() => formatDateTime(this.request().end));
  protected readonly length = computed(() => formatLength(this.request(), this.now()));
  protected readonly statusLabel = computed(
    () => accessRequestsPage.statusLabels[this.request().status],
  );
  protected readonly decidedAt = computed(() => {
    const at = this.request().decidedAt;
    return at ? formatMoment(at) : '';
  });

  constructor() {
    // Opening another request moves focus to its name, so keyboard and screen reader users land on it.
    const requestId = computed(() => this.request().id);
    effect(() => {
      requestId();
      untracked(() => this.copyState.set('idle'));
    });
    afterRenderEffect(() => {
      requestId();
      this.title()?.nativeElement.focus();
    });
    afterRenderEffect((onCleanup) => {
      const { end, status } = this.request();
      this.clock.set(new Date());
      const wait = Date.parse(end) - Date.now();
      if (status === 'approved' && wait > 0 && wait <= MAX_TIMER_MS) {
        const timer = setTimeout(() => this.clock.set(new Date()), wait + 250);
        onCleanup(() => clearTimeout(timer));
      }
    });
  }

  /** Puts the address of this request on the clipboard, to send to another manager. */
  protected async copyLink(): Promise<void> {
    const id = this.request().id;
    try {
      const address = new URL(accessRequestPath(id), document.baseURI).href;
      await navigator.clipboard.writeText(address);
      // The answer comes late: when another request is open, it is not about that one.
      if (this.request().id === id) this.copyState.set('copied');
    } catch {
      if (this.request().id === id) this.copyState.set('failed');
    }
  }

  /**
   * Back to the list. Opened from the list, this goes back in history, so the browser's own Back
   * button does not return to these details afterwards. A direct link replaces itself with the list.
   */
  protected backToList(event: MouseEvent): void {
    if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) {
      return;
    }
    event.preventDefault();
    if (openedFromList(this.location)) {
      this.location.back();
      return;
    }
    void this.router.navigate(accessRequestLink(), { replaceUrl: true });
  }
}
