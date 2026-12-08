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
  BoldUnavailableError,
  BoldUserAmbiguousError,
  BoldUserChangedError,
  BoldUserNotFoundError,
  ConflictError,
  ForbiddenError,
  LockAccessFailedError,
  NotFoundError,
  PeriodNotSupportedError,
  UnavailableError,
  ValidationError,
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

/**
 * Shown above the list: somebody else changed things first, a decision is saved but Bold is not in line with it yet, or
 * a change that is not made from the decision form (asking Bold again) could not be done.
 */
type PageAlert = 'conflict' | 'not-found' | 'lock-access' | Exclude<DecisionError, 'comment'>;

/** Why a decision could not be saved, for the form to say. */
function toDecisionError(error: unknown): DecisionError {
  if (error instanceof SessionExpiredError) return 'session-expired';
  if (error instanceof ForbiddenError) return 'forbidden';
  if (error instanceof ValidationError && error.fields['comment']) return 'comment';
  if (error instanceof BoldUserNotFoundError) return 'bold-user-not-found';
  if (error instanceof BoldUserAmbiguousError) return 'bold-user-ambiguous';
  if (error instanceof BoldUserChangedError) return 'bold-user-changed';
  if (error instanceof PeriodNotSupportedError) return 'period-not-supported';
  if (error instanceof BoldUnavailableError) return 'bold-unavailable';
  return 'unavailable';
}

/** One request a decision was saved for, to undo it. */
interface UndoEntry {
  /** The request as it was before the decision: undoing puts this back. */
  readonly before: AccessRequest;
  /** The request as the decision left it. Undoing names its revision, so it only ever undoes this decision. */
  readonly after: AccessRequest;
}

/** A request of a series that is named in a message: still there to open, or gone. */
interface MemberOfMessage {
  readonly request: AccessRequest;
  /** The request no longer exists: there is nothing to open. */
  readonly removed: boolean;
}

interface Toast {
  /**
   * `undo-failed` is what is left to undo after a failed attempt. `undo-conflict` is an undo that
   * somebody else's change got in the way of: nothing is left to try again.
   */
  readonly kind: 'success' | 'partial' | 'undo-failed' | 'undo-conflict';
  /** What Undo works on. Empty when there is nothing to try again. */
  readonly entries: readonly UndoEntry[];
  readonly text: string;
  readonly detail: string;
  /** Introduces `failed`. */
  readonly failedLabel: string;
  /** The requests of a series that were not saved (or not undone). */
  readonly failed: readonly MemberOfMessage[];
  /** Introduces `lockAccess`. */
  readonly lockAccessLabel?: string;
  /** The requests that were saved, but whose access in Bold is not in line yet: open one to try again. */
  readonly lockAccess?: readonly MemberOfMessage[];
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
  private readonly staleElement = viewChild<ElementRef<HTMLElement>>('staleElement');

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
  /**
   * The list could not be read again after somebody else changed something, so what is on screen
   * may be out of date. Nothing new is decided on it until it was read again.
   */
  protected readonly listStale = signal(false);

  protected readonly email = computed(() => this.authSession.session()?.email);
  protected readonly alertText = computed(() => {
    const { errors } = this.content;
    switch (this.alert()) {
      case 'conflict':
        return errors.conflict;
      case 'lock-access':
        return errors.lockAccessFailed;
      case 'session-expired':
        return errors.sessionExpired;
      case 'forbidden':
        return errors.forbidden;
      case 'bold-user-not-found':
        return errors.boldUserNotFound;
      case 'bold-user-ambiguous':
        return errors.boldUserAmbiguous;
      case 'bold-user-changed':
        return errors.boldUserChanged;
      case 'period-not-supported':
        return errors.periodNotSupported;
      case 'bold-unavailable':
        return errors.boldUnavailable;
      case 'unavailable':
        return errors.unavailable;
      default:
        return errors.notFound;
    }
  });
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
    afterRenderEffect(() => {
      if (this.listStale()) this.staleElement()?.nativeElement.focus();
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
      this.listStale.set(false);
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
   * to the API each, one after the other, each naming the revision on screen. What was saved
   * stays saved, so a series can come out partly done.
   */
  protected async decide(request: AccessRequest, draft: AccessDecisionDraft): Promise<void> {
    if (this.saving() || this.listStale()) return;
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

    const saved: UndoEntry[] = [];
    const errors: unknown[] = [];
    const removed: string[] = [];
    // Saved, but Bold is not in line with the decision yet: not a failure to save, so not in `errors`.
    const notInLine: AccessRequest[] = [];
    // The answer never came or could not be read: the decision may be saved all the same, which only the list can tell.
    const unconfirmed: { readonly target: AccessRequest; readonly error: unknown }[] = [];
    let refreshed = true;
    try {
      for (const target of targets) {
        try {
          const after = await this.service.decide(
            target.id,
            { outcome: draft.outcome, comment: draft.comment, notify: draft.notify },
            target.revision,
          );
          this.replace(after);
          saved.push({ before: target, after });
        } catch (error) {
          if (error instanceof LockAccessFailedError) {
            notInLine.push(target);
            continue;
          }
          errors.push(error);
          if (error instanceof UnavailableError) unconfirmed.push({ target, error });
          if (error instanceof NotFoundError) removed.push(target.id);
          if (error instanceof SessionExpiredError) break;
        }
      }
      const changed =
        removed.length > 0 ||
        notInLine.length > 0 ||
        unconfirmed.length > 0 ||
        errors.some((error) => error instanceof ConflictError);
      if (changed) refreshed = await this.reload();
      if (refreshed) this.settleUnconfirmed(unconfirmed, draft, { errors, saved, notInLine });
    } finally {
      this.saving.set(false);
    }

    if (saved.some((entry) => entry.before.id === request.id) || notInLine.includes(request)) {
      this.editingId.set(null);
    }
    if (targets.length === 1 && notInLine.length === 1) {
      // A single request: the details of the request say which lock, and offer to try again.
      this.alert.set('lock-access');
      return;
    }
    // A decision that is saved but not in line in Bold is a saved decision, so it can be undone: the reloaded request is what
    // the decision left (and carries its revision). Without a reloaded list there is nothing to name.
    const lockAccess = refreshed ? this.keepSaved(notInLine, saved) : [];
    if (notInLine.length > lockAccess.length) this.alert.set('lock-access');
    this.reportDecision({ request, draft, targets, saved, errors, removed, refreshed, lockAccess });
  }

  /**
   * A decision whose answer did not arrive is not "nothing changed": the API saves it before it brings Bold in line, and a
   * failure on the way back (or in Bold) can hide that it did. The reloaded list tells. The revision moved to the decision that
   * was sent: it is saved (and may need another try in Bold); to something else: a colleague decided meanwhile; not at all:
   * the error stands. The revision the next action names is then the reloaded one, never the one that was on screen.
   */
  private settleUnconfirmed(
    unconfirmed: readonly { readonly target: AccessRequest; readonly error: unknown }[],
    draft: AccessDecisionDraft,
    outcome: {
      readonly errors: unknown[];
      readonly saved: UndoEntry[];
      readonly notInLine: AccessRequest[];
    },
  ): void {
    for (const { target, error } of unconfirmed) {
      const current = this.all().find((candidate) => candidate.id === target.id);
      const position = outcome.errors.indexOf(error);
      if (!current || current.revision === target.revision || position < 0) continue;
      if (current.status !== draft.outcome) {
        outcome.errors[position] = new ConflictError();
      } else if (current.lockAccess?.some((lock) => lock.state === 'failed')) {
        outcome.errors.splice(position, 1);
        outcome.notInLine.push(target);
      } else {
        outcome.errors.splice(position, 1);
        outcome.saved.push({ before: target, after: current });
      }
    }
  }

  /** Adds the requests that are saved but not in line in Bold to what can be undone, as the reloaded list has them. */
  private keepSaved(notInLine: readonly AccessRequest[], saved: UndoEntry[]): AccessRequest[] {
    const lockAccess: AccessRequest[] = [];
    for (const target of notInLine) {
      const current = this.all().find((candidate) => candidate.id === target.id);
      if (current) {
        saved.push({ before: target, after: current });
        lockAccess.push(current);
      }
    }
    return lockAccess;
  }

  /** The message about a series that was decided: what is saved (with Undo), what is not, and what needs another try in Bold. */
  private reportDecision(outcome: {
    readonly request: AccessRequest;
    readonly draft: AccessDecisionDraft;
    readonly targets: readonly AccessRequest[];
    readonly saved: readonly UndoEntry[];
    readonly errors: readonly unknown[];
    readonly removed: readonly string[];
    readonly refreshed: boolean;
    readonly lockAccess: readonly AccessRequest[];
  }): void {
    const { request, draft, targets, saved, errors, removed, refreshed, lockAccess } = outcome;
    const mailed = saved.map(({ after }) => after.notified === true);
    const who = displayName(request);
    const result = draft.outcome === 'approved' ? 'goedgekeurd' : 'afgewezen';
    const lockAccessLabel = this.content.errors.lockAccessPendingLabel;
    const pendingInBold = lockAccess.map((member) => ({ request: member, removed: false }));

    if (errors.length === 0) {
      const count = targets.length;
      this.toast.set({
        kind: pendingInBold.length > 0 ? 'partial' : 'success',
        entries: saved,
        text: `${count > 1 ? `${count} aanvragen van ${who}` : `Aanvraag van ${who}`} ${result}.`,
        detail: this.mailDetail(draft.notify, mailed, firstName(request)),
        failedLabel: '',
        failed: [],
        lockAccessLabel,
        lockAccess: pendingInBold,
      });
    } else if (saved.length > 0) {
      const failed = this.membersOf(
        targets.filter((target) => !saved.some((entry) => entry.before.id === target.id)),
        refreshed,
        removed,
      );
      const retry = failed.some((member) => !member.removed)
        ? `${this.content.errors.partialRetry} `
        : '';
      this.toast.set({
        kind: 'partial',
        entries: saved,
        text: `${saved.length} van ${targets.length} aanvragen van ${who} ${result}.`,
        detail: `${retry}${this.mailDetail(draft.notify, mailed, firstName(request))}`,
        failedLabel: this.content.errors.partialFailed,
        failed,
        lockAccessLabel,
        lockAccess: pendingInBold,
      });
    } else if (removed.length > 0 || errors.some((error) => error instanceof ConflictError)) {
      // Without a fresh list there is nothing to look at: the notice about the stale list says so.
      if (refreshed) {
        this.alert.set(
          errors.some((error) => error instanceof ConflictError) ? 'conflict' : 'not-found',
        );
      }
    } else {
      this.decisionError.set(toDecisionError(errors[0]));
    }
  }

  /**
   * Asks for the access in Bold to be brought in line with the decision again, after an attempt that
   * could not finish. The decision itself stays as it is.
   */
  protected async syncLockAccess(request: AccessRequest): Promise<void> {
    if (this.saving() || this.listStale()) return;
    this.toast.set(null);
    this.alert.set(null);
    this.decisionError.set(null);
    this.saving.set(true);
    try {
      const after = await this.service.syncLockAccess(request.id, request.revision);
      this.replace(after);
      const { synced, syncedNotMailed } = this.content.lockAccess;
      this.toast.set({
        kind: 'success',
        entries: [],
        text: synced,
        detail:
          after.status === 'approved' && after.notified !== true
            ? syncedNotMailed.replace('{name}', firstName(after))
            : '',
        failedLabel: '',
        failed: [],
      });
    } catch (error) {
      await this.explainSyncFailure(error);
    } finally {
      this.saving.set(false);
    }
  }

  private async explainSyncFailure(error: unknown): Promise<void> {
    if (error instanceof ConflictError || error instanceof NotFoundError) {
      if (await this.reload())
        this.alert.set(error instanceof NotFoundError ? 'not-found' : 'conflict');
    } else if (error instanceof LockAccessFailedError) {
      await this.reload();
      this.alert.set('lock-access');
    } else {
      // No answer is not "nothing happened": read the list again, so the next try names the revision that is there.
      if (error instanceof UnavailableError) await this.reload();
      const reason = toDecisionError(error);
      this.alert.set(reason === 'comment' ? 'unavailable' : reason);
    }
  }

  /**
   * Puts the requests of the last decision back as they were: an open one has its decision
   * withdrawn, a decided one gets its earlier decision again. Each undo names the revision the
   * decision left, so it never undoes something somebody else decided since. What cannot be undone
   * stays in the message: to try again when the API could not be reached, or to look at when
   * somebody else changed the request.
   */
  protected async undo(): Promise<void> {
    const toast = this.toast();
    if (!toast || toast.entries.length === 0 || this.saving()) return;
    this.saving.set(true);

    const remaining: UndoEntry[] = [];
    let refreshed = true;
    const inTheWay: { readonly entry: UndoEntry; readonly gone: boolean }[] = [];
    let notInLine = false;
    try {
      for (const [index, entry] of toast.entries.entries()) {
        const { before, after } = entry;
        try {
          this.replace(
            before.status === 'pending'
              ? await this.service.withdraw(before.id, after.revision)
              : await this.service.decide(
                  before.id,
                  { outcome: before.status, comment: before.comment ?? '', notify: false },
                  after.revision,
                ),
          );
        } catch (error) {
          if (error instanceof LockAccessFailedError) {
            // Taken back, but Bold is not in line yet: the details of the request say so.
            notInLine = true;
          } else if (error instanceof ConflictError || error instanceof NotFoundError) {
            // Somebody else changed it: the decision is not ours to take back any more.
            inTheWay.push({ entry, gone: error instanceof NotFoundError });
          } else {
            remaining.push(entry);
            if (error instanceof SessionExpiredError) {
              remaining.push(...toast.entries.slice(index + 1));
              break;
            }
          }
        }
      }
      if (inTheWay.length > 0 || notInLine) refreshed = await this.reload();
    } finally {
      this.saving.set(false);
    }

    if (remaining.length > 0 || inTheWay.length > 0) {
      const left = this.membersOf(
        inTheWay.map(({ entry }) => entry.before),
        refreshed,
        inTheWay.filter(({ gone }) => gone).map(({ entry }) => entry.before.id),
      );
      this.toast.set({
        kind: remaining.length > 0 ? 'undo-failed' : 'undo-conflict',
        entries: remaining,
        text: this.content.errors.undoFailed,
        detail:
          remaining.length > 0
            ? this.content.errors.undoFailedDetail
            : this.content.errors.undoConflictDetail,
        failedLabel: this.content.errors.undoConflictLabel,
        failed: left,
      });
      return;
    }
    this.toast.set(null);
    this.editingId.set(null);
    if (notInLine) this.alert.set('lock-access');
    await this.router.navigate([], {
      queryParams: { aanvraag: toast.entries[0].before.id },
      queryParamsHandling: 'merge',
      replaceUrl: true,
      // Keep whether this entry was opened from the list, for the panel's back link.
      state: { fromList: openedFromList(this.location) },
    });
  }

  /** Reads the list again, after it could not be read when somebody else had changed something. */
  protected async refreshList(): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    try {
      await this.reload();
    } finally {
      this.saving.set(false);
    }
  }

  /**
   * The requests as they are named in a message. A request that is not in the list any more is gone
   * (or, when the list could not be read, shown as it was). `gone` names the ones the API said so of.
   */
  private membersOf(
    requests: readonly AccessRequest[],
    refreshed: boolean,
    gone: readonly string[] = [],
  ): MemberOfMessage[] {
    return requests.map((target) => {
      const current = this.all().find((candidate) => candidate.id === target.id);
      return {
        request: current ?? target,
        removed: refreshed ? !current : gone.includes(target.id),
      };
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

  /**
   * The list as it is now. Whether it could be read: when it could not, what is on screen is kept
   * but marked as possibly out of date, and nothing is decided on it until it was read again.
   */
  private async reload(): Promise<boolean> {
    try {
      const requests = await this.service.list();
      const editing = this.editingId();
      if (
        editing &&
        this.all().find((r) => r.id === editing)?.revision !==
          requests.find((r) => r.id === editing)?.revision
      ) {
        this.editingId.set(null);
      }
      this.requests.set(requests);
      this.now.set(new Date());
      this.listStale.set(false);
      return true;
    } catch (error) {
      if (error instanceof ForbiddenError) {
        this.loadState.set('forbidden');
        return false;
      }
      if (error instanceof SessionExpiredError) void this.authSession.load();
      this.listStale.set(true);
      return false;
    }
  }
}
