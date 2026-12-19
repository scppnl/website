import { Component, computed, input, output } from '@angular/core';
import { Icon } from '../../shared/icon/icon';
import { reservationsPage } from '../../content/site-content';
import { Reservation } from '../../reservations/reservation';
import {
  buildingLabel,
  daypartNames,
  dateLabel,
  renterName,
  timeLabel,
} from '../../reservations/reservation-format';
import { webKeyLabels } from '../../reservations/reservation-web-key';
import { ReservationStatusBadge } from './reservation-status-badge';

/** One reservation in the list. A button: the page shows which one is open. */
@Component({
  selector: 'app-reservation-row',
  imports: [Icon, ReservationStatusBadge],
  styleUrl: './reservation-row.scss',
  template: `
    <button
      type="button"
      class="row"
      [attr.aria-current]="selected() ? 'true' : null"
      (click)="opened.emit()"
    >
      <span class="row__who">
        <span class="row__name">{{ name() }}</span>
        <span class="row__sub">{{ sub() }}</span>
      </span>
      <span class="row__when">
        <span class="row__date">
          <app-icon name="calendar" [size]="18" [strokeWidth]="2" />
          {{ date() }}
        </span>
        <span class="row__meta">{{ meta() }}</span>
      </span>
      <app-reservation-status-badge [status]="reservation().status" />
      <span class="row__foot">
        {{ foot() }}
        @if (reservation().webKey; as key) {
          <span> · {{ keyLabels[key.status] }}</span>
        }
        @if (conflicted()) {
          <span class="row__conflict">
            <app-icon name="alert-circle" [size]="16" [strokeWidth]="2.2" />
            {{ conflictText }}
          </span>
        }
      </span>
    </button>
  `,
})
export class ReservationRow {
  readonly reservation = input.required<Reservation>();
  readonly selected = input(false);
  readonly opened = output<void>();

  protected readonly keyLabels = webKeyLabels;
  protected readonly conflictText = reservationsPage.conflicts.short;
  protected readonly conflicted = computed(
    () => (this.reservation().accessConflicts?.length ?? 0) > 0,
  );
  protected readonly name = computed(() => renterName(this.reservation()));
  protected readonly sub = computed(() => {
    const { organisation, email } = this.reservation().renter;
    return organisation || email;
  });
  protected readonly date = computed(() => dateLabel(this.reservation().date));
  protected readonly meta = computed(
    () =>
      `${daypartNames(this.reservation().dayparts)} · ${timeLabel(this.reservation().dayparts)}`,
  );
  protected readonly foot = computed(
    () => `${buildingLabel(this.reservation().building)} · ${this.reservation().guests} personen`,
  );
}
