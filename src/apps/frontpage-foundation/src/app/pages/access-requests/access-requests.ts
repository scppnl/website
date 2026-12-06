import {
  afterNextRender,
  afterRenderEffect,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  input,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Location } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import {
  AccessDecisionDraft,
  AccessLock,
  accessLocks,
  AccessRequest,
  StatusTab,
} from '../../access-requests/access-request';
import {
  ConflictError,
  ForbiddenError,
  NotFoundError,
  UnavailableError,
} from '../../access-requests/access-request-errors';
import { formatPeriod } from '../../access-requests/access-request-format';
import {
  countByStatus,
  displayName,
  filterRequests,
  firstName,
  isOwnRequest,
  nextPending,
  overlapsOf,
  seriesMembers,
  seriesOf,
} from '../../access-requests/access-request-queries';
import { AccessRequestService } from '../../access-requests/access-request.service';
import { AuthSessionService } from '../../auth/auth-session.service';
import { canManageAccessRequests } from '../../auth/permissions';
import { accessRequestsPage } from '../../content/site-content';
import { SessionExpiredError } from '../../lock-access/lock-access-request.service';
import { Icon } from '../../shared/icon/icon';
import { DecisionError } from './access-decision-form';
import { AccessRequestPanel } from './access-request-panel';
import { AccessRequestRow } from './access-request-row';
import { openedFromList } from './list-navigation';

/** `forbidden`: the signed-in user may not manage access requests. `failed`: the API did not answer. */
type LoadState = 'loading' | 'ready' | 'failed' | 'forbidden';

/** Shown above the list when somebody else changed things first. */
type PageAlert = 'conflict' | 'not-found';

interface Toast {
  /** `undo-failed` is what is left to undo after a failed attempt. */
  readonly kind: 'success' | 'partial' | 'undo-failed';
  /** The requests the decision was saved for, as they were before it: undoing puts them back. */
  readonly previous: readonly AccessRequest[];
  readonly text: string;
  readonly detail: string;
  /** The requests of a series that were not saved. */
  readonly failed: readonly AccessRequest[];
}

/** Review the access requests from the form: filter the list, open one, approve or reject it. */
@Component({
  selector: 'app-access-requests',
  imports: [AccessRequestRow, AccessRequestPanel, Icon, RouterLink],
  styleUrl: './access-requests.scss',
  templateUrl: './access-requests.html',
})
export class AccessRequests {
  /** The open request, from `?aanvraag=` in the address. */
  readonly aanvraag = input<string>();

  protected readonly content = accessRequestsPage;
  protected readonly locks = accessLocks;
  protected readonly period = (request: AccessRequest) => formatPeriod(request.start, request.end);

  private readonly service = inject(AccessRequestService);
  private readonly authSession = inject(AuthSessionService);
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  private readonly toastElement = viewChild<ElementRef<HTMLElement>>('toastElement');
  private readonly alertElement = viewChild<ElementRef<HTMLElement>>('alertElement');

  protected readonly loadState = signal<LoadState>('loading');
  /** The API's trace id of the failed load, to quote when reporting a problem. */
  protected readonly traceId = signal<string | null>(null);
  /** Null until the requests are loaded: the page is prerendered, so it starts without them. */
  protected readonly requests = signal<readonly AccessRequest[] | null>(null);
  protected readonly now = signal(new Date());
  protected readonly tab = signal<StatusTab>('pending');
  protected readonly query = signal('');
  protected readonly lock = signal<AccessLock | 'all'>('all');
  /** The decided request that is being reconsidered. */
  protected readonly editingId = signal<string | null>(null);
  protected readonly toast = signal<Toast | null>(null);
  /** A decision (or an undo) is being sent. */
  protected readonly saving = signal(false);
  /** Why the last decision could not be saved: the form stays, with this above its button. */
  protected readonly decisionError = signal<DecisionError | null>(null);
  protected readonly alert = signal<PageAlert | null>(null);

  protected readonly email = computed(() => this.authSession.session()?.email);
  protected readonly alertText = computed(() =>
    this.alert() === 'conflict' ? this.content.errors.conflict : this.content.errors.notFound,
  );
  /** The tabs and filters only make sense with requests to filter. */
  protected readonly showFilters = computed(
    () => this.loadState() === 'loading' || this.loadState() === 'ready',
  );

  private readonly all = computed(() => this.requests() ?? []);
  protected readonly counts = computed(() => countByStatus(this.all()));
  protected readonly visible = computed(() =>
    filterRequests(this.all(), { tab: this.tab(), query: this.query(), lock: this.lock() }),
  );
  protected readonly rows = computed(() =>
    this.visible().map((request) => ({
      request,
      own: isOwnRequest(request, this.email()),
      seriesSize: seriesOf(request, this.all()).length + (request.status === 'pending' ? 1 : 0),
    })),
  );

  protected readonly selected = computed(() => {
    const id = this.aanvraag();
    return id ? this.all().find((request) => request.id === id) : undefined;
  });
  protected readonly selectedIsOwn = computed(() => {
    const request = this.selected();
    return !!request && isOwnRequest(request, this.email());
  });
  /** The person's other open requests, each with the access it overlaps. Never for your own. */
  protected readonly siblings = computed(() => {
    const request = this.selected();
    return request && !this.selectedIsOwn() ? seriesMembers(request, this.all()) : [];
  });
  protected readonly overlaps = computed(() => {
    const request = this.selected();
    return request ? overlapsOf(request, this.all()) : [];
  });
  protected readonly nextId = computed(
    () => nextPending(this.all(), this.selected()?.id, this.email())?.id,
  );

  protected readonly caption = computed(() => {
    const count = this.visible().length;
    const adjective = this.content.tabs.find((tab) => tab.id === this.tab())?.adjective;
    const noun = count === 1 ? 'aanvraag' : 'aanvragen';
    const order = this.tab() === 'pending' ? ', eerstvolgende starttijd bovenaan' : '';
    return `${count} ${adjective ? `${adjective} ` : ''}${noun}${order}`;
  });

  protected readonly empty = computed(() => {
    if (this.query().trim() || this.lock() !== 'all') {
      return {
        title: 'Geen aanvragen gevonden',
        text: 'Pas de zoekterm of het slotfilter aan.',
      };
    }
    return this.tab() === 'pending'
      ? {
          title: 'Alles is afgehandeld',
          text: 'Nieuwe aanvragen uit het formulier verschijnen hier.',
        }
      : { title: 'Geen aanvragen', text: 'Er zijn geen aanvragen met deze status.' };
  });

  constructor() {
    afterNextRender(() => void this.load());

    // Opening another request leaves the earlier messages behind.
    effect(() => {
      this.aanvraag();
      untracked(() => {
        this.decisionError.set(null);
        this.alert.set(null);
      });
    });

    // After saving, the form is gone: move focus to the confirmation so it is announced and found.
    afterRenderEffect(() => {
      if (this.toast()) this.toastElement()?.nativeElement.focus();
    });
    afterRenderEffect(() => {
      if (this.alert()) this.alertElement()?.nativeElement.focus();
    });
  }

  /** Loads the requests, unless the signed-in user may not manage them. */
  protected async load(): Promise<void> {
    if (!canManageAccessRequests(this.authSession.session())) {
      this.loadState.set('forbidden');
      return;
    }
    this.loadState.set('loading');
    this.traceId.set(null);
    try {
      this.requests.set(await this.service.list());
      this.now.set(new Date());
      this.loadState.set('ready');
    } catch (error) {
      if (error instanceof ForbiddenError) {
        this.loadState.set('forbidden');
        return;
      }
      // A session that ended: the layout sends signed-out visitors to the sign-in page.
      if (error instanceof SessionExpiredError) void this.authSession.load();
      this.traceId.set(error instanceof UnavailableError ? error.traceId : null);
      this.loadState.set('failed');
    }
  }

  protected setQuery(event: Event): void {
    this.query.set((event.target as HTMLInputElement).value);
  }

  protected setLock(event: Event): void {
    this.lock.set((event.target as HTMLSelectElement).value as AccessLock | 'all');
  }

  /**
   * Saves the decision for the request and, when asked, for the rest of its series: one request
   * to the API each, one after the other. What was saved stays saved, so a series can come out
   * partly done.
   */
  protected async decide(request: AccessRequest, draft: AccessDecisionDraft): Promise<void> {
    if (this.saving()) return;
    const targets = [
      request,
      ...(draft.applyAll && !isOwnRequest(request, this.email())
        ? this.siblings().map((member) => member.request)
        : []),
    ];
    this.toast.set(null);
    this.alert.set(null);
    this.decisionError.set(null);
    this.saving.set(true);

    const saved: AccessRequest[] = [];
    const mailed: boolean[] = [];
    const errors: unknown[] = [];
    try {
      for (const target of targets) {
        try {
          const decided = await this.service.decide(target.id, {
            outcome: draft.outcome,
            comment: draft.comment,
            notify: draft.notify,
          });
          this.replace(decided);
          saved.push(target);
          mailed.push(decided.notified === true);
        } catch (error) {
          errors.push(error);
          if (error instanceof SessionExpiredError) break;
        }
      }
    } finally {
      this.saving.set(false);
    }

    // Somebody else got there first: what is on screen is out of date.
    const changed = errors.some(
      (error) => error instanceof ConflictError || error instanceof NotFoundError,
    );
    if (changed) await this.reload();

    if (saved.some((target) => target.id === request.id)) this.editingId.set(null);
    const who = displayName(request);
    const result = draft.outcome === 'approved' ? 'goedgekeurd' : 'afgewezen';

    if (errors.length === 0) {
      const count = targets.length;
      this.toast.set({
        kind: 'success',
        previous: saved,
        text: `${count > 1 ? `${count} aanvragen van ${who}` : `Aanvraag van ${who}`} ${result}.`,
        detail: this.mailDetail(draft.notify, mailed, firstName(request)),
        failed: [],
      });
    } else if (saved.length > 0) {
      const failed = targets
        .filter((target) => !saved.some((done) => done.id === target.id))
        .map((target) => this.all().find((current) => current.id === target.id) ?? target);
      this.toast.set({
        kind: 'partial',
        previous: saved,
        text: `${saved.length} van ${targets.length} aanvragen van ${who} ${result}.`,
        detail: `${this.content.errors.partialRetry} ${this.mailDetail(draft.notify, mailed, firstName(request))}`,
        failed,
      });
    } else if (changed) {
      this.alert.set(
        errors.some((error) => error instanceof ConflictError) ? 'conflict' : 'not-found',
      );
    } else {
      const [first] = errors;
      this.decisionError.set(
        first instanceof SessionExpiredError
          ? 'session-expired'
          : first instanceof ForbiddenError
            ? 'forbidden'
            : 'unavailable',
      );
    }
  }

  /**
   * Puts the requests of the last decision back as they were: an open one has its decision
   * withdrawn, a decided one gets its earlier decision again. What cannot be undone stays in the
   * message, to try again.
   */
  protected async undo(): Promise<void> {
    const toast = this.toast();
    if (!toast || this.saving()) return;
    this.saving.set(true);

    const remaining: AccessRequest[] = [];
    let changed = false;
    try {
      for (const [index, before] of toast.previous.entries()) {
        try {
          this.replace(
            before.status === 'pending'
              ? await this.service.withdraw(before.id)
              : await this.service.decide(before.id, {
                  outcome: before.status,
                  comment: before.comment ?? '',
                  // Undoing is a correction: nobody is mailed about it.
                  notify: false,
                }),
          );
        } catch (error) {
          if (error instanceof ConflictError || error instanceof NotFoundError) {
            // Somebody else changed it: there is nothing left to undo, only to look at.
            changed = true;
          } else {
            remaining.push(before);
            if (error instanceof SessionExpiredError) {
              remaining.push(...toast.previous.slice(index + 1));
              break;
            }
          }
        }
      }
    } finally {
      this.saving.set(false);
    }
    if (changed) await this.reload();

    if (remaining.length > 0) {
      this.toast.set({
        kind: 'undo-failed',
        previous: remaining,
        text: this.content.errors.undoFailed,
        detail: this.content.errors.undoFailedDetail,
        failed: [],
      });
      return;
    }
    this.toast.set(null);
    this.editingId.set(null);
    await this.router.navigate([], {
      queryParams: { aanvraag: toast.previous[0].id },
      queryParamsHandling: 'merge',
      replaceUrl: true,
      // Keep whether this entry was opened from the list, for the panel's back link.
      state: { fromList: openedFromList(this.location) },
    });
  }

  /**
   * Report delivery from the saved decisions, including earlier mail when the checkbox was off.
   */
  private mailDetail(asked: boolean, mailed: readonly boolean[], first: string): string {
    const { mail, noMail } = this.content;
    const tellThem = mail.tellThem.replace('{name}', first);
    const sent = mailed.filter(Boolean).length;
    if (sent === 0) return `${asked ? mail.failed : noMail}: ${tellThem}.`;
    if (!asked) {
      const alreadySent = `${mail.alreadySent} ${first}`;
      if (sent < mailed.length) {
        return `${alreadySent} (${sent} van ${mailed.length}). ${mail.tellThemRemaining.replace('{name}', first)} ${mail.cannotRecall}`;
      }
      return `${alreadySent}. ${mail.cannotRecall}`;
    }
    if (sent < mailed.length)
      return `${mail.someFailed} (${sent} van ${mailed.length}): ${tellThem}. ${mail.cannotRecall}`;
    return `${mail.sent} ${first}. ${mail.cannotRecall}`;
  }

  private replace(updated: AccessRequest): void {
    this.requests.update((list) =>
      list ? list.map((request) => (request.id === updated.id ? updated : request)) : list,
    );
  }

  /** The list as it is now. A failure keeps what is on screen. */
  private async reload(): Promise<void> {
    try {
      this.requests.set(await this.service.list());
      this.now.set(new Date());
    } catch (error) {
      if (error instanceof ForbiddenError) this.loadState.set('forbidden');
    }
  }
}
