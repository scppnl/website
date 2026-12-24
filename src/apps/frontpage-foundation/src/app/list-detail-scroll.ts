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

/** Where a navigation ended: the list-detail page it is on, and whether its list (no item) is showing. */
interface Place {
  readonly page: Route | null;
  readonly atList: boolean;
}

interface Transition extends Place {
  readonly previous: Route | null;
}

/** The route that is marked `listDetail` in its data, if the router is on one. Its child with an empty path is the list. */
function placeOf(router: Router): Place {
  for (let snapshot = router.routerState.snapshot.root; ;) {
    const route = snapshot.routeConfig;
    if (route?.data?.['listDetail']) {
      return { page: route, atList: snapshot.firstChild?.routeConfig?.path === '' };
    }
    if (!snapshot.firstChild) {
      return { page: null, atList: false };
    }
    snapshot = snapshot.firstChild;
  }
}

/**
 * Scrolls to the top after a navigation, as `scrollPositionRestoration: 'top'` does, except when going back (or forward) in
 * history to the list of the same list-detail page: the list then returns to the position it was left at, which the router
 * supplies in its `Scroll` event. Needs `scrollPositionRestoration: 'disabled'` in the router's scrolling options.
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
    let current: Place = { page: null, atList: false };

    router.events.pipe(takeUntilDestroyed(inject(DestroyRef))).subscribe((event) => {
      if (event instanceof NavigationEnd) {
        const next = placeOf(router);
        transitions.set(event.id, { previous: current.page, ...next });
        current = next;
        return;
      }
      if (!(event instanceof Scroll) || event.scrollBehavior === 'manual') {
        return;
      }
      // An ignored navigation to the URL that is already open ends no navigation: it stays on the same page.
      const id = event.routerEvent instanceof NavigationEnd ? event.routerEvent.id : null;
      const transition = (id === null ? null : transitions.get(id)) ?? {
        previous: current.page,
        ...current,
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
      // Only the history has a position: a navigation through a link starts at the top.
      const restore =
        event.position &&
        transition.atList &&
        transition.page !== null &&
        transition.previous === transition.page;
      // Instant like the router's own scrolling: the global smooth scrolling must not animate the jump.
      viewportScroller.scrollToPosition(restore ? event.position! : [0, 0], {
        behavior: 'instant',
      });
    });
  });
}
