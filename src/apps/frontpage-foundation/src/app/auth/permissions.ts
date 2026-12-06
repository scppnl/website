import { AuthSession } from './auth-session';

/** What the auth API grants to the people who may list and decide access requests. */
export const ACCESS_MANAGE_PERMISSION = 'access-requests.manage';

/** Whether the session may manage access requests. This only hides UI: the access API enforces it. */
export function canManageAccessRequests(session: AuthSession | null | undefined): boolean {
  return !!session?.permissions.includes(ACCESS_MANAGE_PERMISSION);
}
