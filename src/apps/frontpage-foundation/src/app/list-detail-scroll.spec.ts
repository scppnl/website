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
    { path: 'nieuw', children: [] },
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

  function setup() {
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
    setup();
  });

  const top = () =>
    expect(scrollToPosition).toHaveBeenLastCalledWith([0, 0], { behavior: 'instant' });

  describe.each(['/beheer/reserveringen', '/beheer/toegangsaanvragen'])('on %s', (list) => {
    it('starts at the top when an item is opened, and again when the next one is', async () => {
      await go(list);
      scrollToPosition.mockClear();

      await go(`${list}/a`);
      expect(scrollToPosition).toHaveBeenCalledTimes(1);
      top();

      await go(`${list}/b`);
      expect(scrollToPosition).toHaveBeenCalledTimes(2);
      top();
    });

    it('restores the position of the list after going back to it', async () => {
      await go(list);
      await go(`${list}/a`);
      scrollToPosition.mockClear();

      restored = [0, 800];
      await go(list);

      expect(scrollToPosition).toHaveBeenCalledOnce();
      expect(scrollToPosition).toHaveBeenCalledWith([0, 800], { behavior: 'instant' });
    });

    it('starts at the top when the list is reached through a link', async () => {
      await go(`${list}/a`);
      scrollToPosition.mockClear();

      await go(list);

      top();
    });

    it('starts at the top when going back or forward to an item', async () => {
      await go(list);
      await go(`${list}/a`);
      scrollToPosition.mockClear();

      restored = [0, 800];
      await go(`${list}/b`);

      top();
    });

    it('starts at the top for a direct link to an item', async () => {
      await go(`${list}/a`);
      top();
    });

    it('starts at the top for the adding page', async () => {
      await go(list);
      scrollToPosition.mockClear();

      restored = [0, 800];
      await go(`${list}/nieuw`);

      top();
    });
  });

  it('starts at the top when going back to a list from another page', async () => {
    await go('/plain');
    scrollToPosition.mockClear();

    restored = [0, 800];
    await go('/beheer/reserveringen');

    top();
  });

  it('starts at the top when going from one list to the other', async () => {
    await go('/beheer/reserveringen/a');
    scrollToPosition.mockClear();

    restored = [0, 800];
    await go('/beheer/toegangsaanvragen');

    top();
  });

  it('starts at the top when a list is left', async () => {
    await go('/beheer/reserveringen/a');
    scrollToPosition.mockClear();

    restored = [0, 800];
    await go('/plain');

    top();
  });

  it('leaves a navigation to an anchor to the router', async () => {
    await go('/plain');
    scrollToPosition.mockClear();

    await go('/plain#onderaan');
    await go('/beheer/reserveringen#onderaan');

    expect(scrollToPosition).not.toHaveBeenCalled();
  });
});
