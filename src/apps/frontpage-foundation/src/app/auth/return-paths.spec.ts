import { Routes } from '@angular/router';
import { routes } from '../app.routes';
import { isReturnPath, RETURN_PATHS } from './return-paths';

/** Every page the router can show, as a path: a route with a component or a redirect, not wildcards. */
function pagePaths(list: Routes, parent = ''): string[] {
  return list.flatMap((route) => {
    if (route.path === '**') return [];
    const path = [parent, route.path ?? ''].filter(Boolean).join('/');
    const isPage = route.loadComponent !== undefined || route.redirectTo !== undefined;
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
