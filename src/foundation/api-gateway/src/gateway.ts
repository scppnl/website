import type { Env } from './env.ts';

type FetchLike = (request: Request) => Promise<Response>;

/** First path segment to the binding that holds the upstream origin. */
const routes: Readonly<Record<string, keyof Env>> = {
  contact: 'CONTACT_API_ORIGIN',
  bookings: 'BOOKING_API_ORIGIN',
  'access-requests': 'ACCESS_API_ORIGIN',
};

const plain = (status: number, body: string): Response =>
  new Response(body, { status, headers: { 'content-type': 'text/plain; charset=utf-8', 'cache-control': 'no-store' } });

function upstreamOrigin(value: string | undefined): URL | undefined {
  try {
    const url = new URL(value ?? '');
    return url.protocol === 'https:' && url.pathname === '/' && !url.search && !url.hash ? url : undefined;
  } catch {
    return undefined;
  }
}

/**
 * Forwards /contact, /bookings and /access-requests (and anything below them) to the matching Cloud Run API.
 * CORS, validation, Turnstile and bearer-token checks stay in the APIs; preflights pass straight through,
 * and the `Authorization` header is forwarded untouched.
 */
export async function handle(request: Request, env: Env, fetchImpl: FetchLike): Promise<Response> {
  const incoming = new URL(request.url);
  const segment = incoming.pathname.split('/')[1] ?? '';
  const binding = Object.hasOwn(routes, segment) ? routes[segment] : undefined;
  const rest = incoming.pathname.slice(segment.length + 1);
  if (!binding || !(rest === '' || rest.startsWith('/'))) return plain(404, 'Not found');

  const origin = upstreamOrigin(env[binding]);
  if (!origin) return plain(500, 'Gateway misconfigured');

  const headers = new Headers(request.headers);
  // The session cookie belongs to the auth API only. Host is set from the upstream URL.
  headers.delete('cookie');
  headers.delete('host');

  const target = new URL(`${incoming.pathname}${incoming.search}`, origin);
  try {
    return await fetchImpl(new Request(target, {
      method: request.method,
      headers,
      body: request.method === 'GET' || request.method === 'HEAD' ? null : request.body,
      redirect: 'manual',
      // Node's Request needs this to stream a body; workerd ignores it.
      duplex: 'half',
    } as RequestInit));
  } catch {
    return plain(502, 'Bad gateway');
  }
}
