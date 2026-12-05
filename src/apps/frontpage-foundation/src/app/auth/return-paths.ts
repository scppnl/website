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
] as const;

export type ReturnPath = (typeof RETURN_PATHS)[number];

/** The page the lock access form lives on, which `/inloggen` words its sign-in prompt for. */
export const LOCK_ACCESS_PATH: ReturnPath = '/toegang-aanvragen';

export function isReturnPath(value: unknown): value is ReturnPath {
  return RETURN_PATHS.some((path) => path === value);
}
