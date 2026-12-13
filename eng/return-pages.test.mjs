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

// A link to one access request survives signing in only when both sides accept the same shape: this prefix and an id.
test('the auth API and the site use the same prefix and id shape for access request pages', () => {
  const api = read('src/foundation/auth-api/src/Scpp.Foundation.Auth.Api/Configuration/AuthSettings.cs');
  const site = read('src/apps/frontpage-foundation/src/app/auth/return-paths.ts');

  const apiPrefix = api.match(/AccessRequestReturnPrefix = "([^"]+)"/)?.[1];
  const sitePrefix = site.match(/ACCESS_REQUEST_RETURN_PREFIX = '([^']+)'/)?.[1];
  assert.ok(apiPrefix, 'the API prefix was not found');
  assert.equal(sitePrefix, apiPrefix, 'AccessRequestReturnPrefix (auth API) and ACCESS_REQUEST_RETURN_PREFIX (site) differ: change both');

  const apiLength = api.match(/AccessRequestIdLength = (\d+)/)?.[1];
  const siteLength = site.match(/ACCESS_REQUEST_ID = \/\^\[A-Za-z0-9\]\{(\d+)\}\$\//)?.[1];
  assert.ok(apiLength, 'the API id length was not found');
  assert.equal(siteLength, apiLength, 'the id length differs between the auth API and the site: change both');
});

// A link to one reservation survives signing in only when both sides accept the same shape: this prefix and a lowercase UUID.
test('the auth API and the site use the same prefix and id shape for reservation pages', () => {
  const api = read('src/foundation/auth-api/src/Scpp.Foundation.Auth.Api/Configuration/AuthSettings.cs');
  const site = read('src/apps/frontpage-foundation/src/app/auth/return-paths.ts');

  const apiPrefix = api.match(/ReservationReturnPrefix = "([^"]+)"/)?.[1];
  const sitePrefix = site.match(/RESERVATION_RETURN_PREFIX = '([^']+)'/)?.[1];
  assert.ok(apiPrefix, 'the API prefix was not found');
  assert.equal(sitePrefix, apiPrefix, 'ReservationReturnPrefix (auth API) and RESERVATION_RETURN_PREFIX (site) differ: change both');

  // The site matches the id with one regular expression: one group of lowercase hexadecimal digits, then groups that each follow a
  // single hyphen. Anything else (a missing or doubled hyphen, a hyphen at the end) is not found, so the hyphen positions below are exact.
  const siteId = site.match(/RESERVATION_ID = \/\^(\[0-9a-f\]\{\d+\}(?:-\[0-9a-f\]\{\d+\})*)\$\//)?.[1];
  assert.ok(siteId, 'the site id pattern was not found, or is no longer groups of [0-9a-f] separated by hyphens');
  const groups = [...siteId.matchAll(/\[0-9a-f\]\{(\d+)\}/g)].map((match) => Number(match[1]));
  const hyphens = groups.slice(0, -1).map((_, index) => groups.slice(0, index + 1).reduce((sum, size) => sum + size, index));
  const siteLength = groups.reduce((sum, size) => sum + size, 0) + hyphens.length;

  const apiLength = Number(api.match(/ReservationIdLength = (\d+)/)?.[1]);
  assert.ok(apiLength, 'the API id length was not found');
  assert.equal(siteLength, apiLength, 'the reservation id length differs between the auth API and the site: change both');

  const apiHyphens = api.match(/var isHyphen = index is ([\d, or]+);/)?.[1].match(/\d+/g)?.map(Number);
  assert.deepEqual(apiHyphens, hyphens, 'the hyphens of a reservation id are at different places in the auth API and the site: change both');

  const apiDigits = api.match(/LowercaseHexCharacters =\s*System\.Buffers\.SearchValues\.Create\("([^"]+)"\)/)?.[1];
  assert.equal(apiDigits, '0123456789abcdef', 'the auth API accepts other digits than lowercase hexadecimal ones in a reservation id');
});
