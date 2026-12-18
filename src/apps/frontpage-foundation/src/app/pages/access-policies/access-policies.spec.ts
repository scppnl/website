import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { apiBody } from '../../api/api-response-testing';
import { policyDraftKey, AccessPolicyService } from '../../access-policies/access-policy.service';
import { routes } from '../../app.routes';
import {
  bookingManagerSession,
  managerSession,
  provideSessionStatus,
} from '../../auth/auth-session-testing';
import { ACCESS_REQUEST_CATEGORIES } from '../../lock-access/access-request-category';

const policyUrl = '/beheer/toegangsaanvragen?weergave=beleid';

describe('Toegangsbeleid in the management area', () => {
  beforeEach(() => sessionStorage.removeItem(policyDraftKey));
  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
    sessionStorage.removeItem(policyDraftKey);
  });

  async function visit(session = managerSession) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideSessionStatus('signed-in', session),
      ],
    });
    const harness = await RouterTestingHarness.create(policyUrl);
    await harness.fixture.whenStable();
    harness.detectChanges();
    return { harness, page: harness.routeNativeElement as HTMLElement };
  }

  it('exposes fixed categories and makes the current navigation link active without contacting policy APIs', async () => {
    const { harness, page } = await visit();
    const policy = page.querySelector('app-access-policies')!;
    expect(policy).toBeTruthy();
    expect(page.querySelector('app-access-requests')).toBeNull();
    expect(page.querySelector('nav [aria-current="page"]')?.textContent?.trim()).toBe(
      'Toegangsbeleid',
    );
    expect(
      [...policy.querySelectorAll('.category strong')].map((item) => item.textContent?.trim()),
    ).toEqual(Object.values(ACCESS_REQUEST_CATEGORIES).map(({ label }) => label));
    expect(policy.querySelector('button[disabled], button[aria-disabled]')).toBeNull();

    const buttons = [...policy.querySelectorAll<HTMLButtonElement>('.switch button')];
    buttons[1].click();
    harness.detectChanges();
    expect(policy.querySelector('#policy-simulation')?.textContent).toContain('42 uur');
    const rental = policy.querySelector<HTMLInputElement>('.rental input')!;
    rental.click();
    harness.detectChanges();
    expect(policy.querySelector('.result')?.textContent).toContain('Indienen is niet mogelijk');
    const http = TestBed.inject(HttpTestingController);
    http.verify();
    await harness.navigateByUrl('/beheer/toegangsaanvragen');
    http.expectOne((request) => request.url.endsWith('/access/requests')).flush(apiBody([]));
    await harness.fixture.whenStable();
    harness.detectChanges();
    expect(page.querySelector('app-access-policies')).toBeNull();
    expect(page.querySelector('nav [aria-current="page"]')?.textContent?.trim()).toBe(
      'Toegangsaanvragen',
    );
    await harness.navigateByUrl(policyUrl);
    expect(TestBed.inject(Router).url).toBe(policyUrl);
    expect(page.querySelector('app-access-requests')?.hasAttribute('hidden')).toBe(true);
  });

  it('validates group addition with an enabled button and keeps edits independent per category', async () => {
    const { harness, page } = await visit();
    page.querySelector<HTMLElement>('.policy-card details summary')!.click();
    const field = page.querySelector<HTMLInputElement>(
      'app-access-policy-editor input[type="email"]',
    )!;
    const add = page.querySelector<HTMLButtonElement>('.add-group button')!;
    expect(add.disabled).toBe(false);
    const enter = (value: string) => {
      field.value = value;
      field.dispatchEvent(new Event('input'));
      add.click();
      harness.detectChanges();
    };
    enter('geen-adres');
    expect(page.querySelector('#policy-group-error')?.textContent).toContain('geldig groepsadres');
    enter(' Extra@Example.org ');
    const store = TestBed.inject(AccessPolicyService);
    expect(store.policies().kamp.groups).toContain('extra@example.org');
    expect(store.policies().draaidag.groups).not.toContain('extra@example.org');
    enter('extra@example.org');
    expect(page.querySelector('#policy-group-error')?.textContent).toContain('al geselecteerd');
    [...page.querySelectorAll<HTMLButtonElement>('.category')][0].click();
    harness.detectChanges();
    expect(page.querySelector('#policy-category')?.textContent).toContain('Draaidag');
    expect(page.querySelector('app-access-policy-editor')?.textContent).toContain(
      'Alleen zaterdag',
    );
  });

  it('keeps the editor out of the management view for reservation-only staff', async () => {
    const { page } = await visit(bookingManagerSession);
    expect(page.querySelector('app-access-policy-editor')).toBeNull();
    expect(page.querySelector('nav')?.textContent).not.toContain('Toegangsbeleid');
    expect(page.querySelector('[role="alert"]')?.textContent).toContain('geen toegang');
  });
});
