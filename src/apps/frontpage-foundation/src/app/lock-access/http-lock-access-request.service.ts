import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { apiErrorCode } from '../api/api-response';
import { AccessTokenService } from '../auth/access-token.service';
import { BoldUserNotFoundError, PeriodReservedError } from '../access-requests/access-request-errors';
import { ACCESS_API_BASE_URL } from './access-api-config';
import { LockAccessRequest } from './lock-access-request';
import { LockAccessRequestService, SessionExpiredError } from './lock-access-request.service';

/**
 * Sends the request to `POST /access/requests` of the access API. The bearer token is added by
 * `accessTokenInterceptor`, and the API takes who asks from it, so the body holds no requester. A requester
 * Bold has no user for (`409` `bold-user-not-found`, nothing was saved) is a `BoldUserNotFoundError`, and a period in which
 * the clubhouse is rented (`409` `period-reserved`, nothing was saved) a `PeriodReservedError`.
 */
@Injectable()
export class HttpLockAccessRequestService extends LockAccessRequestService {
  private readonly http = inject(HttpClient);
  private readonly tokens = inject(AccessTokenService);
  private readonly baseUrl = inject(ACCESS_API_BASE_URL).trim().replace(/\/+$/, '');
  readonly available = this.baseUrl.length > 0;

  async submit(request: LockAccessRequest): Promise<void> {
    if (!this.available) throw new Error('Access API is not configured');
    try {
      await firstValueFrom(this.http.post<unknown>(`${this.baseUrl}/access/requests`, request));
    } catch (error) {
      // From the access API (the token was refused twice) or from the auth API (no session).
      if (error instanceof HttpErrorResponse && error.status === 401) {
        throw new SessionExpiredError();
      }
      if (
        error instanceof HttpErrorResponse &&
        error.status === 409 &&
        apiErrorCode(error) === 'bold-user-not-found'
      ) {
        // The account the request was made with, which may not be the one this tab was signed in with when it was opened.
        throw new BoldUserNotFoundError(this.tokens.email());
      }
      if (
        error instanceof HttpErrorResponse &&
        error.status === 409 &&
        apiErrorCode(error) === 'period-reserved'
      ) {
        throw new PeriodReservedError();
      }
      throw error;
    }
  }
}
