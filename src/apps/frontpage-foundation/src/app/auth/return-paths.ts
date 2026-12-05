/**
 * Pages that can be the landing page after signing in. The auth API has the same fixed list and
 * ignores any other value, so a page is only added here once it is added there.
 */
export const RETURN_PATHS = ['/toegang-aanvragen'] as const;

export type ReturnPath = (typeof RETURN_PATHS)[number];

export function isReturnPath(value: unknown): value is ReturnPath {
  return RETURN_PATHS.some((path) => path === value);
}
