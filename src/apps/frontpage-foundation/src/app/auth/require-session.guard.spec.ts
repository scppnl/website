import { PLATFORM_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { vi } from 'vitest';
import { AuthSessionService } from './auth-session.service';
import { requireSession } from './require-session.guard';

const session = {
  email: 'jan@scpp.nl',
  name: 'Jan Jansen',
  expiresAt: '2026-11-21T20:00:00Z',
  permissions: [],
};

describe('requireSession', () => {
  const current = vi.fn();

  function run(url: string, platform: 'browser' | 'server' = 'browser') {
    TestBed.configureTestingModule({
      providers: [
        { provide: PLATFORM_ID, useValue: platform },
        { provide: AuthSessionService, useValue: { current } },
      ],
    });
    return TestBed.runInInjectionContext(() =>
      requireSession({} as never, { url } as RouterStateSnapshot),
    ) as Promise<boolean | UrlTree>;
  }

  beforeEach(() => vi.clearAllMocks());

  it('lets a signed-in member through', async () => {
    current.mockResolvedValue(session);

    expect(await run('/toegang-aanvragen')).toBe(true);
  });

  it('sends everybody else to sign in, and back to the page afterwards', async () => {
    current.mockResolvedValue(null);

    const result = await run('/toegang-aanvragen');

    expect(result).toBeInstanceOf(UrlTree);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe(
      '/inloggen?return=%2Ftoegang-aanvragen',
    );
  });

  it('only remembers the path, not the query or fragment', async () => {
    current.mockResolvedValue(null);

    const result = await run('/toegang-aanvragen?x=1#top');

    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe(
      '/inloggen?return=%2Ftoegang-aanvragen',
    );
  });

  it('does not check anything while prerendering', async () => {
    expect(await run('/toegang-aanvragen', 'server')).toBe(true);
    expect(current).not.toHaveBeenCalled();
  });
});
