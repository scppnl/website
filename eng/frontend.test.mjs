import { test } from 'node:test';
import assert from 'node:assert/strict';
import { siteKey, testSiteKey, bookingApiUrl, contactApiUrl, authApiUrl, accessApiUrl } from './frontend.mjs';

test('booking API activation defaults off and accepts only an HTTPS origin', () => {
  assert.equal(bookingApiUrl({}), '');
  assert.equal(bookingApiUrl({ BOOKING_API_BASE_URL: ' https://booking.example.org/ ' }), 'https://booking.example.org');
  for (const value of ['booking.example.org', 'http://example.org', 'https://example.org/bookings', 'https://user:password@example.org', 'https://example.org?x=1'])
    assert.throws(() => bookingApiUrl({ BOOKING_API_BASE_URL: value }), /BOOKING_API_BASE_URL must be an HTTPS origin/);
});

test('only release builds require a real site key', () => {
  assert.equal(siteKey({}), '');
  assert.equal(siteKey({ TURNSTILE_SITE_KEY: testSiteKey }), testSiteKey);
  for (const key of ['', testSiteKey, '2x00000000000000000000AB', '3x00000000000000000000FF'])
    assert.throws(() => siteKey({ TURNSTILE_SITE_KEY: key, REQUIRE_TURNSTILE_SITE_KEY: 'true' }));
  assert.equal(siteKey({ TURNSTILE_SITE_KEY: 'real-public-key', REQUIRE_TURNSTILE_SITE_KEY: 'true' }), 'real-public-key');
  assert.throws(() => siteKey({ TURNSTILE_SITE_KEY: 'bad\"value' }));
});

test('booking keys are independent and enforce release validation when selected', () => {
  const name = 'BOOKING_TURNSTILE_SITE_KEY';
  assert.equal(siteKey({}, name), '');
  assert.equal(siteKey({ [name]: testSiteKey }, name), testSiteKey);
  for (const key of ['', testSiteKey, '2x00000000000000000000AB', '3x00000000000000000000FF'])
    assert.throws(() => siteKey({ [name]: key, REQUIRE_TURNSTILE_SITE_KEY: 'true' }, name), /BOOKING_TURNSTILE_SITE_KEY/);
  assert.equal(siteKey({ [name]: 'booking-key', TURNSTILE_SITE_KEY: 'contact-key', REQUIRE_TURNSTILE_SITE_KEY: 'true' }, name), 'booking-key');
  assert.throws(() => siteKey({ [name]: 'bad"value' }, name));
  assert.equal(siteKey({ TURNSTILE_SITE_KEY: 'contact-key', REQUIRE_TURNSTILE_SITE_KEY: 'true' }), 'contact-key');
});

test('contact API activation uses a public HTTPS origin for both forms', () => {
  assert.equal(contactApiUrl({}), '');
  assert.equal(contactApiUrl({ CONTACT_API_BASE_URL: ' https://contact-api-979979719406.europe-west4.run.app/ ' }),
    'https://contact-api-979979719406.europe-west4.run.app');
  for (const value of ['http://example.org', 'https://example.org/contact', 'https://user:password@example.org', 'https://example.org?x=1', 'https://example.org#contact'])
    assert.throws(() => contactApiUrl({ CONTACT_API_BASE_URL: value }), /CONTACT_API_BASE_URL must be an HTTPS origin/);
});

test('access API activation defaults off and accepts only an HTTPS origin', () => {
  assert.equal(accessApiUrl({}), '');
  assert.equal(accessApiUrl({ ACCESS_API_BASE_URL: ' https://api.blokhutdewildert.nl/ ' }), 'https://api.blokhutdewildert.nl');
  for (const value of ['api.example.org', 'http://example.org', 'https://example.org/access-requests', 'https://user:password@example.org', 'https://example.org?x=1'])
    assert.throws(() => accessApiUrl({ ACCESS_API_BASE_URL: value }), /ACCESS_API_BASE_URL must be an HTTPS origin/);
});

test('auth API activation defaults off and accepts only an HTTPS origin', () => {
  assert.equal(authApiUrl({}), '');
  assert.equal(authApiUrl({ AUTH_API_BASE_URL: ' https://auth.example.org/ ' }), 'https://auth.example.org');
  for (const value of ['auth.example.org', 'http://example.org', 'https://example.org/auth', 'https://user:password@example.org', 'https://example.org?x=1'])
    assert.throws(() => authApiUrl({ AUTH_API_BASE_URL: value }), /AUTH_API_BASE_URL must be an HTTPS origin/);
});

test('auth API activation rejects public-suffix hosts that cannot share the session cookie', () => {
  assert.equal(authApiUrl({ AUTH_API_BASE_URL: 'https://auth.blokhutdewildert.nl' }), 'https://auth.blokhutdewildert.nl');
  for (const value of ['https://auth-api-979979719406.europe-west4.run.app', 'https://scpp-foundation.de-wildert-penp.workers.dev', 'https://x.pages.dev'])
    assert.throws(() => authApiUrl({ AUTH_API_BASE_URL: value }), /same site as the website/);
});

test('a rejected API origin is named in the error, without any credentials', () => {
  assert.throws(() => authApiUrl({ AUTH_API_BASE_URL: 'auth.blokhutdewildert.nl' }), /Received "auth\.blokhutdewildert\.nl"/);
  assert.throws(() => authApiUrl({ AUTH_API_BASE_URL: 'https://auth.example.org/auth' }), /Received "https:\/\/auth\.example\.org\/auth"/);
  assert.throws(() => authApiUrl({ AUTH_API_BASE_URL: 'https://user:secret@example.org' }), (error) =>
    /Received "https:\/\/\*\*\*@example\.org"/.test(error.message) && !error.message.includes('secret'));
});
