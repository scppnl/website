import { Component, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, NavigationEnd, Router } from '@angular/router';
import { filter, map } from 'rxjs';
import { policyViewParam, policyViewValue } from '../../access-policies/access-policy-links';
import { AccessPolicies } from '../access-policies/access-policies';
import { AccessRequests } from './access-requests';

@Component({
  selector: 'app-access-management',
  imports: [AccessRequests, AccessPolicies],
  template: `
    @if (policyView()) {
      <app-access-policies />
    }
    @if (!policyView() || visitedRequests()) {
      <app-access-requests [hidden]="policyView()" />
    }
  `,
  styles: '[hidden] { display: none !important; }',
})
export class AccessManagement {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly policyView = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map(() => this.isPolicyView()),
    ),
    { initialValue: this.isPolicyView() },
  );
  protected readonly visitedRequests = signal(false);

  constructor() {
    effect(() => {
      if (!this.policyView()) this.visitedRequests.set(true);
    });
  }

  private isPolicyView(): boolean {
    return (
      !this.route.snapshot.firstChild?.paramMap.has('aanvraag') &&
      this.route.snapshot.queryParamMap.get(policyViewParam) === policyViewValue
    );
  }
}
