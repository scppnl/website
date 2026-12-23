import { computed, effect, inject, Injectable, linkedSignal, signal } from '@angular/core';
import {
  ConflictError,
  ForbiddenError,
  UnavailableError,
  ValidationError,
} from '../access-requests/access-request-errors';
import { AccountChangedError } from '../auth/account-changed-error';
import { AuthSessionService } from '../auth/auth-session.service';
import { canManageAccessRequests } from '../auth/permissions';
import { AccessRequestCategory } from '../lock-access/access-request-category';
import { SessionExpiredError } from '../lock-access/lock-access-request.service';
import {
  AccessPolicy,
  policyCategories,
  savableLimit,
  SavedAccessPolicies,
  samePolicy,
  sameValues,
} from './access-policy';
import { AccessPolicyService } from './access-policy.service';

/** Why the access API refused groups, as the fields of its answer name it. */
export const refusedGroupReasons = [
  'groups-unknown',
  'groups-not-security',
  'groups-unreadable',
] as const;

export interface RefusedGroups {
  readonly reason: (typeof refusedGroupReasons)[number];
  readonly addresses: readonly string[];
}

export type PolicyFailure =
  | { readonly kind: 'session-expired' | 'forbidden' }
  | { readonly kind: 'unavailable' | 'load'; readonly traceId: string | null }
  | { readonly kind: 'groups'; readonly refused: readonly RefusedGroups[] }
  | { readonly kind: 'validation'; readonly fields: readonly string[] };

export type PolicyNotice = 'saved' | 'saved-with-edits' | 'undone' | 'reloaded';

export interface CategoryState {
  readonly draft?: AccessPolicy;
  readonly pending: 'save' | 'reload' | null;
  /** Somebody else saved this category: nothing is saved until the stored rule was loaded. */
  readonly conflict: boolean;
  readonly failure: PolicyFailure | null;
  readonly notice: PolicyNotice | null;
}

export type PolicyLoadState = 'idle' | 'loading' | 'ready' | 'failed' | 'forbidden';

interface State {
  readonly loadState: PolicyLoadState;
  readonly traceId: string | null;
  readonly saved: SavedAccessPolicies | null;
  readonly categories: Partial<Record<AccessRequestCategory, CategoryState>>;
}

const untouched: CategoryState = { pending: null, conflict: false, failure: null, notice: null };

function toFailure(error: unknown): PolicyFailure {
  if (error instanceof SessionExpiredError) return { kind: 'session-expired' };
  if (error instanceof ForbiddenError) return { kind: 'forbidden' };
  if (error instanceof ValidationError) {
    const refused = refusedGroupReasons
      .filter((reason) => error.fields[reason]?.length)
      .map((reason) => ({ reason, addresses: error.fields[reason] }));
    return refused.length
      ? { kind: 'groups', refused }
      : { kind: 'validation', fields: Object.keys(error.fields) };
  }
  return { kind: 'unavailable', traceId: error instanceof UnavailableError ? error.traceId : null };
}

/**
 * The saved rules and the unsaved changes of the signed-in manager. It is provided by the route, so changes are kept while
 * the manager looks at the requests, and they are only held in memory.
 */
@Injectable()
export class AccessPolicyStore {
  private readonly service = inject(AccessPolicyService);
  private readonly auth = inject(AuthSessionService);
  /** The session that a refresh is under way for. */
  private refreshing: object | null = null;
  private readonly accountChangedState = signal(false);
  /** A save was not sent because somebody else had signed in. It outlives the reset that drops the changes. */
  readonly accountChanged = this.accountChangedState.asReadonly();

  /** A session that could not be checked keeps its owner: only signing out, another account or losing the permission end it. */
  private readonly owner = linkedSignal<
    { readonly status: string; readonly email: string | null },
    string | null
  >({
    source: () => {
      const session = this.auth.session();
      return {
        status: this.auth.status(),
        email: canManageAccessRequests(session)
          ? (session?.email.trim().toLowerCase() ?? null)
          : null,
      };
    },
    computation: ({ status, email }, previous) => {
      if (status === 'signed-in') return email;
      return status === 'signed-out' ? null : (previous?.value ?? null);
    },
  });

  /** Another owner gets a new object, which also makes answers that are still under way count for nothing. */
  private readonly state = linkedSignal<string | null, State>({
    source: this.owner,
    computation: () => ({ loadState: 'idle', traceId: null, saved: null, categories: {} }),
  });
  /** Stays the same for as long as the owner does. */
  private readonly session = computed(() => {
    this.owner();
    return {};
  });

  readonly loadState = computed(() => this.state().loadState);
  readonly traceId = computed(() => this.state().traceId);
  readonly saved = computed(() => this.state().saved);

  /** The rules as they are shown: the change where there is one, the saved rule otherwise. */
  readonly policies = computed(() => {
    const { saved, categories } = this.state();
    return saved
      ? (Object.fromEntries(
          policyCategories.map((id) => [id, categories[id]?.draft ?? saved[id].rule]),
        ) as Record<AccessRequestCategory, AccessPolicy>)
      : null;
  });
  /** Every group that any saved or changed rule names. */
  readonly groups = computed(() => {
    const { saved, categories } = this.state();
    return [
      ...new Set(
        policyCategories.flatMap((id) => [
          ...(saved?.[id].rule.groups ?? []),
          ...(categories[id]?.draft?.groups ?? []),
        ]),
      ),
    ].sort();
  });
  readonly changed = computed(
    () => new Set(policyCategories.filter((id) => this.isChanged(this.state(), id))),
  );

  constructor() {
    // Follows the account also while the page is not open, so a change of account is never missed.
    effect(() => this.state());
  }

  category(id: AccessRequestCategory): CategoryState {
    return this.state().categories[id] ?? untouched;
  }

  async load(): Promise<void> {
    const { loadState } = this.state();
    if (!this.owner() || loadState === 'loading' || loadState === 'ready') return;
    const session = this.session();
    this.state.update((state) => ({ ...state, loadState: 'loading', traceId: null }));
    try {
      const saved = await this.service.list();
      if (session !== this.session()) return;
      this.state.update((state) => ({ ...state, loadState: 'ready', saved }));
    } catch (error) {
      if (session !== this.session()) return;
      // A session that ended: the layout sends signed-out visitors to the sign-in page.
      if (error instanceof SessionExpiredError) void this.auth.load();
      this.state.update((state) => ({
        ...state,
        loadState: error instanceof ForbiddenError ? 'forbidden' : 'failed',
        traceId: error instanceof UnavailableError ? error.traceId : null,
      }));
    }
  }

  /**
   * Reads the rules again for a page that is opened again, as colleagues may have saved since. What is shown stays until
   * the answer is there, and also when there is none: saving on an old rule is still refused.
   */
  async refresh(): Promise<void> {
    const { saved: before, loadState } = this.state();
    const session = this.session();
    if (loadState !== 'ready' || !before || this.refreshing === session) return;
    this.refreshing = session;
    try {
      const fresh = await this.service.list();
      if (session !== this.session()) return;
      this.state.update((state) => this.merge(state, before, fresh));
    } catch {
      // Nothing to tell: the page works on what it has. An ended session shows up at the next save.
    } finally {
      if (this.refreshing === session) this.refreshing = null;
    }
  }

  dismissAccountChanged(): void {
    this.accountChangedState.set(false);
  }

  edit(id: AccessRequestCategory, rule: AccessPolicy): void {
    this.dismissAccountChanged();
    const { saved } = this.state();
    // While the stored rule is read, what it will replace cannot be changed.
    if (!saved || this.category(id).pending === 'reload') return;
    const current = this.category(id);
    // A refusal of groups is about the groups that were sent.
    const keepsRefusal =
      current.failure?.kind === 'groups' &&
      sameValues((current.draft ?? saved[id].rule).groups, rule.groups);
    this.patch(id, { draft: rule, failure: keepsRefusal ? current.failure : null, notice: null });
  }

  undo(id: AccessRequestCategory): void {
    if (this.category(id).pending) return;
    this.patch(id, { draft: undefined, failure: null, notice: 'undone' });
  }

  canSave(id: AccessRequestCategory): boolean {
    const { draft, pending, conflict } = this.category(id);
    return this.changed().has(id) && !pending && !conflict && savableLimit(draft!.monthlyLimit);
  }

  /** Whether there is an outcome to show: not when nothing was sent, or the account changed meanwhile. */
  async save(id: AccessRequestCategory): Promise<boolean> {
    const { saved } = this.state();
    const account = this.owner();
    if (!account || !saved || !this.canSave(id)) return false;
    const sent = this.category(id).draft!;
    const session = this.session();
    this.dismissAccountChanged();
    this.patch(id, { pending: 'save', failure: null, notice: null });
    try {
      const stored = await this.service.save(id, sent, saved[id].revision, account);
      if (session !== this.session()) return false;
      const { draft } = this.category(id);
      // What was changed while the save was running stays, on top of the rule that is saved now.
      const later = draft && draft !== sent && !samePolicy(draft, stored.rule) ? draft : undefined;
      this.state.update((state) => ({ ...state, saved: { ...state.saved!, [id]: stored } }));
      this.patch(id, {
        draft: later,
        pending: null,
        notice: later ? 'saved-with-edits' : 'saved',
      });
    } catch (error) {
      if (session !== this.session()) return false;
      if (error instanceof AccountChangedError) return this.recheckAccount(id, session);
      const conflict = error instanceof ConflictError;
      this.patch(id, { pending: null, conflict, failure: conflict ? null : toFailure(error) });
    }
    return true;
  }

  /** The token was somebody else's than the page shows, so nothing was sent: asks whose session this is now. */
  private async recheckAccount(id: AccessRequestCategory, session: object): Promise<boolean> {
    await this.auth.load();
    if (session === this.session()) {
      this.patch(id, { pending: null, failure: { kind: 'unavailable', traceId: null } });
      return true;
    }
    // The change went with the former account. Signing out needs no words: it leaves this page.
    this.accountChangedState.set(this.auth.status() === 'signed-in');
    return false;
  }

  /**
   * Reads the rules again after a conflict and drops the change of this category only. Another category that has a change
   * keeps the revision the change was made on, so saving it still finds out that a colleague saved in the meantime.
   */
  async reload(id: AccessRequestCategory): Promise<boolean> {
    const before = this.state().saved;
    if (!before || this.category(id).pending) return false;
    const session = this.session();
    this.patch(id, { pending: 'reload', failure: null, notice: null });
    try {
      const fresh = await this.service.list();
      if (session !== this.session()) return false;
      this.state.update((state) => this.merge(state, before, fresh, id));
    } catch (error) {
      if (session !== this.session()) return false;
      const failure = toFailure(error);
      this.patch(id, {
        pending: null,
        failure:
          failure.kind === 'unavailable' ? { kind: 'load', traceId: failure.traceId } : failure,
      });
    }
    return true;
  }

  /**
   * Puts rules that were just read in place of the saved ones, except where the manager is ahead of them: a category with
   * a change, with a save under way, or saved since the reading started. The category that is reloaded is replaced anyway.
   */
  private merge(
    state: State,
    before: SavedAccessPolicies,
    fresh: SavedAccessPolicies,
    reloaded?: AccessRequestCategory,
  ): State {
    const saved = { ...state.saved! };
    const categories = { ...state.categories };
    for (const id of policyCategories) {
      const ahead =
        this.isChanged(state, id) || !!categories[id]?.pending || saved[id] !== before[id];
      if (ahead && id !== reloaded) continue;
      const current = categories[id] ?? untouched;
      categories[id] =
        id === reloaded
          ? { ...untouched, notice: 'reloaded' }
          : {
              ...current,
              draft: undefined,
              conflict: false,
              failure: current.conflict ? null : current.failure,
              // A message about a rule that a colleague has since replaced no longer holds.
              notice: fresh[id].revision === saved[id].revision ? current.notice : null,
            };
      saved[id] = fresh[id];
    }
    return { ...state, saved, categories };
  }

  private isChanged({ saved, categories }: State, id: AccessRequestCategory): boolean {
    const draft = categories[id]?.draft;
    return !!saved && !!draft && !samePolicy(draft, saved[id].rule);
  }

  private patch(id: AccessRequestCategory, change: Partial<CategoryState>): void {
    this.state.update((state) => ({
      ...state,
      categories: {
        ...state.categories,
        [id]: { ...(state.categories[id] ?? untouched), ...change },
      },
    }));
  }
}
