import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import {
  apiErrorCode,
  apiFieldErrors,
  ApiResponse,
  apiTraceId,
  unwrapApiData,
} from '../api/api-response';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import { SessionExpiredError } from '../lock-access/lock-access-request.service';
import { AccessRequest, AccessRequestDecision } from './access-request';
import { AccessDecisionBody, AccessRequestDto } from './access-request-dto';
import {
  BoldUnavailableError,
  BoldUserAmbiguousError,
  BoldUserChangedError,
  BoldUserNotFoundError,
  ConflictError,
  ForbiddenError,
  LockAccessFailedError,
  NotFoundError,
  PeriodNotSupportedError,
  UnavailableError,
  ValidationError,
} from './access-request-errors';
import { toAccessRequest } from './access-request-mapping';
import { AccessRequestService } from './access-request.service';

/** What an HTTP failure means for the page. */
function toAccessError(error: unknown): Error {
  if (error instanceof HttpErrorResponse) {
    switch (error.status) {
      case 400:
        return new ValidationError(apiFieldErrors(error));
      case 401:
        // From the access API (the token was refused twice) or from the auth API (no session).
        return new SessionExpiredError();
      case 403:
        return new ForbiddenError();
      case 404:
        return new NotFoundError();
      // A 409 after email delivery also requires a fresh read of the decision.
      case 409:
        return conflictError(apiErrorCode(error));
      case 412:
        return new ConflictError();
      case 502:
        return badGatewayError(error);
    }
  }
  return new UnavailableError(apiTraceId(error));
}

/** A `409`: Bold does not know the requester (nothing was saved), or the request changed. */
function conflictError(code: string | null): Error {
  switch (code) {
    case 'bold-user-not-found':
      return new BoldUserNotFoundError();
    case 'bold-user-ambiguous':
      return new BoldUserAmbiguousError();
    case 'bold-user-changed':
      return new BoldUserChangedError();
    case 'period-not-supported':
      return new PeriodNotSupportedError();
    default:
      return new ConflictError();
  }
}

/** A `502`: Bold is down (nothing was saved), or the decision was saved but Bold is not in line yet. */
function badGatewayError(error: HttpErrorResponse): Error {
  switch (apiErrorCode(error)) {
    case 'bold-unavailable':
      return new BoldUnavailableError();
    case 'lock-access-failed':
      return new LockAccessFailedError();
    default:
      return new UnavailableError(apiTraceId(error));
  }
}

/** The revision as the API wants it in `If-Match`: one quoted strong entity tag. */
function ifMatch(revision: string): HttpHeaders {
  return new HttpHeaders({ 'If-Match': `"${revision}"` });
}

/**
 * Reads and decides requests at the access API's `/access/requests`. The bearer token is added by
 * `accessTokenInterceptor`, and the API takes who decides from it, so no body holds a name. A
 * decision names the revision it was based on in `If-Match`, so the API can refuse it when the
 * request changed since.
 */
@Injectable()
export class HttpAccessRequestService extends AccessRequestService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(ACCESS_API_BASE_URL).trim().replace(/\/+$/, '');

  async list(): Promise<AccessRequest[]> {
    const requests = await this.send(
      this.http.get<ApiResponse<AccessRequestDto[]> | AccessRequestDto[]>(this.url()),
    );
    // An older API can serve the list during a rollout. The page offers a fresh load on failure.
    if (requests?.some((request) => !request.revision)) throw new UnavailableError(null);
    return (requests ?? []).map(toAccessRequest);
  }

  async decide(
    id: string,
    decision: AccessRequestDecision,
    revision: string,
  ): Promise<AccessRequest> {
    const body: AccessDecisionBody = {
      outcome: decision.outcome,
      comment: decision.comment.trim(),
      notify: decision.notify,
    };
    const request = await this.send(
      this.http.put<ApiResponse<AccessRequestDto> | AccessRequestDto>(
        this.url(id, 'decision'),
        body,
        { headers: ifMatch(revision) },
      ),
    );
    return this.mapped(request);
  }

  async withdraw(id: string, revision: string): Promise<AccessRequest> {
    // The answer is the request as it is now: once the withdrawal has succeeded there is nothing left to retry.
    const request = await this.send(
      this.http.delete<ApiResponse<AccessRequestDto> | AccessRequestDto>(this.url(id, 'decision'), {
        headers: ifMatch(revision),
      }),
    );
    return this.mapped(request);
  }

  async syncLockAccess(id: string, revision: string): Promise<AccessRequest> {
    const request = await this.send(
      this.http.put<ApiResponse<AccessRequestDto> | AccessRequestDto>(
        this.url(id, 'lock-access'),
        null,
        { headers: ifMatch(revision) },
      ),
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
    return `${this.baseUrl}/access/requests${path}`;
  }
}
