import { HttpClient, HttpContext, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { BOOKING_API_BASE_URL } from '../booking/booking-api-config';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import {
  accessTokenInterceptor,
  ANONYMOUS_REQUEST,
  EXPECTED_ACCOUNT,
  MANAGEMENT_REQUEST,
} from './access-token.interceptor';
import { AccessTokenService } from './access-token.service';
import { AccountChangedError } from './account-changed-error';

/** Only the payload matters: the interceptor reads the address from it. */
const tokenOf = (email: string) => `header.${btoa(JSON.stringify({ email }))}.signature`;

describe('accessTokenInterceptor', () => {
  const get = vi.fn<() => Promise<string>>();
  const invalidate = vi.fn();

  beforeEach(() => {
    vi.clearAllMocks();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([accessTokenInterceptor])),
        provideHttpClientTesting(),
        { provide: ACCESS_API_BASE_URL, useValue: 'https://api.example.org/' },
        { provide: BOOKING_API_BASE_URL, useValue: 'https://booking.example.org' },
        { provide: AccessTokenService, useValue: { get, invalidate } },
      ],
    });
  });

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  const http = () => TestBed.inject(HttpClient);
  const controller = () => TestBed.inject(HttpTestingController);

  const settle = () => new Promise<void>((resolve) => setTimeout(resolve));

  it('adds the bearer token to requests to the access API', async () => {
    get.mockResolvedValue('abc');
    const result = firstValueFrom(http().post('https://api.example.org/access/requests', {}));
    await settle();

    const request = controller().expectOne('https://api.example.org/access/requests');
    expect(request.request.headers.get('Authorization')).toBe('Bearer abc');
    request.flush({});
    await result;
  });

  it('leaves an anonymous request alone, even on the access API origin', async () => {
    const context = new HttpContext().set(ANONYMOUS_REQUEST, true);
    const result = firstValueFrom(http().post('https://api.example.org/bookings', {}, { context }));

    const request = controller().expectOne('https://api.example.org/bookings');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({});
    await result;
    expect(get).not.toHaveBeenCalled();
  });

  it('asks for a token on the access API origin when the request is not anonymous', async () => {
    get.mockResolvedValue('abc');
    const result = firstValueFrom(http().post('https://api.example.org/bookings', {}));
    await settle();

    const request = controller().expectOne('https://api.example.org/bookings');
    expect(request.request.headers.get('Authorization')).toBe('Bearer abc');
    request.flush({});
    await result;
  });

  it('adds the token to a management request to the booking API, when that is another origin', async () => {
    get.mockResolvedValue('abc');
    const context = new HttpContext().set(MANAGEMENT_REQUEST, true);
    const result = firstValueFrom(http().get('https://booking.example.org/bookings', { context }));
    await settle();

    const request = controller().expectOne('https://booking.example.org/bookings');
    expect(request.request.headers.get('Authorization')).toBe('Bearer abc');
    request.flush({});
    await result;
  });

  it('sends nothing to the booking API unless the request asks for it', async () => {
    const result = firstValueFrom(http().get('https://booking.example.org/bookings/availability'));

    const request = controller().expectOne('https://booking.example.org/bookings/availability');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({});
    await result;
    expect(get).not.toHaveBeenCalled();
  });

  it('never sends the token to another host, even when the request asks for it', async () => {
    const context = new HttpContext().set(MANAGEMENT_REQUEST, true);
    const result = firstValueFrom(
      http().get('https://booking.example.org.evil.example/bookings', { context }),
    );

    const request = controller().expectOne('https://booking.example.org.evil.example/bookings');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({});
    await result;
    expect(get).not.toHaveBeenCalled();
  });

  it('keeps an anonymous request anonymous even when it also asks for a token', async () => {
    const context = new HttpContext().set(MANAGEMENT_REQUEST, true).set(ANONYMOUS_REQUEST, true);
    const result = firstValueFrom(http().get('https://booking.example.org/bookings', { context }));

    const request = controller().expectOne('https://booking.example.org/bookings');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({});
    await result;
  });

  it.each([
    'https://auth.example.org/auth/session',
    'https://api.example.org.evil.example/access/requests',
    'https://contact.example.org/contact',
  ])('leaves %s alone, so the token goes nowhere else', async (url) => {
    const result = firstValueFrom(http().get(url));

    const request = controller().expectOne(url);
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({});
    await result;
    expect(get).not.toHaveBeenCalled();
  });

  it('fetches a fresh token and sends the request again after a 401', async () => {
    get.mockResolvedValueOnce('stale').mockResolvedValueOnce('fresh');
    const result = firstValueFrom(http().post('https://api.example.org/access/requests', {}));
    await settle();

    controller()
      .expectOne('https://api.example.org/access/requests')
      .flush('', { status: 401, statusText: 'Unauthorized' });
    await settle();

    expect(invalidate).toHaveBeenCalledOnce();
    const retry = controller().expectOne('https://api.example.org/access/requests');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer fresh');
    retry.flush({ id: 'x' });
    expect(await result).toEqual({ id: 'x' });
  });

  it('gives up after a second 401', async () => {
    get.mockResolvedValueOnce('stale').mockResolvedValueOnce('also refused');
    const result = firstValueFrom(http().post('https://api.example.org/access/requests', {}));
    const failed = expect(result).rejects.toMatchObject({ status: 401 });
    await settle();

    controller()
      .expectOne('https://api.example.org/access/requests')
      .flush('', { status: 401, statusText: 'Unauthorized' });
    await settle();
    controller()
      .expectOne('https://api.example.org/access/requests')
      .flush('', { status: 401, statusText: 'Unauthorized' });

    await failed;
    expect(get).toHaveBeenCalledTimes(2);
  });

  it.each([400, 403, 503])('does not retry a %s', async (status) => {
    get.mockResolvedValue('abc');
    const result = firstValueFrom(http().post('https://api.example.org/access/requests', {}));
    const failed = expect(result).rejects.toMatchObject({ status });
    await settle();

    controller().expectOne('https://api.example.org/access/requests').flush('', {
      status,
      statusText: 'Error',
    });

    await failed;
    expect(invalidate).not.toHaveBeenCalled();
  });

  it('fails without sending anything when no token can be had', async () => {
    get.mockRejectedValue({ status: 401 });

    await expect(
      firstValueFrom(http().post('https://api.example.org/access/requests', {})),
    ).rejects.toMatchObject({ status: 401 });
    controller().expectNone('https://api.example.org/access/requests');
  });

  describe('a request bound to an account', () => {
    const url = 'https://api.example.org/access/policies/kamp';
    const jan = tokenOf('Jan@SCPP.nl ');
    const piet = tokenOf('piet@scpp.nl');
    const put = () => {
      const context = new HttpContext().set(EXPECTED_ACCOUNT, ' jan@scpp.nl');
      return firstValueFrom(http().put(url, {}, { context }));
    };

    it('is sent with a token of that account', async () => {
      get.mockResolvedValue(jan);
      const result = put();
      await settle();

      const request = controller().expectOne(url);
      expect(request.request.headers.get('Authorization')).toBe(`Bearer ${jan}`);
      request.flush({});
      await result;
      expect(invalidate).not.toHaveBeenCalled();
    });

    it.each([
      ['another account', piet],
      ['no readable address', 'not-a-token'],
    ])('is not sent with a token of %s', async (_, token) => {
      get.mockResolvedValue(token);
      const failed = expect(put()).rejects.toBeInstanceOf(AccountChangedError);
      await failed;

      expect(invalidate).toHaveBeenCalledOnce();
      expect(get).toHaveBeenCalledTimes(2);
      controller().expectNone(url);
    });

    it('is sent with a fresh token when the cached one is of an earlier account', async () => {
      get.mockResolvedValueOnce(piet).mockResolvedValueOnce(jan);
      const result = put();
      await settle();

      expect(invalidate).toHaveBeenCalledOnce();
      const request = controller().expectOne(url);
      expect(request.request.headers.get('Authorization')).toBe(`Bearer ${jan}`);
      request.flush({});
      await result;
    });

    it('is not sent again after a 401 when another account is signed in by then', async () => {
      get.mockResolvedValueOnce(jan).mockResolvedValue(piet);
      const failed = expect(put()).rejects.toBeInstanceOf(AccountChangedError);
      await settle();

      controller().expectOne(url).flush('', { status: 401, statusText: 'Unauthorized' });

      await failed;
      controller().expectNone(url);
    });
  });
});
