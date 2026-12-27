import {
  afterNextRender,
  afterRenderEffect,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { RouterLink } from '@angular/router';
import { distinctUntilChanged, map } from 'rxjs';
import { currentDate } from '../../../current-date';
import {
  BookingRequest,
  BuildingChoice,
  DaypartId,
  GroupType,
} from '../../booking/booking-request';
import { BookingSlotUnavailableError, BookingSubmissionConflictError } from '../../booking/booking-errors';
import { bookingLimits, tooLongMessage } from '../../booking/booking-limits';
import { BookingRequestService } from '../../booking/booking-request.service';
import { hasDaypartGap } from '../../booking/dayparts';
import { newSubmissionId } from '../../booking/submission-id';
import { BOOKING_TURNSTILE_SITE_KEY } from '../../booking/booking-turnstile';
import { TurnstileWidget } from '../../contact/turnstile-widget';
import {
  countLabel,
  daypartRanges,
  formatLongDate,
  formatShortDate,
  freeCancellationDeadline,
  isCommercial,
  parseIsoDate,
  quote,
} from '../../booking/price';
import {
  bookingPage,
  building,
  commercialRate,
  dayparts,
  formatEuro,
  rentalOptions,
} from '../../content/site-content';
import { Icon } from '../../shared/icon/icon';
import { PageHeader } from '../../shared/page-header/page-header';
import { Photo } from '../../shared/photo/photo';
import { PaymentTimeline } from './payment-timeline';
import { PriceBreakdown } from './price-breakdown';

type SubmitStatus = 'idle' | 'submitting' | 'success' | 'error' | 'slot-taken';

type RequestDetails = Omit<BookingRequest, 'submissionId'>;

const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/;

/**
 * The price is per day, but the dagdelen decide what is free, so at least one has to be chosen. They have to be consecutive: a
 * rental is one unbroken stretch of time.
 */
function atLeastOneDaypart(group: AbstractControl): ValidationErrors | null {
  const value = group.value as Record<string, boolean>;
  if (!Object.values(value).some(Boolean)) {
    return { noDaypart: true };
  }
  return hasDaypartGap(value) ? { daypartGap: true } : null;
}

@Component({
  selector: 'app-booking',
  imports: [
    TurnstileWidget,
    ReactiveFormsModule,
    RouterLink,
    PageHeader,
    Icon,
    Photo,
    PriceBreakdown,
    PaymentTimeline,
  ],
  styleUrls: ['./booking.scss', './booking-choices.scss'],
  templateUrl: './booking.html',
})
export class Booking {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly bookingService = inject(BookingRequestService);
  protected readonly available = this.bookingService.available;
  protected readonly bookingSitekey = inject(BOOKING_TURNSTILE_SITE_KEY);
  protected readonly turnstileToken = signal<string | null>(null);
  private readonly widget = viewChild(TurnstileWidget);
  private readonly sheet = viewChild<ElementRef<HTMLDialogElement>>('sheet');
  /** Whichever result alert is shown: the success, slot-taken or error message. */
  private readonly result = viewChild<ElementRef<HTMLElement>>('result');

  protected readonly content = bookingPage;
  protected readonly options = rentalOptions;
  protected readonly dayparts = dayparts;
  protected readonly countLabel = countLabel;
  protected readonly formatEuro = formatEuro;
  protected readonly capacity = building.capacity;
  protected readonly today = currentDate();
  protected readonly status = signal<SubmitStatus>('idle');
  protected readonly breakdownOpen = signal(false);
  private readonly submitted = signal(false);
  protected readonly taken = signal<readonly DaypartId[]>([]);
  protected readonly takenNotice = signal(false);
  private availabilityRun = 0;
  private takenFor: string | null = null;
  private attempt: { readonly fingerprint: string; readonly id: string } | null = null;

  protected readonly form = this.fb.group({
    name: ['', [Validators.required, Validators.maxLength(bookingLimits.name)]],
    organisation: ['', Validators.maxLength(bookingLimits.organisation)],
    email: ['', [Validators.required, Validators.email]],
    phone: ['', Validators.maxLength(bookingLimits.phone)],
    building: ['' as BuildingChoice | '', Validators.required],
    groupType: ['' as GroupType | '', Validators.required],
    date: ['', [Validators.required, (control: AbstractControl) => this.pastDate(control)]],
    dayparts: this.fb.group(
      Object.fromEntries(dayparts.map((part) => [part.id, this.fb.control(false)])) as Record<
        DaypartId,
        FormControl<boolean>
      >,
      { validators: atLeastOneDaypart },
    ),
    guests: [
      null as number | null,
      [Validators.required, Validators.min(1), Validators.max(building.capacity)],
    ],
    remarks: ['', Validators.maxLength(bookingLimits.remarks)],
    acceptRules: [false, Validators.requiredTrue],
  });

  private readonly value = toSignal(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() },
  );

  private readonly selectedDayparts = computed(() => {
    const chosen = this.value().dayparts;
    return dayparts.filter((part) => chosen[part.id]).map((part) => part.id);
  });

  protected readonly price = computed(() => quote(this.value().building, this.value().groupType));

  protected readonly commercial = computed(() => isCommercial(this.value().groupType));

  protected readonly rateLabel = computed(() =>
    this.commercial() ? this.content.rate.commercial : this.content.rate.normal,
  );

  protected cardRate(amount: number): number {
    return this.commercial() ? commercialRate(amount) : amount;
  }

  protected readonly ranges = computed(() => daypartRanges(this.selectedDayparts()));

  private readonly rentalDate = computed(() => parseIsoDate(this.value().date));

  protected readonly daypartSummary = computed(() => {
    const count = this.selectedDayparts().length;
    if (count === 0) {
      return '';
    }
    const date = this.rentalDate();
    return `${countLabel(count)}${date ? ` op ${formatLongDate(date)}` : ''} · ${this.ranges()}`;
  });

  protected readonly headerLine = computed(() => {
    const date = this.rentalDate();
    const guests = this.value().guests;
    const bits = [
      date ? formatShortDate(date) : '',
      this.ranges(),
      guests ? `${guests} personen` : '',
    ].filter(Boolean);
    return bits.length ? bits.join(' · ') : this.content.price.nothingChosen;
  });

  protected readonly cancelBy = computed(() => {
    const deadline = freeCancellationDeadline(this.value().date);
    return deadline ? formatLongDate(deadline) : null;
  });

  protected readonly emptyHint = computed(() => {
    const { price } = this.content;
    const { building: chosen, groupType } = this.value();
    if (chosen && !groupType) {
      return price.emptyGroupType;
    }
    return !chosen && groupType ? price.emptyBuilding : price.emptyBoth;
  });

  protected readonly guestsTooMany = computed(() => (this.value().guests ?? 0) > building.capacity);

  constructor() {
    const destroyRef = inject(DestroyRef);
    // Only a change by the renter gets here, so the prerendered page never asks for availability.
    this.form.controls.date.valueChanges
      .pipe(distinctUntilChanged(), takeUntilDestroyed(destroyRef))
      .subscribe((date) => void this.refreshAvailability(date));
    // The sheet is hidden on wide screens. A modal dialog that stays open there would keep the page inert.
    afterNextRender(() => {
      if (typeof matchMedia !== 'function') {
        return;
      }
      const wide = matchMedia('(min-width: 64rem)');
      const onChange = (event: MediaQueryListEvent) => event.matches && this.closeBreakdown();
      wide.addEventListener('change', onChange);
      destroyRef.onDestroy(() => wide.removeEventListener('change', onChange));
    });
    // The submit button is at the bottom of a long form, while the result renders at its top. Bring it into view and move
    // focus there so it is also announced and found with the keyboard. It only runs when the status changes to a result.
    afterRenderEffect(() => {
      const status = this.status();
      const element = this.result()?.nativeElement;
      if (!element || (status !== 'success' && status !== 'slot-taken' && status !== 'error')) {
        return;
      }
      element.focus({ preventScroll: true });
      if (typeof element.scrollIntoView === 'function') {
        const reduced =
          typeof matchMedia === 'function' &&
          matchMedia('(prefers-reduced-motion: reduce)').matches;
        element.scrollIntoView({ block: 'start', behavior: reduced ? 'instant' : 'smooth' });
      }
    });
  }

  protected showError(controlName: string): boolean {
    const control = this.form.get(controlName);
    return !!control && control.invalid && control.touched;
  }

  /** The message for text over its limit, or null. */
  protected lengthError(controlName: keyof typeof bookingLimits): string | null {
    const error = this.form.controls[controlName].errors?.['maxlength'];
    return error ? tooLongMessage(error.requiredLength) : null;
  }

  protected showDaypartsError(): boolean {
    return this.daypartGap() || (this.submitted() && this.noDaypart());
  }

  protected daypartsError(): string {
    return this.daypartGap() ? this.content.daypartsGapError : this.content.daypartsError;
  }

  private daypartGap(): boolean {
    return hasDaypartGap(this.value().dayparts);
  }

  protected isTaken(id: DaypartId): boolean {
    return this.taken().includes(id);
  }

  /** A date on which every dagdeel is taken leaves no enabled control to fail the group's validator. */
  private noDaypart(): boolean {
    return this.form.controls.dayparts.invalid || this.selectedDayparts().length === 0;
  }

  protected openBreakdown(): void {
    const dialog = this.sheet()?.nativeElement;
    if (!dialog || dialog.open) {
      return;
    }
    if (typeof dialog.showModal === 'function') {
      dialog.showModal();
    } else {
      dialog.setAttribute('open', '');
    }
    this.breakdownOpen.set(true);
  }

  protected closeBreakdown(): void {
    const dialog = this.sheet()?.nativeElement;
    if (!dialog) {
      return;
    }
    if (typeof dialog.close === 'function') {
      dialog.close();
    } else {
      dialog.removeAttribute('open');
    }
    this.breakdownOpen.set(false);
  }

  /** A click on the dimmed backdrop lands on the dialog itself, not on its content. */
  protected onSheetClick(event: MouseEvent): void {
    if (event.target === this.sheet()?.nativeElement) {
      this.closeBreakdown();
    }
  }

  protected async submit(): Promise<void> {
    if (!this.available || this.status() === 'submitting') return;
    if (this.form.invalid || this.noDaypart()) {
      this.submitted.set(true);
      this.form.markAllAsTouched();
      return;
    }

    const token = this.turnstileToken();
    if (!token) return;
    const request = this.withSubmissionId(this.toRequest());
    this.status.set('submitting');
    this.form.disable();
    try {
      await this.bookingService.submit(request, token);
      this.status.set('success');
      this.submitted.set(false);
      this.attempt = null;
      this.form.reset();
    } catch (error) {
      this.fail(error, request.date);
    } finally {
      this.turnstileToken.set(null);
      this.widget()?.reset();
      this.form.enable();
      this.applyTaken(this.taken());
    }
  }

  private fail(error: unknown, date: string): void {
    if (error instanceof BookingSlotUnavailableError) {
      this.status.set('slot-taken');
      this.takenFor = date;
      this.applyTaken([...new Set([...this.taken(), ...error.dayparts])]);
      void this.refreshAvailability(date);
      return;
    }
    if (error instanceof BookingSubmissionConflictError) {
      this.attempt = null;
    }
    this.status.set('error');
  }

  /** The same request keeps its id across retries; a changed form is a new request. */
  private withSubmissionId(request: RequestDetails): BookingRequest {
    const fingerprint = JSON.stringify(request);
    if (this.attempt?.fingerprint !== fingerprint) {
      this.attempt = { fingerprint, id: newSubmissionId() };
    }
    return { ...request, submissionId: this.attempt.id };
  }

  /** The form works without: a failed lookup shows none, except for what the API already refused for this date, which stays taken until a lookup says otherwise or the date changes. */
  private async refreshAvailability(date: string): Promise<void> {
    const run = ++this.availabilityRun;
    if (!this.available || !ISO_DATE.test(date) || date < this.today().today) {
      this.forgetTaken();
      return;
    }
    if (date !== this.takenFor) {
      this.forgetTaken();
    }
    try {
      const taken = await this.bookingService.takenDayparts(date);
      if (run === this.availabilityRun) {
        this.takenFor = date;
        this.applyTaken(taken);
      }
    } catch {
      // The API refuses a taken dagdeel on submit, so a missing answer here costs nothing.
    }
  }

  private forgetTaken(): void {
    this.takenFor = null;
    this.applyTaken([]);
  }

  private applyTaken(taken: readonly DaypartId[]): void {
    this.taken.set(taken);
    let unticked = false;
    for (const part of dayparts) {
      const control = this.form.controls.dayparts.controls[part.id];
      if (taken.includes(part.id)) {
        unticked ||= control.value;
        control.setValue(false);
        control.disable();
      } else if (!this.form.disabled) {
        control.enable();
      }
    }
    this.takenNotice.set(taken.length > 0 && (this.takenNotice() || unticked));
  }

  private pastDate(control: AbstractControl): ValidationErrors | null {
    const date: string = control.value;
    return date && date < this.today().today ? { pastDate: true } : null;
  }

  private toRequest(): RequestDetails {
    const {
      acceptRules: _acceptRules,
      building: choice,
      groupType,
      guests,
      dayparts: chosen,
      ...rest
    } = this.form.getRawValue();
    return {
      ...rest,
      building: choice as BuildingChoice,
      groupType: groupType as GroupType,
      guests: guests as number,
      dayparts: dayparts.filter((part) => chosen[part.id]).map((part) => part.id),
    };
  }
}
