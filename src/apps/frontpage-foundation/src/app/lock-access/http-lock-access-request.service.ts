import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { apiErrorCode, ApiResponse, unwrapApiData } from '../api/api-response';
import { AccessTokenService } from '../auth/access-token.service';
import { AccessRequestDto } from '../access-requests/access-request-dto';
import {
  BoldUserNotFoundError,
  CategoryBlockedError,
  PeriodReservedError,
} from '../access-requests/access-request-errors';
import { ACCESS_API_BASE_URL } from './access-api-config';
import { LockAccessRequest, LockAccessSubmission } from './lock-access-request';
import { LockAccessRequestService, SessionExpiredError } from './lock-access-request.service';

/** An older API answers without the request, which leaves it for a manager. */
function toSubmission(
  stored: Partial<AccessRequestDto> | null | undefined,
  { locks }: LockAccessRequest,
): LockAccessSubmission {
  if (stored?.status !== 'approved' && stored?.status !== 'rejected') {
    return { outcome: 'pending', mailed: false };
  }
  const mailed = stored.decision?.notified === true;
  if (stored.status === 'rejected') return { outcome: 'rejected', mailed };
  const shares = stored.lockAccess?.locks ?? [];
  const ready = locks.every((lock) =>
    shares.some((share) => share.lock === lock && share.state === 'granted'),
  );
  return { outcome: ready ? 'approved' : 'approved-without-locks', mailed };
}

/** The bearer token is added by `accessTokenInterceptor`, and the API takes who asks from it, so the body holds no requester. */
@Injectable()
export class HttpLockAccessRequestService extends LockAccessRequestService {
  private readonly http = inject(HttpClient);
  private readonly tokens = inject(AccessTokenService);
  private readonly baseUrl = inject(ACCESS_API_BASE_URL).trim().replace(/\/+$/, '');
  readonly available = this.baseUrl.length > 0;

  async submit(request: LockAccessRequest): Promise<LockAccessSubmission> {
    if (!this.available) throw new Error('Access API is not configured');
    try {
      const answer = await firstValueFrom(
        this.http.post<ApiResponse<Partial<AccessRequestDto>> | Partial<AccessRequestDto>>(
          `${this.baseUrl}/access/requests`,
          request,
        ),
      );
      return toSubmission(unwrapApiData(answer), request);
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
      if (
        error instanceof HttpErrorResponse &&
        error.status === 409 &&
        apiErrorCode(error) === 'category-blocked'
      ) {
        throw new CategoryBlockedError();
      }
      throw error;
    }
  }
}
