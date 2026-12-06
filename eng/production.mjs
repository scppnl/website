import { appendFileSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { setTimeout } from 'node:timers/promises';
import { gateway, preflightOrigin } from './gateway.mjs';
import { isMain, main, npm, root } from './process.mjs';

export const accountId = '92f5552d0543ddca6c17f012ab294a9f';
export const sites = [
  { project: 'frontpage-association', worker: 'scpp-association', assets: 'dist/client', route: '/speltakken' },
  { project: 'frontpage-foundation', worker: 'scpp-foundation', assets: 'dist/frontpage-foundation/browser', route: '/gebouw' },
].map(site => ({ ...site, directory: `src/apps/${site.project}`,
  url: `https://${site.worker}.de-wildert-penp.workers.dev` }));

export function siteFor(project) {
  const site = sites.find(site => site.project === project);
  if (!site) throw new Error(`Unregistered production website: ${project}`);
  return site;
}

export function selectedSites(projects) {
  return sites.filter(site => projects.includes(site.project)).map(site => site.project);
}

export function writeSelection(projects, output = process.env.GITHUB_OUTPUT) {
  if (output) appendFileSync(output, `sites=${JSON.stringify(selectedSites(projects))}\n`);
}

export function validateDeployment(site, env = process.env) {
  if (!env.CLOUDFLARE_API_TOKEN?.trim()) throw new Error('Set the production environment secret CLOUDFLARE_API_TOKEN');
  if (env.CLOUDFLARE_ACCOUNT_ID !== accountId) throw new Error(`Set production CLOUDFLARE_ACCOUNT_ID to ${accountId}`);
  if (!/^[a-f0-9]{40}$/.test(env.GITHUB_SHA ?? '')) throw new Error('Expected the checked-out GitHub commit SHA');
  const config = JSON.parse(readFileSync(resolve(root, site.directory, 'wrangler.json'), 'utf8'));
  if (config.name !== site.worker || config.assets?.directory !== site.assets) {
    throw new Error(`Production target does not match wrangler.json for ${site.project}`);
  }
}

// One preflight as a manager's browser sends it. Returns what is wrong with the answer, or nothing when it is fine.
async function preflightProblem(url, origin, method, fetchImpl) {
  const headers = ['authorization', 'content-type', 'if-match'];
  const response = await fetchImpl(url, {
    method: 'OPTIONS', redirect: 'error', signal: AbortSignal.timeout(15_000),
    headers: { Origin: origin, 'Access-Control-Request-Method': method,
      'Access-Control-Request-Headers': headers.join(', ') },
  });
  const received = name => response.headers.get(name) ?? '';
  const allowed = name => received(name).toLowerCase().split(',').map(value => value.trim());
  if (response.ok && received('access-control-allow-origin') === origin &&
    allowed('access-control-allow-methods').includes(method.toLowerCase()) &&
    headers.every(header => allowed('access-control-allow-headers').includes(header))) {
    await response.body?.cancel();
    return undefined;
  }
  // Who answered: Cloudflare's own blocks carry server, cf-ray and cf-mitigated, and an HTML page.
  const body = (await response.text().catch(() => '')).replace(/\s+/g, ' ').trim().slice(0, 120);
  const shown = (label, name = label) => `${label}: ${received(name) || '-'}`;
  return `The access API does not allow ${method} decisions with If-Match from ${origin} (HTTP ${response.status}; ` + [
    shown('allow-origin', 'access-control-allow-origin'),
    shown('allow-methods', 'access-control-allow-methods'),
    shown('allow-headers', 'access-control-allow-headers'),
    shown('server'), shown('cf-ray'), shown('cf-mitigated'),
    `body: ${body || '-'}`,
  ].join('; ') + ')';
}

// Ask through the gateway Worker's workers.dev URL: the same Worker and access API a manager's browser reaches through
// https://api.blokhutdewildert.nl, so this also covers sites-only releases. The custom domain is not used because the
// blokhutdewildert.nl zone's bot protection answers GitHub-hosted runners with 403 before the Worker runs.
// Cloud Run can keep serving the previous revision for a short while after deploy-api reports the new one ready,
// so a mismatch is retried before it fails the publication.
export async function checkAccessApi(baseUrl, { fetchImpl = fetch, attempts = 12, pause = setTimeout } = {}) {
  const origin = preflightOrigin;
  const url = new URL('access-requests/preflight/decision', baseUrl.replace(/\/+$/, '') + '/');
  for (let attempt = 1; ; attempt++) {
    let problem;
    try {
      for (const method of ['PUT', 'DELETE']) {
        problem = await preflightProblem(url, origin, method, fetchImpl);
        if (problem) break;
      }
    } catch (error) {
      problem = `The access API preflight failed: ${error instanceof Error ? error.message : error}`;
    }
    if (!problem) return;
    if (attempt >= attempts) throw new Error(problem);
    console.warn(`access API preflight attempt ${attempt}/${attempts} failed: ${problem}`);
    await pause(5_000);
  }
}

if (isMain(import.meta.url)) main(() => {
  const [command, project] = process.argv.slice(2);
  if (command === 'check-access') return checkAccessApi(gateway.url);
  const site = siteFor(project);
  if (command === 'site') {
    if (!process.env.GITHUB_OUTPUT) throw new Error('Expected GITHUB_OUTPUT');
    appendFileSync(process.env.GITHUB_OUTPUT,
      `directory=${site.directory}\nassets=${site.directory}/${site.assets}\nurl=${site.url}\nworker=${site.worker}\n`);

  } else if (command === 'deploy') {
    validateDeployment(site);
    npm(['exec', '--no', '--', 'wrangler', 'deploy', '--message', `GitHub ${process.env.GITHUB_SHA}`],
      { cwd: resolve(root, site.directory) });
  } else {
    throw new Error('Usage: node eng/production.mjs site|deploy <project> or check-access');
  }
});
