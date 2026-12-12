import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { apiBody, apiErrorBody } from '../api/api-response-testing';
import { MANAGEMENT_REQUEST } from '../auth/access-token.interceptor';
import { BOOKING_API_BASE_URL } from '../booking/booking-api-config';
import { SessionExpiredError } from '../lock-access/lock-access-request.service';
import { HttpReservationService } from './http-reservation.service';
import {
  ReservationForbiddenError,
  ReservationNotFoundError,
  ReservationSlotTakenError,
  ReservationSubmissionConflictError,
  ReservationStaleError,
  ReservationTransitionError,
  ReservationUnavailableError,
  ReservationValidationError,
} from './reservation-errors';
import { detailsOf, sampleReservation } from './reservation-testing';

describe('HttpReservationService', () => {
  const base = 'https://api.example.org/bookings';
  const reservation = sampleReservation();

  function setup(baseUrl = 'https://api.example.org/') {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        HttpReservationService,
        { provide: BOOKING_API_BASE_URL, useValue: baseUrl },
      ],
    });
    return {
      service: TestBed.inject(HttpReservationService),
      http: TestBed.inject(HttpTestingController),
    };
  }

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('lists the reservations, asking for the bearer token', async () => {
    const { service, http } = setup();

    const result = service.list();
    const call = http.expectOne(base);
    expect(call.request.method).toBe('GET');
    expect(call.request.params.keys()).toEqual([]);
    expect(call.request.context.get(MANAGEMENT_REQUEST)).toBe(true);
    call.flush(apiBody([reservation]));

    expect(await result).toEqual([reservation]);
  });

  it('lists the reservations of one status', async () => {
    const { service, http } = setup();

    const result = service.list('approved');
    const call = http.expectOne((request) => request.url === base);
    expect(call.request.params.get('status')).toBe('approved');
    call.flush(apiBody([]));

    expect(await result).toEqual([]);
  });

  it('moves a reservation to a status, naming the revision it saw in a quoted If-Match', async () => {
    const { service, http } = setup();
    const changed = sampleReservation({ status: 'approved', revision: 'r2' });

    const result = service.setStatus(
      reservation.id,
      { status: 'approved', comment: '  Prima.  ', notify: true },
      'r1',
    );
    const call = http.expectOne(`${base}/${reservation.id}/status`);
    expect(call.request.method).toBe('PUT');
    expect(call.request.headers.get('If-Match')).toBe('"r1"');
    expect(call.request.context.get(MANAGEMENT_REQUEST)).toBe(true);
    expect(call.request.body).toEqual({ status: 'approved', comment: 'Prima.', notify: true });
    call.flush(apiBody(changed));

    expect(await result).toEqual(changed);
  });

  it('replaces all details of a reservation, naming the revision', async () => {
    const { service, http } = setup();
    const details = { ...detailsOf(reservation), guests: 12 };

    const result = service.edit(reservation.id, details, 'r1');
    const call = http.expectOne(`${base}/${reservation.id}`);
    expect(call.request.method).toBe('PUT');
    expect(call.request.headers.get('If-Match')).toBe('"r1"');
    expect(call.request.context.get(MANAGEMENT_REQUEST)).toBe(true);
    expect(call.request.body).toEqual(details);
    call.flush(apiBody(sampleReservation({ guests: 12, revision: 'r2' })));

    expect((await result).guests).toBe(12);
  });

  it('adds a reservation with its starting status, without If-Match', async () => {
    const { service, http } = setup();
    const added = {
      ...detailsOf(reservation),
      status: 'approved' as const,
      submissionId: '5b0f3a52-6a62-4c7a-9a5e-0c3b6f5c9d11',
    };

    const result = service.add(added);
    const call = http.expectOne(base);
    expect(call.request.method).toBe('POST');
    expect(call.request.headers.has('If-Match')).toBe(false);
    expect(call.request.context.get(MANAGEMENT_REQUEST)).toBe(true);
    expect(call.request.body).toEqual(added);
    call.flush(apiBody(sampleReservation({ status: 'approved', source: 'manager' })), {
      status: 201,
      statusText: 'Created',
    });

    expect((await result).source).toBe('manager');
  });

  it('percent-encodes the id', async () => {
    const { service, http } = setup();

    const result = service.setStatus('a/b', { status: 'approved', comment: '', notify: false }, 'r1');
    http.expectOne(`${base.replace('/bookings', '')}/bookings/a%2Fb/status`).flush(apiBody(reservation));

    await result;
  });

  describe('failures', () => {
    async function failure(
      status: number,
      body: object | string | null = null,
      call: 'status' | 'list' = 'status',
    ): Promise<unknown> {
      // One test can look at several failures: each gets a fresh module.
      TestBed.resetTestingModule();
      const { service, http } = setup();
      const result =
        call === 'list'
          ? service.list()
          : service.setStatus(reservation.id, { status: 'approved', comment: '', notify: false }, 'r1');
      http.expectOne(() => true).flush(body, { status, statusText: 'Error' });
      return result.then(
        () => null,
        (error: unknown) => error,
      );
    }

    it('reads a refused input as a validation error with its fields', async () => {
      const error = await failure(400, apiErrorBody(400, 'validation-failed', { comment: ['Too long.'] }));

      expect(error).toBeInstanceOf(ReservationValidationError);
      expect((error as ReservationValidationError).fields).toEqual({ comment: ['Too long.'] });
    });

    it('reads a 401 as an ended session', async () => {
      expect(await failure(401, apiErrorBody(401, 'unauthorized'))).toBeInstanceOf(SessionExpiredError);
    });

    it('reads a 403 as forbidden', async () => {
      expect(await failure(403, apiErrorBody(403, 'forbidden'))).toBeInstanceOf(
        ReservationForbiddenError,
      );
    });

    it('reads a 404 as not found', async () => {
      expect(await failure(404, apiErrorBody(404, 'not-found'))).toBeInstanceOf(
        ReservationNotFoundError,
      );
    });

    it('reads a 412 and a 428 as a reservation that has to be looked at again', async () => {
      expect(await failure(412, apiErrorBody(412, 'precondition-failed'))).toBeInstanceOf(
        ReservationStaleError,
      );
      expect(await failure(428, apiErrorBody(428, 'precondition-required'))).toBeInstanceOf(
        ReservationStaleError,
      );
    });

    it('reads a 409 slot-taken with the dayparts that are held', async () => {
      const error = await failure(
        409,
        apiErrorBody(409, 'slot-taken', { dayparts: ['middag', 'avond'] }),
      );

      expect(error).toBeInstanceOf(ReservationSlotTakenError);
      expect((error as ReservationSlotTakenError).dayparts).toEqual(['middag', 'avond']);
    });

    it('reads a 409 transition-not-allowed', async () => {
      expect(await failure(409, apiErrorBody(409, 'transition-not-allowed'))).toBeInstanceOf(
        ReservationTransitionError,
      );
    });

    it('reads a 409 submission-conflict', async () => {
      expect(await failure(409, apiErrorBody(409, 'submission-conflict'))).toBeInstanceOf(
        ReservationSubmissionConflictError,
      );
    });

    it('reads a 503 and any other failure as unavailable, with the trace id to quote', async () => {
      const error = await failure(503, apiErrorBody(503, 'unavailable'));

      expect(error).toBeInstanceOf(ReservationUnavailableError);
      expect((error as ReservationUnavailableError).traceId).toBe('4bf92f3577b34da6a3ce929d0e0e4736');
      expect(await failure(500, 'oops', 'list')).toBeInstanceOf(ReservationUnavailableError);
      expect(await failure(409, apiErrorBody(409, 'something-else'))).toBeInstanceOf(
        ReservationUnavailableError,
      );
    });

    it('treats a change answered without a revision as unavailable', async () => {
      const { service, http } = setup();

      const result = service.edit(reservation.id, detailsOf(reservation), 'r1');
      http.expectOne(() => true).flush(apiBody({ ...reservation, revision: '' }));

      await expect(result).rejects.toBeInstanceOf(ReservationUnavailableError);
    });

    it('is unavailable without a request when no booking API is configured', async () => {
      const { service, http } = setup('  ');

      await expect(service.list()).rejects.toBeInstanceOf(ReservationUnavailableError);
      http.expectNone(() => true);
    });
  });
});
