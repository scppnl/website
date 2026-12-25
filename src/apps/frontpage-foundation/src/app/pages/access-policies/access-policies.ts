import { NgTemplateOutlet } from '@angular/common';
import {
  afterNextRender,
  afterRenderEffect,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  Injector,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  AccessPolicy,
  clockTime,
  durationLabel,
  policyCategories,
  savableLimit,
  unsavedRevision,
  weekdays,
} from '../../access-policies/access-policy';
import { policyIssues } from '../../access-policies/access-policy-evaluator';
import { ACCESS_POLICIES_PATH } from '../../access-policies/access-policy-links';
import {
  AccessPolicyStore,
  PolicyNotice,
  RefusedGroups,
} from '../../access-policies/access-policy-store';
import { formatMoment } from '../../access-requests/access-request-format';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { AuthSessionService } from '../../auth/auth-session.service';
import { canManageAccessRequests } from '../../auth/permissions';
import { signInUrl } from '../../auth/sign-in-url';
import { accessRequestsPage } from '../../content/site-content';
import {
  ACCESS_REQUEST_CATEGORIES,
  AccessRequestCategory,
} from '../../lock-access/access-request-category';
import { Icon } from '../../shared/icon/icon';
import { AccessPolicyEditor } from './access-policy-editor';
import { AccessPolicySimulator } from './access-policy-simulator';

const notices: Record<PolicyNotice, string> = {
  saved: 'De regel is opgeslagen en geldt voor aanvragen die vanaf nu worden ingediend.',
  'saved-with-edits':
    'De regel is opgeslagen. Wat je daarna hebt gewijzigd, is nog niet opgeslagen.',
  undone: 'Je wijzigingen zijn ongedaan gemaakt.',
  reloaded: 'De opgeslagen regel is geladen.',
};

const refusals: Record<RefusedGroups['reason'], string> = {
  'groups-unknown': 'Deze groepen bestaan niet in Google Workspace',
  'groups-not-security': 'Dit zijn geen beveiligingsgroepen, want het label Beveiliging ontbreekt',
  'groups-unreadable':
    'Deze groepen kunnen niet worden gelezen. Controleer het adres en of de toegangs-API de rol Groepslezer heeft',
};

const fieldLabels: Readonly<Record<string, string>> = {
  mode: 'wie beslist',
  groups: 'de groepen',
  monthlyLimit: 'het maximum per maand',
  days: 'de dagen',
  start: 'de begintijd',
  end: 'de eindtijd',
  maximumDuration: 'de maximale duur',
  locks: 'de sloten',
};

const policyStatuses = {
  incomplete: { id: 'policy-status-incomplete', label: 'Regel onvolledig' },
  blocked: { id: 'policy-status-blocked', label: 'Geblokkeerd' },
  review: { id: 'policy-status-review', label: 'Beheerder beslist' },
  auto: { id: 'policy-status-auto', label: 'Automatisch binnen de regels' },
};

function policyStatus(category: AccessRequestCategory, policy: AccessPolicy) {
  if (policy.mode === 'review') return policyStatuses.review;
  if (policy.mode === 'block') return policyStatuses.blocked;
  const complete = savableLimit(policy.monthlyLimit) && policyIssues(category, policy).length === 0;
  return complete ? policyStatuses.auto : policyStatuses.incomplete;
}

@Component({
  selector: 'app-access-policies',
  imports: [AccessPolicyEditor, AccessPolicySimulator, Icon, NgTemplateOutlet, RouterLink],
  templateUrl: './access-policies.html',
  styleUrl: './access-policies.scss',
})
export class AccessPolicies {
  protected readonly store = inject(AccessPolicyStore);
  private readonly auth = inject(AuthSessionService);
  private readonly injector = inject(Injector);
  protected readonly authorized = computed(
    () => this.auth.status() === 'signed-in' && canManageAccessRequests(this.auth.session()),
  );
  protected readonly category = signal<AccessRequestCategory>('kamp');
  protected readonly view = signal<'rules' | 'simulation'>('rules');
  protected readonly definitions = ACCESS_REQUEST_CATEGORIES;
  protected readonly categories = policyCategories;
  protected readonly unsavedRevision = unsavedRevision;
  protected readonly moment = formatMoment;
  protected readonly errors = accessRequestsPage.errors;
  /** Opens in a new tab, so the changes on this page stay. */
  protected readonly signInHref = signInUrl(inject(AUTH_API_BASE_URL), {
    returnTo: ACCESS_POLICIES_PATH,
  });
  protected readonly categoryStatuses = computed(() => {
    const policies = this.store.policies();
    return new Map(
      this.categories.map((id) => [id, policies ? policyStatus(id, policies[id]) : null]),
    );
  });
  protected readonly statusOverview = computed(() => {
    const categoryStatuses = this.categoryStatuses();
    return Object.values(policyStatuses)
      .map((status) => ({
        ...status,
        names: this.categories
          .filter((id) => categoryStatuses.get(id) === status)
          .map((id) => this.definitions[id].label),
      }))
      .filter(({ names }) => names.length > 0);
  });
  protected readonly summary = computed(() => {
    const category = this.category();
    const status = this.categoryStatuses().get(category);
    const rule = this.store.policies()?.[category];
    if (!rule) return '';
    if (status && status !== policyStatuses.auto) return status.label;
    const days =
      rule.days.length === 7
        ? 'Elke dag'
        : [...rule.days]
            .sort()
            .map((day) => weekdays[day])
            .join(', ');
    const period =
      category === 'kamp'
        ? `Max. ${durationLabel(rule.maximumDuration)}`
        : `${days} · ${clockTime(rule.start)}–${clockTime(rule.end)}`;
    return `${period} · ${rule.monthlyLimit}× per maand`;
  });
  protected readonly current = computed(() => this.store.category(this.category()));
  protected readonly changed = computed(() => this.store.changed().has(this.category()));
  /** Also for a rule whose maximum is not shown, because a manager decides or the category is blocked. */
  protected readonly limitBlocksSaving = computed(() => {
    const rule = this.store.policies()?.[this.category()];
    return this.changed() && !!rule && !savableLimit(rule.monthlyLimit);
  });
  protected readonly notice = computed(() => {
    const notice = this.current().notice;
    return notice ? notices[notice] : '';
  });
  protected readonly refusals = refusals;

  private readonly problem = viewChild<ElementRef<HTMLElement>>('problem');
  private readonly noticeElement = viewChild<ElementRef<HTMLElement>>('noticeElement');
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private readonly retryButton = viewChild<ElementRef<HTMLElement>>('retryButton');
  private readonly accountAlert = viewChild<ElementRef<HTMLElement>>('accountAlert');
  private destroyed = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.store.dismissAccountChanged();
    });
    afterRenderEffect(() => this.accountAlert()?.nativeElement.focus());
    // Opening the page again tries a failed load once more, and looks for what colleagues have saved since.
    if (this.store.loadState() === 'failed') void this.store.load();
    else void this.store.refresh();
    effect(() => {
      if (this.authorized() && this.store.loadState() === 'idle') {
        untracked(() => void this.store.load());
      }
    });
  }

  /** The button is gone while loading: focus returns to it after another failure, and goes to the top of the page otherwise. */
  protected async retry(): Promise<void> {
    await this.store.load();
    if (this.destroyed) return;
    afterNextRender(() => (this.retryButton() ?? this.heading()).nativeElement.focus(), {
      injector: this.injector,
    });
  }

  protected select(id: string): void {
    const category = policyCategories.find((item) => item === id);
    if (!category) return;
    this.store.dismissAccountChanged();
    this.category.set(category);
  }

  protected describedBy(id: AccessRequestCategory): string | null {
    const ids = [
      this.categoryStatuses().get(id)?.id,
      this.store.changed().has(id) ? `policy-unsaved-${id}` : null,
    ].filter(Boolean);
    return ids.join(' ') || null;
  }

  protected optionLabel(id: AccessRequestCategory): string {
    const label = this.definitions[id].label;
    return this.store.changed().has(id) ? `${label} · niet opgeslagen` : label;
  }

  protected fieldNames(fields: readonly string[]): string {
    return fields.map((field) => fieldLabels[field] ?? field).join(', ');
  }

  protected edit(category: AccessRequestCategory, policy: AccessPolicy): void {
    this.store.edit(category, policy);
  }

  protected async save(): Promise<void> {
    const category = this.category();
    if (await this.store.save(category)) this.focusOutcome(category);
  }

  protected undo(): void {
    const category = this.category();
    this.store.undo(category);
    this.focusOutcome(category);
  }

  protected async reload(): Promise<void> {
    const category = this.category();
    if (await this.store.reload(category)) this.focusOutcome(category);
  }

  /** The button that was pressed is disabled or gone now: focus moves to what came of it. */
  private focusOutcome(category: AccessRequestCategory): void {
    if (this.destroyed || category !== this.category()) return;
    afterNextRender(() => (this.problem() ?? this.noticeElement())?.nativeElement.focus(), {
      injector: this.injector,
    });
  }
}
