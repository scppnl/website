import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { BOOKING_API_BASE_URL } from '../booking/booking-api-config';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import { AccessTokenService } from './access-token.service';

/**
 * Set on a request that anyone may send, signed in or not, such as a booking request. The
 * gateway serves the booking and access routes from one origin, so without this the interceptor
 * would demand a session from an anonymous visitor.
 */
export const ANONYMOUS_REQUEST = new HttpContextToken<boolean>(() => false);

/**
 * Set on a request to the booking API that only a manager may send, such as listing reservations. Opt-in: the booking
 * API is mostly public, so a booking request carries a token only when it asks for one, and the public calls never do.
 */
export const MANAGEMENT_REQUEST = new HttpContextToken<boolean>(() => false);

const withoutTrailingSlash = (url: string) => url.trim().replace(/\/+$/, '');

const isBelow = (url: string, base: string) => !!base && (url === base || url.startsWith(`${base}/`));

/**
 * Adds the bearer token to requests to the access API, and to management requests to the booking API, and to nobody
 * else: the token must not leak to other hosts. A `401` means the token was refused (it expired on the way, or the keys
 * rotated), so one fresh token is fetched and the request is sent again. A second `401`, or a `401` from the auth API
 * itself, is the answer: there is no session.
 */
export const accessTokenInterceptor: HttpInterceptorFn = (request, next) => {
  if (request.context.get(ANONYMOUS_REQUEST)) {
    return next(request);
  }

  const toAccessApi = isBelow(request.url, withoutTrailingSlash(inject(ACCESS_API_BASE_URL)));
  const toBookingApi =
    request.context.get(MANAGEMENT_REQUEST) &&
    isBelow(request.url, withoutTrailingSlash(inject(BOOKING_API_BASE_URL)));
  if (!toAccessApi && !toBookingApi) {
    return next(request);
  }

  const tokens = inject(AccessTokenService);
  const send = (token: string) =>
    next(request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }));

  return from(tokens.get()).pipe(
    switchMap((token) =>
      send(token).pipe(
        catchError((error: unknown) => {
          if (!(error instanceof HttpErrorResponse) || error.status !== 401) {
            return throwError(() => error);
          }
          tokens.invalidate();
          return from(tokens.get()).pipe(switchMap(send));
        }),
      ),
    ),
  );
};
