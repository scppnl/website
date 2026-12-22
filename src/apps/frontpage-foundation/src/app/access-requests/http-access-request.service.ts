import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import { ApiResponse, unwrapApiData } from '../api/api-response';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import { ifMatch, toAccessError } from './access-api-http';
import { AccessRequest, AccessRequestDecision } from './access-request';
import { AccessDecisionBody, AccessRequestDto } from './access-request-dto';
import { UnavailableError } from './access-request-errors';
import { toAccessRequest } from './access-request-mapping';
import { AccessRequestService } from './access-request.service';

/** The bearer token is added by `accessTokenInterceptor`, and the API takes who decides from it, so no body holds a name. A decision names the revision it was based on in `If-Match`, so the API can refuse it when the request changed since. */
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
