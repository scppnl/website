import { PLATFORM_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { vi } from 'vitest';
import { AuthSessionService } from './auth-session.service';
import { provideSessionStatus } from './auth-session-testing';
import { requireSession } from './require-session.guard';

describe('requireSession', () => {
  function run(url: string, ...providers: unknown[]) {
    TestBed.configureTestingModule({ providers: providers as never[] });
    return TestBed.runInInjectionContext(() =>
      requireSession({} as never, { url } as RouterStateSnapshot),
    ) as Promise<boolean | UrlTree>;
  }

  function signInUrl(result: boolean | UrlTree) {
    expect(result).toBeInstanceOf(UrlTree);
    return TestBed.inject(Router).serializeUrl(result as UrlTree);
  }

  it('lets a signed-in member through', async () => {
    expect(await run('/toegang-aanvragen', provideSessionStatus('signed-in'))).toBe(true);
  });

  it.each(['signed-out', 'unavailable'] as const)(
    'sends a visitor who is %s to sign in, and back to the page afterwards',
    async (status) => {
      const result = await run('/toegang-aanvragen', provideSessionStatus(status));

      expect(signInUrl(result)).toBe('/inloggen?return=%2Ftoegang-aanvragen');
    },
  );

  it('only remembers the path, not the query or fragment', async () => {
    const result = await run('/toegang-aanvragen?x=1#top', provideSessionStatus('signed-out'));

    expect(signInUrl(result)).toBe('/inloggen?return=%2Ftoegang-aanvragen');
  });

  it('does not ask for the session while prerendering', async () => {
    const ensureLoaded = vi.fn();

    const result = await run(
      '/toegang-aanvragen',
      { provide: PLATFORM_ID, useValue: 'server' },
      { provide: AuthSessionService, useValue: { ensureLoaded } },
    );

    expect(result).toBe(true);
    expect(ensureLoaded).not.toHaveBeenCalled();
  });
});
