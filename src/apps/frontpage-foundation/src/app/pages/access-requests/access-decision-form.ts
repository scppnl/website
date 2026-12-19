import { categoryLabel } from '../../lock-access/access-request-category';
import {
  afterNextRender,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  input,
  output,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
} from '@angular/forms';
import { map } from 'rxjs';
import {
  AccessDecisionDraft,
  AccessOutcome,
  AccessRequest,
  MAX_COMMENT_LENGTH,
} from '../../access-requests/access-request';
import { formatPeriod } from '../../access-requests/access-request-format';
import {
  displayName,
  firstName,
  hasAllLocks,
  SeriesMember,
} from '../../access-requests/access-request-queries';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { returnQuery } from '../../auth/return-paths';
import { signInUrl } from '../../auth/sign-in-url';
import { accessRequestPath } from '../../access-requests/access-request-links';
import { accessRequestsPage } from '../../content/site-content';
import { Icon } from '../../shared/icon/icon';

export const CHOOSE_OUTCOME_ERROR = 'Kies eerst of je de aanvraag goedkeurt of afwijst.';
export const COMMENT_REQUIRED_ERROR = 'Geef een toelichting bij een afwijzing.';

/** The explanation is longer than the API accepts: said beside it, with how much has to go. */
export function commentTooLongError(length: number): string {
  const over = length - MAX_COMMENT_LENGTH;
  return over > 0
    ? `De toelichting is ${over} ${over === 1 ? 'teken' : 'tekens'} te lang: maak hem korter dan ${MAX_COMMENT_LENGTH} tekens.`
    : `De toelichting is te lang: maak hem korter dan ${MAX_COMMENT_LENGTH} tekens.`;
}

/** Without the e-mail nothing delivers the comment, so the manager has to pass it on. */
const NOT_SEEN_HINT =
  'De aanvrager ziet dit niet vanzelf: geef het door als je het besluit laat weten.';
const SEEN_HINT = 'De aanvrager krijgt dit in de e-mail.';

/**
 * Why the decision could not be saved, while the form stays as it is. `comment`: the API refused the
 * explanation, which is shown beside it and not as a failure to save.
 */
export type DecisionError =
  | 'unavailable'
  | 'session-expired'
  | 'forbidden'
  | 'comment'
  | 'bold-user-not-found'
  | 'bold-user-ambiguous'
  | 'bold-user-changed'
  | 'period-not-supported'
  | 'bold-unavailable';

/**
 * What "Ongedaan maken" opens the form with: the opposite of the decision that was just saved, to check and save.
 * Nothing is saved until the manager does.
 */
export interface ReversalPrefill {
  readonly outcome: AccessOutcome;
  readonly comment: string;
  /** Whether the decision that is taken back was mailed, which the mail checkbox follows. */
  readonly notify: boolean;
  /** Taking back an approval records a rejection: the request does not go back to open. */
  readonly recordsRejection: boolean;
  /** The other requests of the series that was decided: taken back as well while the box is ticked. */
  readonly others: readonly SeriesMember[];
}

interface DecisionFormValue {
  readonly outcome: AccessOutcome | '';
  readonly comment: string;
  readonly notify: boolean;
}

/** Whether the explanation is longer than the API accepts, which counts it trimmed, as it is sent. */
export function commentTooLong(comment: string): boolean {
  return comment.trim().length > MAX_COMMENT_LENGTH;
}

/**
 * What is still wrong before a decision can be saved. A rejection needs an explanation, and an
 * explanation has a maximum length.
 */
export function decisionProblem(
  value: DecisionFormValue,
): 'outcome' | 'comment' | 'comment-length' | null {
  if (!value.outcome) return 'outcome';
  if (commentTooLong(value.comment)) return 'comment-length';
  if (value.outcome === 'rejected' && !value.comment.trim()) return 'comment';
  return null;
}

function decisionRules(group: AbstractControl): ValidationErrors | null {
  const problem = decisionProblem(group.getRawValue() as DecisionFormValue);
  return problem ? { [problem]: true } : null;
}

/** Approve or reject one request, and optionally the rest of the person's open requests. */
@Component({
  selector: 'app-access-decision-form',
  imports: [ReactiveFormsModule, Icon],
  styleUrl: './access-decision-form.scss',
  template: `
    <form class="decision" [formGroup]="form" (ngSubmit)="submit()" novalidate>
      @if (reversal(); as taken) {
        <div #noteElement id="decision-reversal" class="reversal" tabindex="-1">
          <strong>{{ reversalText.title }}</strong>
          {{ reversalNote() }}
          @if (taken.recordsRejection && outcome() === 'rejected') {
            <span class="reversal__warning">{{ reversalText.recordsRejection }}</span>
          }
        </div>
      }

      <fieldset class="decision__outcome">
        <legend>Besluit</legend>
        <div class="decision__choices">
          <button
            type="button"
            class="choice choice--approved"
            [attr.aria-pressed]="outcome() === 'approved'"
            (click)="choose('approved')"
          >
            <app-icon name="check" [size]="20" [strokeWidth]="2.6" />
            Goedkeuren
          </button>
          <button
            type="button"
            class="choice choice--rejected"
            [attr.aria-pressed]="outcome() === 'rejected'"
            (click)="choose('rejected')"
          >
            <app-icon name="close" [size]="20" [strokeWidth]="2.6" />
            Afwijzen
          </button>
        </div>
      </fieldset>

      <div class="field">
        <label for="decision-comment">
          Toelichting voor de aanvrager
          @if (commentTag()) {
            <span class="optional">{{ commentTag() }}</span>
          }
        </label>
        <p id="decision-comment-hint" class="hint">{{ commentHint() }}</p>
        <textarea
          #comment
          id="decision-comment"
          rows="4"
          formControlName="comment"
          [attr.aria-invalid]="!!commentError()"
          [attr.aria-describedby]="
            commentError()
              ? 'decision-comment-hint decision-comment-count decision-comment-error'
              : 'decision-comment-hint decision-comment-count'
          "
        ></textarea>
        <p
          id="decision-comment-count"
          class="hint count"
          [class.count--over]="commentLength() > maxComment"
        >
          {{ commentLength() }} van maximaal {{ maxComment }} tekens
        </p>
        @if (commentError(); as message) {
          <p id="decision-comment-error" class="error" role="alert">
            <app-icon name="alert-circle" [size]="18" [strokeWidth]="2.2" />
            {{ message }}
          </p>
        }
      </div>

      @if (members().length > 0) {
        <div class="series">
          <label class="check">
            <input type="checkbox" formControlName="applyAll" />
            <span>{{ siblingsLabel() }}</span>
          </label>
          <ul>
            @for (member of members(); track member.request.id) {
              <li class="series__item">
                <span
                  >{{ period(member.request) }} · {{ categoryLabel(member.request.category) }} ·
                  {{ member.request.reason }}</span
                >
                <span class="series__locks">
                  <app-icon name="lock" [size]="14" [strokeWidth]="2.2" />
                  {{ locks(member.request) }}
                </span>
                @for (overlap of member.overlaps; track overlap.request.id) {
                  <span class="series__overlap">
                    <app-icon name="users" [size]="16" [strokeWidth]="2" />
                    <span
                      >Ook toegang: <strong>{{ name(overlap.request) }}</strong> ·
                      {{ period(overlap.request) }} · {{ overlap.locks.join(', ') }}</span
                    >
                  </span>
                }
              </li>
            }
          </ul>
        </div>
      }

      <div class="mail">
        <label class="check check--plain">
          <input type="checkbox" formControlName="notify" aria-describedby="decision-mail-note" />
          <span>Stuur {{ first() }} een e-mail met het besluit en de toelichting</span>
        </label>
        <p id="decision-mail-note" class="hint">{{ mailNote() }}</p>
      </div>

      @if (shownProblem() === 'outcome') {
        <p class="error" role="alert">
          <app-icon name="alert-circle" [size]="18" [strokeWidth]="2.2" />
          {{ chooseOutcomeError }}
        </p>
      }

      @if (error(); as problem) {
        @if (problem !== 'comment') {
          <p class="alert alert--error decision__alert" role="alert">
            @switch (problem) {
              @case ('session-expired') {
                {{ errors.sessionExpired }}
                @if (signInHref(); as href) {
                  <a [href]="href" target="_blank" rel="noopener">{{ errors.signInAgain }}</a>
                }
              }
              @case ('forbidden') {
                {{ errors.forbidden }}
              }
              @case ('bold-user-not-found') {
                {{ errors.boldUserNotFound }}
              }
              @case ('bold-user-ambiguous') {
                {{ errors.boldUserAmbiguous }}
              }
              @case ('bold-user-changed') {
                {{ errors.boldUserChanged }}
              }
              @case ('period-not-supported') {
                {{ errors.periodNotSupported }}
              }
              @case ('bold-unavailable') {
                {{ errors.boldUnavailable }}
              }
              @default {
                {{ errors.unavailable }}
              }
            }
          </p>
        }
      }

      @if (blocked()) {
        <p id="decision-blocked" class="hint">{{ errors.blocked }}</p>
      }

      <div class="decision__actions">
        <button
          type="submit"
          class="btn decision__submit"
          [class.decision__submit--rejected]="outcome() === 'rejected'"
          [attr.aria-disabled]="saving() || blocked()"
          [attr.aria-describedby]="blocked() ? 'decision-blocked' : null"
        >
          {{ submitLabel() }}
        </button>
        @if (reconsidering()) {
          <button
            type="button"
            class="btn btn--outline"
            [attr.aria-disabled]="saving()"
            (click)="cancel()"
          >
            Annuleren
          </button>
        }
      </div>
      <p class="hint">Het besluit, de toelichting en je naam worden bij de aanvraag opgeslagen.</p>
    </form>
  `,
})
export class AccessDecisionForm {
  protected readonly categoryLabel = categoryLabel;
  readonly request = input.required<AccessRequest>();
  /** The person's other open requests, which the decision can be applied to as well. */
  readonly siblings = input<readonly SeriesMember[]>([]);
  /** Changing a decision that was already made. */
  readonly reconsidering = input(false);
  /** Taking back the decision that was just saved: the form starts on its opposite. */
  readonly reversal = input<ReversalPrefill | null>(null);
  /** The decision is being sent. */
  readonly saving = input(false);
  /** Why the last attempt to save failed. */
  readonly error = input<DecisionError | null>(null);
  /** The list on screen may be out of date, so nothing is saved until it was read again. */
  readonly blocked = input(false);

  readonly decided = output<AccessDecisionDraft>();
  readonly cancelled = output<void>();

  protected readonly chooseOutcomeError = CHOOSE_OUTCOME_ERROR;
  protected readonly maxComment = MAX_COMMENT_LENGTH;
  protected readonly errors = accessRequestsPage.errors;
  protected readonly reversalText = accessRequestsPage.reversal;
  private readonly authApiBaseUrl = inject(AUTH_API_BASE_URL);
  /**
   * Opens in a new tab, so the filled-in form stays. Signing in again leads back to this request (or to the list, for an id the auth API
   * would not accept). `null` while no auth API is configured.
   */
  protected readonly signInHref = computed(() =>
    signInUrl(this.authApiBaseUrl, {
      returnTo:
        returnQuery(accessRequestPath(this.request().id)).return ?? '/beheer/toegangsaanvragen',
    }),
  );
  protected readonly period = (request: AccessRequest) => formatPeriod(request.start, request.end);
  protected readonly name = displayName;
  protected readonly locks = (request: AccessRequest) =>
    hasAllLocks(request) ? 'Alle sloten' : request.locks.join(', ');

  private readonly fb = inject(NonNullableFormBuilder);
  private readonly commentField = viewChild<ElementRef<HTMLTextAreaElement>>('comment');
  private readonly noteField = viewChild<ElementRef<HTMLElement>>('noteElement');

  protected readonly form = this.fb.group(
    {
      outcome: ['' as AccessOutcome | ''],
      comment: [''],
      applyAll: [false],
      // The request page promises the requester an e-mail, so it is on unless the manager turns it off.
      notify: [true],
    },
    { validators: decisionRules },
  );

  private readonly value = toSignal(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    {
      initialValue: this.form.getRawValue(),
    },
  );
  /** Problems only show once the admin tried to save, and go away again as soon as they edit. */
  private readonly attempted = signal(false);

  /** The requests the decision can be applied to as well: the open ones, or the series that is taken back. */
  protected readonly members = computed<readonly SeriesMember[]>(() => {
    const taken = this.reversal();
    if (taken) return taken.others;
    return this.reconsidering() ? [] : this.siblings();
  });
  protected readonly outcome = computed(() => this.value().outcome);
  protected readonly first = computed(() => firstName(this.request()));
  protected readonly shownProblem = computed(() =>
    this.attempted() ? decisionProblem(this.value()) : null,
  );

  protected readonly commentLength = computed(() => this.value().comment.trim().length);
  /**
   * A comment that is too long is shown as soon as it is typed, because only the person typing can
   * shorten it. The API refusing the comment (`error`) shows the same. A missing explanation waits
   * until the manager tried to save.
   */
  protected readonly commentError = computed(() => {
    if (commentTooLong(this.value().comment) || this.error() === 'comment') {
      return commentTooLongError(this.commentLength());
    }
    return this.shownProblem() === 'comment' ? COMMENT_REQUIRED_ERROR : null;
  });

  protected readonly commentTag = computed(() =>
    this.outcome() === 'rejected'
      ? '(verplicht)'
      : this.outcome() === 'approved'
        ? '(optioneel)'
        : '',
  );
  protected readonly commentHint = computed(() => {
    const seen = this.value().notify ? SEEN_HINT : NOT_SEEN_HINT;
    switch (this.outcome()) {
      case 'rejected':
        return `Leg uit waarom, en wat de aanvrager wel kan doen. ${seen}`;
      case 'approved':
        return `Bijvoorbeeld afspraken over afsluiten of de verwarming. ${seen}`;
      default:
        return `Verplicht bij afwijzen. ${seen}`;
    }
  });
  protected readonly mailNote = computed(() => {
    const count = 1 + (this.value().applyAll ? this.members().length : 0);
    return this.value().notify
      ? count > 1
        ? `${this.first()} krijgt per aanvraag een e-mail: ${count} in totaal.`
        : `${this.first()} krijgt direct een e-mail. Wordt die niet verstuurd, dan zie je dat hierna.`
      : `Er wordt geen e-mail verstuurd. Laat ${this.first()} het besluit zelf weten.`;
  });

  protected readonly siblingsLabel = computed(() => {
    const count = this.members().length;
    const kind = this.reversal() ? '' : 'openstaande ';
    const others = count === 1 ? `andere ${kind}aanvraag` : `${count} andere ${kind}aanvragen`;
    const verb =
      this.outcome() === 'rejected'
        ? 'afwijzen'
        : this.outcome() === 'approved'
          ? 'goedkeuren'
          : 'toepassen';
    return `Ook de ${others} van ${this.first()} ${verb}`;
  });

  protected readonly submitLabel = computed(() => {
    if (this.saving()) return 'Bezig met opslaan…';
    const { outcome, applyAll } = this.value();
    if (!outcome) return 'Besluit opslaan';
    const count = 1 + (applyAll ? this.members().length : 0);
    const verb = outcome === 'approved' ? 'Goedkeuren' : 'Afwijzen';
    return `${verb}${count > 1 ? ` (${count})` : ''} en opslaan`;
  });

  constructor() {
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.attempted.set(false));

    // A fresh form for every request, and the earlier decision filled in when it is reconsidered.
    // Taking a decision back starts from its opposite instead.
    const requestId = computed(() => this.request().id);
    const revision = computed(() => this.request().revision);
    // Only whether a reversal is open: its prefill is computed again on every reload of the list (the overlaps), and the
    // manager's edits (the outcome, the explanation, the boxes) must survive that.
    const reversing = computed(() => this.reversal() !== null);
    effect(() => {
      requestId();
      revision();
      reversing();
      const reconsidering = this.reconsidering();
      untracked(() => {
        const taken = this.reversal();
        const { status, comment } = this.request();
        this.form.reset(
          taken
            ? {
                outcome: taken.outcome,
                comment: taken.comment,
                applyAll: taken.others.length > 0,
                notify: taken.notify,
              }
            : {
                outcome: reconsidering && status !== 'pending' ? status : '',
                comment: reconsidering ? (comment ?? '') : '',
                applyAll: false,
                notify: true,
              },
        );
        this.attempted.set(false);
      });
    });

    // The banner that opened the form is gone: a missing explanation is where to start, otherwise the note.
    afterNextRender(() => {
      const taken = this.reversal();
      if (!taken) return;
      if (taken.outcome === 'rejected' && !taken.comment.trim()) {
        this.commentField()?.nativeElement.focus();
      } else {
        this.noteField()?.nativeElement.focus();
      }
    });
  }

  /** What saving does, for the outcome that is chosen: the opposite of the decision, or the same one again. */
  protected readonly reversalNote = computed(() => {
    const chosen = this.outcome();
    const taken = this.reversal();
    if (!taken || !chosen) return '';
    const verb = chosen === 'approved' ? 'goedkeuren' : 'afwijzen';
    const note = chosen === taken.outcome ? this.reversalText.note : this.reversalText.same;
    return note.replace('{verb}', verb);
  });

  protected cancel(): void {
    if (!this.saving()) this.cancelled.emit();
  }

  protected choose(outcome: AccessOutcome): void {
    this.form.controls.outcome.setValue(outcome);
  }

  protected submit(): void {
    if (this.saving() || this.blocked()) return;
    this.attempted.set(true);
    const value = this.form.getRawValue();
    const problem = decisionProblem(value);
    if (problem) {
      if (problem !== 'outcome') this.commentField()?.nativeElement.focus();
      return;
    }
    this.decided.emit({
      outcome: value.outcome as AccessOutcome,
      comment: value.comment,
      applyAll: value.applyAll && this.members().length > 0,
      notify: value.notify,
    });
  }
}
