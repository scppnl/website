import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { BookingRequest } from './booking-request';
import { BOOKING_TURNSTILE_SITE_KEY } from './booking-turnstile';
import { BOOKING_API_BASE_URL, BookingRequestService } from './booking-request.service';
import { apiBody, apiErrorBody } from '../api/api-response-testing';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import { accessTokenInterceptor } from '../auth/access-token.interceptor';
import { AccessTokenService } from '../auth/access-token.service';
import { BookingSlotUnavailableError, BookingSubmissionConflictError } from './booking-errors';

const request: BookingRequest = {
  name: 'Test Renter',
  submissionId: '2f0f4d3c-6a53-4a47-9d2a-0b5d3f6a9c11',
  organisation: 'Test Organisation',
  email: 'renter@example.org',
  phone: '0123456789',
  building: 'groot',
  groupType: 'family',
  date: '2027-03-13',
  dayparts: ['ochtend', 'middag'],
  guests: 30,
  remarks: 'Booking test',
};

describe('BookingRequestService', () => {
  let service: BookingRequestService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: BOOKING_TURNSTILE_SITE_KEY, useValue: 'booking-key' },
        { provide: BOOKING_API_BASE_URL, useValue: 'https://booking.example.org/' },
      ],
    });
  });

  afterEach(() => http.verify());

  it('posts the exact payload to the configured host and waits for success', async () => {
    service = TestBed.inject(BookingRequestService);
    http = TestBed.inject(HttpTestingController);
    let resolved = false;
    const result = service.submit(request, 'fresh-token').then(() => {
      resolved = true;
    });
    const pending = http.expectOne('https://booking.example.org/bookings');
    expect(pending.request.method).toBe('POST');
    expect(pending.request.body).toEqual({ ...request, turnstileToken: 'fresh-token' });
    expect(resolved).toBe(false);
    pending.flush(apiBody(), { status: 200, statusText: 'OK' });
    await result;
    expect(resolved).toBe(true);
  });

  it.each([200, 201])('accepts a %i answer', async (status) => {
    service = TestBed.inject(BookingRequestService);
    http = TestBed.inject(HttpTestingController);
    const result = service.submit(request, 'fresh-token');
    http
      .expectOne('https://booking.example.org/bookings')
      .flush(apiBody({ id: 'b1', status: 'requested' }), { status, statusText: 'OK' });
    await expect(result).resolves.toBeUndefined();
  });

  it('names the taken dayparts of a 409 slot-unavailable', async () => {
    service = TestBed.inject(BookingRequestService);
    http = TestBed.inject(HttpTestingController);
    const result = service.submit(request, 'fresh-token');
    const failed = expect(result).rejects.toMatchObject({ dayparts: ['middag'] });
    http
      .expectOne('https://booking.example.org/bookings')
      .flush(apiErrorBody(409, 'slot-unavailable', { dayparts: ['middag', 'nacht'] }), {
        status: 409,
        statusText: 'Conflict',
      });
    await failed;
    await expect(result).rejects.toBeInstanceOf(BookingSlotUnavailableError);
  });

  it('recognises a 409 submission-conflict', async () => {
    service = TestBed.inject(BookingRequestService);
    http = TestBed.inject(HttpTestingController);
    const result = expect(service.submit(request, 'fresh-token')).rejects.toBeInstanceOf(
      BookingSubmissionConflictError,
    );
    http
      .expectOne('https://booking.example.org/bookings')
      .flush(apiErrorBody(409, 'submission-conflict'), { status: 409, statusText: 'Conflict' });
    await result;
  });

  it('leaves an unknown 409 as the HTTP error', async () => {
    service = TestBed.inject(BookingRequestService);
    http = TestBed.inject(HttpTestingController);
    const result = expect(service.submit(request, 'fresh-token')).rejects.toMatchObject({
      status: 409,
    });
    http
      .expectOne('https://booking.example.org/bookings')
      .flush(apiErrorBody(409, 'other'), { status: 409, statusText: 'Conflict' });
    await result;
  });

  describe('takenDayparts', () => {
    it('asks for one date and returns the taken dayparts of that date', async () => {
      service = TestBed.inject(BookingRequestService);
      http = TestBed.inject(HttpTestingController);
      const result = service.takenDayparts('2027-03-13');
      const pending = http.expectOne(
        'https://booking.example.org/bookings/availability?from=2027-03-13&to=2027-03-13',
      );
      expect(pending.request.method).toBe('GET');
      pending.flush(
        apiBody({
          from: '2027-03-13',
          to: '2027-03-13',
          taken: [
            { date: '2027-03-13', daypart: 'middag' },
            { date: '2027-03-14', daypart: 'avond' },
            { date: '2027-03-13', daypart: 'nacht' },
          ],
        }),
      );
      await expect(result).resolves.toEqual(['middag']);
    });

    it('rejects when the API fails', async () => {
      service = TestBed.inject(BookingRequestService);
      http = TestBed.inject(HttpTestingController);
      const result = expect(service.takenDayparts('2027-03-13')).rejects.toMatchObject({
        status: 503,
      });
      http
        .expectOne((r) => r.url.endsWith('/bookings/availability'))
        .flush(apiErrorBody(503, 'unavailable'), { status: 503, statusText: 'Unavailable' });
      await result;
    });

    it('rejects an unconfigured host without sending a request', async () => {
      TestBed.overrideProvider(BOOKING_API_BASE_URL, { useValue: '' });
      service = TestBed.inject(BookingRequestService);
      http = TestBed.inject(HttpTestingController);
      await expect(service.takenDayparts('2027-03-13')).rejects.toThrow('not configured');
      http.expectNone(() => true);
    });
  });

  it.each([400, 403, 503, 500])('rejects HTTP %i responses', async (status) => {
    service = TestBed.inject(BookingRequestService);
    http = TestBed.inject(HttpTestingController);
    const result = expect(service.submit(request, 'fresh-token')).rejects.toMatchObject({ status });
    http
      .expectOne('https://booking.example.org/bookings')
      .flush(apiErrorBody(status, 'error'), { status, statusText: 'Error' });
    await result;
  });

  it('rejects network failures', async () => {
    service = TestBed.inject(BookingRequestService);
    http = TestBed.inject(HttpTestingController);
    const result = expect(service.submit(request, 'fresh-token')).rejects.toMatchObject({ status: 0 });
    http.expectOne('https://booking.example.org/bookings').error(new ProgressEvent('error'));
    await result;
  });

  it('rejects an unconfigured host without sending a request', async () => {
    TestBed.overrideProvider(BOOKING_API_BASE_URL, { useValue: '  ' });
    service = TestBed.inject(BookingRequestService);
    http = TestBed.inject(HttpTestingController);
    await expect(service.submit(request, 'fresh-token')).rejects.toThrow('not configured');
    http.expectNone(() => true);
  });

  it('rejects a missing booking key without sending a request', async () => {
    TestBed.overrideProvider(BOOKING_TURNSTILE_SITE_KEY, { useValue: '' });
    service = TestBed.inject(BookingRequestService);
    http = TestBed.inject(HttpTestingController);
    expect(service.available).toBe(false);
    await expect(service.submit(request, 'fresh-token')).rejects.toThrow('not configured');
    http.expectNone(() => true);
  });
});

describe('BookingRequestService without a session', () => {
  const get = vi.fn<() => Promise<string>>();

  /** The booking API may share the gateway origin with the access API: no token, no session needed. */
  beforeEach(() => {
    get.mockRejectedValue({ status: 401 });
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([accessTokenInterceptor])),
        provideHttpClientTesting(),
        { provide: BOOKING_TURNSTILE_SITE_KEY, useValue: 'booking-key' },
        { provide: BOOKING_API_BASE_URL, useValue: 'https://api.example.org' },
        { provide: ACCESS_API_BASE_URL, useValue: 'https://api.example.org' },
        { provide: AccessTokenService, useValue: { get, invalidate: vi.fn() } },
      ],
    });
  });

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('submits a request without asking for a token', async () => {
    const http = TestBed.inject(HttpTestingController);
    const result = TestBed.inject(BookingRequestService).submit(request, 'fresh-token');
    const pending = http.expectOne('https://api.example.org/bookings');
    expect(pending.request.headers.has('Authorization')).toBe(false);
    pending.flush(apiBody({ id: 'b1', status: 'requested' }), { status: 201, statusText: 'Created' });
    await result;
    expect(get).not.toHaveBeenCalled();
  });

  it('reads the availability without asking for a token', async () => {
    const http = TestBed.inject(HttpTestingController);
    const result = TestBed.inject(BookingRequestService).takenDayparts('2027-03-13');
    const pending = http.expectOne((r) => r.url === 'https://api.example.org/bookings/availability');
    expect(pending.request.headers.has('Authorization')).toBe(false);
    pending.flush(apiBody({ from: '2027-03-13', to: '2027-03-13', taken: [] }));
    await expect(result).resolves.toEqual([]);
    expect(get).not.toHaveBeenCalled();
  });
});
