export const ACCESS_REQUESTS_PATH = '/beheer/toegangsaanvragen';

/** Ids are letters and digits, so nothing needs escaping. */
export function accessRequestPath(id: string): string {
  return `${ACCESS_REQUESTS_PATH}/${encodeURIComponent(id)}`;
}

export function accessRequestLink(id?: string | null): readonly string[] {
  return id ? [ACCESS_REQUESTS_PATH, id] : [ACCESS_REQUESTS_PATH];
}
