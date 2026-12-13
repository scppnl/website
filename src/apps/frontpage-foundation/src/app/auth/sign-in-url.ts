import { ReturnPath } from './return-paths';

export interface SignInUrlOptions {
  /** Ask Google to show its account picker instead of reusing the current account. */
  readonly selectAccount?: boolean;
  /** The page to land on after signing in. The auth API only accepts the pages in `RETURN_PATHS`, one access request page and one reservation page. */
  readonly returnTo?: ReturnPath;
}

/** URL that starts the Google sign-in flow, or `null` while no auth API is configured. */
export function signInUrl(baseUrl: string, options: SignInUrlOptions = {}): string | null {
  const base = baseUrl.trim().replace(/\/+$/, '');
  if (!base) return null;
  const query = new URLSearchParams();
  if (options.selectAccount) query.set('prompt', 'select_account');
  if (options.returnTo) query.set('return', options.returnTo);
  const text = query.toString();
  return `${base}/auth/google${text ? `?${text}` : ''}`;
}
