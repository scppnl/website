import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AUTH_API_BASE_URL } from './auth-api-config';
import { AuthSessionService } from './auth-session.service';
import { apiBody, apiErrorBody } from '../api/api-response-testing';

const url = 'https://auth.example.nl/auth/session';
const session = {
  email: 'jan@scpp.nl',
  name: 'Jan Jansen',
  expiresAt: '2026-11-21T20:00:00Z',
  permissions: ['bookings.manage'],
};

describe('AuthSessionService', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AUTH_API_BASE_URL, useValue: 'https://auth.example.nl/' },
      ],
    }),
  );
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('still reads a response that is not an envelope yet', async () => {
    const pending = TestBed.inject(AuthSessionService).current();
    TestBed.inject(HttpTestingController).expectOne(url).flush(session);

    expect(await pending).toEqual(session);
  });

  it('reads the session with credentials', async () => {
    const pending = TestBed.inject(AuthSessionService).current();
    const request = TestBed.inject(HttpTestingController).expectOne(url);
    expect(request.request.method).toBe('GET');
    expect(request.request.withCredentials).toBe(true);
    request.flush(apiBody(session));

    expect(await pending).toEqual(session);
  });

  it('resolves null when nobody is signed in or the API cannot be reached', async () => {
    for (const network of [false, true]) {
      const pending = TestBed.inject(AuthSessionService).current();
      const request = TestBed.inject(HttpTestingController).expectOne(url);
      if (network) request.error(new ProgressEvent('error'));
      else request.flush(null, { status: 401, statusText: 'Unauthorized' });

      expect(await pending).toBeNull();
    }
  });

  it('maps the answer to a status: signed in, signed out, or unavailable', async () => {
    const service = TestBed.inject(AuthSessionService);
    const http = TestBed.inject(HttpTestingController);
    expect(service.status()).toBe('unknown');

    const answer = async (respond: (request: ReturnType<typeof http.expectOne>) => void) => {
      const pending = service.load();
      respond(http.expectOne(url));
      await pending;
      return [service.status(), service.session()] as const;
    };

    expect(await answer((r) => r.flush(apiBody(session)))).toEqual(['signed-in', session]);
    expect(await answer((r) => r.flush(null, { status: 401, statusText: 'Unauthorized' }))).toEqual(
      ['signed-out', null],
    );
    expect(
      await answer((r) => r.flush('later', { status: 503, statusText: 'Service Unavailable' })),
    ).toEqual(['unavailable', null]);
    expect(await answer((r) => r.error(new ProgressEvent('error')))).toEqual(['unavailable', null]);
  });

  it('shares one request between overlapping loads', async () => {
    const service = TestBed.inject(AuthSessionService);
    const first = service.load();
    const second = service.load();
    TestBed.inject(HttpTestingController).expectOne(url).flush(apiBody(session));

    expect(await first).toEqual(session);
    expect(await second).toEqual(session);
  });

  it('keeps a known answer, but asks again when the API was unavailable', async () => {
    const service = TestBed.inject(AuthSessionService);
    const http = TestBed.inject(HttpTestingController);

    const first = service.ensureLoaded();
    http.expectOne(url).flush('later', { status: 503, statusText: 'Service Unavailable' });
    await first;
    expect(service.status()).toBe('unavailable');

    const second = service.ensureLoaded();
    http.expectOne(url).flush(apiBody(session));
    expect(await second).toEqual(session);

    expect(await service.ensureLoaded()).toEqual(session);
    http.expectNone(url);
  });

  it('is signed out, without a request, when the API is not configured', async () => {
    TestBed.overrideProvider(AUTH_API_BASE_URL, { useValue: '' });
    const service = TestBed.inject(AuthSessionService);

    await service.load();
    expect(service.status()).toBe('signed-out');
  });

  it('does not call the API when it is not configured', async () => {
    TestBed.overrideProvider(AUTH_API_BASE_URL, { useValue: '' });
    const service = TestBed.inject(AuthSessionService);

    expect(service.available).toBe(false);
    expect(await service.current()).toBeNull();
    await expect(service.signOut()).rejects.toThrow('not configured');
    TestBed.inject(HttpTestingController).expectNone(() => true);
  });

  it('signs out with a credentialed DELETE', async () => {
    const pending = TestBed.inject(AuthSessionService).signOut();
    const request = TestBed.inject(HttpTestingController).expectOne(url);
    expect(request.request.method).toBe('DELETE');
    expect(request.request.withCredentials).toBe(true);
    request.flush(apiBody(), { status: 200, statusText: 'OK' });

    await expect(pending).resolves.toBeUndefined();
  });

  it('remembers that this page signed the user out', async () => {
    const service = TestBed.inject(AuthSessionService);
    const load = service.load();
    TestBed.inject(HttpTestingController).expectOne(url).flush(apiBody(session));
    await load;
    expect(service.signedOut()).toBe(false);

    const pending = service.signOut();
    TestBed.inject(HttpTestingController)
      .expectOne(url)
      .flush(apiBody(), { status: 200, statusText: 'OK' });
    await pending;

    expect(service.signedOut()).toBe(true);
    expect(service.status()).toBe('signed-out');
    expect(service.session()).toBeNull();
  });

  it('rejects when signing out fails', async () => {
    for (const network of [false, true]) {
      const pending = TestBed.inject(AuthSessionService).signOut();
      const assertion = expect(pending).rejects.toBeTruthy();
      const request = TestBed.inject(HttpTestingController).expectOne(url);
      if (network) request.error(new ProgressEvent('error'));
      else request.flush(null, { status: 403, statusText: 'Forbidden' });

      await assertion;
    }
  });
});
