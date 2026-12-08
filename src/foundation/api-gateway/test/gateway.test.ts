import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Env } from '../src/env.ts';
import { handle } from '../src/gateway.ts';

const env: Env = {
  CONTACT_API_ORIGIN: 'https://contact.example.run.app',
  BOOKING_API_ORIGIN: 'https://booking.example.run.app',
  ACCESS_API_ORIGIN: 'https://access.example.run.app',
  ALLOWED_ORIGINS: ['https://blokhutdewildert.nl', 'https://scpp.nl'],
};

function recorder(response = () => new Response('upstream', { status: 201 })) {
  const calls: Request[] = [];
  return { calls, fetchImpl: async (request: Request) => { calls.push(request); return response(); } };
}

test('routes /contact, /bookings and /access to their own origin and returns the upstream response', async () => {
  for (const [path, origin] of [
    ['/contact', env.CONTACT_API_ORIGIN],
    ['/bookings', env.BOOKING_API_ORIGIN],
    ['/access/requests', env.ACCESS_API_ORIGIN],
  ] as const) {
    const { calls, fetchImpl } = recorder();
    const response = await handle(new Request(`https://api.example.test${path}`, { method: 'POST', body: '{"a":1}' }), env, fetchImpl);
    assert.equal(response.status, 201);
    assert.equal(await response.text(), 'upstream');
    assert.equal(calls.length, 1);
    assert.equal(calls[0]!.url, `${origin}${path}`);
    assert.equal(calls[0]!.method, 'POST');
    assert.equal(await calls[0]!.text(), '{"a":1}');
  }
});

test('keeps subpaths and the query string', async () => {
  const { calls, fetchImpl } = recorder();
  await handle(new Request('https://api.example.test/contact/health?x=1&y=2'), env, fetchImpl);
  assert.equal(calls[0]!.url, `${env.CONTACT_API_ORIGIN}/contact/health?x=1&y=2`);
});

test('passes CORS preflights through untouched', async () => {
  const { calls, fetchImpl } = recorder(() => new Response(null, { status: 204, headers: { 'access-control-allow-origin': 'https://blokhutdewildert.nl' } }));
  const response = await handle(new Request('https://api.example.test/bookings', {
    method: 'OPTIONS',
    headers: { origin: 'https://blokhutdewildert.nl', 'access-control-request-method': 'POST', 'access-control-request-headers': 'content-type' },
  }), env, fetchImpl);
  assert.equal(response.status, 204);
  assert.equal(response.headers.get('access-control-allow-origin'), 'https://blokhutdewildert.nl');
  assert.equal(calls[0]!.method, 'OPTIONS');
  assert.equal(calls[0]!.headers.get('origin'), 'https://blokhutdewildert.nl');
  assert.equal(calls[0]!.headers.get('access-control-request-method'), 'POST');
});

test('never forwards cookies and keeps other headers', async () => {
  const { calls, fetchImpl } = recorder();
  await handle(new Request('https://api.example.test/contact', {
    method: 'POST', body: 'x',
    headers: { cookie: '__Host-scpp-session=secret', 'content-type': 'application/json', origin: 'https://scpp.nl' },
  }), env, fetchImpl);
  assert.equal(calls[0]!.headers.get('cookie'), null);
  assert.equal(calls[0]!.headers.get('content-type'), 'application/json');
  assert.equal(calls[0]!.headers.get('origin'), 'https://scpp.nl');
});

test('forwards the bearer token and the nested decision routes of the access API, but still no cookie', async () => {
  const { calls, fetchImpl } = recorder();
  await handle(new Request('https://api.example.test/access/requests/abc123/decision?x=1', {
    method: 'PUT', body: '{"outcome":"approved"}',
    headers: { authorization: 'Bearer token-value', cookie: '__Host-scpp-session=secret', 'content-type': 'application/json', origin: 'https://blokhutdewildert.nl' },
  }), env, fetchImpl);
  assert.equal(calls[0]!.url, `${env.ACCESS_API_ORIGIN}/access/requests/abc123/decision?x=1`);
  assert.equal(calls[0]!.method, 'PUT');
  assert.equal(calls[0]!.headers.get('authorization'), 'Bearer token-value');
  assert.equal(calls[0]!.headers.get('cookie'), null);
  assert.equal(await calls[0]!.text(), '{"outcome":"approved"}');
});

test('does not follow upstream redirects', async () => {
  const { calls, fetchImpl } = recorder();
  await handle(new Request('https://api.example.test/contact'), env, fetchImpl);
  assert.equal(calls[0]!.redirect, 'manual');
});

test('unknown and look-alike paths answer 404 without calling upstream', async () => {
  for (const path of ['/', '/auth/session', '/contactx', '/bookingsx', '/contacts', '//contact', '/access-requests', '/access-request', '/accessx', '/access-x', '/api/access', '/api/access/requests', '/constructor', '/__proto__', '/toString']) {
    const { calls, fetchImpl } = recorder();
    const response = await handle(new Request(`https://api.example.test${path}`), env, fetchImpl);
    assert.equal(response.status, 404, path);
    assert.equal(response.headers.get('cache-control'), 'no-store');
    assert.equal(response.headers.get('content-type'), 'application/json; charset=utf-8');
    const body = await response.json() as { data: unknown; error: { status: number; code: string }; trace: { traceId: string } };
    assert.equal(body.data, null);
    assert.deepEqual([body.error.status, body.error.code], [404, 'not-found']);
    assert.match(body.trace.traceId, /^[0-9a-f]{32}$/);
    assert.equal(response.headers.get('x-trace-id'), body.trace.traceId);
    assert.equal(calls.length, 0, path);
  }
});

test('rejects a missing, insecure or non-origin upstream setting with 500 and no details', async () => {
  for (const value of ['', 'http://contact.example.run.app', 'https://contact.example.run.app/path', 'not a url', 'https://contact.example.run.app/?x=1']) {
    const { calls, fetchImpl } = recorder();
    const response = await handle(new Request('https://api.example.test/contact'), { ...env, CONTACT_API_ORIGIN: value }, fetchImpl);
    assert.equal(response.status, 500, value);
    const text = await response.text();
    assert.equal((JSON.parse(text) as { error: { code: string } }).error.code, 'internal-error');
    assert.ok(!text.includes('example.run.app'), 'no upstream details');
    assert.equal(calls.length, 0);
  }
});

test('answers 502 when the upstream is unreachable', async () => {
  const response = await handle(new Request('https://api.example.test/contact'), env, async () => { throw new Error('connect ECONNREFUSED 10.0.0.1'); });
  assert.equal(response.status, 502);
  const text = await response.text();
  assert.equal((JSON.parse(text) as { error: { code: string } }).error.code, 'unavailable');
  assert.ok(!text.includes('ECONNREFUSED') && !text.includes('10.0.0.1'), 'no connection details');
});

test('an error of the gateway keeps the trace id of a valid traceparent and ignores an invalid one', async () => {
  const traceId = '4bf92f3577b34da6a3ce929d0e0e4736';
  const valid = await handle(new Request('https://api.example.test/nowhere', {
    headers: { traceparent: `00-${traceId}-00f067aa0ba902b7-01` },
  }), env, recorder().fetchImpl);
  assert.equal(valid.headers.get('x-trace-id'), traceId);
  assert.equal(((await valid.json()) as { trace: { traceId: string } }).trace.traceId, traceId);

  for (const header of ['garbage', `00-${'0'.repeat(32)}-00f067aa0ba902b7-01`, `00-${traceId}-${'0'.repeat(16)}-01`]) {
    const response = await handle(new Request('https://api.example.test/nowhere', { headers: { traceparent: header } }), env, recorder().fetchImpl);
    const id = response.headers.get('x-trace-id');
    assert.match(id!, /^[0-9a-f]{32}$/, header);
    assert.notEqual(id, traceId, header);
  }
});

test('answers of the upstream pass through without an envelope or an extra trace header', async () => {
  const { fetchImpl } = recorder(() => new Response('upstream', { status: 503 }));
  const response = await handle(new Request('https://api.example.test/contact'), env, fetchImpl);
  assert.equal(response.status, 503);
  assert.equal(await response.text(), 'upstream');
  assert.equal(response.headers.get('x-trace-id'), null);
});

test('a 502 of the upstream passes through with its envelope, trace id and CORS headers', async () => {
  // The access API answers 502 for "the decision is saved, but Bold is not in line yet": the site tells that apart by its code.
  const body = JSON.stringify({ data: null, error: { status: 502, code: 'lock-access-failed', message: 'x' }, trace: { traceId: 'abc' } });
  const { fetchImpl } = recorder(() => new Response(body, {
    status: 502,
    headers: { 'content-type': 'application/json; charset=utf-8', 'access-control-allow-origin': 'https://scpp.nl', 'x-trace-id': 'abc' },
  }));
  const response = await handle(new Request('https://api.example.test/access/requests/r1/decision', {
    method: 'PUT',
    body: '{}',
    headers: { origin: 'https://scpp.nl', 'if-match': '"1"' },
  }), env, fetchImpl);
  assert.equal(response.status, 502);
  assert.equal(await response.text(), body);
  assert.equal(response.headers.get('content-type'), 'application/json; charset=utf-8');
  assert.equal(response.headers.get('access-control-allow-origin'), 'https://scpp.nl');
  assert.equal(response.headers.get('x-trace-id'), 'abc');
});

test('an error of the gateway is readable by the site that asked: CORS headers and the exposed trace id', async () => {
  const failing = async () => { throw new Error('connect ECONNREFUSED'); };
  for (const [path, upstream, status] of [['/contact', failing, 502], ['/nowhere', recorder().fetchImpl, 404]] as const) {
    const response = await handle(new Request(`https://api.example.test${path}`, {
      method: 'POST', body: '{}', headers: { origin: 'https://blokhutdewildert.nl' },
    }), env, upstream);
    assert.equal(response.status, status, path);
    assert.equal(response.headers.get('access-control-allow-origin'), 'https://blokhutdewildert.nl', path);
    assert.equal(response.headers.get('access-control-expose-headers'), 'X-Trace-Id', path);
    assert.match(response.headers.get('vary') ?? '', /Origin/i, path);
  }
  const misconfigured = await handle(new Request('https://api.example.test/contact', { headers: { origin: 'https://scpp.nl' } }),
    { ...env, CONTACT_API_ORIGIN: 'http://insecure.example' }, recorder().fetchImpl);
  assert.equal(misconfigured.status, 500);
  assert.equal(misconfigured.headers.get('access-control-allow-origin'), 'https://scpp.nl');
});

test('an error of the gateway has no CORS headers for another origin or without one', async () => {
  for (const origin of ['https://evil.example', 'https://blokhutdewildert.nl.evil.example', null]) {
    const headers: Record<string, string> = origin ? { origin } : {};
    const response = await handle(new Request('https://api.example.test/contact', { headers }), env, async () => { throw new Error('down'); });
    assert.equal(response.status, 502);
    assert.equal(response.headers.get('access-control-allow-origin'), null, String(origin));
    assert.equal(response.headers.get('access-control-expose-headers'), null, String(origin));
  }
});
