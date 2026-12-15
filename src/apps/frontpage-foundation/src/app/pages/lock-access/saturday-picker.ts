import {
  afterNextRender,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { isSaturday } from '../../lock-access/access-request-category';
import { addDays, addMonths } from '../../lock-access/blocked-period';
import { formatDay } from '../../lock-access/period';
import { Icon } from '../../shared/icon/icon';

const monthName = new Intl.DateTimeFormat('nl-NL', {
  month: 'long',
  year: 'numeric',
  timeZone: 'UTC',
});

@Component({
  selector: 'app-saturday-picker',
  imports: [Icon],
  styleUrl: './saturday-picker.scss',
  template: `
    <button
      type="button"
      class="date"
      aria-haspopup="dialog"
      aria-labelledby="saturday-label saturday-value"
      [attr.aria-describedby]="invalid() ? 'saturday-rule start-error' : 'saturday-rule'"
      [attr.aria-invalid]="invalid()"
      [disabled]="disabled()"
      (click)="open()"
    >
      <span id="saturday-value">{{ value() ? formatDay(value(), true) : 'Kies een datum' }}</span>
      <app-icon name="calendar" [size]="20" />
    </button>
    <dialog #dialog aria-labelledby="saturday-title" aria-describedby="saturday-help">
      <div class="top">
        <h3 id="saturday-title">Datum kiezen</h3>
        <button type="button" aria-label="Sluiten" (click)="dialog.close()">
          <app-icon name="close" />
        </button>
      </div>
      <p id="saturday-help">Kies een zaterdag voor je draaidag.</p>
      <div class="month">
        <button
          type="button"
          aria-label="Vorige maand"
          [disabled]="month() <= min()"
          (click)="changeMonth(-1)"
        >
          <app-icon name="chevron-left" />
        </button>
        <strong aria-live="polite">{{ title() }}</strong>
        <button
          type="button"
          aria-label="Volgende maand"
          [disabled]="!month() || addMonths(month(), 1) > max()"
          (click)="changeMonth(1)"
        >
          <app-icon name="chevron-right" />
        </button>
      </div>
      <div class="week" aria-hidden="true">
        @for (day of weekdays; track day) {
          <span>{{ day }}</span>
        }
      </div>
      <div class="week" (keydown)="navigate($event)">
        @for (day of days(); track day.date) {
          <button
            type="button"
            class="day"
            [style.grid-column-start]="day.column"
            [disabled]="!day.available"
            [attr.aria-label]="formatDay(day.date, true)"
            [attr.aria-pressed]="pending() === day.date"
            [attr.data-date]="day.date"
            [tabIndex]="focused() === day.date ? 0 : -1"
            (click)="choose(day.date)"
          >
            {{ day.number }}
          </button>
        }
      </div>
      <button type="button" class="btn confirm" [disabled]="!pending()" (click)="confirm()">
        {{ pending() ? formatDay(pending()) + ' kiezen' : 'Datum kiezen' }}
      </button>
    </dialog>
  `,
})
export class SaturdayPicker {
  readonly value = input.required<string>();
  readonly min = input.required<string>();
  readonly max = input.required<string>();
  readonly invalid = input(false);
  readonly disabled = input(false);
  readonly picked = output<string>();
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly injector = inject(Injector);
  protected readonly month = signal('');
  protected readonly pending = signal('');
  protected readonly focused = signal('');
  protected readonly weekdays = ['ma', 'di', 'wo', 'do', 'vr', 'za', 'zo'];
  protected readonly formatDay = formatDay;
  protected readonly addMonths = addMonths;
  protected readonly title = computed(() =>
    this.month() ? monthName.format(new Date(this.month())) : '',
  );
  protected readonly days = computed(() => {
    const month = this.month();
    if (!month) return [];
    const offset = (new Date(month).getUTCDay() + 6) % 7;
    const length = Number(addDays(addMonths(month, 1), -1).slice(-2));
    return Array.from({ length }, (_, index) => {
      const date = addDays(month, index);
      return {
        date,
        number: index + 1,
        column: index === 0 ? offset + 1 : null,
        available: this.available(date),
      };
    });
  });

  private available(date: string): boolean {
    return date >= this.min() && date <= this.max() && isSaturday(date);
  }

  protected open(): void {
    const chosen = this.available(this.value()) ? this.value() : '';
    this.pending.set(chosen);
    const weekday = new Date(this.min()).getUTCDay();
    const first = chosen || addDays(this.min(), 6 - weekday);
    this.month.set(first.slice(0, 7) + '-01');
    this.dialog().nativeElement.showModal();
    this.focusDay(first);
  }

  protected changeMonth(offset: number): void {
    const next = addMonths(this.month(), offset);
    this.month.set(next);
    const first = this.days().find((day) => day.available);
    if (first) this.focusDay(first.date);
    else this.focused.set('');
  }

  protected navigate(event: KeyboardEvent): void {
    const date = (event.target as HTMLElement).dataset['date'];
    const direction = ['ArrowLeft', 'ArrowUp'].includes(event.key)
      ? -1
      : ['ArrowRight', 'ArrowDown'].includes(event.key)
        ? 1
        : 0;
    if (!date || direction === 0) return;
    event.preventDefault();
    const next = addDays(date, direction * 7);
    if (this.available(next)) {
      this.month.set(next.slice(0, 7) + '-01');
      this.focusDay(next);
    }
  }

  private focusDay(date: string): void {
    this.focused.set(date);
    afterNextRender(
      () =>
        this.dialog().nativeElement.querySelector<HTMLElement>(`[data-date="${date}"]`)?.focus(),
      { injector: this.injector },
    );
  }

  protected choose(date: string): void {
    this.focused.set(date);
    this.pending.set(date);
  }

  protected confirm(): void {
    if (!this.available(this.pending())) return;
    this.dialog().nativeElement.close();
    this.picked.emit(this.pending());
  }
}
