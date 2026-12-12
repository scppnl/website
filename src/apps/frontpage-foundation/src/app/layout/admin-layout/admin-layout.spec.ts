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

function answer(http: HttpTestingController, kind: Answer) {
  const request = http.expectOne(sessionUrl);
  if (kind === 'signed-in') request.flush(apiBody(signedIn));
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

  /** Opens a management page as the first navigation, like a visitor following a link or a bookmark. */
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
