import { AuthSession } from './auth-session';

/** What the auth API grants to the people who may list and decide access requests. */
export const ACCESS_MANAGE_PERMISSION = 'access-requests.manage';

/** What the auth API grants to the rental team, who may manage reservations. */
export const BOOKING_MANAGE_PERMISSION = 'bookings.manage';

/** Whether the session may manage access requests. This only hides UI: the access API enforces it. */
export function canManageAccessRequests(session: AuthSession | null | undefined): boolean {
  return !!session?.permissions.includes(ACCESS_MANAGE_PERMISSION);
}

/** Whether the session may manage reservations. This only hides UI: the booking API enforces it. */
export function canManageBookings(session: AuthSession | null | undefined): boolean {
  return !!session?.permissions.includes(BOOKING_MANAGE_PERMISSION);
}

/** Whether the session may manage anything at `/beheer`: only these people have something to see there. */
export function canManageSomething(session: AuthSession | null | undefined): boolean {
  return canManageAccessRequests(session) || canManageBookings(session);
}

/**
 * The first page of `/beheer` the session may use, which `/beheer` itself sends the visitor to: the access requests, then the
 * reservations. Someone who may use neither is sent to the access requests, whose page says they have no access.
 */
export function firstManagementPage(session: AuthSession | null | undefined): string {
  return !canManageAccessRequests(session) && canManageBookings(session)
    ? '/beheer/reserveringen'
    : '/beheer/toegangsaanvragen';
}
