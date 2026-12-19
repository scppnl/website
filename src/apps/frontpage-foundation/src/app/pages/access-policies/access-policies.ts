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
  protected readonly summary = computed(() => {
    const category = this.category();
    const rule = this.store.policies()[category];
    if (rule.mode === 'review') return 'Beheerder beslist';
    if (rule.mode === 'block') return 'Geblokkeerd';
    if (policyIssues(category, rule).length) return 'Regel onvolledig';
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
