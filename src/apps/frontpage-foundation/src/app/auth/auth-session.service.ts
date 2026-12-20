import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiResponse, unwrapApiData } from '../api/api-response';
import { AUTH_API_BASE_URL } from './auth-api-config';
import { AuthSession } from './auth-session';

export type AuthStatus = 'unknown' | 'signed-in' | 'signed-out' | 'unavailable';

/** The session cookie is HttpOnly, so the page can only ask the API whose session it is. That works only when the API and this site are the same site. */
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
  readonly session = this.sessionState.asReadonly();
  readonly signedOut = this.signedOutState.asReadonly();

  /** Browser only: the server never has the visitor's cookie. */
  load(): Promise<AuthSession | null> {
    if (!this.available) {
      this.set('signed-out', null);
      return Promise.resolve(null);
    }

    this.pending ??= this.fetchSession().finally(() => (this.pending = null));
    return this.pending;
  }

  /** Signing in is a full page load, so a known status stays right until this page ends the session. */
  ensureLoaded(): Promise<AuthSession | null> {
    const status = this.statusState();
    return status === 'unknown' || status === 'unavailable'
      ? this.load()
      : Promise.resolve(this.sessionState());
  }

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
