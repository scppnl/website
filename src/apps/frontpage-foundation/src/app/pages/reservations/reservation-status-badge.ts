import { Component, computed, input } from '@angular/core';
import { Icon, IconName } from '../../shared/icon/icon';
import { ReservationStatus } from '../../reservations/reservation';
import { statusLabel } from '../../reservations/reservation-format';

const ICONS: Record<ReservationStatus, IconName> = {
  requested: 'clock',
  approved: 'check',
  completed: 'check',
  rejected: 'close',
  cancelled: 'close',
};

/** The status as a coloured label. The icon repeats the word, so colour is never the only cue. */
@Component({
  selector: 'app-reservation-status-badge',
  imports: [Icon],
  host: { '[class]': '"badge badge--" + status()' },
  styles: `
    :host {
      display: inline-flex;
      align-items: center;
      gap: 0.375rem;
      flex: none;
      padding: 0.1875rem 0.75rem 0.1875rem 0.5625rem;
      border-radius: 999px;
      font-size: 0.875rem;
      font-weight: 700;
      line-height: 1.4;
    }
    :host(.badge--requested) {
      background: var(--color-pending-bg);
      color: var(--color-pending);
    }
    :host(.badge--approved) {
      background: var(--color-approved-bg);
      color: var(--color-primary-dark);
    }
    :host(.badge--completed) {
      background: var(--color-primary);
      color: #fff;
    }
    :host(.badge--rejected) {
      background: var(--color-rejected-bg);
      color: var(--color-rejected);
    }
    :host(.badge--cancelled) {
      background: var(--color-tint);
      color: var(--color-muted);
    }
  `,
  template: `<app-icon [name]="icon()" [size]="15" [strokeWidth]="2.4" />{{ label() }}`,
})
export class ReservationStatusBadge {
  readonly status = input.required<ReservationStatus>();
  protected readonly icon = computed(() => ICONS[this.status()]);
  protected readonly label = computed(() => statusLabel(this.status()));
}
