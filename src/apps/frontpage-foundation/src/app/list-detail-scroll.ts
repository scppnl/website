import { isPlatformBrowser, ViewportScroller } from '@angular/common';
import {
  DestroyRef,
  EnvironmentProviders,
  inject,
  PLATFORM_ID,
  provideAppInitializer,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Route, Router, Scroll } from '@angular/router';

/** From this width the list and the detail of a list-detail page sit side by side. */
const SIDE_BY_SIDE = '(min-width: 64rem)';

interface Transition {
  readonly previous: Route | null;
  readonly current: Route | null;
}

/** The route that is marked `listDetail` in its data, if the router is on one. */
function listDetailRoute(router: Router): Route | null {
  for (let snapshot = router.routerState.snapshot.root; ;) {
    const route = snapshot.routeConfig;
    if (route?.data?.['listDetail']) {
      return route;
    }
    if (!snapshot.firstChild) {
      return null;
    }
    snapshot = snapshot.firstChild;
  }
}

function samePage({ previous, current }: Transition): boolean {
  return !!previous && previous === current;
}

/**
 * Scrolls to the top after a navigation, as `scrollPositionRestoration: 'top'` does, except between two items of the same
 * list-detail page on a wide screen. There the list and the detail are both in view, so opening another item must not move
 * the page. The router cannot do this for a `routerLink`, which has no per-navigation `scroll` option, so it is decided here.
 * Needs `scrollPositionRestoration: 'disabled'` in the router's scrolling options.
 */
export function provideListDetailScroll(): EnvironmentProviders {
  return provideAppInitializer(() => {
    if (!isPlatformBrowser(inject(PLATFORM_ID))) {
      return;
    }
    const router = inject(Router);
    const viewportScroller = inject(ViewportScroller);
    // The router only takes over the history's scroll restoration for the modes other than 'disabled'. The browser would
    // otherwise restore a position of its own after going back.
    viewportScroller.setHistoryScrollRestoration('manual');

    // A Scroll event follows its NavigationEnd after a timeout, so another navigation may have ended in between: remember what
    // each navigation went from and to instead of reading the latest.
    const transitions = new Map<number, Transition>();
    let page: Route | null = null;

    router.events.pipe(takeUntilDestroyed(inject(DestroyRef))).subscribe((event) => {
      if (event instanceof NavigationEnd) {
        const current = listDetailRoute(router);
        transitions.set(event.id, { previous: page, current });
        page = current;
        return;
      }
      if (!(event instanceof Scroll) || event.scrollBehavior === 'manual') {
        return;
      }
      // An ignored navigation to the URL that is already open ends no navigation: it stays on the same page.
      const id = event.routerEvent instanceof NavigationEnd ? event.routerEvent.id : null;
      const transition = (id === null ? null : transitions.get(id)) ?? {
        previous: page,
        current: page,
      };
      if (id !== null) {
        // Navigations that ended before this one never get a Scroll event of their own to clean up after.
        for (const known of transitions.keys()) {
          if (known <= id) transitions.delete(known);
        }
      }
      // The router scrolls to an anchor itself.
      if (event.anchor && !event.position) {
        return;
      }
      if (
        samePage(transition) &&
        typeof matchMedia === 'function' &&
        matchMedia(SIDE_BY_SIDE).matches
      ) {
        return;
      }
      // Instant like the router's own scrolling: the global smooth scrolling must not animate the jump.
      viewportScroller.scrollToPosition([0, 0], { behavior: 'instant' });
    });
  });
}
