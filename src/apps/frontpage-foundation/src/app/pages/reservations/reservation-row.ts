import { Location } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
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
import { reservationLink } from '../../reservations/reservation-links';
import { FROM_LIST_STATE, openedFromList } from '../../shared/list-navigation';
import { ReservationStatusBadge } from './reservation-status-badge';

@Component({
  selector: 'app-reservation-row',
  imports: [RouterLink, Icon, ReservationStatusBadge],
  styleUrl: './reservation-row.scss',
  host: { '[attr.data-id]': 'reservation().id' },
  template: `
    <a
      class="row"
      [routerLink]="link()"
      [replaceUrl]="replaceUrl()"
      [state]="linkState()"
      [attr.aria-current]="selected() ? 'true' : null"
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
    </a>
  `,
})
export class ReservationRow {
  readonly reservation = input.required<Reservation>();
  readonly selected = input(false);
  /** Switching between reservations should not fill the browser history. */
  readonly replaceUrl = input(false);

  private readonly location = inject(Location);

  /** So the details can go back to the list instead of adding another entry. */
  protected linkState() {
    return this.replaceUrl() ? { fromList: openedFromList(this.location) } : FROM_LIST_STATE;
  }

  protected readonly link = computed(() => reservationLink(this.reservation().id));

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
