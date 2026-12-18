import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { effect, inject, Injectable, PLATFORM_ID, signal, untracked } from '@angular/core';
import { AuthSessionService } from '../auth/auth-session.service';
import { canManageAccessRequests } from '../auth/permissions';
import { lockAccessPage } from '../content/site-content';
import { AccessRequestCategory } from '../lock-access/access-request-category';
import {
  AccessPoliciesDraft,
  AccessPolicy,
  campMaximum,
  exampleGroups,
  examplePolicies,
  firstDaytimeMinute,
  lastDaytimeMinute,
  ordinaryMaximum,
  policyCategories,
  policyModes,
  saturday,
  validGroup,
} from './access-policy';

export const policyDraftKey = 'foundation.access-policy-draft.v1';

interface SavedDraft {
  readonly owner: string;
  readonly policies: AccessPoliciesDraft;
  readonly groups: readonly string[];
}

function record(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function integer(value: unknown, min: number, max: number, step = 1): value is number {
  return (
    typeof value === 'number' &&
    Number.isSafeInteger(value) &&
    value >= min &&
    value <= max &&
    value % step === 0
  );
}

function isPolicy(value: unknown, category: AccessRequestCategory): value is AccessPolicy {
  if (!record(value)) return false;
  const camp = category === 'kamp';
  const step = camp ? 60 : 30;
  return (
    policyModes.some((mode) => mode.id === value['mode']) &&
    Array.isArray(value['groups']) &&
    value['groups'].every((item) => typeof item === 'string' && validGroup(item)) &&
    (value['monthlyLimit'] === null ||
      (typeof value['monthlyLimit'] === 'number' && Number.isFinite(value['monthlyLimit']))) &&
    Array.isArray(value['days']) &&
    value['days'].every((day) => integer(day, 0, 6)) &&
    (category !== 'draaidag' || (value['days'].length === 1 && value['days'][0] === saturday)) &&
    integer(value['start'], firstDaytimeMinute, lastDaytimeMinute - 15, 15) &&
    integer(value['end'], firstDaytimeMinute + 15, lastDaytimeMinute, 15) &&
    integer(value['maximumDuration'], step, camp ? campMaximum : ordinaryMaximum, step) &&
    Array.isArray(value['locks']) &&
    value['locks'].every((id) => lockAccessPage.locks.some((lock) => lock.id === id)) &&
    typeof value['allowOvernight'] === 'boolean'
  );
}

@Injectable({ providedIn: 'root', useFactory: () => inject(LocalAccessPolicyService) })
export abstract class AccessPolicyService {
  abstract readonly policies: () => AccessPoliciesDraft;
  abstract readonly groups: () => readonly string[];
  abstract readonly storageUnavailable: () => boolean;
  abstract save(category: AccessRequestCategory, policy: AccessPolicy): void;
}

@Injectable({ providedIn: 'root' })
export class LocalAccessPolicyService extends AccessPolicyService {
  private readonly auth = inject(AuthSessionService);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly window = inject(DOCUMENT).defaultView;
  private readonly draft = signal(examplePolicies());
  private readonly directory = signal<readonly string[]>(exampleGroups);
  private readonly storageFailed = signal(false);
  private owner: string | null = null;
  private initialized = false;

  readonly policies = this.draft.asReadonly();
  readonly groups = this.directory.asReadonly();
  readonly storageUnavailable = this.storageFailed.asReadonly();

  constructor() {
    super();
    effect(() => {
      const status = this.auth.status();
      const email = this.auth.session()?.email;
      if (this.browser && (status === 'signed-in' || status === 'signed-out')) {
        const owner =
          status === 'signed-in' && canManageAccessRequests(this.auth.session())
            ? email?.trim().toLowerCase() || null
            : null;
        untracked(() => this.useOwner(owner));
      }
    });
  }

  save(category: AccessRequestCategory, policy: AccessPolicy): void {
    const session = this.auth.session();
    if (
      !this.browser ||
      this.auth.status() !== 'signed-in' ||
      !canManageAccessRequests(session) ||
      !session
    )
      return;
    this.useOwner(session.email.trim().toLowerCase());
    this.draft.update((current) => ({ ...current, [category]: policy }));
    this.directory.update((groups) => [...new Set([...groups, ...policy.groups])]);
    const saved: SavedDraft = {
      owner: session.email.trim().toLowerCase(),
      policies: this.draft(),
      groups: this.directory(),
    };
    this.storage((storage) => storage.setItem(policyDraftKey, JSON.stringify(saved)));
  }

  private useOwner(owner: string | null): void {
    if (this.initialized && owner === this.owner) return;
    this.initialized = true;
    this.owner = owner;
    this.draft.set(examplePolicies());
    this.directory.set(exampleGroups);
    this.storage((storage) => {
      const raw = storage.getItem(policyDraftKey);
      if (!raw) return;
      let saved: unknown;
      try {
        saved = JSON.parse(raw);
      } catch {
        storage.removeItem(policyDraftKey);
        return;
      }
      if (!owner || !record(saved) || saved['owner'] !== owner || !record(saved['policies'])) {
        storage.removeItem(policyDraftKey);
        return;
      }
      const policies = saved['policies'];
      const restored = examplePolicies();
      for (const category of policyCategories) {
        const value = policies[category];
        if (isPolicy(value, category)) restored[category] = value;
      }
      const savedGroups = saved['groups'];
      const directory = Array.isArray(savedGroups)
        ? savedGroups.filter(
            (group): group is string => typeof group === 'string' && validGroup(group),
          )
        : [];
      this.draft.set(restored);
      this.directory.set([
        ...new Set([
          ...exampleGroups,
          ...directory,
          ...policyCategories.flatMap((id) => restored[id].groups),
        ]),
      ]);
    });
  }

  private storage(action: (storage: Storage) => void): void {
    try {
      if (!this.window) return;
      action(this.window.sessionStorage);
      this.storageFailed.set(false);
    } catch {
      this.storageFailed.set(true);
    }
  }
}
