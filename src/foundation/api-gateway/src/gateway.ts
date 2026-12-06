import type { Env } from './env.ts';

type FetchLike = (request: Request) => Promise<Response>;

/** First path segment to the binding that holds the upstream origin. */
const routes: Readonly<Record<string, 'CONTACT_API_ORIGIN' | 'BOOKING_API_ORIGIN' | 'ACCESS_API_ORIGIN'>> = {
  contact: 'CONTACT_API_ORIGIN',
  bookings: 'BOOKING_API_ORIGIN',
  'access-requests': 'ACCESS_API_ORIGIN',
};

/** A W3C `traceparent` header: version, 32 hex trace id, 16 hex parent id, flags. */
const traceparent = /^00-(?!0{32})([0-9a-f]{32})-(?!0{16})[0-9a-f]{16}-[0-9a-f]{2}$/;

/** The trace id of the request, so its error can be found next to the API's traces; a new one without a valid `traceparent`. */
function traceIdOf(request: Request): string {
  const match = traceparent.exec(request.headers.get('traceparent')?.trim().toLowerCase() ?? '');
  if (match) return match[1]!;
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) => byte.toString(16).padStart(2, '0')).join('');
}

/**
 * The gateway's own errors use the envelope of the APIs, `{ data, error, trace }`, and send the trace id as
 * `X-Trace-Id`. For a request from one of the sites (`ALLOWED_ORIGINS`) they also carry the CORS headers the APIs
 * would send, so the browser lets the site read the status, the body and the trace id instead of a network error.
 * Answers of the APIs pass through untouched.
 */
function envelope(request: Request, env: Env, status: number, code: string, message: string): Response {
  const traceId = traceIdOf(request);
  const headers = new Headers({
    'content-type': 'application/json; charset=utf-8',
    'cache-control': 'no-store',
    'x-trace-id': traceId,
    vary: 'Origin',
  });
  const origin = request.headers.get('origin');
  if (origin && Array.isArray(env.ALLOWED_ORIGINS) && env.ALLOWED_ORIGINS.includes(origin)) {
    headers.set('access-control-allow-origin', origin);
    headers.set('access-control-expose-headers', 'X-Trace-Id');
  }
  return new Response(JSON.stringify({ data: null, error: { status, code, message }, trace: { traceId } }), { status, headers });
}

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
  if (!binding || !(rest === '' || rest.startsWith('/'))) return envelope(request, env, 404, 'not-found', 'Not found.');

  const origin = upstreamOrigin(env[binding]);
  if (!origin) return envelope(request, env, 500, 'internal-error', 'Gateway misconfigured.');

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
    return envelope(request, env, 502, 'unavailable', 'The service is temporarily unavailable. Please try again.');
  }
}
