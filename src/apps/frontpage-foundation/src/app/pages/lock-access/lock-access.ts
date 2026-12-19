import {
  afterNextRender,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { map } from 'rxjs';
import {
  BoldUserNotFoundError,
  PeriodReservedError,
} from '../../access-requests/access-request-errors';
import { apiFieldErrors } from '../../api/api-response';
import {
  ACCESS_REQUEST_CATEGORIES,
  AccessRequestCategory,
  categoryLabel,
  isSaturday,
} from '../../lock-access/access-request-category';
import { SaturdayPicker } from './saturday-picker';
import { currentDate } from '../../../current-date';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { signInUrl } from '../../auth/sign-in-url';
import { lockAccessPage } from '../../content/site-content';
import {
  addDays,
  addMonths,
  BlockedPeriod,
  formatBlockedPeriod,
  MAX_BLOCKED_RANGE_DAYS,
  overlappingBlockedPeriods,
} from '../../lock-access/blocked-period';
import { BlockedPeriodsService } from '../../lock-access/blocked-periods.service';
import { LockAccessRequest, LockId } from '../../lock-access/lock-access-request';
import {
  LockAccessRequestService,
  SessionExpiredError,
} from '../../lock-access/lock-access-request.service';
import {
  clubhouseInstant,
  isAmbiguousClubhouseTime,
  clubhouseNow,
  runsPastLateHour,
  formatDay,
  formatDuration,
  formatPeriod,
  toLocalIso,
} from '../../lock-access/period';
import { MemberBar } from '../../layout/member-bar/member-bar';
import { Icon } from '../../shared/icon/icon';

type SubmitStatus =
  'idle' | 'submitting' | 'success' | 'error' | 'session-expired' | 'bold-user-not-found';
type FieldKey = 'category' | 'locks' | 'start' | 'end' | 'period' | 'reason';
type BlockedState = 'loading' | 'ready' | 'failed';
type Errors = Partial<Record<FieldKey, string>>;

interface FormValue {
  readonly category: AccessRequestCategory | '';
  readonly locks: Readonly<Record<LockId, boolean>>;
  readonly period: {
    readonly startDate: string;
    readonly startTime: string;
    readonly endDate: string;
    readonly endTime: string;
  };
  readonly reason: string;
}

interface SentRequest {
  readonly category: string;
  readonly locks: string;
  readonly start: string;
  readonly end: string;
  readonly reason: string;
  readonly submittedAt: string;
}

/** The error summary lists problems in the order the fields appear on the page. */
const FIELD_ORDER: readonly FieldKey[] = ['category', 'start', 'end', 'period', 'locks', 'reason'];

/** How far ahead the blocked periods are loaded before the member has picked a period. */
const BLOCKED_MONTHS_AHEAD = 3;
const MAX_AHEAD_MS = 730 * 86_400_000;

@Component({
  selector: 'app-lock-access',
  imports: [ReactiveFormsModule, RouterLink, MemberBar, Icon, SaturdayPicker],
  styleUrls: ['./lock-access.scss', './lock-access-fields.scss'],
  templateUrl: './lock-access.html',
})
export class LockAccess {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly service = inject(LockAccessRequestService);
  private readonly blockedService = inject(BlockedPeriodsService);
  private readonly injector = inject(Injector);

  protected readonly content = lockAccessPage;
  protected readonly categories = Object.entries(ACCESS_REQUEST_CATEGORIES);
  /**
   * Signing in again is a full page load, which would empty the form, so the link opens a new tab and
   * the visitor presses the button again here. `null` while no auth API is configured.
   */
  protected readonly signInHref = signInUrl(inject(AUTH_API_BASE_URL), {
    returnTo: '/toegang-aanvragen',
  });
  /** Prerendered with the build's date, then the clubhouse date in the browser. */
  protected readonly minDate = signal(currentDate()().today);
  protected readonly maxDate = signal('');
  protected readonly camp = computed(() => this.value().category === 'kamp');
  protected readonly saturday = computed(() => this.value().category === 'draaidag');
  protected readonly startDate = computed(() => this.value().period.startDate);
  protected readonly category = computed(() => this.value().category);

  /** The visible fields define the requested period. A hidden end date can never affect it. */
  private static effectivePeriod({ category, period }: FormValue): FormValue['period'] {
    if (category === 'kamp') return period;

    const { startDate, endTime } = period;
    const endDate =
      startDate && (endTime === '00:00' || endTime === '00:00:00')
        ? addDays(startDate, 1)
        : startDate;
    return { ...period, endDate };
  }
  /**
   * The form only shows in the browser. The page is prerendered for everybody, and the route guard
   * only lets signed-in members reach it once it runs there, so the prerendered page holds no form.
   */
  protected readonly ready = signal(false);
  protected readonly status = signal<SubmitStatus>('idle');
  /** The address the rejected request was made with, when that is known: the account Bold has no user for. */
  private readonly rejectedEmail = signal<string | null>(null);
  /** Shown when Bold does not know the visitor, with the address that was looked up, or without one when that cannot be told. */
  protected readonly boldUserNotFound = computed(() => {
    const { boldUserNotFound, boldUserNotFoundFor } = this.content.errors;
    const email = this.rejectedEmail();
    return email ? boldUserNotFoundFor.replace('{email}', email) : boldUserNotFound;
  });
  protected readonly sent = signal<SentRequest | null>(null);
  /** The times in which the clubhouse is rented, from today to `loadedTo`. */
  protected readonly blocked = signal<readonly BlockedPeriod[]>([]);
  protected readonly blockedState = signal<BlockedState>('loading');
  /**
   * Shown while the chosen period shares time with a rental, or the access API refused it as rented: only the rented times that
   * overlap it, never the whole schedule. `null` while the period is free, not yet filled in, or the clubhouse is not rented in it.
   */
  protected readonly reservedWarning = computed(() => {
    const period = LockAccess.effectivePeriod(this.value());
    const start = clubhouseInstant(period.startDate, period.startTime);
    const end = clubhouseInstant(period.endDate, period.endTime);
    if (!start || !end || end <= start) {
      return null;
    }
    const lines = overlappingBlockedPeriods(this.blocked(), start, end).map((blocked) => ({
      key: blocked.start.getTime(),
      text: formatBlockedPeriod(blocked),
    }));
    return lines.length > 0 || this.refusedPeriod() === LockAccess.periodKey(period)
      ? { lines }
      : null;
  });
  /** The short sentence that is announced with the warning: how many rented times the period overlaps. `''` when none is known. */
  protected readonly overlapCount = computed(() => {
    const count = this.reservedWarning()?.lines.length ?? 0;
    const { overlapsOne, overlapsMany } = this.content.blocked;
    return count === 0
      ? ''
      : count === 1
        ? overlapsOne
        : overlapsMany.replace('{count}', String(count));
  });
  /** The last clubhouse day the blocked periods cover, or the one being loaded; `''` before the first load. */
  private loadedTo = '';
  /** Counts the loads, so only the latest one counts when they overtake each other. */
  private loads = 0;
  /**
   * The period the access API refused as rented, as {@link periodKey} reads it, for as long as the
   * form still holds it: the API has the last word, even when the list on the page was out of date.
   */
  private readonly refusedPeriod = signal<string | null>(null);
  /** Errors only show once the visitor tried to submit. */
  private readonly submitted = signal(false);
  /** Bumped on every submit, so the shown errors are re-checked against the clock each time. */
  private readonly attempt = signal(0);

  private readonly summary = viewChild<ElementRef<HTMLElement>>('summary');
  private readonly sentHeading = viewChild<ElementRef<HTMLElement>>('sentHeading');
  /** The alert about a submit that failed; only one of them is shown at a time. */
  private readonly failure = viewChild<ElementRef<HTMLElement>>('failure');

  private readonly serverErrors = signal<Errors>({});
  protected readonly form = this.fb.group({
    category: this.fb.control<AccessRequestCategory | ''>(''),
    locks: this.fb.group(
      Object.fromEntries(
        this.content.locks.map((lock) => [lock.id, this.fb.control(false)]),
      ) as Record<LockId, FormControl<boolean>>,
    ),
    period: this.fb.group({
      startDate: [''],
      startTime: [''],
      endDate: [''],
      endTime: [''],
    }),
    reason: [''],
  });

  private readonly value = toSignal(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() },
  );

  private readonly chosenLocks = computed(() =>
    this.content.locks.filter((lock) => this.value().locks[lock.id]),
  );

  protected readonly allChosen = computed(
    () => this.chosenLocks().length === this.content.locks.length,
  );

  /** Shown once both ends are valid and in the right order. */
  protected readonly summaryLine = computed(() => {
    const { startDate, startTime, endDate, endTime } = LockAccess.effectivePeriod(this.value());
    const [start, end] = [
      clubhouseInstant(startDate, startTime),
      clubhouseInstant(endDate, endTime),
    ];
    return start && end && end > start
      ? {
          period: formatPeriod(startDate, startTime, endDate, endTime),
          duration: formatDuration(start, end),
        }
      : null;
  });

  /** Warns while the period has access after 22:00, so the reason can explain it before the form is sent. */
  protected readonly lateAccess = computed(() => {
    const { startDate, startTime, endDate, endTime } = LockAccess.effectivePeriod(this.value());
    return runsPastLateHour(startDate, startTime, endDate, endTime);
  });

  protected readonly reasonCount = computed(
    () => `${this.value().reason.length} / ${this.content.reasonMaxLength}`,
  );

  protected readonly errors = computed<Errors>(() => {
    this.attempt();
    return this.submitted() ? { ...this.validate(this.value()), ...this.serverErrors() } : {};
  });

  protected readonly errorList = computed(() => {
    const errors = this.errors();
    return FIELD_ORDER.filter((key) => errors[key]).map((key) => ({
      id: `field-${key}`,
      text: errors[key] as string,
    }));
  });

  protected readonly errorTitle = computed(() => {
    const count = this.errorList().length;
    return count === 1
      ? 'Nog één ding voor je kunt versturen'
      : `Nog ${count} dingen voor je kunt versturen`;
  });

  constructor() {
    // Keep an explicitly selected camp end date while it is still compatible with the start.
    const { startDate, endDate } = this.form.controls.period.controls;
    const subscription = startDate.valueChanges.subscribe((date) => {
      if (
        this.form.controls.category.value === 'kamp' &&
        date &&
        endDate.value &&
        endDate.value < date
      ) {
        endDate.setValue('', { emitEvent: false });
      }
    });
    // A period that reaches past the blocked periods loaded so far needs the ones after them too, and a refusal only counts for
    // the period it was given for: the clubhouse may be free again by the time the member comes back to it.
    const categoryChange = this.form.controls.category.valueChanges.subscribe((category) => {
      if (category !== 'kamp') endDate.setValue('', { emitEvent: false });
      if (category === 'draaidag' && !isSaturday(startDate.value)) {
        startDate.setValue('', { emitEvent: false });
      }
    });
    const reach = this.form.valueChanges.subscribe(() => {
      this.serverErrors.set({});
      this.forgetRefusalOfAnotherPeriod();
      this.loadBlockedFor();
    });
    inject(DestroyRef).onDestroy(() => {
      subscription.unsubscribe();
      categoryChange.unsubscribe();
      reach.unsubscribe();
    });
    afterNextRender(() => {
      this.minDate.set(clubhouseNow().date);
      this.maxDate.set(clubhouseNow(Date.now() + MAX_AHEAD_MS).date);
      this.ready.set(true);
      void this.loadBlocked(addMonths(clubhouseNow().date, BLOCKED_MONTHS_AHEAD));
    });
  }

  /**
   * Loads the blocked periods from today to `to`, as far as the access API allows. Quiet when it
   * fails: the form works without them, and the API refuses a period that is rented anyway.
   */
  private async loadBlocked(to: string): Promise<void> {
    const today = clubhouseNow().date;
    const last = LockAccess.reachableDay(to);
    const load = ++this.loads;
    this.loadedTo = last;
    try {
      const periods = await this.blockedService.list(today, last);
      if (load !== this.loads) return;
      const now = Date.now();
      this.blocked.set(periods.filter((period) => period.end.getTime() > now));
      this.blockedState.set('ready');
    } catch {
      if (load !== this.loads) return;
      // Times that could not be brought up to date are not shown, so they are not held against the member either: the access API
      // has the last word.
      this.blocked.set([]);
      this.blockedState.set('failed');
    }
  }

  /** The refusal protects the period it was given for, as long as the form holds it unchanged. */
  private forgetRefusalOfAnotherPeriod(): void {
    const refused = this.refusedPeriod();
    if (
      refused !== null &&
      refused !== LockAccess.periodKey(LockAccess.effectivePeriod(this.form.getRawValue()))
    ) {
      this.refusedPeriod.set(null);
    }
  }

  /** Extends the blocked periods when the chosen period ends after the last day they cover. */
  private loadBlockedFor(): void {
    const { endDate, endTime } = LockAccess.effectivePeriod(this.form.getRawValue());
    if (
      this.blockedState() === 'failed' ||
      this.loadedTo === '' ||
      !clubhouseInstant(endDate, endTime) ||
      LockAccess.reachableDay(endDate) <= this.loadedTo
    ) {
      return;
    }
    void this.loadBlocked(endDate);
  }

  /** The day itself, or the last day the access API gives blocked periods for when it is further away. */
  private static reachableDay(day: string): string {
    const last = addDays(clubhouseNow().date, MAX_BLOCKED_RANGE_DAYS);
    return day < last ? day : last;
  }

  private static periodKey(period: FormValue['period']): string {
    return [period.startDate, period.startTime, period.endDate, period.endTime].join('|');
  }

  /** Checked against the clubhouse clock at the moment of asking, so a stale page cannot pass a past start. */
  private validate(value: FormValue): Errors {
    const errors: Errors = {};
    const messages = this.content.errors;
    const { category, locks, reason } = value;
    const period = LockAccess.effectivePeriod(value);
    const start = clubhouseInstant(period.startDate, period.startTime);
    const end = clubhouseInstant(period.endDate, period.endTime);

    if (!this.content.locks.some((lock) => locks[lock.id])) {
      errors.locks = messages.locks;
    }
    if (!category) {
      errors.category = messages.category;
    } else {
      this.validatePeriod(category, period, start, end, errors);
    }
    if (
      reason.trim().length < this.content.reasonMinLength ||
      reason.trim().length > this.content.reasonMaxLength
    ) {
      errors.reason = messages.reason;
    }
    return errors;
  }

  private validatePeriod(
    category: AccessRequestCategory,
    period: FormValue['period'],
    start: Date | null,
    end: Date | null,
    errors: Errors,
  ): void {
    const messages = this.content.errors;
    if (!start) {
      errors.start = messages.startMissing;
    } else if (category === 'draaidag' && !isSaturday(period.startDate)) {
      errors.start = messages.saturday;
    } else if (start.getTime() < Date.now()) {
      errors.start = messages.startPast;
    } else if (isAmbiguousClubhouseTime(period.startDate, period.startTime)) {
      errors.start = messages.startAmbiguous;
    }
    if (!end) {
      errors.end = messages.endMissing;
    } else if (start && end <= start) {
      errors.end = messages.endBeforeStart;
    } else if (end.getTime() > Date.now() + MAX_AHEAD_MS) {
      errors.end = messages.endTooFar;
    } else if (isAmbiguousClubhouseTime(period.endDate, period.endTime)) {
      errors.end = messages.endAmbiguous;
    }
    if (
      start &&
      end &&
      !errors.start &&
      !errors.end &&
      (overlappingBlockedPeriods(this.blocked(), start, end).length > 0 ||
        this.refusedPeriod() === LockAccess.periodKey(period))
    ) {
      errors.period = messages.periodReserved;
    }
  }

  protected pickSaturday(date: string): void {
    this.form.controls.period.controls.startDate.setValue(date);
  }

  protected toggleAll(): void {
    const on = !this.allChosen();
    this.form.controls.locks.setValue(
      Object.fromEntries(this.content.locks.map((lock) => [lock.id, on])) as Record<
        LockId,
        boolean
      >,
    );
  }

  /** The summary links point at a field's group; focus its first control. */
  protected focusField(event: Event, id: string): void {
    event.preventDefault();
    const group = document.getElementById(id);
    // The blocked periods hold no input: the group itself takes the focus.
    (
      group?.querySelector<HTMLElement>('input, textarea, app-saturday-picker > button') ?? group
    )?.focus();
  }

  protected async submit(): Promise<void> {
    if (this.status() === 'submitting') {
      return;
    }
    this.submitted.set(true);
    this.attempt.update((count) => count + 1);
    if (Object.keys(this.errors()).length > 0) {
      afterNextRender(() => this.summary()?.nativeElement.focus(), { injector: this.injector });
      return;
    }

    const { request, local } = this.toRequest();
    const period = LockAccess.periodKey(LockAccess.effectivePeriod(this.form.getRawValue()));
    this.status.set('submitting');
    this.form.disable({ emitEvent: false });
    try {
      await this.service.submit(request);
    } catch (error) {
      if (error instanceof PeriodReservedError) {
        this.refuse(period, request);
      } else {
        this.fail(error);
      }
      return;
    } finally {
      this.form.enable({ emitEvent: false });
    }
    this.sent.set(this.toSent(request, local));
    this.status.set('success');
    afterNextRender(() => this.sentHeading()?.nativeElement.focus(), { injector: this.injector });
  }

  /**
   * The clubhouse is rented in the period, which the list on the page did not show (yet). Shows the
   * same error as for a period the list shows, and loads the rented times again.
   */
  private refuse(period: string, request: LockAccessRequest): void {
    this.refusedPeriod.set(period);
    this.status.set('idle');
    this.attempt.update((count) => count + 1);
    const end = clubhouseNow(new Date(request.end).getTime()).date;
    void this.loadBlocked(LockAccess.reachableDay(end) > this.loadedTo ? end : this.loadedTo);
    afterNextRender(() => this.summary()?.nativeElement.focus(), { injector: this.injector });
  }

  /** Shows why the submit failed and moves focus to it: the button is below the form, where the message would go unseen. */
  private fail(error: unknown): void {
    const fields = apiFieldErrors(error);
    const messages: Errors = {
      category: this.content.errors.category,
      locks: this.content.errors.locks,
      reason: this.content.errors.reason,
      start: this.content.errors.checkStart,
      end: this.content.errors.checkEnd,
    };
    const errors = Object.fromEntries(
      FIELD_ORDER.filter((key) => fields[key]?.length && messages[key]).map((key) => [
        key,
        messages[key],
      ]),
    );
    if (Object.keys(errors).length > 0) {
      this.serverErrors.set(errors);
      this.status.set('idle');
      afterNextRender(() => this.summary()?.nativeElement.focus(), { injector: this.injector });
      return;
    }
    if (error instanceof BoldUserNotFoundError) {
      this.rejectedEmail.set(error.email);
      this.status.set('bold-user-not-found');
    } else {
      this.status.set(error instanceof SessionExpiredError ? 'session-expired' : 'error');
    }
    afterNextRender(() => this.failure()?.nativeElement.focus(), { injector: this.injector });
  }

  /** Start over with nothing filled in. */
  protected again(): void {
    this.form.reset();
    this.back();
  }

  /** Keep the chosen locks, ask for another period. */
  protected sameLocks(): void {
    this.form.controls.period.reset();
    this.form.controls.reason.reset();
    this.back();
  }

  private back(): void {
    this.submitted.set(false);
    this.sent.set(null);
    this.status.set('idle');
  }

  /**
   * What is sent (UTC instants, which the API stores) and the clubhouse wall-clock times the visitor
   * typed, which the confirmation shows. The form was validated, so both ends are real times.
   */
  private toRequest(): { request: LockAccessRequest; local: { start: string; end: string } } {
    const value = this.form.getRawValue();
    const { category, reason } = value;
    if (!category) throw new Error('A category is required before submitting.');
    const period = LockAccess.effectivePeriod(value);
    const instant = (date: string, time: string) =>
      (clubhouseInstant(date, time) ?? new Date(Number.NaN)).toISOString();
    return {
      request: {
        category,
        locks: this.chosenLocks().map((lock) => lock.id),
        start: instant(period.startDate, period.startTime),
        end: instant(period.endDate, period.endTime),
        reason: reason.trim(),
      },
      local: {
        start: toLocalIso(period.startDate, period.startTime),
        end: toLocalIso(period.endDate, period.endTime),
      },
    };
  }

  /** Built from what was sent, not from the form, which the visitor may have changed meanwhile. */
  private toSent(request: LockAccessRequest, local: { start: string; end: string }): SentRequest {
    const moment = (value: string) => {
      const [date, time] = value.split('T');
      return `${formatDay(date, true)}, ${time}`;
    };
    return {
      category: categoryLabel(request.category),
      locks: request.locks
        .map((id) => this.content.locks.find((lock) => lock.id === id)?.name ?? id)
        .join(', '),
      start: moment(local.start),
      end: moment(local.end),
      reason: request.reason,
      submittedAt: clubhouseNow().time,
    };
  }
}
