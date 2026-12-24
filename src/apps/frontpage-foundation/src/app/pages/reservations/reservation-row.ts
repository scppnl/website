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
  groupLabel,
  renterName,
  timeLabel,
} from '../../reservations/reservation-format';
import { webKeyLabels } from '../../reservations/reservation-web-key';
import { reservationLink } from '../../reservations/reservation-links';
import { FROM_LIST_STATE, openedFromList } from '../../shared/list-navigation';
import { ReservationStatusBadge } from './reservation-status-badge';

/** One reservation in the list: a row of the table, shown as a card on a narrow screen. The name links to it, over the whole row. */
@Component({
  selector: 'tr[app-reservation-row]',
  imports: [RouterLink, Icon, ReservationStatusBadge],
  styleUrl: './reservation-row.scss',
  host: { role: 'row', '[attr.data-id]': 'reservation().id' },
  template: `
    <td role="cell" class="row__who">
      <a
        class="row__link row__name"
        [routerLink]="link()"
        [replaceUrl]="replaceUrl()"
        [state]="linkState()"
        [attr.aria-current]="selected() ? 'true' : null"
        >{{ name() }}</a
      >
      <span class="row__sub">{{ sub() }}</span>
      @if (showStatus()) {
        <app-reservation-status-badge [status]="reservation().status" />
      }
    </td>
    <td role="cell" class="row__when">
      <span class="row__period">
        <app-icon name="calendar" [size]="18" [strokeWidth]="2" />
        {{ date() }}
      </span>
      <span class="row__meta">{{ meta() }}</span>
    </td>
    <td role="cell" class="row__building">{{ building() }}</td>
    <td role="cell" class="row__group">
      <span class="row__guests">{{ guests() }}</span>
      <span class="row__grouptype">{{ group() }}</span>
    </td>
    <td role="cell" class="row__attention">
      @if (conflicted()) {
        <span class="row__conflict">
          <app-icon name="alert-circle" [size]="16" [strokeWidth]="2.2" />
          {{ conflictText }}
        </span>
      }
      @if (reservation().webKey; as key) {
        <span class="row__key">{{ keyLabels[key.status] }}</span>
      }
    </td>
  `,
})
export class ReservationRow {
  readonly reservation = input.required<Reservation>();
  readonly selected = input(false);
  /** Only the tab with every status says which status a reservation has. */
  readonly showStatus = input(false);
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
  protected readonly building = computed(() => buildingLabel(this.reservation().building));
  protected readonly guests = computed(
    () => `${this.reservation().guests} ${reservationsPage.panel.guests}`,
  );
  protected readonly group = computed(() => groupLabel(this.reservation().groupType));
}
