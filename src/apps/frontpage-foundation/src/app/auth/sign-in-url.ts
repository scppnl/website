import { ReturnPath } from './return-paths';

export interface SignInUrlOptions {
  readonly selectAccount?: boolean;
  /** The auth API only accepts the pages in `RETURN_PATHS`, one access request page and one reservation page. */
  readonly returnTo?: ReturnPath;
}

export function signInUrl(baseUrl: string, options: SignInUrlOptions = {}): string | null {
  const base = baseUrl.trim().replace(/\/+$/, '');
  if (!base) return null;
  const query = new URLSearchParams();
  if (options.selectAccount) query.set('prompt', 'select_account');
  if (options.returnTo) query.set('return', options.returnTo);
  const text = query.toString();
  return `${base}/auth/google${text ? `?${text}` : ''}`;
}
