import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ACCESS_API_BASE_URL } from './access-api-config';
import { LockAccessRequest } from './lock-access-request';
import { LockAccessRequestService, SessionExpiredError } from './lock-access-request.service';

/**
 * Sends the request to `POST /access-requests` of the access API. The bearer token is added by
 * `accessTokenInterceptor`, and the API takes who asks from it, so the body holds no requester.
 */
@Injectable()
export class HttpLockAccessRequestService extends LockAccessRequestService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(ACCESS_API_BASE_URL).trim().replace(/\/+$/, '');
  readonly available = this.baseUrl.length > 0;

  async submit(request: LockAccessRequest): Promise<void> {
    if (!this.available) throw new Error('Access API is not configured');
    try {
      await firstValueFrom(this.http.post<unknown>(`${this.baseUrl}/access-requests`, request));
    } catch (error) {
      // From the access API (the token was refused twice) or from the auth API (no session).
      if (error instanceof HttpErrorResponse && error.status === 401) {
        throw new SessionExpiredError();
      }
      throw error;
    }
  }
}
