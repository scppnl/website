import { ACCESS_REQUESTS_PATH } from '../access-requests/access-request-links';

export const policyViewParam = 'weergave';
export const policyViewValue = 'beleid';
export const policyQueryParams = { [policyViewParam]: policyViewValue };

export function isPolicyUrl(url: string): boolean {
  const [path, query] = url.split('#')[0].split('?');
  return (
    path === ACCESS_REQUESTS_PATH &&
    new URLSearchParams(query).get(policyViewParam) === policyViewValue
  );
}
