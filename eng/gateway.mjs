import assert from 'node:assert/strict';
import { appendFileSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { setTimeout } from 'node:timers/promises';
import { isMain, main, npm, root } from './process.mjs';
import { accountId } from './production.mjs';

// The API gateway is a code Worker, not a static site, so it has its own deployment path.
export const gateway = {
  project: 'api-gateway',
  worker: 'scpp-api-gateway',
  directory: 'src/foundation/api-gateway',
  url: 'https://scpp-api-gateway.de-wildert-penp.workers.dev',
};
// A browser origin each API allows (infra/production/apis.tf), used for the CORS preflight checks.
export const preflightOrigin = 'https://blokhutdewildert.nl';
export const preflightPaths = ['/contact', '/bookings', '/access-requests'];

export function writeGatewaySelection(projects, output = process.env.GITHUB_OUTPUT) {
  if (output) appendFileSync(output, `gateway=${projects.includes(gateway.project)}\n`);
}

export function validateDeployment(env = process.env, readConfig = () =>
  JSON.parse(readFileSync(resolve(root, gateway.directory, 'wrangler.json'), 'utf8'))) {
  if (!env.CLOUDFLARE_API_TOKEN?.trim()) throw new Error('Set the production environment secret CLOUDFLARE_API_TOKEN');
  if (env.CLOUDFLARE_ACCOUNT_ID !== accountId) throw new Error(`Set production CLOUDFLARE_ACCOUNT_ID to ${accountId}`);
  if (!/^[a-f0-9]{40}$/.test(env.GITHUB_SHA ?? '')) throw new Error('Expected the checked-out GitHub commit SHA');
  if (readConfig().name !== gateway.worker) throw new Error('Production target does not match wrangler.json for api-gateway');
}

export async function smoke({ fetchImpl = fetch, attempts = 6, pause = setTimeout, url = gateway.url } = {}) {
  const request = (path, init = {}) => fetchImpl(new URL(path, url), {
    redirect: 'manual', signal: AbortSignal.timeout(15_000), cache: 'no-store', ...init,
  });
  for (let attempt = 1; attempt <= attempts; attempt++) {
    try {
      for (const path of preflightPaths) {
        const response = await request(path, { method: 'OPTIONS', headers: {
          origin: preflightOrigin, 'access-control-request-method': 'POST', 'access-control-request-headers': 'content-type',
        } });
        assert.equal(response.status, 204, `${path}: preflight HTTP status`);
        assert.equal(response.headers.get('access-control-allow-origin'), preflightOrigin, `${path}: allowed origin`);
        await response.body?.cancel();
      }
      const missing = await request('/__ci_missing__');
      assert.equal(missing.status, 404, '/__ci_missing__: HTTP status');
      await missing.body?.cancel();
      console.log(`${gateway.worker}: contact, bookings and access-requests preflights and 404 passed at ${url}`);
      return;
    } catch (error) {
      if (attempt === attempts) throw error;
      console.warn(`${gateway.worker}: smoke attempt ${attempt}/${attempts} failed: ${error.message}`);
      await pause(5_000);
    }
  }
}

if (isMain(import.meta.url)) main(async () => {
  const command = process.argv[2];
  if (command === 'deploy') {
    validateDeployment();
    npm(['exec', '--no', '--', 'wrangler', 'deploy', '--message', `GitHub ${process.env.GITHUB_SHA}`],
      { cwd: resolve(root, gateway.directory) });
  } else if (command === 'smoke') {
    await smoke();
  } else {
    throw new Error('Usage: node eng/gateway.mjs deploy|smoke');
  }
});
