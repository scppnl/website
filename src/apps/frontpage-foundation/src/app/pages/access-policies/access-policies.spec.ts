import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { EnvironmentProviders, Provider, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AccessPolicyDto } from '../../access-policies/access-policy-dto';
import { policyDto, policyDtos, unsaved } from '../../access-policies/access-policy-testing';
import { apiBody, apiErrorBody } from '../../api/api-response-testing';
import { routes } from '../../app.routes';
import { accessTokenInterceptor } from '../../auth/access-token.interceptor';
import { AccessTokenService } from '../../auth/access-token.service';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { AuthSessionService } from '../../auth/auth-session.service';
import {
  bookingManagerSession,
  managerSession,
  provideSessionStatus,
} from '../../auth/auth-session-testing';
import { ACCESS_API_BASE_URL } from '../../lock-access/access-api-config';

const policyUrl = '/beheer/toegangsbeleid';
const policiesUrl = 'https://api.example.org/access/policies';
const categoryNames = [
  'Draaidag',
  'Afwijkende draaidag',
  'Kamp',
  'Ophalen/uitleen materiaal',
  'Voorbereiden/opruimen programma',
  'Overig',
];

/** The requests are answered by hand, so the page cannot be waited for until it is stable while one is open. */
async function settle(harness: RouterTestingHarness) {
  await new Promise((resolve) => setTimeout(resolve));
  harness.detectChanges();
  await new Promise((resolve) => setTimeout(resolve));
  harness.detectChanges();
}

/** The names in all groups of the status overview together. */
function overviewNames(overview: Element) {
  return [...overview.querySelectorAll('dd')].flatMap((item) =>
    item.textContent!.trim().split(', '),
  );
}

describe('Toegangsbeleid in the management area', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  async function open(
    session = managerSession,
    providers: (Provider | EnvironmentProviders)[] = [],
  ) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideSessionStatus('signed-in', session),
        { provide: ACCESS_API_BASE_URL, useValue: 'https://api.example.org' },
        { provide: AUTH_API_BASE_URL, useValue: 'https://auth.example.org' },
        ...providers,
      ],
    });
    const harness = await RouterTestingHarness.create(policyUrl);
    await settle(harness);
    return {
      harness,
      page: harness.routeNativeElement as HTMLElement,
      http: TestBed.inject(HttpTestingController),
    };
  }

  async function visit(
    policies: AccessPolicyDto[] = policyDtos(),
    providers: (Provider | EnvironmentProviders)[] = [],
  ) {
    const opened = await open(managerSession, providers);
    opened.http.expectOne(policiesUrl).flush(apiBody(policies));
    await settle(opened.harness);
    const { harness, page, http } = opened;
    const one = <T extends HTMLElement = HTMLElement>(selector: string) =>
      page.querySelector<T>(selector)!;
    const button = (text: string) =>
      [...page.querySelectorAll('button')].find((item) => item.textContent?.trim() === text)!;
    const text = (selector: string) =>
      (page.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
    const click = async (label: string) => {
      button(label).click();
      await settle(harness);
    };
    const limit = async (value: string) => {
      const input = one<HTMLInputElement>('.month-limit input');
      input.value = value;
      input.dispatchEvent(new Event('input'));
      await settle(harness);
    };
    const category = async (index: number) => {
      page.querySelectorAll<HTMLButtonElement>('.category')[index].click();
      await settle(harness);
    };
    const groupBox = (address: string) =>
      [...page.querySelectorAll<HTMLLabelElement>('app-access-policy-editor .check')]
        .find((label) => label.textContent?.trim() === address)
        ?.querySelector<HTMLInputElement>('input');
    const addGroup = async (address: string) => {
      const field = one<HTMLInputElement>('app-access-policy-editor input[type="email"]');
      field.value = address;
      field.dispatchEvent(new Event('input'));
      one<HTMLButtonElement>('.add-group button').click();
      await settle(harness);
    };
    const put = (id: string) => http.expectOne(`${policiesUrl}/${id}`);
    return {
      harness,
      page,
      http,
      one,
      button,
      text,
      click,
      limit,
      category,
      groupBox,
      addGroup,
      put,
    };
  }

  it('exposes fixed categories and makes the current navigation link active, without calls from the simulator', async () => {
    const { harness, page, http } = await visit();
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
    // Nothing is changed yet, so only saving and undoing have nothing to do.
    expect(
      [...policy.querySelectorAll('button[disabled], button[aria-disabled]')].map((item) =>
        item.textContent?.trim(),
      ),
    ).toEqual(['Opslaan', 'Wijzigingen ongedaan maken']);
    expect(policy.textContent).not.toContain('Proefversie');

    const buttons = [...policy.querySelectorAll<HTMLButtonElement>('.switch button')];
    buttons[1].click();
    harness.detectChanges();
    expect(policy.querySelector('#policy-simulation')?.textContent).toContain('42 uur');
    const rental = policy.querySelector<HTMLInputElement>('.rental input')!;
    rental.click();
    harness.detectChanges();
    expect(policy.querySelector('.result')?.textContent).toContain('Indienen is niet mogelijk');
    http.verify();
    await harness.navigateByUrl('/beheer/toegangsaanvragen');
    await settle(harness);
    http.expectOne((request) => request.url.endsWith('/access/requests')).flush(apiBody([]));
    await harness.fixture.whenStable();
    harness.detectChanges();
    expect(page.querySelector('app-access-policies')).toBeNull();
    expect(page.querySelector('nav [aria-current="page"]')?.textContent?.trim()).toBe(
      'Toegangsaanvragen',
    );
    await harness.navigateByUrl(policyUrl);
    expect(TestBed.inject(Router).url).toBe(policyUrl);
    expect(page.querySelector('app-access-requests')).toBeNull();
    // Opened again, the page reads the rules once more.
    await settle(harness);
    http.expectOne(policiesUrl).flush(apiBody(policyDtos()));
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
    expect(categories[0].getAttribute('aria-describedby')).toBe('policy-status-auto');
    expect(picker.options[0].getAttribute('aria-describedby')).toBe('policy-status-auto');
    const automatic = () =>
      overview.querySelector('#policy-status-auto')?.nextElementSibling?.textContent?.trim();
    const allOnce = [...categoryNames].sort();
    expect(automatic()).toBe('Draaidag, Kamp, Voorbereiden/opruimen programma');
    expect(overviewNames(overview).sort()).toEqual(allOnce);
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
    expect(categories[0].getAttribute('aria-describedby')).toBe(
      `${review.id} policy-unsaved-draaidag`,
    );
    expect(picker.options[0].getAttribute('aria-describedby')).toBe(review.id);
    expect(review.nextElementSibling?.textContent?.trim()).toBe(
      'Draaidag, Afwijkende draaidag, Ophalen/uitleen materiaal, Overig',
    );
    expect(automatic()).toBe('Kamp, Voorbereiden/opruimen programma');
    expect(overviewNames(overview).sort()).toEqual(allOnce);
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
    expect(categories[0].getAttribute('aria-describedby')).toBe(
      `${blocked.id} policy-unsaved-draaidag`,
    );
    expect(picker.options[0].getAttribute('aria-describedby')).toBe(blocked.id);
    expect(automatic()).toBe('Kamp, Voorbereiden/opruimen programma');
    expect(overviewNames(overview).sort()).toEqual(allOnce);
    expect(categories[0].textContent?.trim()).toBe('Draaidag');
    expect(picker.options[0].textContent?.trim()).toBe('Draaidag · niet opgeslagen');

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
    const { harness, page, groupBox, category } = await visit();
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
    expect(groupBox('extra@example.org')!.checked).toBe(true);
    await category(0);
    expect(groupBox('extra@example.org')!.checked).toBe(false);
    await category(2);
    expect(groupBox('extra@example.org')!.checked).toBe(true);
    const again = page.querySelector<HTMLInputElement>(
      'app-access-policy-editor input[type="email"]',
    )!;
    page.querySelector<HTMLElement>('.policy-card details summary')!.click();
    again.value = 'extra@example.org';
    again.dispatchEvent(new Event('input'));
    page.querySelector<HTMLButtonElement>('.add-group button')!.click();
    harness.detectChanges();
    expect(page.querySelector('#policy-group-error')?.textContent).toContain('al geselecteerd');
    [...page.querySelectorAll<HTMLButtonElement>('.category')][0].click();
    harness.detectChanges();
    expect(page.querySelector('#policy-category')?.textContent).toContain('Draaidag');
    expect(page.querySelector('app-access-policy-editor')?.textContent).toContain(
      'Alleen zaterdag',
    );
  });

  it('keeps the editor out of the management view for reservation-only staff, and loads nothing', async () => {
    const { page, http } = await open(bookingManagerSession);
    http.expectNone(policiesUrl);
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

  it('lists every category once in the only group when all rules are automatic', async () => {
    const automatic = Object.fromEntries(
      policyDtos().map(({ category }) => [category, { mode: 'auto' as const }]),
    );
    const { page } = await visit(policyDtos(automatic));
    const overview = page.querySelector('.categories .status-overview')!;
    expect([...overview.querySelectorAll('dt')].map((item) => item.id)).toEqual([
      'policy-status-auto',
    ]);
    expect(overviewNames(overview)).toEqual(categoryNames);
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
    expect(campButton.getAttribute('aria-describedby')).toBe(
      `${incomplete.id} policy-unsaved-kamp`,
    );
    expect(campOption.getAttribute('aria-describedby')).toBe(incomplete.id);
    expect(campButton.textContent?.trim()).toBe('Kamp');
    expect(campOption.textContent?.trim()).toBe('Kamp · niet opgeslagen');
    const automatic = () =>
      overview.querySelector('#policy-status-auto')?.nextElementSibling?.textContent?.trim();
    const allOnce = [...categoryNames].sort();
    expect(automatic()).toBe('Draaidag, Voorbereiden/opruimen programma');
    expect(overviewNames(overview).sort()).toEqual(allOnce);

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
    expect(campButton.getAttribute('aria-describedby')).toBe('policy-status-auto');
    expect(campOption.getAttribute('aria-describedby')).toBe('policy-status-auto');
    expect(automatic()).toBe('Draaidag, Kamp, Voorbereiden/opruimen programma');
    expect(overviewNames(overview).sort()).toEqual(allOnce);
    expect(page.querySelector('.shared-rules')?.textContent).toContain('Tussen 22:00 en 08:00');
  });

  it('says that it is loading, and offers another try after a failure', async () => {
    const { harness, page, http } = await open();
    expect(page.querySelector('[role="status"]')?.textContent).toContain('Toegangsbeleid laden');
    expect(page.querySelector('.policy-card')).toBeNull();

    http
      .expectOne(policiesUrl)
      .flush(apiErrorBody(503, 'unavailable'), { status: 503, statusText: 'Unavailable' });
    await settle(harness);
    const failed = page.querySelector('.state[role="alert"]')!;
    expect(failed.textContent).toContain('kon niet worden geladen');
    expect(failed.textContent).toContain('4bf92f3577b34da6a3ce929d0e0e4736');

    // Nothing was pressed yet: the first load does not move focus.
    expect(failed.contains(document.activeElement)).toBe(false);

    failed.querySelector('button')!.click();
    await settle(harness);
    http
      .expectOne(policiesUrl)
      .flush(apiErrorBody(503, 'unavailable'), { status: 503, statusText: 'Unavailable' });
    await settle(harness);
    const retry = page.querySelector<HTMLButtonElement>('.state button')!;
    expect(document.activeElement).toBe(retry);

    retry.click();
    await settle(harness);
    http.expectOne(policiesUrl).flush(apiBody(policyDtos()));
    await settle(harness);
    expect(page.querySelector('.policy-card')).toBeTruthy();
    expect(document.activeElement).toBe(page.querySelector('h1'));
  });

  it('reads the rules again when the page is opened again, keeping what is shown and changed', async () => {
    const { harness, one, text, limit, category, http } = await visit();
    await category(0);
    await limit('7');
    const reopen = async () => {
      await harness.navigateByUrl('/beheer/toegangsaanvragen');
      await settle(harness);
      http
        .match((request) => request.url.endsWith('/access/requests'))
        .forEach((call) => call.flush(apiBody([])));
      await harness.navigateByUrl(policyUrl);
      await settle(harness);
    };

    await reopen();
    const read = http.expectOne(policiesUrl);
    // The rules that were read before stay on screen.
    expect(harness.routeNativeElement!.querySelector('.policy-card')).toBeTruthy();
    expect(harness.routeNativeElement!.querySelector('.loading')).toBeNull();
    read.flush(
      apiBody(
        policyDtos({
          draaidag: { monthlyLimit: 9, revision: 'draaidag-r9' },
          kamp: {
            monthlyLimit: 3,
            revision: 'kamp-r9',
            updatedBy: { email: 'ruud@scpp.nl', name: 'Ruud Hermans' },
          },
        }),
      ),
    );
    await settle(harness);
    const reopened = harness.routeNativeElement!;
    expect(reopened.querySelector('.policy-changed')?.textContent).toContain('Ruud Hermans');
    expect(reopened.querySelector<HTMLInputElement>('.month-limit input')!.value).toBe('3');
    reopened.querySelectorAll<HTMLButtonElement>('.category')[0].click();
    await settle(harness);
    expect(reopened.querySelector<HTMLInputElement>('.month-limit input')!.value).toBe('7');
  });

  it('shows an answer of an older API as a failed load, not as an empty page', async () => {
    const { harness, page, http } = await open();
    http.expectOne(policiesUrl).flush(null, { status: 404, statusText: 'Not Found' });
    await settle(harness);

    expect(page.querySelector('.state[role="alert"]')).toBeTruthy();
    expect(page.querySelector('.policy-card')).toBeNull();
  });

  it('shows who changed a category last, or that nobody set a rule yet', async () => {
    const { text, category } = await visit(policyDtos({ overig: unsaved }));
    expect(text('.policy-changed')).toBe(
      'Laatst gewijzigd door Karin Willems op 21 dec 2026 om 10:30',
    );

    await category(5);
    expect(text('.policy-changed')).toContain('Nog niemand heeft een regel ingesteld');
  });

  it('marks an unsaved category until the change is undone, in both views', async () => {
    const { page, button, text, click, limit, category, one } = await visit();
    expect(button('Opslaan').disabled).toBe(true);

    await limit('5');
    expect(text('#policy-unsaved-kamp')).toBe('Niet opgeslagen');
    expect(one('.category[aria-pressed="true"]').getAttribute('aria-describedby')).toBe(
      'policy-status-auto policy-unsaved-kamp',
    );
    expect(one('.mobile-category select').getAttribute('aria-describedby')).toBe(
      'policy-summary policy-unsaved-picker',
    );
    await category(5);
    expect(page.querySelector('#policy-unsaved-picker')).toBeNull();
    expect(button('Opslaan').disabled).toBe(true);
    await category(2);
    await click('Proefaanvraag');
    expect(button('Opslaan').disabled).toBe(false);
    expect(page.querySelector('#policy-simulation')?.textContent).toContain('0 van 5 goedgekeurd');

    await click('Wijzigingen ongedaan maken');
    expect(page.querySelector('.unsaved')).toBeNull();
    expect(one<HTMLInputElement>('.month-limit input').value).toBe('2');
    expect(document.activeElement).toBe(one('.save__notice'));
    expect(text('.save__notice')).toContain('ongedaan gemaakt');
  });

  it('saves a rule on its revision, says so and focuses the message', async () => {
    const { harness, page, button, text, limit, one, put } = await visit();
    await limit('5');

    button('Opslaan').click();
    button('Opslaan').click();
    await settle(harness);
    const call = put('kamp');
    expect(call.request.headers.get('If-Match')).toBe('"kamp-r1"');
    expect(Object.keys(call.request.body as object)).toEqual([
      'mode',
      'groups',
      'monthlyLimit',
      'days',
      'start',
      'end',
      'maximumDuration',
      'locks',
      'allowOvernight',
    ]);
    expect(call.request.body).toMatchObject({ monthlyLimit: 5 });
    expect(button('Opslaan…').disabled).toBe(true);
    call.flush(apiBody(policyDto('kamp', { monthlyLimit: 5, revision: 'kamp-r2' })));
    await settle(harness);

    expect(text('.save__notice')).toContain('De regel is opgeslagen');
    expect(one('.save__notice').getAttribute('role')).toBe('status');
    expect(document.activeElement).toBe(one('.save__notice'));
    expect(page.querySelector('.unsaved')).toBeNull();
    expect(button('Opslaan').disabled).toBe(true);
  });

  it('keeps the other changes while the stored rule is loaded after a conflict', async () => {
    const { harness, button, text, click, limit, category, one, put, http } = await visit();
    await category(0);
    await limit('7');
    await category(2);
    await limit('5');
    await click('Opslaan');
    put('kamp').flush(apiErrorBody(412, 'precondition-failed'), {
      status: 412,
      statusText: 'Precondition Failed',
    });
    await settle(harness);

    expect(text('.save__problem')).toContain('Iemand anders heeft deze regel intussen opgeslagen');
    expect(one('.save__problem').getAttribute('role')).toBe('alert');
    expect(document.activeElement).toBe(one('.save__problem'));
    await limit('6');
    expect(button('Opslaan').disabled).toBe(true);

    await click('Opgeslagen regel laden');
    http
      .expectOne(policiesUrl)
      .flush(apiBody(policyDtos({ kamp: { monthlyLimit: 3, revision: 'kamp-r9' } })));
    await settle(harness);
    expect(one<HTMLInputElement>('.month-limit input').value).toBe('3');
    expect(document.activeElement).toBe(one('.save__notice'));
    expect(text('.save__notice')).toBe('De opgeslagen regel is geladen.');
    await category(0);
    expect(one<HTMLInputElement>('.month-limit input').value).toBe('7');
    expect(button('Opslaan').disabled).toBe(false);
  });

  it('names the refused groups with the reason until the groups are edited', async () => {
    const { harness, page, text, click, limit, put, addGroup } = await visit();
    await addGroup('weg@scpp.nl');
    await click('Opslaan');
    put('kamp').flush(
      apiErrorBody(400, 'validation-failed', {
        'groups-unknown': ['weg@scpp.nl'],
        'groups-not-security': ['leiding@scpp.nl'],
        'groups-unreadable': ['bestuur@scpp.nl'],
      }),
      { status: 400, statusText: 'Bad Request' },
    );
    await settle(harness);

    expect(
      [...page.querySelectorAll('.save__problem li')].map((item) =>
        item.textContent?.replace(/\s+/g, ' ').trim(),
      ),
    ).toEqual([
      'Deze groepen bestaan niet in Google Workspace: weg@scpp.nl',
      'Dit zijn geen beveiligingsgroepen, want het label Beveiliging ontbreekt: leiding@scpp.nl',
      'Deze groepen kunnen niet worden gelezen. Controleer het adres en of de toegangs-API de rol Groepslezer heeft: bestuur@scpp.nl',
    ]);
    await limit('5');
    expect(text('.save__problem')).toContain('weg@scpp.nl');
    await addGroup('nog@scpp.nl');
    expect(page.querySelector('.save__problem')).toBeNull();
  });

  it.each([
    [401, 'Je bent niet meer ingelogd'],
    [403, 'Je mag het toegangsbeleid niet wijzigen'],
    [503, 'Het opslaan kon niet worden bevestigd'],
    [400, 'De regel is niet aangenomen'],
  ])('explains a save that answers %i and keeps the change', async (status, message) => {
    const { harness, page, button, text, click, limit, put } = await visit();
    await limit('5');
    await click('Opslaan');
    put('kamp').flush(apiErrorBody(status, 'error'), { status, statusText: 'Error' });
    await settle(harness);

    expect(text('.save__problem')).toContain(message);
    expect(page.querySelector('.save__problem a')?.getAttribute('target') ?? null).toBe(
      status === 401 ? '_blank' : null,
    );
    if (status === 401) {
      // Signing in again leads back to this page.
      expect(page.querySelector('.save__problem a')?.getAttribute('href')).toContain(
        'return=%2Fbeheer%2Ftoegangsbeleid',
      );
    }
    expect(page.querySelector('#policy-unsaved-kamp')).toBeTruthy();
    expect(button('Opslaan').disabled).toBe(false);
  });

  it('does not save a maximum outside 1 to 999, but does save an empty one', async () => {
    const { harness, button, text, click, limit, one, put } = await visit();
    for (const value of ['0', '1000', '2.5']) {
      await limit(value);
      expect(button('Opslaan').disabled).toBe(true);
      expect(text('#policy-month-error')).toContain('Vul een positief geheel aantal');
      expect(text('.save__hint')).toContain('dus je kunt niet opslaan');
      expect(text('#policy-summary'), value).toBe('Regel onvolledig');
      expect(text('#policy-status-incomplete + dd'), value).toBe('Kamp');
      expect(text('#policy-status-auto + dd'), value).toBe(
        'Draaidag, Voorbereiden/opruimen programma',
      );
    }
    await limit('');
    expect(button('Opslaan').disabled).toBe(false);
    expect(text('#policy-month-error')).toContain('Vul een positief geheel aantal');

    await click('Opslaan');
    const call = put('kamp');
    expect(call.request.body).toMatchObject({ monthlyLimit: null });
    call.flush(apiBody(policyDto('kamp', { monthlyLimit: null, revision: 'kamp-r2' })));
    await settle(harness);
    expect(one<HTMLInputElement>('.month-limit input').value).toBe('');
  });

  it('opens group addition when there is no group, and takes no more than ten', async () => {
    const none = Object.fromEntries(policyDtos().map(({ category }) => [category, { groups: [] }]));
    const { text, one, addGroup, groupBox, harness } = await visit(policyDtos(none));
    expect(one<HTMLDetailsElement>('app-access-policy-editor details').open).toBe(true);

    for (let index = 0; index < 10; index++) await addGroup(`groep${index}@scpp.nl`);
    expect(one<HTMLDetailsElement>('app-access-policy-editor details').open).toBe(true);
    await addGroup('groep10@scpp.nl');
    expect(text('#policy-group-error')).toContain('hoogstens 10 groepen');
    expect(groupBox('groep10@scpp.nl')).toBeUndefined();

    groupBox('groep0@scpp.nl')!.click();
    await settle(harness);
    await addGroup('groep10@scpp.nl');
    expect(groupBox('groep10@scpp.nl')!.checked).toBe(true);
  });

  it('refuses to tick an eleventh group', async () => {
    const groups = Array.from({ length: 10 }, (_, index) => `groep${index}@scpp.nl`);
    const { text, groupBox, harness } = await visit(
      policyDtos({ kamp: { groups }, overig: { groups: ['extra@scpp.nl'] } }),
    );

    groupBox('extra@scpp.nl')!.click();
    await settle(harness);

    expect(groupBox('extra@scpp.nl')!.checked).toBe(false);
    expect(text('app-access-policy-editor [role="alert"]')).toContain('hoogstens 10 groepen');
  });

  it('starts the simulator on a group of the shown rule until the manager picks one', async () => {
    const { harness, one, category } = await visit(
      policyDtos({ overig: { groups: [] }, draaidag: { groups: ['stam@scpp.nl'] } }),
    );
    const group = () => one<HTMLSelectElement>('app-access-policy-simulator select');
    const chosen = () => group().selectedOptions[0].textContent?.trim();
    expect(chosen()).toBe('leiding@scpp.nl');

    await category(0);
    expect(chosen()).toBe('stam@scpp.nl');
    await category(5);
    expect(chosen()).toBe('Geen van deze groepen');

    group().value = [...group().options].find(
      (option) => option.textContent?.trim() === 'materiaal@scpp.nl',
    )!.value;
    group().dispatchEvent(new Event('change'));
    await settle(harness);
    await category(0);
    expect(chosen()).toBe('materiaal@scpp.nl');
  });

  /**
   * The real interceptor, with a sign-in that another tab can change: `signIn` swaps the session cookie, which the page only
   * learns about when it checks the session again. A token is cached until it is refused, like the real one.
   */
  function otherTab() {
    let cookie = managerSession;
    let cached: string | null = null;
    const shown = signal(managerSession);
    const providers = [
      provideHttpClient(withInterceptors([accessTokenInterceptor])),
      provideHttpClientTesting(),
      {
        provide: AuthSessionService,
        useValue: {
          available: true,
          status: signal('signed-in'),
          session: shown,
          signedOut: signal(false),
          load: async () => {
            shown.set(cookie);
            return cookie;
          },
          ensureLoaded: async () => shown(),
          current: async () => shown(),
        },
      },
      {
        provide: AccessTokenService,
        useValue: {
          get: async () =>
            (cached ??= `header.${btoa(JSON.stringify({ email: cookie.email }))}.signature`),
          invalidate: () => (cached = null),
        },
      },
    ];
    return {
      providers,
      signIn: () => (cookie = { ...managerSession, email: 'piet@scpp.nl', name: 'Piet Peters' }),
      expireToken: () => (cached = null),
    };
  }

  it.each(['the cached token has run out', 'the save is answered with a 401'])(
    "does not save one manager's change as another when %s",
    async (moment) => {
      const tab = otherTab();
      const { harness, page, button, text, limit, category, one, put, http } = await visit(
        policyDtos(),
        tab.providers,
      );
      await limit('5');
      tab.signIn();

      if (moment === 'the cached token has run out') {
        tab.expireToken();
        button('Opslaan').click();
      } else {
        button('Opslaan').click();
        await settle(harness);
        put('kamp').flush(apiErrorBody(401, 'unauthorized'), {
          status: 401,
          statusText: 'Unauthorized',
        });
      }
      await settle(harness);

      // Nothing more is sent: only the rules are read, for the manager who is signed in now.
      http.expectNone(`${policiesUrl}/kamp`);
      http.expectOne(policiesUrl).flush(apiBody(policyDtos()));
      await settle(harness);
      expect(text('.account-changed')).toBe(
        'Je bent nu ingelogd met een ander account. Je wijzigingen zijn niet opgeslagen en zijn vervallen.',
      );
      expect(one('.account-changed').getAttribute('role')).toBe('alert');
      expect(document.activeElement).toBe(one('.account-changed'));
      expect(one<HTMLInputElement>('.month-limit input').value).toBe('2');
      expect(page.querySelector('.unsaved')).toBeNull();

      await category(0);
      expect(page.querySelector('.account-changed')).toBeNull();
    },
  );

  it('forgets the message about another account when the page is left', async () => {
    const tab = otherTab();
    const { harness, page, button, limit, http } = await visit(policyDtos(), tab.providers);
    await limit('5');
    tab.signIn();
    tab.expireToken();
    button('Opslaan').click();
    await settle(harness);
    http.expectOne(policiesUrl).flush(apiBody(policyDtos()));
    await settle(harness);
    expect(page.querySelector('.account-changed')).toBeTruthy();

    await harness.navigateByUrl('/beheer/toegangsaanvragen');
    await settle(harness);
    http
      .match((request) => request.url.endsWith('/access/requests'))
      .forEach((call) => call.flush(apiBody([])));
    await harness.navigateByUrl(policyUrl);
    await settle(harness);
    http.expectOne(policiesUrl).flush(apiBody(policyDtos()));
    await settle(harness);

    expect(harness.routeNativeElement!.querySelector('.policy-card')).toBeTruthy();
    expect(harness.routeNativeElement!.querySelector('.account-changed')).toBeNull();
  });

  it.each(['succeeds', 'fails'])(
    'closes the editor while the stored rule is loaded, and opens it again when that %s',
    async (ending) => {
      const { harness, button, click, limit, category, one, put, http } = await visit();
      await limit('5');
      await click('Opslaan');
      put('kamp').flush(apiErrorBody(412, 'precondition-failed'), {
        status: 412,
        statusText: 'Precondition Failed',
      });
      await settle(harness);
      const rules = () => one<HTMLFieldSetElement>('fieldset.rules-lock');
      expect(rules().disabled).toBe(false);
      expect(rules().getAttribute('aria-label')).toBe('Regels voor Kamp');

      await click('Opgeslagen regel laden');
      expect(rules().disabled).toBe(true);
      expect(one<HTMLInputElement>('.month-limit input').matches(':disabled')).toBe(true);
      expect(button('Laden…').disabled).toBe(true);
      // Another category stays open.
      await category(0);
      expect(rules().disabled).toBe(false);
      await category(2);
      expect(rules().disabled).toBe(true);

      const read = http.expectOne(policiesUrl);
      if (ending === 'succeeds') {
        read.flush(apiBody(policyDtos({ kamp: { monthlyLimit: 3, revision: 'kamp-r9' } })));
      } else {
        read.flush(apiErrorBody(503, 'unavailable'), { status: 503, statusText: 'Unavailable' });
      }
      await settle(harness);
      expect(rules().disabled).toBe(false);
      await limit('6');
      expect(one<HTMLInputElement>('.month-limit input').value).toBe('6');
      expect(one('.category-slot--changed')).toBeTruthy();
    },
  );
});
