import { resolve } from 'node:path';
import { isMain, main, run } from './process.mjs';

export const testSiteKey = '1x00000000000000000000AA';
export function bookingApiUrl(env = process.env) {
  return apiUrl(env, 'BOOKING_API_BASE_URL');
}
export function contactApiUrl(env = process.env) {
  return apiUrl(env, 'CONTACT_API_BASE_URL');
}
// The origin of the access API as the browser reaches it: the API gateway (https://api.blokhutdewildert.nl),
// which sends no cookies, so any HTTPS origin is fine. Empty until the API is deployed and verified.
export function accessApiUrl(env = process.env) {
  return apiUrl(env, 'ACCESS_API_BASE_URL');
}
// These platforms are on the Public Suffix List: the host-only session cookie of an API there is
// never sent on a fetch from the site, so the page would always look signed out.
const publicSuffixHosts = /\.(run\.app|workers\.dev|pages\.dev)$/;
export function authApiUrl(env = process.env) {
  const value = apiUrl(env, 'AUTH_API_BASE_URL');
  if (value && publicSuffixHosts.test(new URL(value).hostname))
    throw new Error('AUTH_API_BASE_URL must be on the same site as the website (https://auth.blokhutdewildert.nl), not a run.app, workers.dev or pages.dev host: the session cookie would never reach the site.');
  return value;
}
function apiUrl(env, name) {
  const value = (env[name] ?? '').trim().replace(/\/+$/, '');
  if (!value) return '';
  const url = URL.parse(value);
  if (!url || url.protocol !== 'https:' || url.origin !== value || url.username || url.password)
    throw new Error(`${name} must be an HTTPS origin without a path or credentials, such as https://auth.example.org. Received ${JSON.stringify(value.replace(/\/\/[^/@]*@/, '//***@'))}.`);
  return value;
}
export function siteKey(env = process.env, name = 'TURNSTILE_SITE_KEY') {
  const key = (env[name] ?? '').trim();
  if (env.REQUIRE_TURNSTILE_SITE_KEY === 'true' &&
      (!key || /^[123]x0+/.test(key))) {
    throw new Error(`Production builds require a real ${name === 'TURNSTILE_SITE_KEY' ? 'CONTACT_TURNSTILE_SITE_KEY' : name} GitHub secret.`);
  }
  if (key && !/^[A-Za-z0-9_-]+$/.test(key)) throw new Error(`Invalid ${name}`);
  return key;
}

if (isMain(import.meta.url)) main(() => {
  const [command, ...rawArgs] = process.argv.slice(2);
  const booking = rawArgs.includes('--booking-turnstile');
  const args = rawArgs.filter(arg => arg !== '--booking-turnstile');
  if (!['build', 'serve'].includes(command)) throw new Error('Expected build or serve');
  const cwd = process.cwd();
  run(process.execPath, [resolve(cwd, 'node_modules/@angular/cli/bin/ng.js'), command,
    `--define=__TURNSTILE_SITE_KEY__=${JSON.stringify(siteKey())}`,
    `--define=__CONTACT_API_BASE_URL__=${JSON.stringify(contactApiUrl())}`,
    `--define=__AUTH_API_BASE_URL__=${JSON.stringify(authApiUrl())}`,
    `--define=__ACCESS_API_BASE_URL__=${JSON.stringify(accessApiUrl())}`,
    ...(booking ? [
      `--define=__BOOKING_TURNSTILE_SITE_KEY__=${JSON.stringify(siteKey(process.env, 'BOOKING_TURNSTILE_SITE_KEY'))}`,
      `--define=__BOOKING_API_BASE_URL__=${JSON.stringify(bookingApiUrl())}`,
    ] : []),
    ...args], { cwd });
  if (command === 'build') run(process.execPath, [resolve(import.meta.dirname, 'static-hosting.mjs'), 'prepare'], { cwd });
});
