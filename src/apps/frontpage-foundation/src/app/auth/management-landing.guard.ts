import { isPlatformBrowser } from '@angular/common';
import { inject, PLATFORM_ID } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthSessionService } from './auth-session.service';
import { firstManagementPage } from './permissions';

/**
 * `/beheer` itself: sends the visitor to the first management page they may use. The session is only known in the browser, so
 * the prerendered page, a visitor who is not signed in (the layout sends them to the sign-in page) and a session that could not be
 * checked all go to the access requests, like `/beheer` always did.
 */
export const managementLanding: CanActivateFn = async () => {
  const router = inject(Router);
  const authSession = inject(AuthSessionService);
  if (!isPlatformBrowser(inject(PLATFORM_ID))) return router.parseUrl(firstManagementPage(null));

  await authSession.ensureLoaded();
  return router.parseUrl(firstManagementPage(authSession.session()));
};
