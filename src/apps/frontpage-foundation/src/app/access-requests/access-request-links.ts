/** The manager page. Also where the list of requests is, with none of them open. */
export const ACCESS_REQUESTS_PATH = '/beheer/toegangsaanvragen';

/** The address of one request: `/beheer/toegangsaanvragen/{id}`. Ids are letters and digits, so nothing needs escaping. */
export function accessRequestPath(id: string): string {
  return `${ACCESS_REQUESTS_PATH}/${encodeURIComponent(id)}`;
}

/** Router commands for the list (without an id) or for one request of it. */
export function accessRequestLink(id?: string | null): readonly string[] {
  return id ? [ACCESS_REQUESTS_PATH, id] : [ACCESS_REQUESTS_PATH];
}
