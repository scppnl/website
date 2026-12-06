import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiResponse, unwrapApiData } from '../api/api-response';
import { AUTH_API_BASE_URL } from './auth-api-config';

/** The `data` of what `POST /auth/token` answers. */
interface AccessTokenResponse {
  readonly accessToken: string;
  /** ISO timestamp; the token is never valid for longer than five minutes. */
  readonly expiresAt: string;
}

/** A token is not used in the last seconds of its life, so it cannot expire on the way to the API. */
const MARGIN_MS = 30_000;

/**
 * Gets the short-lived bearer token the other APIs want. They are behind the gateway, which never
 * sees the host-only session cookie, so the auth API trades the session for a token (`POST
 * /auth/token`, with the cookie). The token is kept in memory only and reused until shortly
 * before it expires; overlapping calls share one request.
 */
@Injectable({ providedIn: 'root' })
export class AccessTokenService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(AUTH_API_BASE_URL).trim().replace(/\/+$/, '');

  private cached: { readonly token: string; readonly validUntil: number } | null = null;
  private pending: Promise<string> | null = null;

  /** A token that is still valid. Rejects with the HTTP error when the auth API refuses, a 401 meaning there is no session. */
  get(): Promise<string> {
    if (this.cached && Date.now() < this.cached.validUntil) {
      return Promise.resolve(this.cached.token);
    }
    this.pending ??= this.fetch().finally(() => (this.pending = null));
    return this.pending;
  }

  /** Forget the token, for when an API refused it (a key rotation, or a session that ended). */
  invalidate(): void {
    this.cached = null;
  }

  private async fetch(): Promise<string> {
    if (!this.baseUrl) throw new Error('Auth API is not configured');
    const response = unwrapApiData(
      await firstValueFrom(
        this.http.post<ApiResponse<AccessTokenResponse> | AccessTokenResponse>(
          `${this.baseUrl}/auth/token`,
          null,
          { withCredentials: true },
        ),
      ),
    ) as AccessTokenResponse;
    this.cached = {
      token: response.accessToken,
      validUntil: Date.parse(response.expiresAt) - MARGIN_MS,
    };
    return response.accessToken;
  }
}
