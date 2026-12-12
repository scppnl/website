import { Provider, signal } from '@angular/core';
import { AuthSession } from './auth-session';
import { AuthSessionService, AuthStatus } from './auth-session.service';

export const testSession: AuthSession = {
  email: 'jan@scpp.nl',
  name: 'Jan Jansen',
  expiresAt: '2026-11-21T20:00:00Z',
  permissions: [],
};

/** The same person, in the group that may manage access requests. */
export const managerSession: AuthSession = {
  ...testSession,
  permissions: ['access-requests.manage'],
};

/** The same person, in the rental team that may manage reservations. */
export const bookingManagerSession: AuthSession = {
  ...testSession,
  permissions: ['bookings.manage'],
};

/** An already answered session, for tests of pages that sit behind the sign-in. */
export function provideSessionStatus(
  status: AuthStatus = 'signed-in',
  session: AuthSession | null = status === 'signed-in' ? testSession : null,
  signOut: () => Promise<void> = async () => undefined,
): Provider {
  const state = signal(status);
  const current = signal(session);
  return {
    provide: AuthSessionService,
    useValue: {
      available: true,
      status: state.asReadonly(),
      session: current.asReadonly(),
      signedOut: signal(false).asReadonly(),
      load: async () => session,
      ensureLoaded: async () => session,
      current: async () => session,
      signOut: async () => {
        await signOut();
        state.set('signed-out');
        current.set(null);
      },
    },
  };
}
