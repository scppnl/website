import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AuthSession } from '../auth/auth-session';
import { AuthSessionService, AuthStatus } from '../auth/auth-session.service';
import { managerSession } from '../auth/auth-session-testing';
import { examplePolicies } from './access-policy';
import { AccessPolicyService, policyDraftKey } from './access-policy.service';

describe('access policy drafts', () => {
  const current = signal<AuthSession | null>(null);
  const status = signal<AuthStatus>('unknown');

  beforeEach(() => {
    sessionStorage.removeItem(policyDraftKey);
    current.set(managerSession);
    status.set('signed-in');
    TestBed.configureTestingModule({
      providers: [{ provide: AuthSessionService, useValue: { status, session: current } }],
    });
  });
  afterEach(() => sessionStorage.removeItem(policyDraftKey));

  it('restores a draft in the same tab for the same account', () => {
    const policies = examplePolicies();
    policies.kamp = { ...policies.kamp, allowOvernight: true, monthlyLimit: 3 };
    sessionStorage.setItem(
      policyDraftKey,
      JSON.stringify({ owner: managerSession.email, policies }),
    );
    const store = TestBed.inject(AccessPolicyService);
    TestBed.tick();
    expect(store.policies().kamp).toEqual(policies.kamp);
    expect(store.policies().draaidag).toEqual(examplePolicies().draaidag);
  });

  it('isolates accounts and clears the current draft on sign-out', () => {
    const store = TestBed.inject(AccessPolicyService);
    TestBed.tick();
    store.save('kamp', { ...store.policies().kamp, monthlyLimit: 7 });
    expect(JSON.parse(sessionStorage.getItem(policyDraftKey)!).policies.kamp.monthlyLimit).toBe(7);
    current.set({ ...managerSession, email: 'another@scpp.nl' });
    TestBed.tick();
    expect(store.policies().kamp.monthlyLimit).toBe(2);
    expect(sessionStorage.getItem(policyDraftKey)).toBeNull();
    store.save('kamp', { ...store.policies().kamp, monthlyLimit: 5 });
    status.set('signed-out');
    current.set(null);
    TestBed.tick();
    expect(sessionStorage.getItem(policyDraftKey)).toBeNull();
    expect(store.policies().kamp.monthlyLimit).toBe(2);
  });
});
