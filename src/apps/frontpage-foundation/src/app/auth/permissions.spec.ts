import { AuthSession } from './auth-session';
import {
  canManageAccessRequests,
  canManageBookings,
  canManageSomething,
  firstManagementPage,
} from './permissions';

function sessionWith(...permissions: string[]): AuthSession {
  return { email: 'jan@scpp.nl', name: 'Jan', expiresAt: '2026-11-21T20:00:00Z', permissions };
}

describe('permissions', () => {
  const access = sessionWith('access-requests.manage');
  const bookings = sessionWith('bookings.manage');
  const both = sessionWith('access-requests.manage', 'bookings.manage');
  const none = sessionWith('something.else');

  it('checks the permission of each page', () => {
    expect(canManageAccessRequests(access)).toBe(true);
    expect(canManageAccessRequests(bookings)).toBe(false);
    expect(canManageBookings(bookings)).toBe(true);
    expect(canManageBookings(access)).toBe(false);
    expect(canManageBookings(none)).toBe(false);
  });

  it('grants nothing without a session', () => {
    for (const session of [null, undefined]) {
      expect(canManageAccessRequests(session)).toBe(false);
      expect(canManageBookings(session)).toBe(false);
      expect(canManageSomething(session)).toBe(false);
    }
  });

  it('has something to manage with either permission', () => {
    expect(canManageSomething(access)).toBe(true);
    expect(canManageSomething(bookings)).toBe(true);
    expect(canManageSomething(both)).toBe(true);
    expect(canManageSomething(none)).toBe(false);
  });

  it('names the first page of /beheer the session may use', () => {
    expect(firstManagementPage(access)).toBe('/beheer/toegangsaanvragen');
    expect(firstManagementPage(both)).toBe('/beheer/toegangsaanvragen');
    expect(firstManagementPage(bookings)).toBe('/beheer/reserveringen');
    expect(firstManagementPage(none)).toBe('/beheer/toegangsaanvragen');
    expect(firstManagementPage(null)).toBe('/beheer/toegangsaanvragen');
  });
});
