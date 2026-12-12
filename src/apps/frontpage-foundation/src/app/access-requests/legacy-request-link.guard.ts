import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { accessRequestLink } from './access-request-links';

/**
 * Links made before a request had its own address were `/beheer/toegangsaanvragen?aanvraag={id}`. They are sent on to
 * `/beheer/toegangsaanvragen/{id}`, so a bookmark keeps working. Only the bare list is migrated: an address that already
 * names a request in its path wins over a stale `?aanvraag=`, so it can never open another request than the one it names.
 */
export const legacyRequestLink: CanActivateFn = (route) => {
  if (route.firstChild?.paramMap.has('aanvraag')) return true;
  const id = route.queryParamMap.get('aanvraag');
  if (!id) return true;
  return inject(Router).createUrlTree(accessRequestLink(id));
};
