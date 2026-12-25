import { Routes } from '@angular/router';
import { authGuard } from './auth/auth.guard';
import { requireSession } from './auth/require-session.guard';
import { AccessPolicyStore } from './access-policies/access-policy-store';
import { AccessPolicyService } from './access-policies/access-policy.service';
import { HttpAccessPolicyService } from './access-policies/http-access-policy.service';
import { AdminLayout } from './layout/admin-layout/admin-layout';
import { SiteLayout } from './layout/site-layout/site-layout';
import { AccessRequestService } from './access-requests/access-request.service';
import { HttpAccessRequestService } from './access-requests/http-access-request.service';
import { legacyRequestLink } from './access-requests/legacy-request-link.guard';
import { HttpLockAccessRequestService } from './lock-access/http-lock-access-request.service';
import { BlockedPeriodsService } from './lock-access/blocked-periods.service';
import { HttpBlockedPeriodsService } from './lock-access/http-blocked-periods.service';
import { LockAccessRequestService } from './lock-access/lock-access-request.service';
import { managementLanding } from './auth/management-landing.guard';
import { HttpReservationService } from './reservations/http-reservation.service';
import { ReservationService } from './reservations/reservation.service';

export const routes: Routes = [
  {
    path: 'inloggen',
    title: 'Inloggen',
    data: {
      description:
        'Log in met je Google-account van de stichting om reserveringen en berichten te beheren.',
      robots: 'noindex',
    },
    loadComponent: () => import('./pages/login/login').then((m) => m.Login),
  },
  {
    path: 'inloggen/geen-toegang',
    title: 'Geen toegang',
    data: { robots: 'noindex' },
    loadComponent: () => import('./pages/login-denied/login-denied').then((m) => m.LoginDenied),
  },
  {
    path: 'toegang-aanvragen',
    title: 'Toegang aanvragen',
    data: {
      description: 'Vraag het bestuur van de stichting toegang tot de sloten van het clubhuis.',
      robots: 'noindex',
    },
    // Members only: signed-out visitors go to /inloggen and come back here afterwards.
    canActivate: [requireSession],
    providers: [
      { provide: LockAccessRequestService, useClass: HttpLockAccessRequestService },
      { provide: BlockedPeriodsService, useClass: HttpBlockedPeriodsService },
    ],
    loadComponent: () => import('./pages/lock-access/lock-access').then((m) => m.LockAccess),
  },
  {
    path: 'beheer',
    component: AdminLayout,
    canActivateChild: [authGuard],
    children: [
      // The first page the visitor may manage, so someone who only manages reservations is not sent to a page that refuses them.
      { path: '', pathMatch: 'full', canActivate: [managementLanding], children: [] },
      {
        path: 'toegangsaanvragen',
        title: 'Toegangsaanvragen',
        // `listDetail`: a list and its items on the same page, so going back to the list restores its scroll position.
        data: { robots: 'noindex', listDetail: true },
        // Older links name the request in the query: they are sent on to the address of the request.
        canActivate: [legacyRequestLink],
        runGuardsAndResolvers: 'always',
        providers: [{ provide: AccessRequestService, useClass: HttpAccessRequestService }],
        loadComponent: () =>
          import('./pages/access-requests/access-requests').then((m) => m.AccessRequests),
        // One component for the list and for every request: opening another request does not rebuild the page. The
        // children render nothing; the page reads which request is open from the child route's `aanvraag`.
        children: [
          { path: '', children: [], data: { robots: 'noindex' } },
          { path: ':aanvraag', children: [], data: { robots: 'noindex' } },
        ],
      },
      {
        path: 'toegangsbeleid',
        title: 'Toegangsbeleid',
        data: { robots: 'noindex' },
        // The route keeps these after the page is left, so unsaved changes are still there on the next visit.
        providers: [
          { provide: AccessPolicyService, useClass: HttpAccessPolicyService },
          AccessPolicyStore,
        ],
        loadComponent: () =>
          import('./pages/access-policies/access-policies').then((m) => m.AccessPolicies),
      },
      {
        path: 'reserveringen',
        title: 'Reserveringen',
        data: { robots: 'noindex', listDetail: true },
        providers: [{ provide: ReservationService, useClass: HttpReservationService }],
        loadComponent: () =>
          import('./pages/reservations/reservations').then((m) => m.Reservations),
        // One component for the list and for every reservation, like the access requests: the children render nothing and the
        // page reads which reservation is open from the child route's `reservering`.
        children: [
          { path: '', children: [], data: { robots: 'noindex' } },
          // Before `:reservering`, which would read `nieuw` as an id.
          { path: 'nieuw', children: [], data: { robots: 'noindex' } },
          { path: ':reservering', children: [], data: { robots: 'noindex' } },
        ],
      },
    ],
  },
  {
    path: '',
    component: SiteLayout,
    children: [
      {
        path: '',
        title: 'Clubhuis huren in Bergen op Zoom',
        data: {
          description:
            'Huur het clubhuis in de bossen van Bergen op Zoom, vlak bij de A4 en A58, voor dagactiviteiten: familiedagen, schooldagen, bedrijfsuitjes en workshops. Overnachten is niet mogelijk.',
        },
        loadComponent: () => import('./pages/home/home').then((m) => m.Home),
      },
      {
        path: 'gebouw',
        title: 'Gebouwen & foto’s',
        data: {
          description:
            'Bekijk het grote en het kleine gebouw, de activiteitenruimtes, de keukens en het buitenterrein van ons clubhuis.',
        },
        loadComponent: () => import('./pages/building/building').then((m) => m.Building),
      },
      {
        path: 'ligging',
        title: 'Ligging & omgeving',
        data: {
          description:
            'Ligging in een bosrijke omgeving, vlak bij de A4 en A58: route en bereikbaarheid van het clubhuis aan de Huijbergsebaan 415 in Bergen op Zoom.',
        },
        loadComponent: () => import('./pages/location/location').then((m) => m.Location),
      },
      {
        path: 'tarieven',
        title: 'Tarieven & info',
        data: {
          description:
            'Tarieven, voorwaarden, huisregels en veelgestelde vragen over het huren van ons clubhuis.',
        },
        loadComponent: () => import('./pages/rates/rates').then((m) => m.Rates),
      },
      {
        path: 'reserveren',
        title: 'Reserveren',
        data: {
          description:
            'Vraag online een reservering aan voor het clubhuis van Stichting Blokhut De Wildert.',
        },
        loadComponent: () => import('./pages/booking/booking').then((m) => m.Booking),
      },
      {
        path: 'contact',
        title: 'Contact',
        data: {
          description:
            'Neem contact op met Stichting Blokhut De Wildert over de verhuur van het clubhuis.',
        },
        loadComponent: () => import('./pages/contact/contact').then((m) => m.Contact),
      },
      {
        path: '404',
        title: 'Pagina niet gevonden',
        loadComponent: () => import('./pages/not-found/not-found').then((m) => m.NotFound),
      },
      {
        path: '**',
        title: 'Pagina niet gevonden',
        loadComponent: () => import('./pages/not-found/not-found').then((m) => m.NotFound),
      },
    ],
  },
];
