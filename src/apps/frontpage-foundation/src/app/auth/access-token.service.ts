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

/**
 * The `email` claim of an access token, or null when there is none or the token cannot be read. Only for telling the member which
 * account a request was made for: the payload is not trusted for anything else, the APIs check the token.
 */
export function tokenEmail(token: string): string | null {
  try {
    const payload = token.split('.')[1]?.replace(/-/g, '+').replace(/_/g, '/');
    if (!payload) return null;
    const bytes = Uint8Array.from(atob(payload), (char) => char.charCodeAt(0));
    const { email } = JSON.parse(new TextDecoder().decode(bytes)) as { email?: unknown };
    return typeof email === 'string' && email.length > 0 ? email : null;
  } catch {
    return null;
  }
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

  private cached: {
    readonly token: string;
    readonly validUntil: number;
    readonly email: string | null;
  } | null = null;
  private pending: Promise<string> | null = null;

  /** A token that is still valid. Rejects with the HTTP error when the auth API refuses, a 401 meaning there is no session. */
  get(): Promise<string> {
    if (this.cached && Date.now() < this.cached.validUntil) {
      return Promise.resolve(this.cached.token);
    }
    this.pending ??= this.fetch().finally(() => (this.pending = null));
    return this.pending;
  }

  /**
   * The account of the token that was fetched last, which is the one a request that has just been answered was sent with (unless
   * the session was changed in another tab meanwhile, which a new token shows). Null when it cannot be told.
   */
  email(): string | null {
    return this.cached?.email ?? null;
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
      email: tokenEmail(response.accessToken),
    };
    return response.accessToken;
  }
}
