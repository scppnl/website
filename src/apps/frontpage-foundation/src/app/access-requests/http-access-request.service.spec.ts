import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { apiBody, apiErrorBody } from '../api/api-response-testing';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import { SessionExpiredError } from '../lock-access/lock-access-request.service';
import { AccessRequestDto } from './access-request-dto';
import {
  BoldUnavailableError,
  BoldUserAmbiguousError,
  BoldUserChangedError,
  BoldUserNotFoundError,
  ConflictError,
  ForbiddenError,
  LockAccessFailedError,
  NotFoundError,
  PeriodNotSupportedError,
  UnavailableError,
  ValidationError,
} from './access-request-errors';
import { HttpAccessRequestService } from './http-access-request.service';

describe('HttpAccessRequestService', () => {
  const dto = (patch: Partial<AccessRequestDto> = {}): AccessRequestDto => ({
    id: 'abc123',
    requester: { email: 'mila@scpp.nl', name: 'Mila Koster' },
    locks: ['voordeur-grote-gebouw'],
    start: '2026-12-28T16:00:00.000Z',
    end: '2026-12-28T22:00:00.000Z',
    reason: 'Winterkamp welpen: opbouw.',
    status: 'pending',
    submittedAt: '2026-12-20T18:10:00.000Z',
    history: [{ event: 'submitted', at: '2026-12-20T18:10:00.000Z', revised: false }],
    revision: '2026-12-20T18:10:00.123456Z',
    ...patch,
  });
  const decided = dto({
    status: 'approved',
    decision: {
      outcome: 'approved',
      by: { email: 'karin@scpp.nl', name: 'Karin Willems' },
      at: '2026-12-21T09:00:00.000Z',
      comment: 'Prima.',
      notified: false,
    },
    revision: '2026-12-21T09:00:00.654321Z',
  });
  const base = 'https://api.example.org/access/requests';

  function setup(baseUrl = 'https://api.example.org/') {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        HttpAccessRequestService,
        { provide: ACCESS_API_BASE_URL, useValue: baseUrl },
      ],
    });
    return {
      service: TestBed.inject(HttpAccessRequestService),
      http: TestBed.inject(HttpTestingController),
    };
  }

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('lists every request, without a status filter, as the page models them', async () => {
    const { service, http } = setup();

    const result = service.list();
    const call = http.expectOne(base);
    expect(call.request.method).toBe('GET');
    expect(call.request.params.keys()).toEqual([]);
    call.flush(apiBody([dto(), decided]));

    const [open, done] = await result;
    expect(open).toMatchObject({
      id: 'abc123',
      name: 'Mila Koster',
      locks: ['Voordeur grote gebouw'],
    });
    expect(done).toMatchObject({
      status: 'approved',
      decidedBy: 'Karin Willems',
      comment: 'Prima.',
    });
  });

  it('requires a fresh list if an older API omitted a revision', async () => {
    const { service, http } = setup();
    const oldList = service.list();
    http.expectOne(base).flush(apiBody([dto({ revision: undefined })]));
    await expect(oldList).rejects.toBeInstanceOf(UnavailableError);

    const refreshed = service.list();
    http.expectOne(base).flush(apiBody([dto()]));
    await expect(refreshed).resolves.toMatchObject([{ revision: dto().revision }]);
  });

  it('puts the decision, without e-mail, naming the revision it is based on, and returns the request as it is now', async () => {
    const { service, http } = setup();

    const result = service.decide(
      'abc123',
      { outcome: 'approved', comment: '  Prima.  ', notify: false },
      '2026-12-20T18:10:00.123456Z',
    );
    const call = http.expectOne(`${base}/abc123/decision`);
    expect(call.request.method).toBe('PUT');
    expect(call.request.headers.get('If-Match')).toBe('"2026-12-20T18:10:00.123456Z"');
    expect(call.request.body).toEqual({ outcome: 'approved', comment: 'Prima.', notify: false });
    call.flush(apiBody(decided));

    await expect(result).resolves.toMatchObject({
      id: 'abc123',
      status: 'approved',
      decidedBy: 'Karin Willems',
      revision: '2026-12-21T09:00:00.654321Z',
    });
  });

  it('withdraws a decision, naming the revision, and takes the request from the answer', async () => {
    const { service, http } = setup();

    const result = service.withdraw('abc123', '2026-12-21T09:00:00.654321Z');
    const withdrawal = http.expectOne(`${base}/abc123/decision`);
    expect(withdrawal.request.method).toBe('DELETE');
    expect(withdrawal.request.headers.get('If-Match')).toBe('"2026-12-21T09:00:00.654321Z"');
    withdrawal.flush(
      apiBody(
        dto({
          revision: '2026-12-21T09:05:00.000001Z',
          history: [
            ...dto().history,
            {
              event: 'withdrawn',
              at: '2026-12-21T09:05:00.000Z',
              revised: false,
              by: { email: 'karin@scpp.nl', name: 'Karin Willems' },
            },
          ],
        }),
      ),
    );

    // One call is all it takes: a withdrawal that succeeded has nothing left to retry.
    http.expectNone(`${base}/abc123`);
    const request = await result;
    expect(request.status).toBe('pending');
    expect(request.revision).toBe('2026-12-21T09:05:00.000001Z');
    expect(request.decidedBy).toBeUndefined();
    expect(request.history.at(-1)).toMatchObject({ event: 'withdrawn', by: 'Karin Willems' });
  });

  it('leaves out characters of the id that would change the address', async () => {
    const { service, http } = setup();

    const result = service.decide(
      'a/b?c',
      { outcome: 'rejected', comment: 'Nee.', notify: true },
      'r1',
    );
    http.expectOne(`${base}/a%2Fb%3Fc/decision`).flush(apiBody(decided));
    await result;
  });

  it('reads an answer that is not in the envelope, for an API that has not moved to it yet', async () => {
    const { service, http } = setup();

    const result = service.list();
    http.expectOne(base).flush([dto()]);

    await expect(result).resolves.toHaveLength(1);
  });

  it.each([
    [401, SessionExpiredError],
    [403, ForbiddenError],
    [404, NotFoundError],
    [409, ConflictError],
    // The request changed since the manager loaded it.
    [412, ConflictError],
  ])('turns a %i into %p', async (status, error) => {
    const { service, http } = setup();

    const result = service.decide(
      'abc123',
      { outcome: 'approved', comment: '', notify: false },
      'r1',
    );
    http
      .expectOne(`${base}/abc123/decision`)
      .flush(apiErrorBody(status, 'x'), { status, statusText: 'Refused' });

    await expect(result).rejects.toBeInstanceOf(error);
  });

  it('turns a refused comment into the problems per field, to show beside the field', async () => {
    const { service, http } = setup();

    const result = service.decide(
      'abc123',
      { outcome: 'approved', comment: 'x', notify: false },
      'r1',
    );
    http.expectOne(`${base}/abc123/decision`).flush(
      {
        data: null,
        error: {
          status: 400,
          code: 'validation-failed',
          message: 'One or more fields are not valid.',
          fields: { comment: ['Keep the comment to 1000 characters.'] },
        },
        trace: { traceId: '4bf92f3577b34da6a3ce929d0e0e4736' },
      },
      { status: 400, statusText: 'Bad Request' },
    );

    const error = await result.catch((caught: unknown) => caught);
    expect(error).toBeInstanceOf(ValidationError);
    expect((error as ValidationError).fields['comment']).toEqual([
      'Keep the comment to 1000 characters.',
    ]);
  });

  it('turns a withdrawal that conflicts into a conflict too', async () => {
    const { service, http } = setup();

    const result = service.withdraw('abc123', 'old');
    http
      .expectOne(`${base}/abc123/decision`)
      .flush(apiErrorBody(412, 'precondition-failed'), { status: 412, statusText: 'Failed' });

    await expect(result).rejects.toBeInstanceOf(ConflictError);
  });

  it('tells a requester Bold does not know apart from a request that changed, by the code of the 409', async () => {
    const { service, http } = setup();
    const body = { outcome: 'approved', comment: '', notify: false } as const;
    const cases: [string, new () => Error][] = [
      ['bold-user-not-found', BoldUserNotFoundError],
      ['bold-user-ambiguous', BoldUserAmbiguousError],
      ['bold-user-changed', BoldUserChangedError],
      ['period-not-supported', PeriodNotSupportedError],
      ['notification-unconfirmed', ConflictError],
    ];

    for (const [code, expected] of cases) {
      const result = service.decide('abc123', body, 'r1');
      http
        .expectOne(`${base}/abc123/decision`)
        .flush(apiErrorBody(409, code), { status: 409, statusText: 'Conflict' });
      await expect(result).rejects.toBeInstanceOf(expected);
    }

    const plain = service.decide('abc123', body, 'r1');
    http
      .expectOne(`${base}/abc123/decision`)
      .flush('conflict', { status: 409, statusText: 'Conflict' });
    await expect(plain).rejects.toBeInstanceOf(ConflictError);
  });

  it('tells Bold being down (nothing saved) from access that is not in line yet (decision saved), by the code of the 502', async () => {
    const { service, http } = setup();
    const body = { outcome: 'approved', comment: '', notify: false } as const;

    const down = service.decide('abc123', body, 'r1');
    http
      .expectOne(`${base}/abc123/decision`)
      .flush(apiErrorBody(502, 'bold-unavailable'), { status: 502, statusText: 'Bad Gateway' });
    await expect(down).rejects.toBeInstanceOf(BoldUnavailableError);

    const notInLine = service.withdraw('abc123', 'r1');
    http
      .expectOne(`${base}/abc123/decision`)
      .flush(apiErrorBody(502, 'lock-access-failed'), { status: 502, statusText: 'Bad Gateway' });
    await expect(notInLine).rejects.toBeInstanceOf(LockAccessFailedError);

    const other = service.decide('abc123', body, 'r1');
    http
      .expectOne(`${base}/abc123/decision`)
      .flush(apiErrorBody(502, 'something-else'), { status: 502, statusText: 'Bad Gateway' });
    await expect(other).rejects.toBeInstanceOf(UnavailableError);
  });

  it('asks for the access in Bold to be brought in line, naming the revision and sending no body', async () => {
    const { service, http } = setup();

    const result = service.syncLockAccess('abc123', '2026-12-21T09:00:00.654321Z');
    const call = http.expectOne(`${base}/abc123/lock-access`);
    expect(call.request.method).toBe('PUT');
    expect(call.request.headers.get('If-Match')).toBe('"2026-12-21T09:00:00.654321Z"');
    expect(call.request.body).toBeNull();
    call.flush(
      apiBody({
        ...decided,
        lockAccess: { locks: [{ lock: 'voordeur-grote-gebouw', state: 'granted' }] },
      }),
    );

    await expect(result).resolves.toMatchObject({
      status: 'approved',
      lockAccess: [{ lock: 'Voordeur grote gebouw', state: 'granted' }],
    });
  });

  it('turns a failed retry into the same errors as a decision', async () => {
    const { service, http } = setup();

    const failed = service.syncLockAccess('abc123', 'r1');
    http
      .expectOne(`${base}/abc123/lock-access`)
      .flush(apiErrorBody(502, 'lock-access-failed'), { status: 502, statusText: 'Bad Gateway' });
    await expect(failed).rejects.toBeInstanceOf(LockAccessFailedError);

    const stale = service.syncLockAccess('abc123', 'old');
    http
      .expectOne(`${base}/abc123/lock-access`)
      .flush(apiErrorBody(412, 'precondition-failed'), { status: 412, statusText: 'Failed' });
    await expect(stale).rejects.toBeInstanceOf(ConflictError);
  });

  it('turns a 503 into "not available", with the trace id to quote', async () => {
    const { service, http } = setup();

    const result = service.list();
    http
      .expectOne(base)
      .flush(apiErrorBody(503, 'unavailable'), { status: 503, statusText: 'Unavailable' });

    await expect(result).rejects.toMatchObject({
      name: 'UnavailableError',
      traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
    });
  });

  it('turns a lost connection into "not available" as well', async () => {
    const { service, http } = setup();

    const result = service.list();
    http.expectOne(base).error(new ProgressEvent('error'));

    await expect(result).rejects.toBeInstanceOf(UnavailableError);
  });

  it('does not send anything when no API is configured', async () => {
    const { service, http } = setup('');

    await expect(service.list()).rejects.toBeInstanceOf(UnavailableError);
    await expect(
      service.decide('abc123', { outcome: 'approved', comment: '', notify: false }, 'r1'),
    ).rejects.toBeInstanceOf(UnavailableError);
    await expect(service.syncLockAccess('abc123', 'r1')).rejects.toBeInstanceOf(UnavailableError);
    http.expectNone(() => true);
  });
});
