import { isPlatformBrowser } from '@angular/common';
import { inject, PLATFORM_ID } from '@angular/core';
import { CanActivateChildFn, Router } from '@angular/router';
import { returnQuery } from './return-paths';
import { AuthSessionService } from './auth-session.service';

/** The first navigation is left alone: it hydrates the prerendered page, which has no way of knowing the session, so the protected layout checks the session itself once it is running. This only hides pages. Whatever they show must be enforced by the APIs. */
export const authGuard: CanActivateChildFn = async (_route, state) => {
  const router = inject(Router);
  const authSession = inject(AuthSessionService);
  if (!isPlatformBrowser(inject(PLATFORM_ID)) || !router.navigated) return true;

  await authSession.ensureLoaded();
  // An unreachable API is handled by the layout, which offers a retry.
  return authSession.status() === 'signed-out'
    ? router.createUrlTree(['/inloggen'], { queryParams: returnQuery(state.url) })
    : true;
};
