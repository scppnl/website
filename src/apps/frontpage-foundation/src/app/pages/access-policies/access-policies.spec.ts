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

const policyUrl = '/beheer/toegangsaanvragen?weergave=beleid';
const categoryNames = [
  'Draaidag',
  'Afwijkende draaidag',
  'Kamp',
  'Ophalen/uitleen materiaal',
  'Voorbereiden/opruimen programma',
  'Overig',
];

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
      [...policy.querySelectorAll('.category')].map((item) => item.textContent?.trim()),
    ).toEqual(categoryNames);
    expect(policy.querySelectorAll('.category app-icon[aria-hidden="true"]')).toHaveLength(6);
    const picker = policy.querySelector<HTMLSelectElement>('.mobile-category select')!;
    expect([...picker.options].map((option) => option.textContent?.trim())).toEqual(categoryNames);
    expect(picker.selectedOptions[0].textContent?.trim()).toBe('Kamp');
    expect(
      page.querySelector(`#${picker.getAttribute('aria-labelledby')}`)?.textContent?.trim(),
    ).toBe('Categorie');
    const summary = policy.querySelector('#policy-summary')!;
    expect(picker.getAttribute('aria-describedby')).toBe(summary.id);
    expect(summary.textContent?.trim()).toBe('Max. 96 uur · 2× per maand');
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

  it('updates the selected category summary after navigation and policy edits', async () => {
    const { harness, page } = await visit();
    const categories = page.querySelectorAll<HTMLButtonElement>('.category');
    const picker = page.querySelector<HTMLSelectElement>('.mobile-category select')!;
    const summary = page.querySelector('#policy-summary')!;
    const overview = page.querySelector('.categories .status-overview')!;
    const review = overview.querySelector('dt')!;
    expect(review.textContent?.trim()).toBe('Beheerder beslist');
    expect(review.nextElementSibling?.textContent?.trim()).toBe(
      'Afwijkende draaidag, Ophalen/uitleen materiaal, Overig',
    );
    expect(categories[1].getAttribute('aria-describedby')).toBe(review.id);
    expect(picker.options[1].getAttribute('aria-describedby')).toBe(review.id);
    expect(categories[0].hasAttribute('aria-describedby')).toBe(false);
    expect(picker.options[0].hasAttribute('aria-describedby')).toBe(false);
    picker.value = 'draaidag';
    picker.dispatchEvent(new Event('change'));
    harness.detectChanges();
    expect(page.querySelector('.category[aria-pressed="true"]')?.textContent?.trim()).toBe(
      'Draaidag',
    );
    expect(page.querySelector('#policy-category')?.textContent?.trim()).toBe('Draaidag');
    expect(summary.textContent?.trim()).toBe('Zaterdag · 09:00–17:00 · 4× per maand');

    const end = page.querySelectorAll<HTMLSelectElement>('.fields-three select')[1];
    end.value = [...end.options].find((option) => option.textContent?.trim() === '19:00')!.value;
    end.dispatchEvent(new Event('change'));
    harness.detectChanges();
    expect(summary.textContent?.trim()).toBe('Zaterdag · 09:00–19:00 · 4× per maand');

    const mode = page.querySelector<HTMLSelectElement>('app-access-policy-editor select')!;
    mode.value = 'review';
    mode.dispatchEvent(new Event('change'));
    harness.detectChanges();
    expect(summary.textContent?.trim()).toBe('Beheerder beslist');
    expect(categories[0].getAttribute('aria-describedby')).toBe(review.id);
    expect(picker.options[0].getAttribute('aria-describedby')).toBe(review.id);
    expect(review.nextElementSibling?.textContent?.trim()).toBe(
      'Draaidag, Afwijkende draaidag, Ophalen/uitleen materiaal, Overig',
    );
    mode.value = 'block';
    mode.dispatchEvent(new Event('change'));
    harness.detectChanges();
    expect(summary.textContent?.trim()).toBe('Geblokkeerd');
    const blocked = overview.querySelector('dt')!;
    expect(blocked.textContent?.trim()).toBe('Geblokkeerd');
    expect(blocked.nextElementSibling?.textContent?.trim()).toBe('Draaidag');
    expect(review.nextElementSibling?.textContent?.trim()).toBe(
      'Afwijkende draaidag, Ophalen/uitleen materiaal, Overig',
    );
    expect(categories[0].getAttribute('aria-describedby')).toBe(blocked.id);
    expect(picker.options[0].getAttribute('aria-describedby')).toBe(blocked.id);
    expect(categories[0].textContent?.trim()).toBe('Draaidag');
    expect(picker.options[0].textContent?.trim()).toBe('Draaidag');

    categories[4].click();
    harness.detectChanges();
    expect(picker.value).toBe('voorbereiden-opruimen-programma');
    expect(
      page.querySelector('.category-picker-value[aria-hidden="true"]')?.textContent?.trim(),
    ).toBe('Voorbereiden/opruimen programma');
    expect(summary.textContent?.trim()).toBe('Vrijdag, Zaterdag · 16:00–21:00 · 2× per maand');
    expect(blocked.nextElementSibling?.textContent?.trim()).toBe('Draaidag');
    categories[0].click();
    harness.detectChanges();
    expect(picker.value).toBe('draaidag');
    expect(summary.textContent?.trim()).toBe('Geblokkeerd');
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

  it('seeds a qualifying example and preserves edited scenario inputs across categories', async () => {
    const { harness, page } = await visit();
    const categories = [...page.querySelectorAll<HTMLButtonElement>('.category')];
    const choose = (index: number) => {
      categories[index].click();
      harness.detectChanges();
    };
    const simulator = page.querySelector('app-access-policy-simulator')!;
    const count = simulator.querySelector<HTMLInputElement>('input[type=number]')!;
    const group = simulator.querySelector<HTMLSelectElement>('select')!;
    const change = (select: HTMLSelectElement, value: string) => {
      const option = [...select.options].find((item) => item.textContent?.trim() === value);
      select.value = option!.value;
      select.dispatchEvent(new Event('change'));
      harness.detectChanges();
    };
    choose(4);
    expect(count.value).toBe('0');
    expect(simulator.querySelector('.result')?.textContent).toContain('Automatisch goedgekeurd');
    const end = simulator.querySelectorAll<HTMLSelectElement>('select')[2];
    change(end, '16:45');
    change(group, 'bestuur@scpp.nl');
    count.value = '3';
    count.dispatchEvent(new Event('input'));
    choose(0);
    expect(
      simulator.querySelectorAll<HTMLSelectElement>('select')[2].selectedOptions[0].textContent,
    ).toContain('16:45');
    choose(2);
    expect(simulator).toBe(page.querySelector('app-access-policy-simulator'));
    expect(count.value).toBe('3');
    expect(group.value).toBe('bestuur@scpp.nl');
    expect(simulator.querySelector('.camp')?.textContent).toContain('42 uur');
    choose(4);
    expect(
      simulator.querySelectorAll<HTMLSelectElement>('select')[2].selectedOptions[0].textContent,
    ).toContain('16:45');
  });

  it('keeps an incomplete category visible in the overview until its month limit is fixed', async () => {
    const { harness, page } = await visit();
    const limit = page.querySelector<HTMLInputElement>('.month-limit input')!;
    const liveMessage = page.querySelector('#policy-month-error')!;
    const picker = page.querySelector<HTMLSelectElement>('.mobile-category select')!;
    const campOption = picker.options[2];
    const campButton = page.querySelectorAll<HTMLButtonElement>('.category')[2];
    const summary = page.querySelector('#policy-summary')!;
    const overview = page.querySelector('.categories .status-overview')!;
    expect(liveMessage.textContent?.trim()).toBe('');
    limit.value = '';
    limit.dispatchEvent(new Event('input'));
    harness.detectChanges();
    expect(limit.getAttribute('aria-describedby')).toContain(liveMessage.id);
    expect(limit.parentElement?.querySelector('[aria-live]')).toBe(liveMessage);
    expect(liveMessage.textContent).toContain('Vul een positief geheel aantal');
    expect(summary.textContent?.trim()).toBe('Regel onvolledig');
    const incomplete = overview.querySelector('dt')!;
    expect(incomplete.textContent?.trim()).toBe('Regel onvolledig');
    expect(incomplete.nextElementSibling?.textContent?.trim()).toBe('Kamp');
    expect(campButton.getAttribute('aria-describedby')).toBe(incomplete.id);
    expect(campOption.getAttribute('aria-describedby')).toBe(incomplete.id);
    expect(campButton.textContent?.trim()).toBe('Kamp');
    expect(campOption.textContent?.trim()).toBe('Kamp');

    picker.value = 'draaidag';
    picker.dispatchEvent(new Event('change'));
    harness.detectChanges();
    expect(summary.textContent?.trim()).toBe('Zaterdag · 09:00–17:00 · 4× per maand');
    expect(overview.querySelector('dt')).toBe(incomplete);
    expect(incomplete.nextElementSibling?.textContent?.trim()).toBe('Kamp');

    campButton.click();
    harness.detectChanges();
    const restoredLimit = page.querySelector<HTMLInputElement>('.month-limit input')!;
    restoredLimit.value = '2';
    restoredLimit.dispatchEvent(new Event('input'));
    harness.detectChanges();
    expect(summary.textContent?.trim()).toBe('Max. 96 uur · 2× per maand');
    expect(page.querySelector(`#${incomplete.id}`)).toBeNull();
    expect(campButton.hasAttribute('aria-describedby')).toBe(false);
    expect(campOption.hasAttribute('aria-describedby')).toBe(false);
    expect(page.querySelector('.shared-rules')?.textContent).toContain('Tussen 22:00 en 08:00');
  });
});
