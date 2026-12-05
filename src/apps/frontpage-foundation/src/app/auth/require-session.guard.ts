import { isPlatformServer } from '@angular/common';
import { inject, PLATFORM_ID } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthSessionService } from './auth-session.service';

/**
 * Lets only signed-in members through. The pages are prerendered and the session cookie is HttpOnly,
 * so the session can only be checked in the browser: prerendering always passes (the page itself
 * keeps its content back until it runs in the browser), anybody else goes to the sign-in page, which
 * brings them back here afterwards. Unlike `authGuard` (the `/beheer` pages, whose layout checks the
 * session itself) it also checks the first navigation, because this page has no such layout.
 *
 * This only decides what the page shows. The API behind a protected page must check the session too.
 */
export const requireSession: CanActivateFn = async (_route, state) => {
  // Everything is injected before the first await: afterwards there is no injection context.
  const server = isPlatformServer(inject(PLATFORM_ID));
  const authSession = inject(AuthSessionService);
  const router = inject(Router);
  if (server) return true;
  // Keeps an answer that is already known, so a page that has asked before does not ask again. A
  // session that cannot be read (API unreachable) counts as none: `/inloggen` then says so.
  if (await authSession.ensureLoaded()) return true;

  const [path] = state.url.split(/[?#]/);
  return router.createUrlTree(['/inloggen'], { queryParams: { return: path } });
};
