import {
  AfterViewInit,
  Component,
  OnInit,
  ElementRef,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import {
  AbstractControl,
  FormBuilder,
  FormControl,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { amsterdamDay } from '../../access-requests/amsterdam-time';
import { bookingLimits, tooLongMessage } from '../../booking/booking-limits';
import { DaypartId, GroupType } from '../../booking/booking-request';
import { hasDaypartGap } from '../../booking/dayparts';
import { trimmedMaxLength } from '../../contact/contact-validation';
import { StoredBuilding } from '../../reservations/reservation';
import {
  bookingPage,
  buildingLabels,
  dayparts,
  rentalOptions,
  reservationsPage,
} from '../../content/site-content';
import {
  NewReservation,
  ReservationDetails,
} from '../../reservations/reservation';

export type ReservationFormMode = 'edit' | 'add';

function isoDay(now: Date): string {
  const { year, month, day } = amsterdamDay(now);
  return `${year}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`;
}

/** A name or an address of only spaces is no answer, and `Validators.required` takes it for one. */
function notBlank(control: AbstractControl): ValidationErrors | null {
  return typeof control.value === 'string' && control.value.trim() === '' ? { required: true } : null;
}

/** A rental is one unbroken stretch of time. */
function atLeastOneDaypart(group: AbstractControl): ValidationErrors | null {
  const value = group.value as Record<string, boolean>;
  if (!Object.values(value).some(Boolean)) {
    return { dayparts: true };
  }
  return hasDaypartGap(value) ? { daypartGap: true } : null;
}

@Component({
  selector: 'app-reservation-form',
  imports: [ReactiveFormsModule],
  styleUrl: './reservation-form.scss',
  template: `
    <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <header class="detail-head">
        <h1 #heading tabindex="-1">{{ mode() === 'add' ? content.addTitle : content.editTitle }}</h1>
        <p class="lead">{{ mode() === 'add' ? content.addLead : content.editLead }}</p>
      </header>

      <div class="detail-columns">
        <div class="detail-columns__main">
          <section class="card">
            <h2>{{ sections.rental }}</h2>
            <div class="form">
              <div class="field">
                <label for="res-building">{{ content.building }}</label>
                <select id="res-building" formControlName="building"
                  [attr.aria-invalid]="invalid('building') ? 'true' : null" [attr.aria-describedby]="invalid('building') ? 'res-building-error' : null">
                  <option value="">{{ content.choose }}</option>
                  @for (option of buildings(); track option.id) {
                    <option [value]="option.id">{{ option.label }}</option>
                  }
                </select>
                @if (message('building'); as text) {
                  <p id="res-building-error" class="error" role="alert">{{ text }}</p>
                }
              </div>
              <div class="field">
                <label for="res-group">{{ content.groupType }}</label>
                <select id="res-group" formControlName="groupType"
                  [attr.aria-invalid]="invalid('groupType') ? 'true' : null" [attr.aria-describedby]="invalid('groupType') ? 'res-group-error' : null">
                  <option value="">{{ content.choose }}</option>
                  @for (option of groupTypes; track option.value) {
                    <option [value]="option.value">{{ option.label }}</option>
                  }
                </select>
                @if (message('groupType'); as text) {
                  <p id="res-group-error" class="error" role="alert">{{ text }}</p>
                }
              </div>
              <div class="field">
                <label for="res-date">{{ content.date }}</label>
                <input id="res-date" type="date" formControlName="date"
                  [attr.aria-invalid]="invalid('date') ? 'true' : null" [attr.aria-describedby]="invalid('date') ? 'res-date-error' : null" />
                @if (message('date'); as text) {
                  <p id="res-date-error" class="error" role="alert">{{ text }}</p>
                }
              </div>
              <div class="field">
                <label for="res-guests">{{ content.guests }}</label>
                <input id="res-guests" type="number" inputmode="numeric" min="1" [max]="maxGuests" formControlName="guests"
                  [attr.aria-invalid]="invalid('guests') ? 'true' : null" [attr.aria-describedby]="invalid('guests') ? 'res-guests-error' : null" />
                @if (message('guests'); as text) {
                  <p id="res-guests-error" class="error" role="alert">{{ text }}</p>
                }
              </div>
            </div>

            <fieldset class="dayparts" [attr.aria-describedby]="invalid('dayparts') ? 'res-dayparts-error' : null" formGroupName="dayparts">
              <legend>{{ content.dayparts }}</legend>
              <div class="dayparts__choices">
                @for (part of dayparts; track part.id) {
                  <label class="check">
                    <input type="checkbox" [formControlName]="part.id" />
                    <span>{{ part.label }} <span class="optional">{{ part.from }} – {{ part.to }}</span></span>
                  </label>
                }
              </div>
              @if (message('dayparts'); as text) {
                <p id="res-dayparts-error" class="error" role="alert">{{ text }}</p>
              }
            </fieldset>
          </section>

          <section class="card">
            <h2>{{ sections.renter }}</h2>
            <div class="form">
              <div class="field">
                <label for="res-name">{{ content.name }}</label>
                <input id="res-name" type="text" autocomplete="off" formControlName="name"
                  [attr.aria-invalid]="invalid('name') ? 'true' : null" [attr.aria-describedby]="invalid('name') ? 'res-name-error' : null" />
                @if (message('name'); as text) {
                  <p id="res-name-error" class="error" role="alert">{{ text }}</p>
                }
              </div>
              <div class="field">
                <label for="res-organisation">
                  {{ content.organisation }} <span class="optional">{{ content.optional }}</span>
                </label>
                <input id="res-organisation" type="text" autocomplete="off" formControlName="organisation"
                  [attr.aria-invalid]="invalid('organisation') ? 'true' : null" [attr.aria-describedby]="invalid('organisation') ? 'res-organisation-error' : null" />
                @if (message('organisation'); as text) {
                  <p id="res-organisation-error" class="error" role="alert">{{ text }}</p>
                }
              </div>
              <div class="field">
                <label for="res-email">{{ content.email }}</label>
                <input id="res-email" type="email" autocomplete="off" formControlName="email"
                  [attr.aria-invalid]="invalid('email') ? 'true' : null" [attr.aria-describedby]="invalid('email') ? 'res-email-error' : null" />
                @if (message('email'); as text) {
                  <p id="res-email-error" class="error" role="alert">{{ text }}</p>
                }
              </div>
              <div class="field">
                <label for="res-phone">
                  {{ content.phone }} <span class="optional">{{ content.optional }}</span>
                </label>
                <input id="res-phone" type="tel" autocomplete="off" formControlName="phone"
                  [attr.aria-invalid]="invalid('phone') ? 'true' : null" [attr.aria-describedby]="invalid('phone') ? 'res-phone-error' : null" />
                @if (message('phone'); as text) {
                  <p id="res-phone-error" class="error" role="alert">{{ text }}</p>
                }
              </div>
            </div>

            <div class="field">
              <label for="res-remarks">
                {{ content.remarks }} <span class="optional">{{ content.optional }}</span>
              </label>
              <textarea id="res-remarks" rows="3" formControlName="remarks"
                [attr.aria-invalid]="invalid('remarks') ? 'true' : null" [attr.aria-describedby]="invalid('remarks') ? 'res-remarks-error' : null"></textarea>
              @if (message('remarks'); as text) {
                <p id="res-remarks-error" class="error" role="alert">{{ text }}</p>
              }
            </div>
          </section>
        </div>

        <div class="detail-columns__side">
          <section class="card save">
            <h2>{{ content.save }}</h2>
            @if (mode() === 'add') {
              <div class="field">
                <label for="res-status">{{ content.startStatus }}</label>
                <select id="res-status" formControlName="status">
                  @for (item of startStatuses; track item.value) {
                    <option [value]="item.value">{{ item.label }}</option>
                  }
                </select>
              </div>
            }

            @if (replacementEmail(); as recipient) {
              @if (keyMailed()) {
                <p class="save__notice">Bij het opslaan wordt de oude sleutel ingetrokken en een nieuwe link gemaild naar {{ recipient }}.</p>
              } @else {
                <p class="save__notice">Bij het opslaan wordt de oude sleutel ingetrokken en een nieuwe aangemaakt. De link wordt pas gemaild naar {{ recipient }} zodra je de reservering afrondt.</p>
              }
            }

            @if (showSummary()) {
              <p class="error" role="alert">{{ content.problems }}</p>
            }

            <div class="actions">
              <button type="submit" class="btn" [attr.aria-disabled]="saving() ? 'true' : null">
                {{ saving() ? content.saving : content.save }}
              </button>
              <button type="button" class="btn btn--outline" (click)="cancelled.emit()">
                {{ content.cancel }}
              </button>
            </div>
          </section>
        </div>
      </div>
    </form>
  `,
})
export class ReservationForm implements OnInit, AfterViewInit {
  readonly mode = input.required<ReservationFormMode>();
  readonly initial = input<ReservationDetails | null>(null);
  readonly saving = input(false);
  readonly webKeyEdit = input(false);
  /** The new link goes out with the save only when the reservation is completed; before that a manager can preview it. */
  readonly keyMailed = input(true);
  readonly fieldErrors = input<Readonly<Record<string, readonly string[]>>>({});
  readonly now = input(new Date());
  /** The page adds the submission id, so a retry sends the same one. */
  readonly saved = output<Omit<NewReservation, 'submissionId'> | ReservationDetails>();
  readonly cancelled = output<void>();

  protected readonly content = reservationsPage.form;
  /** The titles of the cards, which the details of a reservation use too. */
  protected readonly sections = reservationsPage.panel;
  /**
   * The buildings that can be rented. A reservation made before the rates changed may still hold `beide` or `terrein`:
   * that building stays in the list while it is edited, so the form keeps validating.
   */
  protected readonly buildings = computed(() => {
    const options: { id: StoredBuilding; label: string }[] = rentalOptions.map((option) => ({
      id: option.id,
      label: option.label,
    }));
    const stored = this.initial()?.building;
    if (stored && !options.some((option) => option.id === stored)) {
      options.push({ id: stored, label: buildingLabels[stored] });
    }
    return options;
  });
  protected readonly groupTypes = bookingPage.groupTypes;
  protected readonly dayparts = dayparts;
  protected readonly maxGuests = this.content.maxGuests;
  protected readonly startStatuses = [
    { value: 'requested', label: this.content.startStatuses.requested },
    { value: 'approved', label: this.content.startStatuses.approved },
  ] as const;
  private readonly fb = inject(FormBuilder);
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');
  private readonly submitted = signal(false);
  /** The date a past date is allowed for: an edit may keep the date the reservation already has. */
  private keptDate = '';

  protected readonly form = this.fb.group({
    status: this.fb.nonNullable.control<'requested' | 'approved'>('requested'),
    name: ['', [Validators.required, notBlank, trimmedMaxLength(bookingLimits.name)]],
    organisation: ['', trimmedMaxLength(bookingLimits.organisation)],
    email: ['', [Validators.required, Validators.email]],
    phone: ['', trimmedMaxLength(bookingLimits.phone)],
    building: ['' as StoredBuilding | '', Validators.required],
    groupType: ['' as GroupType | '', Validators.required],
    date: ['', [Validators.required, (control: AbstractControl) => this.pastDate(control)]],
    dayparts: this.fb.group(
      Object.fromEntries(dayparts.map((part) => [part.id, this.fb.nonNullable.control(false)])) as Record<
        DaypartId,
        FormControl<boolean>
      >,
      { validators: atLeastOneDaypart },
    ),
    guests: [
      null as number | null,
      [Validators.required, Validators.min(1), Validators.max(reservationsPage.form.maxGuests)],
    ],
    remarks: ['', trimmedMaxLength(bookingLimits.remarks)],
  });

  protected readonly showSummary = computed(
    () => this.submitted() && (this.form.invalid || Object.keys(this.fieldErrors()).length > 0),
  );

  protected replacementEmail(): string | null {
    const initial = this.initial();
    if (!this.webKeyEdit() || !initial) return null;
    const value = this.form.getRawValue();
    if (value.building === 'terrein' || !value.email) return null;
    const selected = dayparts.filter((part) => value.dayparts[part.id]).map((part) => part.id);
    return value.building !== initial.building || value.date !== initial.date ||
      selected.join(',') !== initial.dayparts.join(',') || value.name?.trim() !== initial.name ||
      (value.organisation ?? '').trim() !== initial.organisation ||
      value.email.trim().toLowerCase() !== initial.email.toLowerCase()
      ? value.email.trim()
      : null;
  }

  ngOnInit(): void {
    const initial = this.initial();
    this.keptDate = initial?.date ?? '';
    if (initial) {
      this.form.patchValue({
        name: initial.name,
        organisation: initial.organisation,
        email: initial.email,
        phone: initial.phone,
        building: initial.building,
        groupType: initial.groupType,
        date: initial.date,
        guests: initial.guests,
        remarks: initial.remarks,
        dayparts: Object.fromEntries(dayparts.map((part) => [part.id, initial.dayparts.includes(part.id)])),
      });
    }
  }

  ngAfterViewInit(): void {
    this.heading()?.nativeElement.focus();
  }

  private pastDate(control: AbstractControl): ValidationErrors | null {
    const value = control.value as string;
    if (!value || value === this.keptDate) return null;
    return value < isoDay(this.now()) ? { pastDate: true } : null;
  }

  protected invalid(name: string): boolean {
    return this.message(name) !== '';
  }

  protected message(name: string): string {
    const api = this.fieldErrors()[name]?.[0];
    if (!this.submitted()) return '';
    const control = name === 'dayparts' ? this.form.controls.dayparts : this.form.get(name);
    const errors = control?.errors ?? {};
    if (errors['maxlength']) return tooLongMessage(errors['maxlength'].requiredLength);
    if (Object.keys(errors).length > 0) return this.content.errors[this.errorKey(name, errors)];
    return api ?? '';
  }

  private errorKey(name: string, errors: ValidationErrors): keyof typeof reservationsPage.form.errors {
    if (errors['pastDate']) return 'pastDate';
    if (errors['daypartGap']) return 'daypartsGap';
    return name as keyof typeof reservationsPage.form.errors;
  }

  protected submit(): void {
    this.submitted.set(true);
    if (this.saving() || this.form.invalid) return;
    const value = this.form.getRawValue();
    const details: ReservationDetails = {
      name: value.name!.trim(),
      organisation: (value.organisation ?? '').trim(),
      email: value.email!.trim(),
      phone: (value.phone ?? '').trim(),
      building: value.building as StoredBuilding,
      groupType: value.groupType as GroupType,
      date: value.date!,
      dayparts: dayparts.filter((part) => value.dayparts[part.id]).map((part) => part.id),
      guests: Number(value.guests),
      remarks: (value.remarks ?? '').trim(),
    };
    this.saved.emit(this.mode() === 'add' ? { ...details, status: value.status } : details);
  }
}
