import { ViewportScroller } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import {
  Event,
  NavigationEnd,
  NavigationSkipped,
  provideRouter,
  Router,
  Routes,
  Scroll,
} from '@angular/router';
import { Subject } from 'rxjs';
import { vi } from 'vitest';
import { provideListDetailScroll } from './list-detail-scroll';

const listDetail = (path: string): Routes[number] => ({
  path,
  data: { listDetail: true },
  children: [
    { path: '', children: [] },
    { path: ':id', children: [] },
  ],
});

const routes: Routes = [
  listDetail('beheer/toegangsaanvragen'),
  listDetail('beheer/reserveringen'),
  { path: 'plain', children: [] },
  { path: '', children: [] },
];

describe('provideListDetailScroll', () => {
  const scrollToPosition = vi.fn();
  let router: Router;
  /** The position the browser restores for the next navigation, as after going back. */
  let restored: [number, number] | null;

  function setup(wide: boolean) {
    vi.stubGlobal(
      'matchMedia',
      vi.fn((query: string) => ({
        matches: wide && query === '(min-width: 64rem)',
        addEventListener: vi.fn(),
        removeEventListener: vi.fn(),
      })),
    );
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideListDetailScroll(),
        {
          provide: ViewportScroller,
          useValue: {
            scrollToPosition,
            scrollToAnchor: vi.fn(),
            setHistoryScrollRestoration: vi.fn(),
            getScrollPosition: () => [0, 0],
            setOffset: vi.fn(),
          },
        },
      ],
    });
    router = TestBed.inject(Router);
    restored = null;
    // The router's own scroller is only started when the application bootstraps, which a test does not do. This sends the
    // Scroll event the way it does: after a timeout, once the navigation has ended or was ignored for being the open URL.
    const events = router.events as Subject<Event>;
    router.events.subscribe((event) => {
      if (event instanceof NavigationEnd || event instanceof NavigationSkipped) {
        const url = event instanceof NavigationEnd ? event.urlAfterRedirects : event.url;
        const anchor = router.parseUrl(url).fragment;
        const position = restored;
        setTimeout(() => events.next(new Scroll(event, position, anchor)));
      }
    });
  }

  /** The router sends its Scroll event after a timeout, so the result of a navigation is only there a moment later. */
  async function go(url: string): Promise<void> {
    await router.navigateByUrl(url);
    await new Promise((resolve) => setTimeout(resolve, 30));
  }

  beforeEach(() => {
    vi.clearAllMocks();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  describe('on a wide screen', () => {
    beforeEach(() => setup(true));

    it('keeps the position when another item of the same list is opened', async () => {
      await go('/beheer/reserveringen');
      scrollToPosition.mockClear();

      await go('/beheer/reserveringen/a');
      await go('/beheer/reserveringen/b');
      await go('/beheer/reserveringen');

      expect(scrollToPosition).not.toHaveBeenCalled();
    });

    it('keeps the position for the access requests too', async () => {
      await go('/beheer/toegangsaanvragen');
      scrollToPosition.mockClear();

      await go('/beheer/toegangsaanvragen/a');
      await go('/beheer/toegangsaanvragen/b');

      expect(scrollToPosition).not.toHaveBeenCalled();
    });

    it('keeps the position when the item that is already open is opened again', async () => {
      await go('/beheer/reserveringen/a');
      scrollToPosition.mockClear();

      await go('/beheer/reserveringen/a');

      expect(scrollToPosition).not.toHaveBeenCalled();
    });

    it('scrolls to the top, instantly, when a list is entered from another page', async () => {
      await go('/plain');
      scrollToPosition.mockClear();

      await go('/beheer/reserveringen/a');

      expect(scrollToPosition).toHaveBeenCalledOnce();
      expect(scrollToPosition).toHaveBeenCalledWith([0, 0], { behavior: 'instant' });
    });

    it('scrolls to the top when a list is left', async () => {
      await go('/beheer/reserveringen/a');
      scrollToPosition.mockClear();

      await go('/plain');

      expect(scrollToPosition).toHaveBeenCalledOnce();
    });

    it('scrolls to the top when going from one list to the other', async () => {
      await go('/beheer/reserveringen/a');
      scrollToPosition.mockClear();

      await go('/beheer/toegangsaanvragen/a');

      expect(scrollToPosition).toHaveBeenCalledOnce();
    });

    it('scrolls to the top between the requests and the policies, which share a route', async () => {
      await go('/beheer/toegangsaanvragen/a');
      scrollToPosition.mockClear();

      await go('/beheer/toegangsaanvragen?weergave=beleid');

      expect(scrollToPosition).toHaveBeenCalledOnce();
    });

    it('leaves a navigation to an anchor to the router', async () => {
      await go('/plain');
      scrollToPosition.mockClear();

      await go('/plain#onderaan');
      await go('/beheer/reserveringen#onderaan');

      expect(scrollToPosition).not.toHaveBeenCalled();
    });

    it('scrolls to the top after going back to another page', async () => {
      await go('/plain');
      scrollToPosition.mockClear();

      restored = [0, 800];
      await go('/beheer/reserveringen/a');

      expect(scrollToPosition).toHaveBeenCalledWith([0, 0], { behavior: 'instant' });
    });

    it('keeps the position after going back within a list', async () => {
      await go('/beheer/reserveringen/a');
      scrollToPosition.mockClear();

      restored = [0, 800];
      await go('/beheer/reserveringen/b');

      expect(scrollToPosition).not.toHaveBeenCalled();
    });
  });

  describe('on a narrow screen', () => {
    beforeEach(() => setup(false));

    it('scrolls to the top when another item of the same list is opened', async () => {
      await go('/beheer/reserveringen');
      scrollToPosition.mockClear();

      await go('/beheer/reserveringen/a');
      expect(scrollToPosition).toHaveBeenCalledTimes(1);
      expect(scrollToPosition).toHaveBeenLastCalledWith([0, 0], { behavior: 'instant' });

      await go('/beheer/reserveringen/b');
      expect(scrollToPosition).toHaveBeenCalledTimes(2);
    });

    it('scrolls to the top for the access requests as well', async () => {
      await go('/beheer/toegangsaanvragen');
      scrollToPosition.mockClear();

      await go('/beheer/toegangsaanvragen/a');

      expect(scrollToPosition).toHaveBeenCalledOnce();
    });

    it('does not scroll to the top for an anchor', async () => {
      await go('/plain');
      scrollToPosition.mockClear();

      await go('/plain#onderaan');

      expect(scrollToPosition).not.toHaveBeenCalled();
    });
  });
});
