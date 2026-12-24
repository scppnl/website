import { RenderMode, ServerRoute } from '@angular/ssr';

export const serverRoutes: ServerRoute[] = [
  // One request of the manager page: its address has an id that is only known at run time, so it is not prerendered.
  // The host serves the prerendered list page for it (`public/_redirects`) and the browser opens the request.
  { path: 'beheer/toegangsaanvragen/:aanvraag', renderMode: RenderMode.Client },
  // The same for one reservation of `/beheer/reserveringen`, and for adding one.
  { path: 'beheer/reserveringen/nieuw', renderMode: RenderMode.Client },
  { path: 'beheer/reserveringen/:reservering', renderMode: RenderMode.Client },
  {
    path: '**',
    renderMode: RenderMode.Prerender
  }
];
