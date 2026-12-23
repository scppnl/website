import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { BOOKING_API_BASE_URL } from '../booking/booking-api-config';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import { AccessTokenService, tokenEmail } from './access-token.service';
import { AccountChangedError } from './account-changed-error';

/** The gateway serves the booking and access routes from one origin, so without this the interceptor would demand a session from an anonymous visitor. */
export const ANONYMOUS_REQUEST = new HttpContextToken<boolean>(() => false);

/** Opt-in: the booking API is mostly public, so a booking request carries a token only when it asks for one, and the public calls never do. */
export const MANAGEMENT_REQUEST = new HttpContextToken<boolean>(() => false);

/** For a write of what one account prepared: it is only sent with a token of that account. */
export const EXPECTED_ACCOUNT = new HttpContextToken<string | null>(() => null);

const sameAccount = (token: string, account: string) =>
  tokenEmail(token)?.trim().toLowerCase() === account.trim().toLowerCase();

/** A cached token can be older than the session the page shows, so a difference is settled with a fresh one. */
async function tokenOf(tokens: AccessTokenService, account: string): Promise<string> {
  const cached = await tokens.get();
  if (sameAccount(cached, account)) return cached;
  tokens.invalidate();
  const fresh = await tokens.get();
  if (sameAccount(fresh, account)) return fresh;
  throw new AccountChangedError();
}

const withoutTrailingSlash = (url: string) => url.trim().replace(/\/+$/, '');

const isBelow = (url: string, base: string) =>
  !!base && (url === base || url.startsWith(`${base}/`));

/** Nobody else gets the token: it must not leak to other hosts. A `401` means the token was refused (it expired on the way, or the keys rotated), so one fresh token is fetched and the request is sent again. A second `401`, or a `401` from the auth API itself, is the answer: there is no session. */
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
  const account = request.context.get(EXPECTED_ACCOUNT);
  const token = () => (account === null ? tokens.get() : tokenOf(tokens, account));
  const send = (token: string) =>
    next(request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }));

  return from(token()).pipe(
    switchMap((first) =>
      send(first).pipe(
        catchError((error: unknown) => {
          if (!(error instanceof HttpErrorResponse) || error.status !== 401) {
            return throwError(() => error);
          }
          tokens.invalidate();
          return from(token()).pipe(switchMap(send));
        }),
      ),
    ),
  );
};
