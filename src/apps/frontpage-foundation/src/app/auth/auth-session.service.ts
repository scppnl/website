import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiResponse, unwrapApiData } from '../api/api-response';
import { AUTH_API_BASE_URL } from './auth-api-config';
import { AuthSession } from './auth-session';

/**
 * - `unknown`: not asked yet. This is also what prerendered pages show.
 * - `signed-out`: the API answered 401, or no auth API is configured.
 * - `unavailable`: the API could not be reached or failed, so nobody can tell who is signed in.
 */
export type AuthStatus = 'unknown' | 'signed-in' | 'signed-out' | 'unavailable';

/**
 * Reads and ends the session at the auth API and shares the answer with every page. The session
 * cookie is HttpOnly, so the page can only ask the API whose session it is. That works only when
 * the API and this site are the same site.
 */
@Injectable({ providedIn: 'root' })
export class AuthSessionService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(AUTH_API_BASE_URL).trim().replace(/\/+$/, '');
  readonly available = this.baseUrl.length > 0;

  private readonly statusState = signal<AuthStatus>('unknown');
  private readonly sessionState = signal<AuthSession | null>(null);
  private readonly signedOutState = signal(false);
  private pending: Promise<AuthSession | null> | null = null;

  readonly status = this.statusState.asReadonly();
  /** The signed-in user, or `null`. */
  readonly session = this.sessionState.asReadonly();
  /** True after this page ended the session, so the sign-in page can say so. */
  readonly signedOut = this.signedOutState.asReadonly();

  /**
   * Asks the API who is signed in and updates `status` and `session`. Calls that overlap share one
   * request. Browser only: the server never has the visitor's cookie.
   */
  load(): Promise<AuthSession | null> {
    if (!this.available) {
      this.set('signed-out', null);
      return Promise.resolve(null);
    }

    this.pending ??= this.fetchSession().finally(() => (this.pending = null));
    return this.pending;
  }

  /**
   * Like `load()`, but keeps an answer that is already known. Signing in is a full page load, so a
   * known status stays right until this page ends the session. An `unavailable` status is asked again.
   */
  ensureLoaded(): Promise<AuthSession | null> {
    const status = this.statusState();
    return status === 'unknown' || status === 'unavailable'
      ? this.load()
      : Promise.resolve(this.sessionState());
  }

  /** The signed-in user, or `null` when nobody is signed in or the API cannot be reached. */
  current(): Promise<AuthSession | null> {
    return this.load();
  }

  async signOut(): Promise<void> {
    if (!this.available) throw new Error('Auth API is not configured');
    await firstValueFrom(
      this.http.delete<unknown>(`${this.baseUrl}/auth/session`, { withCredentials: true }),
    );
    this.signedOutState.set(true);
    this.set('signed-out', null);
  }

  private async fetchSession(): Promise<AuthSession | null> {
    try {
      const session = unwrapApiData(
        await firstValueFrom(
          this.http.get<ApiResponse<AuthSession> | AuthSession>(`${this.baseUrl}/auth/session`, {
            withCredentials: true,
          }),
        ),
      ) as AuthSession;
      this.signedOutState.set(false);
      this.set('signed-in', session);
      return session;
    } catch (error) {
      const unauthorized = error instanceof HttpErrorResponse && error.status === 401;
      this.set(unauthorized ? 'signed-out' : 'unavailable', null);
      return null;
    }
  }

  private set(status: AuthStatus, session: AuthSession | null): void {
    this.statusState.set(status);
    this.sessionState.set(session);
  }
}
