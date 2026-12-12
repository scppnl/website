import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { accessRequestLink } from './access-request-links';

/**
 * Links made before a request had its own address were `/beheer/toegangsaanvragen?aanvraag={id}`. They are sent on to
 * `/beheer/toegangsaanvragen/{id}`, replacing the entry in the history, so a bookmark keeps working.
 */
export const legacyRequestLink: CanActivateFn = (route) => {
  const id = route.queryParamMap.get('aanvraag');
  if (!id) return true;
  return inject(Router).createUrlTree(accessRequestLink(id));
};
