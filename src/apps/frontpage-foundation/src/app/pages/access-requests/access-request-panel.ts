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
import { RouterLink } from '@angular/router';
import { AccessDecisionDraft, AccessRequest } from '../../access-requests/access-request';
import { accessRequestLink, accessRequestPath } from '../../access-requests/access-request-links';
import {
  AUTOMATIC_APPROVAL_LABEL,
  formatLength,
  formatMoment,
  formatPeriod,
  formatSpan,
  historyLabel,
} from '../../access-requests/access-request-format';
import {
  AccessOverlap,
  displayName,
  firstName,
  hasAllLocks,
  lockAccessDisplayState,
  lockAccessOutOfLine,
  SeriesMember,
} from '../../access-requests/access-request-queries';
import { accessRequestsPage } from '../../content/site-content';
import { reservationLink } from '../../reservations/reservation-links';
import { Icon } from '../../shared/icon/icon';
import { openedFromList } from '../../shared/list-navigation';
import { AccessDecisionForm, DecisionError, ReversalPrefill } from './access-decision-form';
import { AccessStatusBadge } from './access-status-badge';

/** The longest a timer can wait; a period that ends later than this is not waited for. */
const MAX_TIMER_MS = 2 ** 31 - 1;

@Component({
  selector: 'app-access-request-panel',
  imports: [RouterLink, Icon, AccessStatusBadge, AccessDecisionForm],
  styleUrl: './access-request-panel.scss',
  template: `
    <article class="panel" aria-labelledby="panel-title">
      <header class="detail-head">
        <div class="detail-head__title">
          <h1 id="panel-title" #title tabindex="-1">{{ name() }}</h1>
          <app-access-status-badge [status]="request().status" />
        </div>
        <div class="detail-head__meta">
          @if (request().name) {
            <a class="panel__mail" [href]="'mailto:' + request().email">
              <app-icon name="mail" [size]="16" [strokeWidth]="2" />
              {{ request().email }}
            </a>
          } @else {
            <span class="panel__note">Bij dit e-mailadres is geen naam gevonden.</span>
          }
          <span class="panel__note">Ingediend {{ submitted() }} via het formulier</span>
          <span class="panel__share">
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
          </span>
        </div>
      </header>

      <div class="detail-columns">
        <div class="detail-columns__main">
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

          <section class="card request">
            <div class="detail-when">
              <app-icon name="calendar" [size]="24" [strokeWidth]="2" />
              <div>
                <p class="detail-when__title">{{ span() }}</p>
                <p class="detail-when__sub">{{ length() }}</p>
              </div>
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
              <div>
                <dt>Categorie</dt>
                <dd>{{ categoryLabel(request().category) }}</dd>
              </div>
              <div>
                <dt>Reden</dt>
                <dd>{{ request().reason }}</dd>
              </div>
            </dl>
          </section>

          @if (overlaps().length > 0) {
            <div class="overlaps">
              <p class="overlaps__title">
                <app-icon name="users" [size]="18" [strokeWidth]="2" />
                Ook toegang in deze periode
              </p>
              @for (overlap of overlaps(); track overlap.request.id) {
                <p>
                  <strong>{{ displayName(overlap.request) }}</strong> ·
                  {{ period(overlap.request) }} ·
                  {{ overlap.locks.join(', ') }}
                </p>
              }
            </div>
          }

          @if (showLockAccess()) {
            <div class="card lockaccess" [class.lockaccess--failed]="lockAccessFailed()">
              <h2 class="lockaccess__title">{{ lockAccessContent.title }}</h2>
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

          <!-- With a form: the requests its "Ook de andere" box decides. Without one: what is still open. -->
          @if (listed().length > 0) {
            <section class="card siblings" aria-labelledby="siblings-title">
              <h2 id="siblings-title">{{ siblingsTitle() }}</h2>
              <ul>
                @for (member of listed(); track member.request.id) {
                  <li>
                    <div class="siblings__summary">
                      <div>
                        <p class="siblings__period">{{ period(member.request) }}</p>
                        <p class="siblings__reason">
                          {{ categoryLabel(member.request.category) }} · {{ member.request.reason }}
                        </p>
                      </div>
                      <span class="siblings__locks">
                        @for (lock of locksOf(member.request); track lock) {
                          <span class="lock">
                            <app-icon name="lock" [size]="14" [strokeWidth]="2.2" />
                            {{ lock }}
                          </span>
                        }
                      </span>
                    </div>
                    @for (overlap of member.overlaps; track overlap.request.id) {
                      <p class="siblings__overlap">
                        <app-icon name="users" [size]="16" [strokeWidth]="2" />
                        <span
                          >Ook toegang: <strong>{{ displayName(overlap.request) }}</strong> ·
                          {{ period(overlap.request) }} · {{ overlap.locks.join(', ') }}</span
                        >
                      </p>
                    }
                  </li>
                }
              </ul>
            </section>
          }

          @if (!editing() && request().status !== 'pending') {
            <section class="card">
              <h2>{{ panelContent.history }}</h2>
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
            </section>
          }
        </div>

        <div class="detail-columns__side">
          <section class="card action">
            @if (editing()) {
              @if (eyebrow()) {
                <p class="eyebrow">{{ eyebrow() }}</p>
              }
              <app-access-decision-form
                [request]="request()"
                [members]="members()"
                [reconsidering]="reconsidering()"
                [reversal]="reversal()"
                [saving]="saving()"
                [error]="error()"
                [blocked]="blocked()"
                (decided)="decided.emit($event)"
                (cancelled)="cancelled.emit()"
              />
            } @else {
              <h2>{{ panelContent.decision }}</h2>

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
                    @if (request().automatic) {
                      {{ automaticLabel }}
                    } @else {
                      {{ statusLabel() }} door {{ request().decidedBy }}
                    }
                  </p>
                  <p class="record__at">{{ decidedAt() }}</p>
                </div>

                <div>
                  <p class="action__label">Toelichting voor de aanvrager</p>
                  @if (request().comment) {
                    <blockquote>{{ request().comment }}</blockquote>
                  } @else {
                    <p class="panel__note">Geen toelichting gegeven.</p>
                  }
                </div>
              }

              @if (canReopen() || nextId()) {
                <div class="action__buttons">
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
                  @if (canReopen()) {
                    <button type="button" class="btn btn--outline" (click)="reopen.emit()">
                      Besluit herzien
                    </button>
                  }
                </div>
              }
            }
          </section>
        </div>
      </div>
    </article>
  `,
})
export class AccessRequestPanel {
  protected readonly categoryLabel = categoryLabel;
  readonly request = input.required<AccessRequest>();
  readonly siblings = input<readonly SeriesMember[]>([]);
  /** The person's open requests beside a decided one. */
  readonly stillOpen = input<readonly SeriesMember[]>([]);
  readonly overlaps = input<readonly AccessOverlap[]>([]);
  readonly nextId = input<string | undefined>();
  readonly reconsidering = input(false);
  readonly reversal = input<ReversalPrefill | null>(null);
  readonly now = input.required<Date>();
  readonly own = input(false);
  readonly saving = input(false);
  readonly error = input<DecisionError | null>(null);
  /** The list may be out of date: nothing is saved until it was read again. */
  readonly blocked = input(false);
  /** The manager may also manage reservations, so a reserved period links to them. */
  readonly canOpenReservations = input(false);
  protected readonly reservationLink = reservationLink;

  readonly decided = output<AccessDecisionDraft>();
  readonly reopen = output<void>();
  readonly cancelled = output<void>();
  readonly retryLockAccess = output<void>();

  protected readonly lockAccessContent = accessRequestsPage.lockAccess;
  protected readonly panelContent = accessRequestsPage.panel;
  protected readonly locksOf = (request: AccessRequest) =>
    hasAllLocks(request) ? ['Alle sloten'] : request.locks;
  protected readonly ownText = accessRequestsPage.own;
  protected readonly reservedContent = accessRequestsPage.reserved;
  protected readonly formatPeriod = formatPeriod;
  protected readonly displayName = displayName;
  protected readonly historyLabel = historyLabel;
  protected readonly automaticLabel = AUTOMATIC_APPROVAL_LABEL;
  protected readonly moment = formatMoment;
  protected readonly period = (request: AccessRequest) => formatPeriod(request.start, request.end);

  private readonly title = viewChild<ElementRef<HTMLElement>>('title');
  private readonly location = inject(Location);

  protected readonly link = accessRequestLink;
  protected readonly copyContent = accessRequestsPage.copyLink;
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
  /** Only while a decision is being changed: the form's own heading says what it is otherwise. */
  protected readonly eyebrow = computed(() => {
    if (this.reversal()) return accessRequestsPage.reversal.eyebrow;
    return this.reconsidering() && this.request().status !== 'pending' ? 'Besluit herzien' : '';
  });
  /** The other requests the form can decide along with this one. */
  protected readonly members = computed<readonly SeriesMember[]>(() => {
    if (!this.editing()) return [];
    const taken = this.reversal();
    if (taken) return taken.others;
    return this.reconsidering() ? [] : this.siblings();
  });
  /** The requests in the card. While there is a form, these are exactly the ones it can decide. */
  protected readonly listed = computed(() => (this.editing() ? this.members() : this.stillOpen()));
  protected readonly siblingsTitle = computed(() => {
    const count = this.listed().length;
    const { siblings, siblingsOne, others, othersOne } = this.panelContent;
    const title = this.reversal()
      ? count === 1
        ? othersOne
        : others
      : count === 1
        ? siblingsOne
        : siblings;
    return title.replace('{count}', String(count)).replace('{name}', firstName(this.request()));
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
  protected readonly span = computed(() => formatSpan(this.request().start, this.request().end));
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
}
