import {
  afterNextRender,
  afterRenderEffect,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Location } from '@angular/common';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, NavigationEnd, Router, RouterLink } from '@angular/router';
import { filter, map } from 'rxjs';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { AuthSessionService } from '../../auth/auth-session.service';
import { canManageAccessRequests, canManageBookings } from '../../auth/permissions';
import { returnQuery } from '../../auth/return-paths';
import { signInUrl } from '../../auth/sign-in-url';
import { newSubmissionId } from '../../booking/submission-id';
import { reservationsPage } from '../../content/site-content';
import {
  RESERVATION_NEW_PATH,
  RESERVATIONS_PATH,
  reservationLink,
  reservationPath,
} from '../../reservations/reservation-links';
import { SessionExpiredError } from '../../lock-access/lock-access-request.service';
import {
  NewReservation,
  Reservation,
  ReservationDetails,
  ReservationStatus,
  StatusChange,
} from '../../reservations/reservation';
import {
  ReservationForbiddenError,
  ReservationNotFoundError,
  ReservationSlotTakenError,
  ReservationStaleError,
  ReservationSubmissionConflictError,
  ReservationTransitionError,
  ReservationUnavailableError,
  ReservationValidationError,
} from '../../reservations/reservation-errors';
import { daypartNames, renterName, statusLabel } from '../../reservations/reservation-format';
import {
  countByStatus,
  filterReservations,
  ReservationTab,
  sortReservations,
} from '../../reservations/reservation-queries';
import { latestEntry } from '../../reservations/reservation-rules';
import { ReservationWebKey } from '../../reservations/reservation-web-key';
import { ReservationService } from '../../reservations/reservation.service';
import { Icon } from '../../shared/icon/icon';
import { ItemPager } from '../../shared/item-pager/item-pager';
import { pagerOf } from '../../shared/item-pager/pager';
import {
  focusListRow,
  followBackToList,
  FROM_LIST_STATE,
  goBackToList,
  openedFromList,
} from '../../shared/list-navigation';
import { ReservationForm } from './reservation-form';
import { ReservationPanel } from './reservation-panel';
import { ReservationRow } from './reservation-row';

/** The longest a timer can wait: a larger delay fires at once. */
const MAX_TIMER_DELAY = 2 ** 31 - 1;

/** Work that a request left behind is shown as failed once its 30 second claim is over: look again just after that. */
const FOLLOW_UP_DELAY = 35_000;
const MAX_FOLLOW_UPS = 3;

/** A key that is being made, revoked or mailed right now, which the API may report differently after the claim ran out. */
const isTransient = (key: ReservationWebKey) =>
  key.status === 'pending' || key.status === 'revoking' || key.emailStatus === 'sending';

type LoadState = 'loading' | 'ready' | 'failed' | 'forbidden';

type View = 'detail' | 'edit' | 'add';

type ActionAlert =
  | 'session-expired'
  | 'forbidden'
  | 'stale'
  | 'not-found'
  | 'transition'
  | 'slot-taken'
  | 'submission-conflict'
  | 'unavailable'
  | 'validation';

interface UndoEntry {
  readonly before: Reservation;
  readonly after: Reservation;
}

interface Toast {
  readonly about: string;
  readonly text: string;
  readonly detail: string;
  readonly undo: UndoEntry | null;
  /** Leaves the focus where it is: the manager is working on something else by now. */
  readonly quiet?: boolean;
}

@Component({
  selector: 'app-reservations',
  imports: [ReservationRow, ReservationPanel, ReservationForm, Icon, ItemPager, RouterLink],
  styleUrl: './reservations.scss',
  templateUrl: './reservations.html',
})
export class Reservations {
  protected readonly content = reservationsPage;
  protected readonly listUrl = RESERVATIONS_PATH;
  private readonly service = inject(ReservationService);
  private readonly authSession = inject(AuthSessionService);
  private readonly authApiBaseUrl = inject(AUTH_API_BASE_URL);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly location = inject(Location);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  private readonly reservering = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map(() => this.openId()),
    ),
    { initialValue: this.openId() },
  );
  /** The address says that a reservation is being added. Editing has no address of its own. */
  private readonly adding = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map(() => this.isAdding()),
    ),
    { initialValue: this.isAdding() },
  );
  private readonly editing = signal(false);

  protected readonly loadState = signal<LoadState>('loading');
  protected readonly traceId = signal<string | null>(null);
  protected readonly all = signal<readonly Reservation[]>([]);
  protected readonly tab = signal<ReservationTab>('requested');
  protected readonly selectedId = signal<string | null>(null);
  protected readonly view = computed<View>(() =>
    this.adding() ? 'add' : this.editing() ? 'edit' : 'detail',
  );
  protected readonly saving = signal(false);
  protected readonly toast = signal<Toast | null>(null);
  protected readonly alert = signal<ActionAlert | null>(null);
  protected readonly alertDayparts = signal<readonly string[]>([]);
  protected readonly fieldErrors = signal<Readonly<Record<string, readonly string[]>>>({});
  protected readonly listStale = signal(false);

  /** The id of the addition being filled in. It stays the same for retries, so a lost answer never adds a second reservation. */
  private submissionId = newSubmissionId();
  /** The revision the edit form was opened on: what was typed is a change to that version, however the list moves meanwhile. */
  private editRevision = '';

  private readonly toastElement = viewChild<ElementRef<HTMLElement>>('toastElement');
  private readonly alertElement = viewChild<ElementRef<HTMLElement>>('alertElement');
  private readonly staleElement = viewChild<ElementRef<HTMLElement>>('staleElement');
  private readonly panel = viewChild(ReservationPanel);
  private readonly formView = viewChild(ReservationForm);

  protected readonly email = computed(() => this.authSession.session()?.email ?? '');
  protected readonly canOpenAccessRequests = computed(() =>
    canManageAccessRequests(this.authSession.session()),
  );
  protected readonly counts = computed(() => countByStatus(this.all()));
  protected readonly rows = computed(() => filterReservations(this.all(), this.tab()));
  protected readonly selected = computed(
    () => this.all().find((item) => item.id === this.selectedId()) ?? null,
  );
  private readonly keyDetail = signal<{ id: string; revision: string; key?: ReservationWebKey } | null>(null);
  protected readonly selectedWebKey = computed(() => {
    const detail = this.keyDetail();
    const reservation = this.selected();
    return detail && detail.id === reservation?.id && detail.revision === reservation.revision
      ? detail.key
      : undefined;
  });
  private readonly hasKey = computed(() => !!this.selected()?.webKey);
  /** A primitive, so that a copy of the same revision (the one read for the key) does not read it again. */
  private readonly selectedRevision = computed(() => this.selected()?.revision ?? null);
  private readonly canManage = computed(() => canManageBookings(this.authSession.session()));

  protected readonly missing = computed(() => !!this.selectedId() && !this.selected());
  protected readonly showDetail = computed(() => this.view() !== 'detail' || !!this.selectedId());
  /** Where the open reservation stands in the list of the tab. Not while it is edited: the arrows would drop what is typed. */
  protected readonly pager = computed(() =>
    this.view() === 'detail'
      ? pagerOf({
          ids: this.rows().map((item) => item.id),
          openId: this.selected()?.id,
          link: reservationLink,
          position: this.content.pager.position,
          status:
            this.tab() === 'all'
              ? ''
              : statusLabel(this.tab() as ReservationStatus).toLowerCase(),
        })
      : null,
  );

  protected fromList(): boolean {
    return openedFromList(this.location);
  }

  protected readonly editable = computed(() => {
    const reservation = this.selected();
    return reservation ? detailsOf(reservation) : null;
  });
  protected readonly caption = computed(() => {
    const count = this.rows().length;
    const adjective = this.content.tabs.find((item) => item.id === this.tab())?.adjective ?? '';
    return `${count} ${adjective ? `${adjective} ` : ''}${count === 1 ? 'reservering' : 'reserveringen'}`;
  });
  protected readonly empty = computed(() => {
    const adjective = this.content.tabs.find((item) => item.id === this.tab())?.adjective ?? '';
    return {
      title: adjective
        ? this.content.empty.adjectiveTitle.replace('{adjective}', adjective)
        : this.content.empty.title,
      text: this.content.empty.text,
    };
  });
  protected readonly alertText = computed(() => this.textOf(this.alert()));
  /** Opens in a new tab, so what was typed stays. Adding a reservation leads back to the list. */
  protected readonly signInHref = computed(() => {
    const id = this.selectedId();
    return signInUrl(this.authApiBaseUrl, {
      returnTo: (id ? returnQuery(reservationPath(id)).return : undefined) ?? RESERVATIONS_PATH,
    });
  });
  protected readonly now = signal(new Date());

  constructor() {
    afterNextRender(() => void this.load());

    // The address decides which reservation is open: a link, or the browser's back button, opens or closes one.
    effect(() => {
      const id = this.reservering() ?? null;
      untracked(() => {
        if (id === this.selectedId()) return;
        this.editing.set(false);
        this.selectedId.set(id);
        // A link or the back button can name a reservation outside the status tab that is open: show the tab it is in, so its row
        // is in the list next to it. (The first load does this too, for an address that is opened before the list is there.)
        const linked = this.all().find((item) => item.id === id);
        if (linked && this.tab() !== 'all' && this.tab() !== linked.status)
          this.tab.set(linked.status);
      });
    });

    // Opening the form for a new reservation leaves the messages behind. Leaving it keeps the confirmation of what was added.
    effect(() => {
      const adding = this.adding();
      untracked(() => {
        this.alert.set(null);
        this.fieldErrors.set({});
        if (adding) this.toast.set(null);
      });
    });

    // Opening another reservation leaves the messages about the earlier one behind.
    effect(() => {
      this.selectedId();
      untracked(() => {
        this.alert.set(null);
        this.fieldErrors.set({});
        const toast = this.toast();
        if (toast && toast.about !== this.selectedId()) this.toast.set(null);
      });
    });

    // The key's link and doors are read once for the open detail (again only when the reservation itself changed), and cleared on
    // navigation, writes or a failed read. Nothing polls: every change to the key comes back in the answer of the request that
    // makes it, a concurrent edit is caught by the revision, and the only change over time, expiry, is worked out here. The one
    // exception is a key that was caught while it was being worked on: that work can be given up without anyone writing, so the
    // reservation is read again after the claim ran out (a few times at most), which does not change its revision.
    effect((onCleanup) => {
      const id = this.selectedId();
      const revision = this.selectedRevision();
      const show =
        id && revision && this.view() === 'detail' && this.hasKey() && !this.saving() && this.canManage();
      untracked(() => this.keyDetail.set(null));
      if (!show) return;

      let closed = false;
      let timer: ReturnType<typeof setTimeout> | undefined;
      let followUp: ReturnType<typeof setTimeout> | undefined;
      const expireAt = (end: number, webKey: ReservationWebKey) => {
        const remaining = end - Date.now();
        if (remaining <= 0) {
          this.keyDetail.set({ id, revision, key: { ...webKey, status: 'expired', url: undefined } });
          // The summary in the list says it too, so the form for the status change does not count on a key that is no longer there.
          // Same revision: what is typed in the open form stays.
          const current = this.all().find((item) => item.id === id);
          if (current?.webKey && current.revision === revision)
            this.apply({ ...current, webKey: { ...current.webKey, status: 'expired' } });
          return;
        }
        // A timer cannot wait longer than this: a reservation further away checks again then.
        timer = setTimeout(() => expireAt(end, webKey), Math.min(remaining, MAX_TIMER_DELAY));
      };
      const read = async (attempt: number): Promise<void> => {
        try {
          const result = await this.service.get(id);
          if (closed) return;
          const { webKey, ...reservation } = result;
          clearTimeout(timer);
          if (webKey) {
            const { url, doors: _doors, periods, ...summary } = webKey;
            this.apply({ ...reservation, webKey: summary });
            this.keyDetail.set({ id, revision: result.revision, key: webKey });
            const end = periods?.at(-1)?.end;
            if (url && end) expireAt(Date.parse(end), webKey);
            if (isTransient(webKey) && attempt < MAX_FOLLOW_UPS)
              followUp = setTimeout(() => void read(attempt + 1), FOLLOW_UP_DELAY);
          } else {
            this.apply(reservation);
            this.keyDetail.set(null);
          }
        } catch (error) {
          if (closed) return;
          // A later look that fails leaves what is shown as it is: the first one has nothing to show.
          if (attempt === 0) this.keyDetail.set(null);
          if (error instanceof SessionExpiredError) void this.authSession.load();
        }
      };
      void read(0);
      onCleanup(() => {
        closed = true;
        clearTimeout(timer);
        clearTimeout(followUp);
      });
    });

    // After saving, the form is gone: move focus to the confirmation so it is announced and found.
    afterRenderEffect(() => {
      if (this.toastTakesFocus()) this.toastElement()?.nativeElement.focus();
    });
    afterRenderEffect(() => {
      if (this.alert()) this.alertElement()?.nativeElement.focus();
    });
    afterRenderEffect(() => {
      if (this.listStale()) this.staleElement()?.nativeElement.focus();
    });
    // Opening a reservation moves focus to its name, so keyboard and screen reader users land on it. A message that takes the
    // focus comes first.
    let titled: string | null = null;
    afterRenderEffect(() => {
      const id = this.selectedId();
      const panel = this.panel();
      if (!id) titled = null;
      if (!id || !panel || id === titled) return;
      titled = id;
      untracked(() => {
        if (!this.toastTakesFocus() && !this.alert() && !this.listStale()) panel.focusTitle();
      });
    });

    // Back on the list, focus the row it was left from (also after the arrows went on to other reservations), or the button
    // that opened the empty form.
    let openedId: string | null = null;
    let wasAdding = false;
    afterRenderEffect(() => {
      const id = this.selectedId();
      const adding = this.adding();
      const shown = this.showDetail();
      const ready = this.loadState() === 'ready';
      if (adding) {
        openedId = null;
        wasAdding = true;
      } else if (id) {
        openedId ??= id;
        wasAdding = false;
      }
      if (shown || !ready || (!openedId && !wasAdding)) return;
      const from = openedId;
      openedId = null;
      wasAdding = false;
      untracked(() => {
        if (this.toastTakesFocus() || this.alert() || this.listStale()) return;
        const host = this.host.nativeElement;
        if (from) focusListRow(host, from);
        else host.querySelector<HTMLElement>('.intro__add')?.focus({ preventScroll: true });
      });
    });
  }

  private toastTakesFocus(): boolean {
    const toast = this.toast();
    return !!toast && !toast.quiet;
  }

  /** Back to the list from a reservation or from the empty form. */
  protected backToList(event: MouseEvent): void {
    followBackToList(event, this.location, this.router, reservationLink());
  }

  protected async load(): Promise<void> {
    if (!canManageBookings(this.authSession.session())) {
      this.loadState.set('forbidden');
      return;
    }
    this.loadState.set('loading');
    this.traceId.set(null);
    try {
      const reservations = await this.service.list();
      this.all.set(reservations);
      // Followed a link to a reservation: show the tab it is in, so its row is in the list next to it.
      const linked = reservations.find((item) => item.id === this.reservering());
      if (linked) this.tab.set(linked.status);
      this.now.set(new Date());
      this.listStale.set(false);
      this.loadState.set('ready');
    } catch (error) {
      if (error instanceof ReservationForbiddenError) {
        this.loadState.set('forbidden');
        return;
      }
      // A session that ended: the layout sends signed-out visitors to the sign-in page.
      if (error instanceof SessionExpiredError) void this.authSession.load();
      this.traceId.set(error instanceof ReservationUnavailableError ? error.traceId : null);
      this.loadState.set('failed');
    }
  }

  protected refreshList(): Promise<boolean> {
    return this.reload();
  }

  private select(id: string): void {
    this.editing.set(false);
    this.selectedId.set(id);
    void this.router.navigate(reservationLink(id));
  }

  /** The reservation that was added takes the place of the empty form, so Back returns to the list and not to a sent form. */
  private selectAdded(id: string): void {
    const state = openedFromList(this.location) ? FROM_LIST_STATE : undefined;
    this.selectedId.set(id);
    void this.router.navigate(reservationLink(id), { replaceUrl: true, state });
  }

  private openId(): string | undefined {
    return this.route.snapshot.firstChild?.paramMap.get('reservering') ?? undefined;
  }

  private isAdding(): boolean {
    return this.route.snapshot.firstChild?.routeConfig?.path === 'nieuw';
  }

  protected startAdd(): void {
    this.toast.set(null);
    void this.router.navigate([RESERVATION_NEW_PATH], { state: FROM_LIST_STATE });
  }

  protected startEdit(): void {
    this.alert.set(null);
    this.fieldErrors.set({});
    this.editRevision = this.selected()?.revision ?? '';
    this.editing.set(true);
  }

  protected cancelForm(): void {
    this.alert.set(null);
    this.fieldErrors.set({});
    if (this.adding()) goBackToList(this.location, this.router, reservationLink());
    else this.editing.set(false);
  }

  protected async changeStatus(shown: Reservation, change: StatusChange): Promise<void> {
    const updated = await this.save(() => this.service.setStatus(shown.id, change, shown.revision));
    if (!updated) return;
    const mail = change.notify && !(updated.status === 'completed' && updated.webKey?.enabled && updated.building !== 'terrein' && updated.webKey.status !== 'expired')
      ? this.mailText(updated)
      : '';
    this.toast.set({
      about: updated.id,
      text: this.content.toast.changed
        .replace('{name}', renterName(updated))
        .replace('{status}', statusLabel(updated.status).toLowerCase()),
      detail: mail,
      undo: { before: shown, after: updated },
    });
  }

  protected async retryMail(shown: Reservation): Promise<void> {
    const comment = latestEntry(shown)?.comment ?? '';
    const updated = await this.save(() =>
      this.service.setStatus(
        shown.id,
        { status: shown.status, comment, notify: true },
        shown.revision,
      ),
    );
    if (!updated) return;
    this.toast.set({
      about: updated.id,
      text: this.content.toast.changed
        .replace('{name}', renterName(updated))
        .replace('{status}', statusLabel(updated.status).toLowerCase()),
      detail: this.mailText(updated),
      undo: null,
    });
  }

  protected async undo(entry: UndoEntry): Promise<void> {
    const { before, after } = entry;
    const updated = await this.save(() =>
      this.service.setStatus(
        after.id,
        { status: before.status, comment: '', notify: false },
        after.revision,
      ),
    );
    if (!updated) return;
    this.toast.set({
      about: updated.id,
      text: this.content.toast.undone
        .replace('{name}', renterName(updated))
        .replace('{status}', statusLabel(updated.status).toLowerCase()),
      detail: after.statusChange?.notified ? this.content.toast.mailGone : '',
      undo: null,
    });
  }

  protected async saveForm(
    shown: Reservation | null,
    details: Omit<NewReservation, 'submissionId'> | ReservationDetails,
  ): Promise<void> {
    const adding = 'status' in details;
    const sent = this.formView();
    const updated = await this.save(() =>
      adding || !shown
        ? this.service.add({
            ...(details as Omit<NewReservation, 'submissionId'>),
            submissionId: this.submissionId,
          })
        : this.service.edit(shown.id, details, this.editRevision),
    );
    if (!updated) return;
    if (adding) this.submissionId = newSubmissionId();
    // The manager may have left while it was saving, and even have opened the form again: what they are doing now stays.
    const stayed =
      this.formView() === sent && (adding ? this.isAdding() : this.openId() === updated.id);
    if (stayed && adding) {
      this.tab.set(updated.status);
      this.selectAdded(updated.id);
    } else if (stayed) {
      this.select(updated.id);
    }
    this.toast.set({
      about: updated.id,
      text: (adding ? this.content.toast.added : this.content.toast.edited)
        .replace('{name}', renterName(updated))
        .replace('{status}', statusLabel(updated.status).toLowerCase()),
      detail: '',
      undo: null,
      quiet: !stayed,
    });
  }

  protected async updateWebKey(reservation: Reservation, emailOnly: boolean): Promise<void> {
    await this.save(() => this.service.synchronizeWebKey(reservation.id, reservation.revision, emailOnly));
  }

  protected closeToast(): void {
    this.toast.set(null);
  }

  protected setTab(tab: ReservationTab): void {
    this.tab.set(tab);
  }

  private async save(work: () => Promise<Reservation>): Promise<Reservation | null> {
    if (this.saving() || this.listStale()) return null;
    this.toast.set(null);
    this.alert.set(null);
    this.fieldErrors.set({});
    this.saving.set(true);
    try {
      const updated = await work();
      this.apply(updated);
      return updated;
    } catch (error) {
      await this.fail(error);
      return null;
    } finally {
      this.saving.set(false);
    }
  }

  private apply(updated: Reservation): void {
    const known = this.all().some((item) => item.id === updated.id);
    // A changed date or daypart moves the reservation: keep the order the API lists in.
    this.all.set(
      sortReservations(
        known
          ? this.all().map((item) => (item.id === updated.id ? updated : item))
          : [...this.all(), updated],
      ),
    );
  }

  private async fail(error: unknown): Promise<void> {
    this.alertDayparts.set([]);
    if (error instanceof ReservationValidationError) {
      this.fieldErrors.set(error.fields);
      this.alert.set('validation');
    } else if (error instanceof ReservationSlotTakenError) {
      this.alertDayparts.set(error.dayparts);
      this.alert.set('slot-taken');
    } else if (error instanceof ReservationSubmissionConflictError) {
      // The id belongs to another reservation: this form starts over with a new one, and the list shows what is there.
      this.submissionId = newSubmissionId();
      await this.refresh(error);
    } else if (error instanceof SessionExpiredError) {
      this.alert.set('session-expired');
    } else if (error instanceof ReservationForbiddenError) {
      this.alert.set('forbidden');
    } else {
      await this.refresh(error);
    }
  }

  private async refresh(error: unknown): Promise<void> {
    if (error instanceof ReservationStaleError) this.alert.set('stale');
    else if (error instanceof ReservationNotFoundError) this.alert.set('not-found');
    else if (error instanceof ReservationTransitionError) this.alert.set('transition');
    else if (error instanceof ReservationSubmissionConflictError)
      this.alert.set('submission-conflict');
    else this.alert.set('unavailable');
    // What was typed belongs to an older version of the reservation: look at the new one first.
    if (this.view() === 'edit' && this.alert() !== 'unavailable') this.editing.set(false);
    await this.reload();
  }

  private async reload(): Promise<boolean> {
    try {
      this.all.set(await this.service.list());
      this.now.set(new Date());
      this.listStale.set(false);
      return true;
    } catch (error) {
      if (error instanceof ReservationForbiddenError) this.loadState.set('forbidden');
      else if (error instanceof SessionExpiredError) void this.authSession.load();
      else this.listStale.set(true);
      return false;
    }
  }

  private mailText(updated: Reservation): string {
    return latestEntry(updated)?.notified
      ? this.content.toast.mailSent
      : this.content.toast.mailFailed;
  }

  private textOf(alert: ActionAlert | null): string {
    const errors = this.content.errors;
    switch (alert) {
      case 'session-expired':
        return errors.sessionExpired;
      case 'forbidden':
        return errors.forbidden;
      case 'stale':
        return errors.stale;
      case 'not-found':
        return errors.notFound;
      case 'transition':
        return errors.transition;
      case 'slot-taken': {
        const names = daypartNames(this.alertDayparts()).toLowerCase();
        return errors.slotTaken.replace('{dayparts}', names || errors.slotTakenUnknown);
      }
      case 'submission-conflict':
        return errors.submissionConflict;
      case 'validation':
        return errors.validation;
      case 'unavailable':
        return errors.unavailable;
      default:
        return '';
    }
  }
}

function detailsOf(reservation: Reservation): ReservationDetails {
  return {
    name: reservation.renter.name,
    organisation: reservation.renter.organisation,
    email: reservation.renter.email,
    phone: reservation.renter.phone,
    building: reservation.building,
    groupType: reservation.groupType,
    date: reservation.date,
    dayparts: reservation.dayparts,
    guests: reservation.guests,
    remarks: reservation.remarks,
  };
}
