import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { apiBody, apiErrorBody } from '../../api/api-response-testing';

const sessionUrl = 'https://auth.example.nl/auth/session';
const signedIn = {
  email: 'jan@scpp.nl',
  name: 'Jan Jansen',
  expiresAt: '2026-11-21T20:00:00Z',
  permissions: [],
};
type Answer = 'signed-in' | 'signed-out' | 'unavailable';

async function settle(harness: RouterTestingHarness) {
  await new Promise((resolve) => setTimeout(resolve));
  await harness.fixture.whenStable();
  harness.detectChanges();
}

function answer(http: HttpTestingController, kind: Answer, permissions: string[] = []) {
  const request = http.expectOne(sessionUrl);
  if (kind === 'signed-in') request.flush(apiBody({ ...signedIn, permissions }));
  else if (kind === 'signed-out') request.flush(null, { status: 401, statusText: 'Unauthorized' });
  else request.flush('later', { status: 503, statusText: 'Service Unavailable' });
}

describe('foundation /beheer protection', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AUTH_API_BASE_URL, useValue: 'https://auth.example.nl' },
      ],
    }),
  );
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  async function open(kind: Answer) {
    const harness = await RouterTestingHarness.create('/beheer/toegangsaanvragen');
    await harness.fixture.whenStable();
    const http = TestBed.inject(HttpTestingController);
    // Until the answer arrives, the page is the placeholder and no management page exists.
    expect((harness.routeNativeElement as HTMLElement).querySelector('app-access-requests')).toBeNull();
    answer(http, kind);
    await settle(harness);
    return { harness, element: harness.routeNativeElement as HTMLElement, http };
  }

  it('shows only a placeholder until the session is known', async () => {
    const harness = await RouterTestingHarness.create('/beheer/toegangsaanvragen');
    await harness.fixture.whenStable();
    const element = harness.routeNativeElement as HTMLElement;

    expect(element.querySelector('h1')?.textContent).toContain('Beheeromgeving');
    expect(element.textContent).toContain('Sessie controleren');
    expect(element.querySelector('app-access-requests, router-outlet')).toBeNull();
    answer(TestBed.inject(HttpTestingController), 'signed-out');
    await settle(harness);
  });

  it('sends a visitor who is not signed in to the sign-in page, which leads back to the page they wanted', async () => {
    const { harness } = await open('signed-out');

    expect(TestBed.inject(Router).url).toBe('/inloggen?return=%2Fbeheer%2Ftoegangsaanvragen');
    expect((harness.routeNativeElement as HTMLElement).querySelector('h1')?.textContent).toContain(
      'Welkom terug',
    );
  });

  it('shows the pages, the signed-in user and a sign-out button when signed in', async () => {
    const { element } = await open('signed-in');

    expect(TestBed.inject(Router).url).toBe('/beheer/toegangsaanvragen');
    expect(element.querySelector('app-access-requests')).toBeTruthy();
    expect(element.querySelector('[data-testid="account"]')?.textContent).toContain('Jan Jansen');
    expect(element.querySelector('.account__signout')?.textContent).toContain('Uitloggen');
  });

  it('signs out from the header and lands on the sign-in page', async () => {
    const { harness, element, http } = await open('signed-in');

    (element.querySelector('.account__signout') as HTMLButtonElement).click();
    const request = http.expectOne(sessionUrl);
    expect(request.request.method).toBe('DELETE');
    request.flush(apiBody(), { status: 200, statusText: 'OK' });
    await settle(harness);

    expect(TestBed.inject(Router).url).toBe('/inloggen');
    expect((harness.routeNativeElement as HTMLElement).textContent).toContain('Je bent uitgelogd');
  });

  it('stays put and shows an error when signing out fails', async () => {
    const { harness, element, http } = await open('signed-in');

    (element.querySelector('.account__signout') as HTMLButtonElement).click();
    http.expectOne(sessionUrl).flush(null, { status: 403, statusText: 'Forbidden' });
    await settle(harness);

    expect(TestBed.inject(Router).url).toBe('/beheer/toegangsaanvragen');
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Uitloggen is mislukt');
  });

  it('offers a retry, without showing the pages, when the session cannot be checked', async () => {
    const { harness, element, http } = await open('unavailable');

    expect(element.querySelector('app-access-requests')).toBeNull();
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('konden niet controleren');

    (element.querySelector('main .btn') as HTMLButtonElement).click();
    answer(http, 'signed-in');
    await settle(harness);
    expect(element.querySelector('app-access-requests')).toBeTruthy();
  });

  it('guards navigation into /beheer once the app is running', async () => {
    const harness = await RouterTestingHarness.create('/');
    await harness.fixture.whenStable();
    const http = TestBed.inject(HttpTestingController);

    const navigation = TestBed.inject(Router).navigateByUrl('/beheer/toegangsaanvragen');
    await new Promise((resolve) => setTimeout(resolve));
    answer(http, 'signed-out');
    await navigation;
    await settle(harness);

    expect(TestBed.inject(Router).url).toBe('/inloggen?return=%2Fbeheer%2Ftoegangsaanvragen');
  });

  it('leads a signed-out visitor of the access policy back to it after signing in', async () => {
    const harness = await RouterTestingHarness.create('/');
    await harness.fixture.whenStable();
    const http = TestBed.inject(HttpTestingController);

    const navigation = TestBed.inject(Router).navigateByUrl('/beheer/toegangsbeleid');
    await new Promise((resolve) => setTimeout(resolve));
    answer(http, 'signed-out');
    await navigation;
    await settle(harness);

    expect(TestBed.inject(Router).url).toBe('/inloggen?return=%2Fbeheer%2Ftoegangsbeleid');
  });

  it('leads a signed-out visitor who opens the access policy directly back to it after signing in', async () => {
    const harness = await RouterTestingHarness.create('/beheer/toegangsbeleid');
    await harness.fixture.whenStable();
    answer(TestBed.inject(HttpTestingController), 'signed-out');
    await settle(harness);

    expect(TestBed.inject(Router).url).toBe('/inloggen?return=%2Fbeheer%2Ftoegangsbeleid');
    const signIn = (harness.routeNativeElement as HTMLElement).querySelector(
      'app-google-sign-in-button a',
    );
    expect(signIn?.getAttribute('href')).toBe(
      'https://auth.example.nl/auth/google?return=%2Fbeheer%2Ftoegangsbeleid',
    );
  });

  it('keeps the request a link names when it sends a visitor to the sign-in page', async () => {
    const harness = await RouterTestingHarness.create('/');
    await harness.fixture.whenStable();
    const http = TestBed.inject(HttpTestingController);

    const navigation = TestBed.inject(Router).navigateByUrl(
      '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09?x=1#top',
    );
    await new Promise((resolve) => setTimeout(resolve));
    answer(http, 'signed-out');
    await navigation;
    await settle(harness);

    expect(TestBed.inject(Router).url).toBe(
      '/inloggen?return=%2Fbeheer%2Ftoegangsaanvragen%2FAbCdEfGhIjKlMnOpQr09',
    );
  });

  it('keeps one reservation, but not its query string or fragment, through signing in', async () => {
    const harness = await RouterTestingHarness.create('/');
    await harness.fixture.whenStable();
    const http = TestBed.inject(HttpTestingController);

    const navigation = TestBed.inject(Router).navigateByUrl(
      '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f?x=1#top',
    );
    await new Promise((resolve) => setTimeout(resolve));
    answer(http, 'signed-out');
    await navigation;
    await settle(harness);

    expect(TestBed.inject(Router).url).toBe(
      '/inloggen?return=%2Fbeheer%2Freserveringen%2F0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f',
    );
  });

  it('keeps the request of an older link, made while the app is running, through signing in', async () => {
    const harness = await RouterTestingHarness.create('/');
    await harness.fixture.whenStable();
    const http = TestBed.inject(HttpTestingController);

    const navigation = TestBed.inject(Router).navigateByUrl(
      '/beheer/toegangsaanvragen?aanvraag=AbCdEfGhIjKlMnOpQr09',
    );
    await new Promise((resolve) => setTimeout(resolve));
    answer(http, 'signed-out');
    await navigation;
    await settle(harness);

    expect(TestBed.inject(Router).url).toBe(
      '/inloggen?return=%2Fbeheer%2Ftoegangsaanvragen%2FAbCdEfGhIjKlMnOpQr09',
    );
  });

  it('does not keep a link that is not a page the visitor can return to', async () => {
    const harness = await RouterTestingHarness.create('/');
    await harness.fixture.whenStable();
    const http = TestBed.inject(HttpTestingController);

    const navigation = TestBed.inject(Router).navigateByUrl('/beheer/toegangsaanvragen/kort');
    await new Promise((resolve) => setTimeout(resolve));
    answer(http, 'signed-out');
    await navigation;
    await settle(harness);

    expect(TestBed.inject(Router).url).toBe('/inloggen');
  });
});

describe('foundation /beheer navigation and landing', () => {
  const access = 'access-requests.manage';
  const bookings = 'bookings.manage';

  beforeEach(() =>
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AUTH_API_BASE_URL, useValue: 'https://auth.example.nl' },
      ],
    }),
  );
  afterEach(() => {
    const http = TestBed.inject(HttpTestingController);
    // The pages load their own data once they are open; what they ask for is not what these tests are about.
    for (const request of http.match(() => true)) request.flush(apiBody([]));
    http.verify();
  });

  async function visit(url: string, kind: Answer, permissions: string[] = []) {
    const http = TestBed.inject(HttpTestingController);
    const creation = RouterTestingHarness.create(url);
    // `/beheer` waits for the session to know where to go; a page asks for it once it is shown (it is loaded lazily).
    let asked = http.match(sessionUrl);
    for (let tries = 0; asked.length === 0 && tries < 50; tries++) {
      await new Promise((resolve) => setTimeout(resolve, 5));
      asked = http.match(sessionUrl);
    }
    expect(asked.length).toBe(1);
    if (kind === 'signed-in') asked[0].flush(apiBody({ ...signedIn, permissions }));
    else asked[0].flush(null, { status: 401, statusText: 'Unauthorized' });
    const harness = await creation;
    await settle(harness);
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  function links(element: HTMLElement): string[] {
    return [...element.querySelectorAll('#admin-nav a')].map((a) => a.textContent?.trim() ?? '');
  }

  it('links the access requests for the people who manage them', async () => {
    const { element } = await visit('/beheer/toegangsaanvragen', 'signed-in', [access]);

    expect(links(element)).toEqual(['Toegangsaanvragen', 'Toegangsbeleid', 'Naar de website']);
  });

  it('marks only the access requests as current while a request is open', async () => {
    const { element } = await visit('/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09', 'signed-in', [
      access,
    ]);

    expect(
      [...element.querySelectorAll('#admin-nav [aria-current="page"]')].map((link) =>
        link.textContent?.trim(),
      ),
    ).toEqual(['Toegangsaanvragen']);
  });

  it('links the reservations for the rental team, and not the access requests', async () => {
    const { element } = await visit('/beheer/reserveringen', 'signed-in', [bookings]);

    expect(links(element)).toEqual(['Reserveringen', 'Naar de website']);
    expect(element.querySelector('app-reservations')).toBeTruthy();
  });

  it('links both pages for someone who manages both', async () => {
    const { element } = await visit('/beheer/toegangsaanvragen', 'signed-in', [access, bookings]);

    expect(links(element)).toEqual([
      'Toegangsaanvragen',
      'Toegangsbeleid',
      'Reserveringen',
      'Naar de website',
    ]);
  });

  it('links neither page for someone who manages nothing', async () => {
    const { element } = await visit('/beheer/toegangsaanvragen', 'signed-in', []);

    expect(links(element)).toEqual(['Naar de website']);
  });

  it('sends /beheer to the access requests for someone who manages them', async () => {
    await visit('/beheer', 'signed-in', [access]);

    expect(TestBed.inject(Router).url).toBe('/beheer/toegangsaanvragen');
  });

  it('sends /beheer to the reservations for someone who only manages those', async () => {
    await visit('/beheer', 'signed-in', [bookings]);

    expect(TestBed.inject(Router).url).toBe('/beheer/reserveringen');
  });

  it('sends /beheer to the access requests first for someone who manages both', async () => {
    await visit('/beheer', 'signed-in', [bookings, access]);

    expect(TestBed.inject(Router).url).toBe('/beheer/toegangsaanvragen');
  });

  it('sends /beheer to the access requests, which explain the missing access, for someone who manages nothing', async () => {
    await visit('/beheer', 'signed-in', []);

    expect(TestBed.inject(Router).url).toBe('/beheer/toegangsaanvragen');
  });

  it('sends /beheer to the sign-in page when nobody is signed in', async () => {
    await visit('/beheer', 'signed-out');

    expect(TestBed.inject(Router).url).toBe('/inloggen?return=%2Fbeheer%2Ftoegangsaanvragen');
  });

  it('keeps the brand link on /beheer, so it leads to the first page the visitor may use', async () => {
    const { element } = await visit('/beheer/reserveringen', 'signed-in', [bookings]);

    expect(element.querySelector('a.brand')?.getAttribute('href')).toBe('/beheer');
  });
});
