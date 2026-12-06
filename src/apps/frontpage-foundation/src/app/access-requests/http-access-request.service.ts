import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import { ApiResponse, apiTraceId, unwrapApiData } from '../api/api-response';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import { SessionExpiredError } from '../lock-access/lock-access-request.service';
import { AccessRequest, AccessRequestDecision } from './access-request';
import { AccessDecisionBody, AccessRequestDto } from './access-request-dto';
import {
  ConflictError,
  ForbiddenError,
  NotFoundError,
  UnavailableError,
} from './access-request-errors';
import { toAccessRequest } from './access-request-mapping';
import { AccessRequestService } from './access-request.service';

/** What an HTTP failure means for the page. */
function toAccessError(error: unknown): Error {
  if (error instanceof HttpErrorResponse) {
    switch (error.status) {
      case 401:
        // From the access API (the token was refused twice) or from the auth API (no session).
        return new SessionExpiredError();
      case 403:
        return new ForbiddenError();
      case 404:
        return new NotFoundError();
      case 409:
        return new ConflictError();
    }
  }
  return new UnavailableError(apiTraceId(error));
}

/**
 * Reads and decides requests at the access API's `/access-requests`. The bearer token is added by
 * `accessTokenInterceptor`, and the API takes who decides from it, so no body holds a name.
 */
@Injectable()
export class HttpAccessRequestService extends AccessRequestService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(ACCESS_API_BASE_URL).trim().replace(/\/+$/, '');

  async list(): Promise<AccessRequest[]> {
    const requests = await this.send(
      this.http.get<ApiResponse<AccessRequestDto[]> | AccessRequestDto[]>(this.url()),
    );
    return (requests ?? []).map(toAccessRequest);
  }

  async decide(id: string, decision: AccessRequestDecision): Promise<AccessRequest> {
    const body: AccessDecisionBody = {
      outcome: decision.outcome,
      comment: decision.comment.trim(),
      notify: decision.notify,
    };
    const request = await this.send(
      this.http.put<ApiResponse<AccessRequestDto> | AccessRequestDto>(
        this.url(id, 'decision'),
        body,
      ),
    );
    return this.mapped(request);
  }

  async withdraw(id: string): Promise<AccessRequest> {
    // The API answers without a request, so ask for it as it is now.
    await this.send(this.http.delete<ApiResponse<null> | null>(this.url(id, 'decision')));
    const request = await this.send(
      this.http.get<ApiResponse<AccessRequestDto> | AccessRequestDto>(this.url(id)),
    );
    return this.mapped(request);
  }

  private mapped(request: AccessRequestDto | null): AccessRequest {
    if (!request) throw new UnavailableError(null);
    return toAccessRequest(request);
  }

  private async send<T>(call: Observable<ApiResponse<T> | T>): Promise<T | null> {
    if (this.baseUrl.length === 0) throw new UnavailableError(null);
    try {
      return unwrapApiData(await firstValueFrom(call)) ?? null;
    } catch (error) {
      throw toAccessError(error);
    }
  }

  private url(id?: string, suffix?: string): string {
    const path = id ? `/${encodeURIComponent(id)}${suffix ? `/${suffix}` : ''}` : '';
    return `${this.baseUrl}/access-requests${path}`;
  }
}
