import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import { AccessTokenService } from './access-token.service';

/**
 * Set on a request that anyone may send, signed in or not, such as a booking request. The
 * gateway serves the booking and access routes from one origin, so without this the interceptor
 * would demand a session from an anonymous visitor.
 */
export const ANONYMOUS_REQUEST = new HttpContextToken<boolean>(() => false);

/**
 * Adds the bearer token to requests to the access API, and to nobody else: the token must not
 * leak to other hosts. A `401` means the token was refused (it expired on the way, or the keys
 * rotated), so one fresh token is fetched and the request is sent again. A second `401`, or a
 * `401` from the auth API itself, is the answer: there is no session.
 */
export const accessTokenInterceptor: HttpInterceptorFn = (request, next) => {
  const base = inject(ACCESS_API_BASE_URL).trim().replace(/\/+$/, '');
  if (request.context.get(ANONYMOUS_REQUEST)) {
    return next(request);
  }
  if (!base || !(request.url === base || request.url.startsWith(`${base}/`))) {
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
