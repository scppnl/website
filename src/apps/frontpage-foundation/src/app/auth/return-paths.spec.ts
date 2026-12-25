import { Routes } from '@angular/router';
import { routes } from '../app.routes';
import { managementLanding } from './management-landing.guard';
import { isReturnPath, RETURN_PATHS, returnQuery } from './return-paths';

function pagePaths(list: Routes, parent = ''): string[] {
  return list.flatMap((route) => {
    if (route.path === '**') return [];
    const path = [parent, route.path ?? ''].filter(Boolean).join('/');
    const isPage =
      route.loadComponent !== undefined ||
      route.redirectTo !== undefined ||
      route.canActivate?.includes(managementLanding) === true;
    return [...(isPage ? [`/${path}`] : []), ...pagePaths(route.children ?? [], path)];
  });
}

describe('RETURN_PATHS', () => {
  it('holds every page of the site except the sign-in pages and the 404 page', () => {
    const pages = pagePaths(routes).filter(
      (path) => path !== '/404' && path !== '/inloggen' && !path.startsWith('/inloggen/'),
    );

    // A page you add to the routes has to be added to RETURN_PATHS and to the auth API's
    // AuthSettings.ReturnPages as well, or signing in cannot send visitors back to it.
    expect([...RETURN_PATHS].sort()).toEqual([...new Set(pages)].sort());
  });

  it('has no duplicates', () => {
    expect(new Set(RETURN_PATHS).size).toBe(RETURN_PATHS.length);
  });
});

describe('isReturnPath', () => {
  it.each(RETURN_PATHS)('accepts the page %s', (value) => {
    expect(isReturnPath(value)).toBe(true);
  });

  it.each([
    '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09',
    '/beheer/toegangsaanvragen/00000000000000000000',
  ])('accepts the access request page %s', (value) => {
    expect(isReturnPath(value)).toBe(true);
  });

  it.each([
    '/beheer/toegangsaanvragen/',
    '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr0',
    '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr012',
    '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr0-',
    '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr0_',
    '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr0%',
    '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr0/',
    '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQ?x',
    '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQ#x',
    '/beheer/toegangsaanvragen/..%2F..%2Fgebouw',
    '/beheer/toegangsaanvragen//evil.example.org',
    '/Beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09',
    '//beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09',
    '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09\n',
  ])('rejects the access request page %j', (value) => {
    expect(isReturnPath(value)).toBe(false);
  });

  it.each([
    '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f',
    '/beheer/reserveringen/00000000-0000-0000-0000-000000000000',
    '/beheer/reserveringen/ffffffff-ffff-ffff-ffff-ffffffffffff',
  ])('accepts the reservation page %s', (value) => {
    expect(isReturnPath(value)).toBe(true);
  });

  it.each([
    '/beheer/reserveringen/',
    '/beheer/reserveringen/r-anna',
    '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6',
    '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f0',
    '/beheer/reserveringen/0F8B2C1E-4D3A-4B6C-9E7F-1A2B3C4D5E6F',
    '/beheer/reserveringen/0f8b2c1e4d3a4b6c9e7f1a2b3c4d5e6f',
    '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6g',
    '/beheer/reserveringen/0f8b2c1-e4d3a-4b6c-9e7f-1a2b3c4d5e6f',
    '/beheer/reserveringen/{0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6}',
    '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f/',
    '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f?x',
    '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f#x',
    '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e%6f',
    '/beheer/reserveringen/..%2F..%2Fgebouw',
    '/beheer/reserveringen//evil.example.org',
    '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6\u0663',
    '/Beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f',
    '//beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f',
    '/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f\n',
  ])('rejects the reservation page %j', (value) => {
    expect(isReturnPath(value)).toBe(false);
  });

  it.each([
    '',
    'tarieven',
    'https://evil.example/',
    'https://evil.example/tarieven',
    '//evil.example',
    '/\\evil.example',
    '/%2Fevil.example',
    'javascript:alert(1)',
    '/tarieven?x=1',
    '/tarieven#top',
    '/tarieven/../contact',
    '/Tarieven',
    '/tarieven/',
    '/onbekend',
    '/404',
    '/inloggen',
    '/inloggen/geen-toegang',
    null,
    undefined,
    42,
    ['/tarieven'],
  ])('rejects %j', (value) => {
    expect(isReturnPath(value)).toBe(false);
  });
});

describe('returnQuery', () => {
  it('names the page without its query string or fragment', () => {
    expect(returnQuery('/beheer/toegangsaanvragen?aanvraag=x#top')).toEqual({
      return: '/beheer/toegangsaanvragen',
    });
    expect(returnQuery('/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09?x=1')).toEqual({
      return: '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09',
    });
  });

  it('names one reservation without its query string or fragment, and only an id the auth API accepts', () => {
    const id = '0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f';
    expect(returnQuery(`/beheer/reserveringen/${id}?x=1#top`)).toEqual({
      return: `/beheer/reserveringen/${id}`,
    });
    expect(returnQuery('/beheer/reserveringen/r-anna')).toEqual({});
    expect(returnQuery('/beheer/reserveringen?x=1')).toEqual({ return: '/beheer/reserveringen' });
  });

  it('leads back to the list from the address for adding a reservation, which the auth API does not know', () => {
    expect(returnQuery('/beheer/reserveringen/nieuw')).toEqual({ return: '/beheer/reserveringen' });
    expect(returnQuery('/beheer/reserveringen/nieuw?x=1#top')).toEqual({
      return: '/beheer/reserveringen',
    });
    expect(isReturnPath('/beheer/reserveringen/nieuw')).toBe(false);
  });

  it('turns an older link to the list with a request in the query into that request', () => {
    expect(returnQuery('/beheer/toegangsaanvragen?aanvraag=AbCdEfGhIjKlMnOpQr09')).toEqual({
      return: '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09',
    });
    expect(returnQuery('/beheer/toegangsaanvragen?x=1&aanvraag=AbCdEfGhIjKlMnOpQr09#top')).toEqual({
      return: '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09',
    });
  });

  it('keeps the request in the path over one in the query, and only accepts ids the auth API accepts', () => {
    expect(
      returnQuery('/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09?aanvraag=ZyXwVuTsRqPoNmLkJi12'),
    ).toEqual({ return: '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09' });
    expect(returnQuery('/beheer/toegangsaanvragen?aanvraag=../../gebouw')).toEqual({
      return: '/beheer/toegangsaanvragen',
    });
    expect(returnQuery('/beheer/toegangsaanvragen?aanvraag=kort')).toEqual({
      return: '/beheer/toegangsaanvragen',
    });
  });

  it('names nothing for a page that cannot be returned to', () => {
    expect(returnQuery('/inloggen')).toEqual({});
    expect(returnQuery('/beheer/toegangsaanvragen/kort')).toEqual({});
  });
});
