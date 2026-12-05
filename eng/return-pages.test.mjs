import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const read = (path) => readFileSync(new URL(`../${path}`, import.meta.url), 'utf8');

/** The quoted strings of the first list that follows `name = ` in the source. */
function listAfter(source, name, open, close, quote) {
  const start = source.indexOf(name);
  assert.notEqual(start, -1, `${name} not found`);
  const from = source.indexOf(open, start);
  const body = source.slice(from + 1, source.indexOf(close, from));
  return [...body.matchAll(new RegExp(`${quote}([^${quote}]*)${quote}`, 'g'))].map((match) => match[1]);
}

// Signing in sends a visitor back to a page only when the auth API and the site agree it is one.
test('the auth API and the site list the same return pages', () => {
  const api = listAfter(
    read('src/foundation/auth-api/src/Scpp.Foundation.Auth.Api/Configuration/AuthSettings.cs'),
    'ReturnPages =',
    '{',
    '}',
    '"',
  );
  const site = listAfter(
    read('src/apps/frontpage-foundation/src/app/auth/return-paths.ts'),
    'RETURN_PATHS =',
    '[',
    ']',
    "'",
  );

  assert.ok(api.length > 0, 'the API list is empty or was not found');
  assert.deepEqual(
    [...site].sort(),
    [...api].sort(),
    'AuthSettings.ReturnPages (auth API) and RETURN_PATHS (frontpage-foundation) differ: change both',
  );
  assert.equal(new Set(api).size, api.length, 'the return pages have duplicates');
});
