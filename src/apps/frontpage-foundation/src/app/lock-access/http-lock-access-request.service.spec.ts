import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AccessTokenService } from '../auth/access-token.service';
import { ACCESS_API_BASE_URL } from './access-api-config';
import { HttpLockAccessRequestService } from './http-lock-access-request.service';
import { LockAccessRequest } from './lock-access-request';
import { SessionExpiredError } from './lock-access-request.service';
import {
  BoldUserNotFoundError,
  CategoryBlockedError,
  PeriodReservedError,
} from '../access-requests/access-request-errors';
import { apiBody, apiErrorBody } from '../api/api-response-testing';

describe('HttpLockAccessRequestService', () => {
  const request: LockAccessRequest = {
    locks: ['voordeur-grote-gebouw', 'magazijn-buitendeur'],
    start: '2026-12-28T16:00:00.000Z',
    end: '2026-12-28T22:00:00.000Z',
    category: 'kamp',
    reason: 'Winterkamp welpen: opbouw.',
  };

  function setup(baseUrl = 'https://api.example.org/', tokenEmail: string | null = null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AccessTokenService, useValue: { email: () => tokenEmail } },
        HttpLockAccessRequestService,
        { provide: ACCESS_API_BASE_URL, useValue: baseUrl },
      ],
    });
    return {
      service: TestBed.inject(HttpLockAccessRequestService),
      http: TestBed.inject(HttpTestingController),
    };
  }

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('posts the request, and only the request, to the access API', async () => {
    const { service, http } = setup();

    const result = service.submit(request);
    const call = http.expectOne('https://api.example.org/access/requests');
    expect(call.request.method).toBe('POST');
    expect(call.request.body).toEqual(request);
    expect(Object.keys(call.request.body as object).sort()).toEqual([
      'category',
      'end',
      'locks',
      'reason',
      'start',
    ]);
    call.flush(apiBody({ id: 'abc' }), { status: 201, statusText: 'Created' });

    await expect(result).resolves.toEqual({ outcome: 'pending', mailed: false });
  });

  const granted = [
    { lock: 'voordeur-grote-gebouw', state: 'granted' },
    { lock: 'magazijn-buitendeur', state: 'granted' },
  ];

  it.each([
    ['a request that waits', { status: 'pending' }, 'pending', false],
    ['an answer without data', null, 'pending', false],
    [
      'an approval with every lock granted',
      { status: 'approved', lockAccess: { locks: granted }, decision: { notified: true } },
      'approved',
      true,
    ],
    [
      'an approval that was not mailed',
      { status: 'approved', lockAccess: { locks: granted }, decision: { notified: false } },
      'approved',
      false,
    ],
    [
      'an approval with a lock that failed',
      {
        status: 'approved',
        lockAccess: { locks: [granted[0], { lock: 'magazijn-buitendeur', state: 'failed' }] },
        decision: { notified: false },
      },
      'approved-without-locks',
      false,
    ],
    [
      'an approval without a record of a requested lock',
      { status: 'approved', lockAccess: { locks: [granted[0]] } },
      'approved-without-locks',
      false,
    ],
    [
      'a rejection that was mailed',
      { status: 'rejected', lockAccess: { locks: [] }, decision: { notified: true } },
      'rejected',
      true,
    ],
    ['a rejection that was not mailed', { status: 'rejected' }, 'rejected', false],
    ['a status it does not know', { status: 'withdrawn' }, 'pending', false],
  ])('reads %s', async (_, data, outcome, mailed) => {
    const { service, http } = setup();

    const result = service.submit(request);
    http
      .expectOne('https://api.example.org/access/requests')
      .flush(apiBody(data), { status: 201, statusText: 'Created' });

    await expect(result).resolves.toEqual({ outcome, mailed });
  });

  it('reports a category that the access policy takes no requests in', async () => {
    const { service, http } = setup();

    const result = service.submit(request);
    http
      .expectOne('https://api.example.org/access/requests')
      .flush(apiErrorBody(409, 'category-blocked'), { status: 409, statusText: 'Conflict' });

    await expect(result).rejects.toBeInstanceOf(CategoryBlockedError);
  });

  it('rejects when the API refuses the request', async () => {
    const { service, http } = setup();

    const result = service.submit(request);
    http
      .expectOne('https://api.example.org/access/requests')
      .flush(
        apiErrorBody(400, 'validation-failed', { start: ['The start cannot be in the past.'] }),
        { status: 400, statusText: 'Bad Request' },
      );

    await expect(result).rejects.toMatchObject({ status: 400 });
  });

  it('rejects when the API is down', async () => {
    const { service, http } = setup();

    const result = service.submit(request);
    http.expectOne('https://api.example.org/access/requests').error(new ProgressEvent('error'));

    await expect(result).rejects.toBeTruthy();
  });

  it('reports a 401 as an ended session', async () => {
    const { service, http } = setup();

    const result = service.submit(request);
    http
      .expectOne('https://api.example.org/access/requests')
      .flush('', { status: 401, statusText: 'Unauthorized' });

    await expect(result).rejects.toBeInstanceOf(SessionExpiredError);
  });

  it('reports a requester that Bold does not know', async () => {
    const { service, http } = setup();

    const result = service.submit(request);
    http
      .expectOne('https://api.example.org/access/requests')
      .flush(apiErrorBody(409, 'bold-user-not-found'), { status: 409, statusText: 'Conflict' });

    await expect(result).rejects.toBeInstanceOf(BoldUserNotFoundError);
  });

  it('names the account the rejected request was made with, when it can be told', async () => {
    const { service, http } = setup('https://api.example.org/', 'lotte@scpp.nl');

    const result = service.submit(request);
    http
      .expectOne('https://api.example.org/access/requests')
      .flush(apiErrorBody(409, 'bold-user-not-found'), { status: 409, statusText: 'Conflict' });

    await expect(result).rejects.toMatchObject({ email: 'lotte@scpp.nl' });
  });

  it('names no account when the token cannot say which one it was', async () => {
    const { service, http } = setup();

    const result = service.submit(request);
    http
      .expectOne('https://api.example.org/access/requests')
      .flush(apiErrorBody(409, 'bold-user-not-found'), { status: 409, statusText: 'Conflict' });

    await expect(result).rejects.toMatchObject({ email: null });
  });

  it('reports a period in which the clubhouse is rented', async () => {
    const { service, http } = setup();

    const result = service.submit(request);
    http
      .expectOne('https://api.example.org/access/requests')
      .flush(apiErrorBody(409, 'period-reserved'), { status: 409, statusText: 'Conflict' });

    await expect(result).rejects.toBeInstanceOf(PeriodReservedError);
  });

  it('leaves any other 409 to the caller', async () => {
    const { service, http } = setup();

    const result = service.submit(request);
    http
      .expectOne('https://api.example.org/access/requests')
      .flush(apiErrorBody(409, 'conflict'), { status: 409, statusText: 'Conflict' });

    await expect(result).rejects.toMatchObject({ status: 409 });
  });

  it('rejects without a request when the access API is not configured', async () => {
    const { service, http } = setup('');

    await expect(service.submit(request)).rejects.toThrow('Access API is not configured');
    http.expectNone(() => true);
  });
});
