import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { AccessTokenService } from './access-token.service';
import { AUTH_API_BASE_URL } from './auth-api-config';
import { apiBody, apiErrorBody } from '../api/api-response-testing';

describe('AccessTokenService', () => {
  const now = new Date('2026-12-05T10:00:00Z');

  function setup(baseUrl = 'https://auth.example.org/') {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AUTH_API_BASE_URL, useValue: baseUrl },
      ],
    });
    return {
      service: TestBed.inject(AccessTokenService),
      http: TestBed.inject(HttpTestingController),
    };
  }

  /** A token that lives for the given number of seconds from `now`. */
  const bare = (value: string, seconds = 300) => ({
    accessToken: value,
    expiresAt: new Date(now.getTime() + seconds * 1000).toISOString(),
  });
  const token = (value: string, seconds = 300) => apiBody(bare(value, seconds));

  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(now);
  });

  afterEach(() => {
    vi.useRealTimers();
    TestBed.inject(HttpTestingController).verify();
  });

  it('still reads a response that is not an envelope yet', async () => {
    const { service, http } = setup();

    const result = service.get();
    http.expectOne('https://auth.example.org/auth/token').flush(bare('legacy'));

    expect(await result).toBe('legacy');
  });

  it('trades the session for a token, sending the cookie', async () => {
    const { service, http } = setup();

    const result = service.get();
    const request = http.expectOne('https://auth.example.org/auth/token');
    expect(request.request.method).toBe('POST');
    expect(request.request.withCredentials).toBe(true);
    request.flush(token('first'));

    expect(await result).toBe('first');
  });

  it('shares one request between overlapping calls', async () => {
    const { service, http } = setup();

    const results = Promise.all([service.get(), service.get()]);
    http.expectOne('https://auth.example.org/auth/token').flush(token('shared'));

    expect(await results).toEqual(['shared', 'shared']);
  });

  it('reuses the token until shortly before it expires', async () => {
    const { service, http } = setup();
    const first = service.get();
    http.expectOne('https://auth.example.org/auth/token').flush(token('first', 300));
    await first;

    // 4 minutes in: still more than the 30 second margin left.
    vi.setSystemTime(now.getTime() + 240_000);
    expect(await service.get()).toBe('first');
    http.expectNone('https://auth.example.org/auth/token');

    // 4 minutes 31 seconds in: inside the margin, so a fresh one is fetched.
    vi.setSystemTime(now.getTime() + 271_000);
    const second = service.get();
    http.expectOne('https://auth.example.org/auth/token').flush(token('second', 300));
    expect(await second).toBe('second');
  });

  it('fetches a new token after the old one was invalidated', async () => {
    const { service, http } = setup();
    const first = service.get();
    http.expectOne('https://auth.example.org/auth/token').flush(token('first'));
    await first;

    service.invalidate();
    const second = service.get();
    http.expectOne('https://auth.example.org/auth/token').flush(token('second'));

    expect(await second).toBe('second');
  });

  it('rejects with the HTTP error when there is no session, and asks again next time', async () => {
    const { service, http } = setup();

    const failed = service.get();
    http
      .expectOne('https://auth.example.org/auth/token')
      .flush('', { status: 401, statusText: 'Unauthorized' });
    await expect(failed).rejects.toMatchObject({ status: 401 });

    const retry = service.get();
    http.expectOne('https://auth.example.org/auth/token').flush(token('now signed in'));
    expect(await retry).toBe('now signed in');
  });

  it('rejects without a request when no auth API is configured', async () => {
    const { service, http } = setup('');

    await expect(service.get()).rejects.toThrow('Auth API is not configured');
    http.expectNone(() => true);
  });
});
