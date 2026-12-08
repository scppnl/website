import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { accountId } from './production.mjs';
import { gateway, preflightOrigin, smoke, validateDeployment, writeGatewaySelection } from './gateway.mjs';

test('gateway selection exports true only when the gateway project is selected', () => {
  const dir = mkdtempSync(join(tmpdir(), 'gateway-output-'));
  try {
    const output = join(dir, 'output');
    writeGatewaySelection([], output);
    writeGatewaySelection(['frontpage-foundation', 'contact-api'], output);
    writeGatewaySelection(['contact-api', gateway.project], output);
    assert.equal(readFileSync(output, 'utf8'), 'gateway=false\ngateway=false\ngateway=true\n');
  } finally { rmSync(dir, { recursive: true, force: true }); }
});

test('deployment rejects absent credentials, wrong account, invalid commit and a mismatched Worker name', () => {
  const env = { CLOUDFLARE_ACCOUNT_ID: accountId, CLOUDFLARE_API_TOKEN: 'test-placeholder', GITHUB_SHA: 'a'.repeat(40) };
  validateDeployment(env);
  assert.throws(() => validateDeployment({ ...env, CLOUDFLARE_API_TOKEN: ' ' }), /secret CLOUDFLARE_API_TOKEN/);
  assert.throws(() => validateDeployment({ ...env, CLOUDFLARE_ACCOUNT_ID: 'other' }), /CLOUDFLARE_ACCOUNT_ID/);
  assert.throws(() => validateDeployment({ ...env, GITHUB_SHA: 'abc' }), /commit SHA/);
  assert.throws(() => validateDeployment(env, () => ({ name: 'scpp-foundation' })), /does not match/);
});

function good() {
  return async (url, options) => {
    assert.equal(options.redirect, 'manual');
    assert.equal(url.origin, gateway.url);
    if (options.method === 'OPTIONS') {
      assert.equal(options.headers.origin, preflightOrigin);
      return new Response(null, { status: 204, headers: { 'access-control-allow-origin': preflightOrigin } });
    }
    return new Response('Not found', { status: 404 });
  };
}

test('smoke checks every preflight and the 404', async () => {
  const seen = [];
  const fetchImpl = good();
  await smoke({ fetchImpl: async (url, options) => { seen.push(`${options.method ?? 'GET'} ${url.pathname}`); return fetchImpl(url, options); } });
  assert.deepEqual(seen, ['OPTIONS /contact', 'OPTIONS /bookings', 'OPTIONS /access/requests', 'GET /__ci_missing__']);
});

test('smoke retries a propagation error', async () => {
  let calls = 0;
  const fetchImpl = good();
  await smoke({ attempts: 2, pause: async () => {}, fetchImpl: async (...args) => {
    if (calls++ === 0) throw new Error('propagating');
    return fetchImpl(...args);
  } });
});

test('smoke rejects a wrong status, a missing CORS header and a non-404 fallback', async () => {
  const fetchImpl = good();
  for (const [name, bad] of [
    ['preflight status', (url, options) => url.pathname === '/bookings' && options.method === 'OPTIONS' ? new Response(null, { status: 502 }) : undefined],
    ['allowed origin', (url, options) => url.pathname === '/contact' && options.method === 'OPTIONS' ? new Response(null, { status: 204 }) : undefined],
    ['404', (url) => url.pathname === '/__ci_missing__' ? new Response('ok', { status: 200 }) : undefined],
  ]) {
    await assert.rejects(smoke({ attempts: 2, pause: async () => {},
      fetchImpl: async (url, options) => bad(url, options) ?? fetchImpl(url, options) }), undefined, name);
  }
});
