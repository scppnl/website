/** The page the lock access form lives on, which `/inloggen` words its sign-in prompt for. */
export const LOCK_ACCESS_PATH = '/toegang-aanvragen';

/** A page of this site to land on after signing in. */
export type ReturnPath = string;

const MAX_LENGTH = 200;
const PLAIN_PATH = /^\/[A-Za-z0-9\-_.~/]*$/;
const SIGN_IN_PAGES = /^\/inloggen(\/|$)/i;

/**
 * Whether a value is a page that the auth API accepts as the landing page after signing in. This
 * is the same rule as the API's `AuthSettings.AllowedReturnPath`: a plain path starting with a
 * single `/`, of ASCII letters, digits and `- _ . ~ /` only, so no host, query, fragment or escape,
 * no empty, `.` or `..` segment, and not a sign-in page (that would only loop). Keep the two in step.
 */
export function isReturnPath(value: unknown): value is ReturnPath {
  return (
    typeof value === 'string' &&
    value.length <= MAX_LENGTH &&
    PLAIN_PATH.test(value) &&
    !value.includes('//') &&
    !value.split('/').some((segment) => segment === '.' || segment === '..') &&
    !SIGN_IN_PAGES.test(value)
  );
}
