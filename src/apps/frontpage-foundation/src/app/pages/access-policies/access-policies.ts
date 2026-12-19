import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  AccessPolicy,
  clockTime,
  durationLabel,
  policyCategories,
  weekdays,
} from '../../access-policies/access-policy';
import { policyIssues } from '../../access-policies/access-policy-evaluator';
import { AccessPolicyService } from '../../access-policies/access-policy.service';
import { AuthSessionService } from '../../auth/auth-session.service';
import { canManageAccessRequests } from '../../auth/permissions';
import {
  ACCESS_REQUEST_CATEGORIES,
  AccessRequestCategory,
} from '../../lock-access/access-request-category';
import { Icon } from '../../shared/icon/icon';
import { AccessPolicyEditor } from './access-policy-editor';
import { AccessPolicySimulator } from './access-policy-simulator';

const policyStatuses = {
  incomplete: { id: 'policy-status-incomplete', label: 'Regel onvolledig' },
  blocked: { id: 'policy-status-blocked', label: 'Geblokkeerd' },
  review: { id: 'policy-status-review', label: 'Beheerder beslist' },
};

function policyStatus(category: AccessRequestCategory, policy: AccessPolicy) {
  if (policy.mode === 'review') return policyStatuses.review;
  if (policy.mode === 'block') return policyStatuses.blocked;
  return policyIssues(category, policy).length ? policyStatuses.incomplete : null;
}

@Component({
  selector: 'app-access-policies',
  imports: [AccessPolicyEditor, AccessPolicySimulator, Icon, NgTemplateOutlet, RouterLink],
  templateUrl: './access-policies.html',
  styleUrl: './access-policies.scss',
})
export class AccessPolicies {
  protected readonly store = inject(AccessPolicyService);
  private readonly auth = inject(AuthSessionService);
  protected readonly authorized = computed(
    () => this.auth.status() === 'signed-in' && canManageAccessRequests(this.auth.session()),
  );
  protected readonly category = signal<AccessRequestCategory>('kamp');
  protected readonly view = signal<'rules' | 'simulation'>('rules');
  protected readonly definitions = ACCESS_REQUEST_CATEGORIES;
  protected readonly categories = policyCategories;
  protected readonly categoryStatuses = computed(() => {
    const policies = this.store.policies();
    return new Map(this.categories.map((id) => [id, policyStatus(id, policies[id])]));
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
    if (status) return status.label;
    const rule = this.store.policies()[category];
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

  protected select(id: string): void {
    const category = policyCategories.find((item) => item === id);
    if (category) this.category.set(category);
  }

  protected save(category: AccessRequestCategory, policy: AccessPolicy): void {
    this.store.save(category, policy);
  }
}
