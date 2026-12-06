import {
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
} from '../../access-requests/access-request';
import { formatPeriod } from '../../access-requests/access-request-format';
import {
  displayName,
  firstName,
  hasAllLocks,
  SeriesMember,
} from '../../access-requests/access-request-queries';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { signInUrl } from '../../auth/sign-in-url';
import { accessRequestsPage } from '../../content/site-content';
import { Icon } from '../../shared/icon/icon';

export const CHOOSE_OUTCOME_ERROR = 'Kies eerst of je de aanvraag goedkeurt of afwijst.';
export const COMMENT_REQUIRED_ERROR = 'Geef een toelichting bij een afwijzing.';

/** Without the e-mail nothing delivers the comment, so the manager has to pass it on. */
const NOT_SEEN_HINT =
  'De aanvrager ziet dit niet vanzelf: geef het door als je het besluit laat weten.';
const SEEN_HINT = 'De aanvrager krijgt dit in de e-mail.';

/** Why the decision could not be saved, while the form stays as it is. */
export type DecisionError = 'unavailable' | 'session-expired' | 'forbidden';

interface DecisionFormValue {
  readonly outcome: AccessOutcome | '';
  readonly comment: string;
  readonly notify: boolean;
}

/** What is still missing before a decision can be saved. A rejection needs an explanation. */
export function decisionProblem(value: DecisionFormValue): 'outcome' | 'comment' | null {
  if (!value.outcome) return 'outcome';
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
          [attr.aria-invalid]="shownProblem() === 'comment'"
          [attr.aria-describedby]="
            shownProblem() === 'comment'
              ? 'decision-comment-hint decision-comment-error'
              : 'decision-comment-hint'
          "
        ></textarea>
        @if (shownProblem() === 'comment') {
          <p id="decision-comment-error" class="error" role="alert">
            <app-icon name="alert-circle" [size]="18" [strokeWidth]="2.2" />
            {{ commentRequiredError }}
          </p>
        }
      </div>

      @if (siblings().length > 0 && !reconsidering()) {
        <div class="series">
          <label class="check">
            <input type="checkbox" formControlName="applyAll" />
            <span>{{ siblingsLabel() }}</span>
          </label>
          <ul>
            @for (member of siblings(); track member.request.id) {
              <li class="series__item">
                <span>{{ period(member.request) }} · {{ member.request.reason }}</span>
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
        <p class="alert alert--error decision__alert" role="alert">
          @switch (problem) {
            @case ('session-expired') {
              {{ errors.sessionExpired }}
              @if (signInHref; as href) {
                <a [href]="href" target="_blank" rel="noopener">{{ errors.signInAgain }}</a>
              }
            }
            @case ('forbidden') {
              {{ errors.forbidden }}
            }
            @default {
              {{ errors.unavailable }}
            }
          }
        </p>
      }

      <div class="decision__actions">
        <button
          type="submit"
          class="btn decision__submit"
          [class.decision__submit--rejected]="outcome() === 'rejected'"
          [attr.aria-disabled]="saving()"
        >
          {{ submitLabel() }}
        </button>
        @if (reconsidering()) {
          <button type="button" class="btn btn--outline" (click)="cancelled.emit()">
            Annuleren
          </button>
        }
      </div>
      <p class="hint">Het besluit, de toelichting en je naam worden bij de aanvraag opgeslagen.</p>
    </form>
  `,
})
export class AccessDecisionForm {
  readonly request = input.required<AccessRequest>();
  /** The person's other open requests, which the decision can be applied to as well. */
  readonly siblings = input<readonly SeriesMember[]>([]);
  /** Changing a decision that was already made. */
  readonly reconsidering = input(false);
  /** The decision is being sent. */
  readonly saving = input(false);
  /** Why the last attempt to save failed. */
  readonly error = input<DecisionError | null>(null);

  readonly decided = output<AccessDecisionDraft>();
  readonly cancelled = output<void>();

  protected readonly chooseOutcomeError = CHOOSE_OUTCOME_ERROR;
  protected readonly commentRequiredError = COMMENT_REQUIRED_ERROR;
  protected readonly errors = accessRequestsPage.errors;
  /** Opens in a new tab, so the filled-in form stays. `null` while no auth API is configured. */
  protected readonly signInHref = signInUrl(inject(AUTH_API_BASE_URL), {
    returnTo: '/beheer/toegangsaanvragen',
  });
  protected readonly period = (request: AccessRequest) => formatPeriod(request.start, request.end);
  protected readonly name = displayName;
  protected readonly locks = (request: AccessRequest) =>
    hasAllLocks(request) ? 'Alle sloten' : request.locks.join(', ');

  private readonly fb = inject(NonNullableFormBuilder);
  private readonly commentField = viewChild<ElementRef<HTMLTextAreaElement>>('comment');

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

  protected readonly outcome = computed(() => this.value().outcome);
  protected readonly first = computed(() => firstName(this.request()));
  protected readonly shownProblem = computed(() =>
    this.attempted() ? decisionProblem(this.value()) : null,
  );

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
    const count = 1 + (this.value().applyAll ? this.siblings().length : 0);
    return this.value().notify
      ? count > 1
        ? `${this.first()} krijgt per aanvraag een e-mail: ${count} in totaal.`
        : `${this.first()} krijgt direct een e-mail. Wordt die niet verstuurd, dan zie je dat hierna.`
      : `Er wordt geen e-mail verstuurd. Laat ${this.first()} het besluit zelf weten.`;
  });

  protected readonly siblingsLabel = computed(() => {
    const count = this.siblings().length;
    const others =
      count === 1 ? 'andere openstaande aanvraag' : `${count} andere openstaande aanvragen`;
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
    const count = 1 + (applyAll ? this.siblings().length : 0);
    const verb = outcome === 'approved' ? 'Goedkeuren' : 'Afwijzen';
    return `${verb}${count > 1 ? ` (${count})` : ''} en opslaan`;
  });

  constructor() {
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.attempted.set(false));

    // A fresh form for every request, and the earlier decision filled in when it is reconsidered.
    const requestId = computed(() => this.request().id);
    effect(() => {
      requestId();
      const reconsidering = this.reconsidering();
      untracked(() => {
        const { status, comment } = this.request();
        this.form.reset({
          outcome: reconsidering && status !== 'pending' ? status : '',
          comment: reconsidering ? (comment ?? '') : '',
          applyAll: false,
          notify: true,
        });
        this.attempted.set(false);
      });
    });
  }

  protected choose(outcome: AccessOutcome): void {
    this.form.controls.outcome.setValue(outcome);
  }

  protected submit(): void {
    if (this.saving()) return;
    this.attempted.set(true);
    const value = this.form.getRawValue();
    const problem = decisionProblem(value);
    if (problem) {
      if (problem === 'comment') this.commentField()?.nativeElement.focus();
      return;
    }
    this.decided.emit({
      outcome: value.outcome as AccessOutcome,
      comment: value.comment,
      applyAll: value.applyAll && this.siblings().length > 0,
      notify: value.notify,
    });
  }
}
