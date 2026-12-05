import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Env } from '../src/env.ts';
import { handle } from '../src/gateway.ts';

const env: Env = {
  CONTACT_API_ORIGIN: 'https://contact.example.run.app',
  BOOKING_API_ORIGIN: 'https://booking.example.run.app',
  ACCESS_API_ORIGIN: 'https://access.example.run.app',
};

function recorder(response = () => new Response('upstream', { status: 201 })) {
  const calls: Request[] = [];
  return { calls, fetchImpl: async (request: Request) => { calls.push(request); return response(); } };
}

test('routes /contact, /bookings and /access-requests to their own origin and returns the upstream response', async () => {
  for (const [path, origin] of [
    ['/contact', env.CONTACT_API_ORIGIN],
    ['/bookings', env.BOOKING_API_ORIGIN],
    ['/access-requests', env.ACCESS_API_ORIGIN],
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
  await handle(new Request('https://api.example.test/access-requests/abc123/decision?x=1', {
    method: 'PUT', body: '{"outcome":"approved"}',
    headers: { authorization: 'Bearer token-value', cookie: '__Host-scpp-session=secret', 'content-type': 'application/json', origin: 'https://blokhutdewildert.nl' },
  }), env, fetchImpl);
  assert.equal(calls[0]!.url, `${env.ACCESS_API_ORIGIN}/access-requests/abc123/decision?x=1`);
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
  for (const path of ['/', '/auth/session', '/contactx', '/bookingsx', '/contacts', '//contact', '/access-request', '/access-requestsx', '/access-requests-x', '/api/access-requests', '/constructor', '/__proto__', '/toString']) {
    const { calls, fetchImpl } = recorder();
    const response = await handle(new Request(`https://api.example.test${path}`), env, fetchImpl);
    assert.equal(response.status, 404, path);
    assert.equal(response.headers.get('cache-control'), 'no-store');
    assert.equal(calls.length, 0, path);
  }
});

test('rejects a missing, insecure or non-origin upstream setting with 500 and no details', async () => {
  for (const value of ['', 'http://contact.example.run.app', 'https://contact.example.run.app/path', 'not a url', 'https://contact.example.run.app/?x=1']) {
    const { calls, fetchImpl } = recorder();
    const response = await handle(new Request('https://api.example.test/contact'), { ...env, CONTACT_API_ORIGIN: value }, fetchImpl);
    assert.equal(response.status, 500, value);
    assert.equal(await response.text(), 'Gateway misconfigured');
    assert.equal(calls.length, 0);
  }
});

test('answers 502 when the upstream is unreachable', async () => {
  const response = await handle(new Request('https://api.example.test/contact'), env, async () => { throw new Error('connect ECONNREFUSED 10.0.0.1'); });
  assert.equal(response.status, 502);
  assert.equal(await response.text(), 'Bad gateway');
});
