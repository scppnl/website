import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { preflightOrigin } from './gateway.mjs';
import { accountId, checkAccessApi, selectedSites, siteFor, sites, validateDeployment, writeSelection } from './production.mjs';
import { smoke } from './smoke-hosting.mjs';

test('production selection allows only registered websites and deduplicates projects', () => {
  assert.deepEqual(selectedSites([]), []);
  for (const site of sites) assert.deepEqual(selectedSites([site.project]), [site.project]);
  assert.deepEqual(selectedSites(['future-api', ...sites.map(s => s.project), sites[0].project]), sites.map(s => s.project));
  assert.throws(() => siteFor('../other'), /Unregistered/);
});

test('selection exports valid JSON, including an empty matrix', () => {
  const dir = mkdtempSync(join(tmpdir(), 'production-output-'));
  try {
    const output = join(dir, 'output');
    writeSelection([], output);
    writeSelection(sites.map(s => s.project), output);
    assert.deepEqual(readFileSync(output, 'utf8').trim().split('\n').map(line => JSON.parse(line.slice(6))),
      [[], sites.map(s => s.project)]);
  } finally { rmSync(dir, { recursive: true, force: true }); }
});

test('deployment rejects absent credentials, wrong account and invalid commit before invoking Wrangler', () => {
  const env = { CLOUDFLARE_ACCOUNT_ID: accountId, CLOUDFLARE_API_TOKEN: 'test-placeholder', GITHUB_SHA: 'a'.repeat(40) };
  for (const site of sites) validateDeployment(site, env);
  assert.throws(() => validateDeployment(sites[0], { ...env, CLOUDFLARE_API_TOKEN: '' }), /secret CLOUDFLARE_API_TOKEN/);
  assert.throws(() => validateDeployment(sites[0], { ...env, CLOUDFLARE_ACCOUNT_ID: 'other' }), /CLOUDFLARE_ACCOUNT_ID/);
  assert.throws(() => validateDeployment(sites[0], { ...env, GITHUB_SHA: '' }), /commit SHA/);
  assert.throws(() => validateDeployment({ ...sites[0], worker: sites[1].worker }, env), /does not match/);
});

function preflight(allowHeaders, { methods = [] } = {}) {
  return (url, options) => {
    assert.equal(url.href, 'https://gateway.example/access/requests/preflight/decision');
    assert.equal(options.method, 'OPTIONS');
    const method = options.headers['Access-Control-Request-Method'];
    methods.push(method);
    return new Response(null, { status: 204, headers: {
      'access-control-allow-origin': options.headers.Origin,
      'access-control-allow-methods': method,
      'access-control-allow-headers': allowHeaders,
    } });
  };
}

const conditional = 'Authorization,Content-Type,If-Match';

test('foundation publication requires the live gateway to allow conditional decisions', async () => {
  const methods = [];
  const pauses = [];
  const pause = async ms => { pauses.push(ms); };
  await checkAccessApi('https://gateway.example/', { fetchImpl: preflight(conditional, { methods }), pause });
  assert.deepEqual(methods, ['PUT', 'DELETE']);
  assert.deepEqual(pauses, []);
});

test('access API check waits for a revision that still answers without If-Match', async () => {
  const stale = preflight('Authorization,Content-Type');
  const fresh = preflight(conditional);
  let calls = 0;
  const pauses = [];
  const warn = console.warn;
  console.warn = () => {};
  try {
    await checkAccessApi('https://gateway.example', {
      fetchImpl: (url, options) => (calls++ < 1 ? stale : fresh)(url, options),
      pause: async ms => { pauses.push(ms); },
    });
  } finally { console.warn = warn; }
  assert.deepEqual(pauses, [5_000]);
});

test('access API check retries a failed request', async () => {
  let calls = 0;
  const good = preflight(conditional);
  const warn = console.warn;
  console.warn = () => {};
  try {
    await checkAccessApi('https://gateway.example', {
      fetchImpl: (url, options) => { if (calls++ === 0) throw new TypeError('fetch failed'); return good(url, options); },
      pause: async () => {},
    });
  } finally { console.warn = warn; }
});

test('access API check fails after its attempts and reports what the API sent', async () => {
  let pauses = 0;
  const warn = console.warn;
  console.warn = () => {};
  try {
    await assert.rejects(checkAccessApi('https://gateway.example', {
      fetchImpl: preflight('Authorization,Content-Type'), attempts: 3, pause: async () => { pauses++; },
    }), /PUT decisions with If-Match.*HTTP 204.*allow-headers: Authorization,Content-Type;/);
    await assert.rejects(checkAccessApi('https://gateway.example', {
      fetchImpl: () => { throw new TypeError('fetch failed'); }, attempts: 2, pause: async () => { pauses++; },
    }), /preflight failed: fetch failed/);
  } finally { console.warn = warn; }
  assert.equal(pauses, 3);
});

test('access API check names who refused the preflight', async () => {
  const blocked = (url, options) => {
    assert.equal(options.headers.Origin, preflightOrigin);
    return new Response('<!DOCTYPE html>\n<html>\n  <title>Just a moment...</title>', { status: 403, headers: {
      server: 'cloudflare', 'cf-ray': 'a65e6487aa178256-IAD', 'cf-mitigated': 'challenge',
    } });
  };
  await assert.rejects(checkAccessApi('https://gateway.example', { fetchImpl: blocked, attempts: 1 }), {
    message: `The access API does not allow PUT decisions with If-Match from ${preflightOrigin} (HTTP 403; ` +
      'allow-origin: -; allow-methods: -; allow-headers: -; server: cloudflare; cf-ray: a65e6487aa178256-IAD; ' +
      'cf-mitigated: challenge; body: <!DOCTYPE html> <html> <title>Just a moment...</title>)',
  });
});

function fixture(site) {
  const files = {
    'index.html': '<h1>Home</h1><script src="main-123.js" type="module"></script>',
    [`${site.route.slice(1)}/index.html`]: '<h1>Internal route</h1>',
    'main-123.js': 'console.log("this artifact")',
    '404.html': '<h1>Pagina niet gevonden</h1>',
  };
  return {
    read: async path => Buffer.from(files[path]),
    fetchImpl: async (url, options) => {
      assert.equal(options.redirect, 'manual');
      assert.equal(options.cache, 'no-store');
      assert.equal(url.origin, site.url);
      if (url.pathname === `${site.route}/`) return new Response(null, { status: 307, headers: { location: site.route } });
      const path = url.pathname === '/' ? 'index.html' : url.pathname === site.route ? `${site.route.slice(1)}/index.html` : url.pathname.slice(1);
      return new Response(files[path] ?? files['404.html'], { status: files[path] ? 200 : 404 });
    },
    pause: async () => {},
  };
}

test('smoke checks each site against its tested artifact, including redirect and genuine 404', async () => {
  for (const site of sites) await smoke(site, fixture(site));
});

test('smoke retries propagation errors and rejects persistent stale HTML, wrong assets, SPA fallbacks and bad redirects', async () => {
  const site = sites[0];
  const good = fixture(site);
  let calls = 0;
  await smoke(site, { ...good, attempts: 2, fetchImpl: async (...args) => {
    if (calls++ === 0) throw new Error('propagating');
    return good.fetchImpl(...args);
  } });
  for (const [target, response] of [
    ['/', () => new Response('<h1>old release</h1>')],
    ['/main-123.js', () => new Response('old asset')],
    ['/__ci_missing_page__', () => new Response('<h1>SPA fallback</h1>')],
    [`${site.route}/`, () => new Response(null, { status: 308, headers: { location: '/' } })],
  ]) {
    let failed = 0;
    await assert.rejects(smoke(site, { ...good, attempts: 2, fetchImpl: async (url, options) => {
      if (url.pathname === target) { failed++; return response(); }
      return good.fetchImpl(url, options);
    } }));
    assert.equal(failed, 2);
  }
});
