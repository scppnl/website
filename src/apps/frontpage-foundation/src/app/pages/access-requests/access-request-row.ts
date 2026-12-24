import { categoryLabel } from '../../lock-access/access-request-category';
import { Location } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AccessRequest } from '../../access-requests/access-request';
import { accessRequestLink } from '../../access-requests/access-request-links';
import { formatLength, formatPeriod } from '../../access-requests/access-request-format';
import { displayName, hasAllLocks } from '../../access-requests/access-request-queries';
import { accessRequestsPage } from '../../content/site-content';
import { Icon } from '../../shared/icon/icon';
import { FROM_LIST_STATE, openedFromList } from '../../shared/list-navigation';
import { AccessStatusBadge } from './access-status-badge';


/** One request in the list: a row of the table, shown as a card on a narrow screen. The name links to it, over the whole row. */
@Component({
  selector: 'tr[app-access-request-row]',
  imports: [RouterLink, Icon, AccessStatusBadge],
  styleUrl: './access-request-row.scss',
  host: { role: 'row', '[attr.data-id]': 'request().id' },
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
      <span class="row__sub">{{ request().name ? request().email : 'Naam niet gevonden' }}</span>
      @if (showStatus()) {
        <app-access-status-badge [status]="request().status" />
      }
    </td>
    <td role="cell" class="row__when">
      <span class="row__period">
        <app-icon name="calendar" [size]="18" [strokeWidth]="2" />
        {{ period() }}
      </span>
      <span class="row__meta">{{ meta() }}</span>
    </td>
    <td role="cell" class="row__locks">
      @for (lock of locks(); track lock) {
        <span class="lock">
          <app-icon name="lock" [size]="14" [strokeWidth]="2.2" />
          {{ lock }}
        </span>
      }
    </td>
    <td role="cell" class="row__why">
      <span class="row__category">{{ categoryLabel(request().category) }}</span>
      <span class="row__reason">{{ request().reason }}</span>
    </td>
    <td role="cell" class="row__attention">
      @if (reserved()) {
        <span class="row__reserved">
          <app-icon name="alert-circle" [size]="16" [strokeWidth]="2.2" />
          {{ reservedText }}
        </span>
      }
      @if (seriesSize() > 1) {
        <span class="row__series">
          <app-icon name="copy" [size]="16" [strokeWidth]="2.2" />
          {{ seriesText() }}
        </span>
      }
      @if (own()) {
        <span class="row__own">{{ ownTag }}</span>
      }
    </td>
  `,
})
export class AccessRequestRow {
  protected readonly categoryLabel = categoryLabel;
  readonly request = input.required<AccessRequest>();
  readonly selected = input(false);
  readonly seriesSize = input(1);
  readonly now = input.required<Date>();
  readonly own = input(false);
  /** Only the tab with every status says which status a request has. */
  readonly showStatus = input(false);
  protected readonly ownTag = accessRequestsPage.own.tag;
  protected readonly reservedText = accessRequestsPage.reserved.short;
  /** Switching between requests should not fill the browser history. */
  readonly replaceUrl = input(false);

  private readonly location = inject(Location);

  /** So the details can go back to the list instead of adding another entry. */
  protected linkState() {
    return this.replaceUrl() ? { fromList: openedFromList(this.location) } : FROM_LIST_STATE;
  }

  protected readonly reserved = computed(() => (this.request().reservedPeriods?.length ?? 0) > 0);
  protected readonly link = computed(() => accessRequestLink(this.request().id));
  protected readonly name = computed(() => displayName(this.request()));
  protected readonly seriesText = computed(() =>
    accessRequestsPage.series.replace('{count}', String(this.seriesSize())),
  );
  protected readonly period = computed(() =>
    formatPeriod(this.request().start, this.request().end),
  );
  protected readonly locks = computed(() =>
    hasAllLocks(this.request()) ? ['Alle sloten'] : this.request().locks,
  );
  protected readonly meta = computed(() => formatLength(this.request(), this.now()));
}
