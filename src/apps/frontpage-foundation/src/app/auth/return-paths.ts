/**
 * The pages that can be the landing page after signing in: every page of the site except the
 * sign-in pages (returning to them would only loop) and the 404 page. The auth API has the same
 * list (`AuthSettings.ReturnPages`) and ignores any other value, so a page is only added here
 * together with it. `return-paths.spec.ts` checks the list against the routes and
 * `eng/return-pages.test.mjs` checks it against the API's list, so CI fails when they drift apart.
 */
export const RETURN_PATHS = [
  '/',
  '/gebouw',
  '/ligging',
  '/tarieven',
  '/reserveren',
  '/contact',
  '/toegang-aanvragen',
  '/beheer',
  '/beheer/toegangsaanvragen',
  '/beheer/reserveringen',
] as const;

/**
 * One access request of the manager page is a landing page too: this prefix and the id of the request. The auth API accepts the
 * same shape (`AuthSettings.AccessRequestReturnPrefix`; `eng/return-pages.test.mjs` checks that the prefix is the same).
 */
export const ACCESS_REQUEST_RETURN_PREFIX = '/beheer/toegangsaanvragen/';

/** An access request id: exactly 20 ASCII letters and digits, like the ids the access API makes. */
const ACCESS_REQUEST_ID = /^[A-Za-z0-9]{20}$/;

/**
 * One reservation of the manager page is a landing page too: this prefix and the id of the reservation. The auth API accepts the
 * same shape (`AuthSettings.ReservationReturnPrefix`; `eng/return-pages.test.mjs` checks that the prefix and the id shape are the same).
 */
export const RESERVATION_RETURN_PREFIX = '/beheer/reserveringen/';

/** A reservation id: a lowercase UUID, like the ids the booking API accepts. */
const RESERVATION_ID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;

export type ReturnPath =
  | (typeof RETURN_PATHS)[number]
  | `${typeof ACCESS_REQUEST_RETURN_PREFIX}${string}`
  | `${typeof RESERVATION_RETURN_PREFIX}${string}`;

/** The page the lock access form lives on, which `/inloggen` words its sign-in prompt for. */
export const LOCK_ACCESS_PATH: ReturnPath = '/toegang-aanvragen';

export function isReturnPath(value: unknown): value is ReturnPath {
  if (typeof value !== 'string') return false;
  return (
    RETURN_PATHS.some((path) => path === value) ||
    (value.startsWith(ACCESS_REQUEST_RETURN_PREFIX) &&
      ACCESS_REQUEST_ID.test(value.slice(ACCESS_REQUEST_RETURN_PREFIX.length))) ||
    (value.startsWith(RESERVATION_RETURN_PREFIX) &&
      RESERVATION_ID.test(value.slice(RESERVATION_RETURN_PREFIX.length)))
  );
}

/**
 * The query for `/inloggen` that brings a visitor back to the page they were on, or none when it is not a page they can return
 * to. The query string and fragment of the address are left out: only the page itself is ever sent to the auth API. The one
 * exception is an older link to the list with a request in the query (`/beheer/toegangsaanvragen?aanvraag={id}`): it is
 * turned into the address of that request first, because that is where the site would send the visitor, and the
 * result still has to be a page the auth API accepts.
 */
export function returnQuery(url: string): { return?: ReturnPath } {
  const [address] = url.split('#');
  const [path, query = ''] = address.split('?');
  const legacyId =
    path === '/beheer/toegangsaanvragen' ? new URLSearchParams(query).get('aanvraag') : null;
  const request = `${ACCESS_REQUEST_RETURN_PREFIX}${legacyId}`;
  // An id the auth API would not accept leaves the list itself.
  const page = legacyId && isReturnPath(request) ? request : path;
  return isReturnPath(page) ? { return: page } : {};
}
