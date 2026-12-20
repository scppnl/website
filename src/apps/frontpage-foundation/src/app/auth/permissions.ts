import { AuthSession } from './auth-session';

export const ACCESS_MANAGE_PERMISSION = 'access-requests.manage';

export const BOOKING_MANAGE_PERMISSION = 'bookings.manage';

/** This only hides UI: the access API enforces it. */
export function canManageAccessRequests(session: AuthSession | null | undefined): boolean {
  return !!session?.permissions.includes(ACCESS_MANAGE_PERMISSION);
}

/** This only hides UI: the booking API enforces it. */
export function canManageBookings(session: AuthSession | null | undefined): boolean {
  return !!session?.permissions.includes(BOOKING_MANAGE_PERMISSION);
}

export function canManageSomething(session: AuthSession | null | undefined): boolean {
  return canManageAccessRequests(session) || canManageBookings(session);
}

/** Someone who may use neither is sent to the access requests, whose page says they have no access. */
export function firstManagementPage(session: AuthSession | null | undefined): string {
  return !canManageAccessRequests(session) && canManageBookings(session)
    ? '/beheer/reserveringen'
    : '/beheer/toegangsaanvragen';
}
