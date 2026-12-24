import {
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
  viewChild,
  ElementRef,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { formatPeriod } from '../../access-requests/access-request-format';
import { accessRequestLink } from '../../access-requests/access-request-links';
import { formatLongDate, parseIsoDate } from '../../booking/price';
import { reservationsPage } from '../../content/site-content';
import {
  AccessConflict,
  Reservation,
  ReservationStatus,
  StatusChange,
} from '../../reservations/reservation';
import {
  buildingLabel,
  daypartNames,
  groupLabel,
  historyLine,
  mailLabel,
  momentLabel,
  statusLabel,
  timeLabel,
} from '../../reservations/reservation-format';
import {
  forwardTargets,
  holdsDayparts,
  mailFailed,
  undoTarget,
} from '../../reservations/reservation-rules';
import { Icon } from '../../shared/icon/icon';
import { ReservationKey } from './reservation-key';
import { ReservationWebKey } from '../../reservations/reservation-web-key';
import { ReservationStatusBadge } from './reservation-status-badge';

@Component({
  selector: 'app-reservation-panel',
  imports: [ReactiveFormsModule, RouterLink, Icon, ReservationStatusBadge, ReservationKey],
  styleUrl: './reservation-panel.scss',
  template: `
    <section class="panel" aria-labelledby="reservation-title">
      <div class="panel__head">
        <p class="eyebrow">{{ source() }}</p>
        <app-reservation-status-badge [status]="reservation().status" />
      </div>
      <h1 id="reservation-title" #title tabindex="-1">{{ reservation().renter.name }}</h1>
      <p class="panel__when">{{ longDate() }} · {{ times() }}</p>

      @if (reservation().accessConflicts; as conflicts) {
        <div class="conflicts" role="note">
          <p class="conflicts__title">
            <app-icon name="alert-circle" [size]="18" [strokeWidth]="2.2" />
            {{ content.conflicts.title }}
          </p>
          <p>{{ content.conflicts.text }}</p>
          <ul class="conflicts__list">
            @for (conflict of conflicts; track conflict.requestId) {
              <li>
                {{ period(conflict) }} · {{ content.conflicts.status[conflict.status] }}
                @if (canOpenAccessRequests()) {
                  ·
                  <a [routerLink]="accessRequestLink(conflict.requestId)">{{
                    content.conflicts.open
                  }}</a>
                }
              </li>
            }
          </ul>
        </div>
      }
      @if (reservation().accessConflictsUnavailable) {
        <p class="panel__note conflicts-unavailable" role="note">
          {{ content.conflicts.unavailable }}
        </p>
      }

      <h3>{{ content.panel.rental }}</h3>
      <dl class="facts">
        <div>
          <dt>{{ content.panel.building }}</dt>
          <dd>{{ building() }}</dd>
        </div>
        <div>
          <dt>{{ content.panel.group }}</dt>
          <dd>{{ group() }}</dd>
        </div>
        <div>
          <dt>Dagdelen</dt>
          <dd>{{ dayparts() }}</dd>
        </div>
        <div>
          <dt>Gasten</dt>
          <dd>{{ reservation().guests }} {{ content.panel.guests }}</dd>
        </div>
      </dl>
      <p class="panel__note">{{ holds() ? content.panel.holds : content.panel.holdsNothing }}</p>

      @if (webKey() ?? reservation().webKey; as key) {
        <app-reservation-key
          [key]="key"
          [renterEmail]="reservation().renter.email"
          [reservationStatus]="reservation().status"
          [disabled]="saving() || blocked()"
          (requested)="webKeyRequested.emit($event)"
        />
      }

      <h3>{{ content.panel.renter }}</h3>
      <dl class="facts">
        @if (reservation().renter.organisation) {
          <div>
            <dt>{{ content.panel.organisation }}</dt>
            <dd>{{ reservation().renter.organisation }}</dd>
          </div>
        }
        <div>
          <dt>{{ content.panel.email }}</dt>
          <dd>
            <a [href]="'mailto:' + reservation().renter.email">{{ reservation().renter.email }}</a>
          </dd>
        </div>
        @if (reservation().renter.phone) {
          <div>
            <dt>{{ content.panel.phone }}</dt>
            <dd>
              <a [href]="'tel:' + reservation().renter.phone">{{ reservation().renter.phone }}</a>
            </dd>
          </div>
        }
        <div>
          <dt>{{ content.panel.submitted }}</dt>
          <dd>{{ submitted() }}</dd>
        </div>
      </dl>

      <h3>{{ content.panel.remarks }}</h3>
      <p class="panel__remarks">{{ reservation().remarks || content.panel.noRemarks }}</p>

      <div class="panel__edit">
        <button type="button" class="btn btn--outline" [disabled]="saving()" (click)="edit.emit()">
          {{ content.panel.edit }}
        </button>
      </div>

      <h3>{{ content.status.legend }}</h3>
      @if (target(); as chosen) {
        <form class="status" [formGroup]="form" (ngSubmit)="submit(chosen)" novalidate>
          <p class="status__target">
            {{ content.status.legend }}: <strong>{{ label(chosen) }}</strong>
          </p>
          @if (holdChange(chosen)) {
            <p class="hint">{{ content.status.holdNote }}</p>
          }
          <div class="field">
            <label for="status-comment">
              {{ content.status.comment }}
              <span class="optional">{{ content.status.optional }}</span>
            </label>
            <p id="status-comment-hint" class="hint">{{ content.status.commentHint }}</p>
            <textarea
              id="status-comment"
              rows="4"
              formControlName="comment"
              [attr.aria-invalid]="commentTooLong() ? 'true' : null"
              aria-describedby="status-comment-hint status-comment-count"
            ></textarea>
            <p id="status-comment-count" class="hint count" [class.count--over]="commentTooLong()">
              {{ countText() }}
            </p>
          </div>
          @if (automaticKeyMail(chosen)) {
            <p class="hint">Rond de reservering af zodra de huurovereenkomst is ondertekend en de huur volledig is betaald. De digitale sleutel wordt automatisch gemaild naar {{ reservation().renter.email }}.</p>
          } @else {
            <label class="check">
              <input type="checkbox" formControlName="notify" aria-describedby="status-mail-note" />
              <span>{{ content.status.notify }}</span>
            </label>
            <p id="status-mail-note" class="hint status__mail">
              {{ form.controls.notify.value ? content.status.notifyHint : content.status.notifyNone }}
            </p>
          }
          @if (keyOnApproval(chosen)) {
            <p class="status__keyhint">
              <svg
                aria-hidden="true"
                width="18"
                height="18"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-width="2.2"
                stroke-linecap="round"
                stroke-linejoin="round"
              >
                <circle cx="8" cy="15" r="4" />
                <path d="m10.8 12.2 8.7-8.7" />
                <path d="m17 6 2 2" />
                <path d="m15 8 2 2" />
              </svg>
              <span>Bij goedkeuren wordt de digitale sleutel aangemaakt. Je kunt de link daarna bekijken; de huurder krijgt hem pas als je de reservering afrondt.</span>
            </p>
          }
          @if (blocked()) {
            <p class="hint">{{ content.errors.blocked }}</p>
          }
          <div class="status__actions">
            <button
              type="submit"
              class="btn status__submit"
              [attr.aria-disabled]="saving() || blocked() ? 'true' : null"
            >
              {{ saving() ? content.status.saving : content.status.save }}
            </button>
            <button type="button" class="btn btn--outline" (click)="close()">
              {{ content.status.cancel }}
            </button>
          </div>
        </form>
      } @else {
        <div class="actions">
          @for (next of forward(); track next) {
            <button
              type="button"
              class="btn"
              [class.btn--danger]="next === 'rejected' || next === 'cancelled'"
              [disabled]="saving() || blocked()"
              (click)="choose(next)"
            >
              {{ content.actions[next] }}
            </button>
          }
          @if (undo(); as previous) {
            <button
              type="button"
              class="btn btn--outline"
              [disabled]="saving() || blocked()"
              (click)="choose(previous)"
            >
              {{ content.status.undoLabel }}
            </button>
          }
        </div>
        @if (forward().length === 0 && !undo()) {
          <p class="panel__note">{{ content.panel.noActions }}</p>
        }
        @if (undo(); as previous) {
          <p class="panel__note">
            {{ content.status.undoNote.replace('{status}', label(previous).toLowerCase()) }}
          </p>
        }
        @if (mailProblem()) {
          <div class="mailfail" role="status">
            <span>{{ content.status.retryMailNote }}</span>
            <button
              type="button"
              class="btn btn--outline"
              [disabled]="saving() || blocked()"
              (click)="retryMail.emit()"
            >
              {{ content.status.retryMail }}
            </button>
          </div>
        }
      }

      <h3>{{ content.panel.history }}</h3>
      <ol class="history">
        @for (entry of history(); track $index) {
          <li>
            <span class="history__what">{{ entry.line }}</span>
            <span class="history__when">{{ entry.when }}</span>
            @if (entry.comment) {
              <span class="history__comment">“{{ entry.comment }}”</span>
            }
            @if (entry.mail) {
              <span class="history__mail">{{ entry.mail }}</span>
            }
          </li>
        }
      </ol>
    </section>
  `,
})
export class ReservationPanel {
  readonly reservation = input.required<Reservation>();
  readonly saving = input(false);
  readonly blocked = input(false);
  /** The manager may also manage access requests, so a conflict links to the request. */
  readonly canOpenAccessRequests = input(false);
  readonly changed = output<StatusChange>();
  readonly retryMail = output<void>();
  readonly webKey = input<ReservationWebKey>();
  readonly webKeyRequested = output<boolean>();
  readonly edit = output<void>();

  private readonly title = viewChild<ElementRef<HTMLElement>>('title');

  /** Called by the page, which decides whether something else should have the focus. */
  focusTitle(): void {
    this.title()?.nativeElement.focus();
  }

  protected readonly content = reservationsPage;
  private readonly fb = inject(FormBuilder);
  protected readonly target = signal<ReservationStatus | null>(null);
  protected readonly form = this.fb.nonNullable.group({
    comment: ['', Validators.maxLength(reservationsPage.status.max)],
    notify: [true],
  });
  private readonly commentText = signal('');

  protected readonly accessRequestLink = accessRequestLink;
  protected readonly period = (conflict: AccessConflict) =>
    formatPeriod(conflict.start, conflict.end);
  protected readonly source = computed(() => this.content.sources[this.reservation().source]);
  protected readonly longDate = computed(() => {
    const date = parseIsoDate(this.reservation().date);
    return date ? formatLongDate(date) : this.reservation().date;
  });
  protected readonly times = computed(() => timeLabel(this.reservation().dayparts));
  protected readonly building = computed(() => buildingLabel(this.reservation().building));
  protected readonly group = computed(() => groupLabel(this.reservation().groupType));
  protected readonly dayparts = computed(() => daypartNames(this.reservation().dayparts));
  protected readonly holds = computed(() => holdsDayparts(this.reservation().status));
  protected readonly submitted = computed(() => momentLabel(this.reservation().submittedAt));
  protected readonly forward = computed(() => forwardTargets(this.reservation().status));
  protected readonly undo = computed(() => undoTarget(this.reservation()));
  protected readonly mailProblem = computed(() => mailFailed(this.reservation()));
  protected readonly history = computed(() =>
    this.reservation().history.map((entry) => ({
      line: historyLine(entry),
      when: momentLabel(entry.at),
      comment: entry.comment ?? '',
      mail: mailLabel(entry),
    })),
  );
  private readonly identity = computed(() => `${this.reservation().id}|${this.reservation().revision}`);
  protected readonly commentTooLong = computed(
    () => this.commentText().length > this.content.status.max,
  );

  constructor() {
    this.form.controls.comment.valueChanges.subscribe((value) => this.commentText.set(value));
    // Another reservation, or the same one after a change: nothing that was typed belongs to it any more.
    // Compared as a string, so a refreshed copy of the same revision does not close the form.
    effect(() => {
      void this.identity();
      untracked(() => this.close());
    });
  }

  protected automaticKeyMail(status: ReservationStatus): boolean {
    const reservation = this.reservation();
    return status === 'completed' && !!reservation.webKey?.enabled &&
      reservation.building !== 'terrein' && reservation.webKey?.status !== 'expired';
  }

  /** The key is made on approval, so a manager can look at it; the renter gets it when the reservation is completed. */
  protected keyOnApproval(status: ReservationStatus): boolean {
    const reservation = this.reservation();
    return status === 'approved' && !!reservation.webKey?.enabled &&
      reservation.building !== 'terrein' && reservation.webKey?.status !== 'expired';
  }

  protected label(status: ReservationStatus): string {
    return statusLabel(status);
  }

  protected holdChange(status: ReservationStatus): boolean {
    return holdsDayparts(status) && !holdsDayparts(this.reservation().status);
  }

  protected countText(): string {
    return this.content.status.count
      .replace('{count}', String(this.commentText().length))
      .replace('{max}', String(this.content.status.max));
  }

  protected choose(status: ReservationStatus): void {
    this.form.reset({ comment: '', notify: true });
    this.commentText.set('');
    this.target.set(status);
  }

  protected close(): void {
    this.target.set(null);
  }

  protected submit(status: ReservationStatus): void {
    if (this.saving() || this.blocked() || this.commentTooLong()) return;
    const { comment, notify } = this.form.getRawValue();
    this.changed.emit({ status, comment, notify });
  }
}
