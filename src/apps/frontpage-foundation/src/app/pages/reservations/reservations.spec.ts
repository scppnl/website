import { Location } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { Meta } from '@angular/platform-browser';
import { provideRouter, Router, Routes, TitleStrategy } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { AuthSession } from '../../auth/auth-session';
import {
  bookingManagerSession,
  managerSession,
  provideSessionStatus,
} from '../../auth/auth-session-testing';
import { SessionExpiredError } from '../../lock-access/lock-access-request.service';
import { Reservation } from '../../reservations/reservation';
import { ReservationWebKey } from '../../reservations/reservation-web-key';
import {
  ReservationForbiddenError,
  ReservationNotFoundError,
  ReservationSlotTakenError,
  ReservationStaleError,
  ReservationSubmissionConflictError,
  ReservationTransitionError,
  ReservationUnavailableError,
  ReservationValidationError,
} from '../../reservations/reservation-errors';
import { ReservationService } from '../../reservations/reservation.service';
import { FakeReservationService, sampleReservation } from '../../reservations/reservation-testing';
import { SeoTitleStrategy } from '../../seo-title-strategy';

const future = '2031-05-01';

function reservation(
  id: string,
  name: string,
  patch: Partial<Reservation> = {},
  organisation?: string,
): Reservation {
  const base = sampleReservation();
  return sampleReservation({
    id,
    renter: {
      ...base.renter,
      name,
      email: `${name.split(' ')[0].toLowerCase()}@example.org`,
      ...(organisation !== undefined && { organisation }),
    },
    ...patch,
  });
}

function sampleList(): Reservation[] {
  return [
    reservation('r-anna', 'Anna de Vries', { date: '2027-03-13' }),
    reservation('r-bram', 'Bram Smit', { date: '2027-04-02', dayparts: ['avond'] }, ''),
    reservation('r-carla', 'Carla Wolters', {
      status: 'approved',
      date: '2027-05-08',
      history: [
        { event: 'submitted', at: '2026-11-01T10:00:00Z' },
        {
          event: 'status-changed',
          at: '2026-11-02T10:00:00Z',
          by: 'karin@scpp.nl',
          from: 'requested',
          to: 'approved',
          comment: 'Tot dan!',
          notified: true,
        },
      ],
    }),
    reservation('r-daan', 'Daan Bos', { status: 'rejected' }),
  ];
}

function routesWith(service: () => ReservationService): Routes {
  const beheer = routes.find((route) => route.path === 'beheer')!;
  return [
    {
      ...beheer,
      children: beheer.children!.map((child) =>
        child.path === 'reserveringen'
          ? { ...child, providers: [{ provide: ReservationService, useFactory: service }] }
          : child,
      ),
    },
  ];
}

async function settle(harness: RouterTestingHarness) {
  await new Promise((resolve) => setTimeout(resolve));
  await harness.fixture.whenStable();
  harness.detectChanges();
}

describe('foundation /beheer/reserveringen page', () => {
  afterEach(() => vi.useRealTimers());

  let harness: RouterTestingHarness;
  let page: HTMLElement;
  let service: FakeReservationService;

  interface RenderOptions {
    readonly items?: Reservation[];
    readonly configure?: (service: FakeReservationService) => void;
    readonly session?: AuthSession;
    readonly url?: string;
  }

  async function render(options: RenderOptions = {}) {
    service = new FakeReservationService(options.items ?? sampleList());
    options.configure?.(service);
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routesWith(() => service)),
        { provide: TitleStrategy, useClass: SeoTitleStrategy },
        { provide: AUTH_API_BASE_URL, useValue: 'https://auth.example.nl' },
        provideSessionStatus('signed-in', options.session ?? bookingManagerSession),
      ],
    });
    harness = await RouterTestingHarness.create(options.url ?? '/beheer/reserveringen');
    // The harness does not do the initial navigation that makes the router follow the history.
    TestBed.inject(Router).setUpLocationChangeListener();
    await settle(harness);
    page = harness.routeNativeElement as HTMLElement;
  }

  const text = (el: Element | null | undefined) =>
    (el?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const $ = <T extends HTMLElement>(selector: string) => page.querySelector<T>(selector);
  const $$ = (selector: string) => Array.from(page.querySelectorAll<HTMLElement>(selector));
  const rows = () => Array.from(page.querySelectorAll<HTMLElement>('[app-reservation-row]'));
  const caption = () => text($('.list__caption'));
  const alert = () => text($('main > * .alert, .page > .alert'));
  const toast = () => text($('.toast'));
  const button = (label: string) =>
    Array.from(page.querySelectorAll<HTMLElement>('button, a')).find((el) =>
      text(el).startsWith(label),
    ) as HTMLElement;
  const tabCount = (label: string) => text(button(label).querySelector('.tab__count'));

  async function click(el: HTMLElement) {
    el.click();
    await settle(harness);
  }

  async function type(selector: string, value: string) {
    const field = $<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
    await settle(harness);
  }

  async function choose(selector: string, value: string) {
    const field = $<HTMLSelectElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event('change'));
    await settle(harness);
  }

  async function tick(selector: string, checked: boolean) {
    const field = $<HTMLInputElement>(selector)!;
    field.checked = checked;
    field.dispatchEvent(new Event('change'));
    await settle(harness);
  }

  async function open(name: string) {
    const row = rows().find((item) => text(item).includes(name))!;
    await click(row.querySelector('a')!);
  }

  const submit = () => click($<HTMLButtonElement>('button[type="submit"]')!);

  /** Going back in history is something jsdom and the router follow a moment later. */
  async function listShown() {
    await vi.waitFor(() => expect(TestBed.inject(Router).url).toBe('/beheer/reserveringen'));
    await settle(harness);
  }

  async function back() {
    await click($('.back-link')!);
    await listShown();
  }

  it('is prerenderable: the heading is there before any data, and the page is not indexed', async () => {
    await render();
    expect(text($('h1'))).toBe('Reserveringen');
    expect(TestBed.inject(Meta).getTag('name="robots"')?.content).toBe('noindex');
  });

  it('lists the requested reservations first, with a count per status', async () => {
    await render();

    expect(caption()).toBe('2 aangevraagde reserveringen');
    expect(rows().map((row) => text(row.querySelector('.row__name')))).toEqual([
      'Anna de Vries',
      'Bram Smit',
    ]);
    expect(tabCount('Aangevraagd')).toBe('2');
    expect(tabCount('Goedgekeurd')).toBe('1');
    expect(tabCount('Afgerond')).toBe('0');
    expect(tabCount('Afgewezen')).toBe('1');
    expect(tabCount('Geannuleerd')).toBe('0');
    expect(tabCount('Alle')).toBe('4');
    expect(button('Aangevraagd').getAttribute('aria-pressed')).toBe('true');
  });

  it('shows when and what is rented in each row', async () => {
    await render();

    const first = text(rows()[0]);
    expect(first).toContain('Basisschool De Bosrand');
    expect(first).toContain('Ochtend en middag · 08:00 – 17:00');
    expect(text(rows()[0].querySelector('.row__building'))).toBe('Groot gebouw');
    expect(text(rows()[0].querySelector('.row__group'))).toBe('30 personenSchool');
    // Every row of this tab has the same status, so only the tab with all of them names it.
    expect(rows()[0].querySelector('app-reservation-status-badge')).toBeNull();
    // Without an organisation the address says who it is.
    expect(text(rows()[1])).toContain('bram@example.org');

    await click(button('Alle'));
    const statuses = rows().map((row) => text(row.querySelector('app-reservation-status-badge')));
    expect(statuses).toContain('Goedgekeurd');
    expect(statuses).toContain('Aangevraagd');
  });

  it('switches status and says when there is nothing in it', async () => {
    await render();

    await click(button('Goedgekeurd'));
    expect(caption()).toBe('1 goedgekeurde reservering');
    expect(text(rows()[0])).toContain('Carla Wolters');

    await click(button('Afgerond'));
    expect(rows()).toHaveLength(0);
    expect(text($('.empty'))).toContain('Geen afgeronde reserveringen');

    await click(button('Alle'));
    expect(rows()).toHaveLength(4);
  });

  describe('the address of a reservation', () => {
    const address = () => TestBed.inject(Router).url;

    it('is where opening a reservation goes, and the list is where closing it goes back to', async () => {
      await render();
      expect(address()).toBe('/beheer/reserveringen');

      await open('Anna');
      expect(address()).toBe('/beheer/reserveringen/r-anna');

      await back();
      expect(address()).toBe('/beheer/reserveringen');
      expect($('app-reservation-panel')).toBeNull();
    });

    it('opens the reservation it names, in the tab that holds it', async () => {
      await render({ url: '/beheer/reserveringen/r-carla' });

      expect(text($('#reservation-title'))).toBe('Carla Wolters');
      expect(rows().map((row) => text(row.querySelector('.row__name')))).toEqual(['Carla Wolters']);
      expect(rows()[0].querySelector('a')!.getAttribute('aria-current')).toBe('true');
    });

    it('opens another reservation when the address changes, and none when it goes back to the list', async () => {
      await render({ url: '/beheer/reserveringen/r-anna' });
      expect(text($('#reservation-title'))).toBe('Anna de Vries');

      await harness.navigateByUrl('/beheer/reserveringen/r-bram');
      await settle(harness);
      expect(text($('#reservation-title'))).toBe('Bram Smit');

      await harness.navigateByUrl('/beheer/reserveringen');
      await settle(harness);
      expect($('app-reservation-panel')).toBeNull();
    });

    it('follows the status tab when the address changes to a reservation outside the open one', async () => {
      await render({ url: '/beheer/reserveringen/r-anna' });
      expect(rows().map((row) => text(row.querySelector('.row__name')))).toEqual([
        'Anna de Vries',
        'Bram Smit',
      ]);

      await harness.navigateByUrl('/beheer/reserveringen/r-carla');
      await settle(harness);

      expect(text($('#reservation-title'))).toBe('Carla Wolters');
      expect(rows().map((row) => text(row.querySelector('.row__name')))).toEqual(['Carla Wolters']);
      expect(rows()[0].querySelector('a')!.getAttribute('aria-current')).toBe('true');
    });

    it('stays on the tab Alle when the address changes', async () => {
      await render({ url: '/beheer/reserveringen/r-anna' });
      await click(button('Alle'));

      await harness.navigateByUrl('/beheer/reserveringen/r-carla');
      await settle(harness);

      expect(rows()).toHaveLength(4);
      expect(text($('#reservation-title'))).toBe('Carla Wolters');
    });

    it('says so when it names a reservation that is not there', async () => {
      await render({ url: '/beheer/reserveringen/onbekend' });

      expect(text($('#reservation-not-found'))).toBeTruthy();
      expect($('app-reservation-panel')).toBeNull();
    });
  });

  describe('the arrows to the previous and next reservation', () => {
    const position = () => text($('.pager__position'));
    const previous = () => $('.pager__previous')!;
    const next = () => $('.pager__next')!;

    it('count the open tab in the order of the list, with a disabled arrow at each end', async () => {
      await render();
      await open('Anna');
      expect(position()).toBe('1 van 2 aangevraagd');
      expect(previous().getAttribute('aria-disabled')).toBe('true');
      expect(previous().getAttribute('href')).toBeNull();
      expect(next().getAttribute('href')).toBe('/beheer/reserveringen/r-bram');

      await click(next());
      expect(text($('#reservation-title'))).toBe('Bram Smit');
      expect(position()).toBe('2 van 2 aangevraagd');
      expect(next().getAttribute('aria-disabled')).toBe('true');
      expect(previous().getAttribute('href')).toBe('/beheer/reserveringen/r-anna');
      expect(document.activeElement).toBe($('#reservation-title'));
    });

    it('say nothing of a status in the tab with all of them', async () => {
      await render();
      await click(button('Alle'));
      await open('Carla');

      expect(position()).toBe('3 van 4');
    });

    it('are gone once a decision moves the reservation out of the tab, and while it is edited', async () => {
      await render();
      await open('Anna');
      await click(button('Gegevens wijzigen'));
      expect($('app-item-pager')).toBeNull();
      await click(button('Annuleren'));
      expect($('app-item-pager')).toBeTruthy();

      await click(button('Afwijzen'));
      await submit();
      expect($('app-item-pager')).toBeNull();
    });

    it('replace the address, so Back still returns to the list', async () => {
      await render();
      await open('Anna');
      const replace = vi.spyOn(TestBed.inject(Location), 'replaceState');

      await click(next());
      await click(previous());
      await click(next());
      expect(replace).toHaveBeenCalledTimes(3);

      await back();
      expect(TestBed.inject(Router).url).toBe('/beheer/reserveringen');
    });
  });

  describe('access that overlaps a reservation', () => {
    const conflict = {
      requestId: 'req-1',
      status: 'approved' as const,
      start: '2031-05-01T06:00:00.000Z',
      end: '2031-05-01T17:00:00.000Z',
    };
    const withConflict = () => [
      reservation('r-anna', 'Anna de Vries', { date: '2031-05-01', accessConflicts: [conflict] }),
      reservation('r-bram', 'Bram Smit', { date: '2031-05-02' }),
    ];

    it('is marked in the list, on that reservation only', async () => {
      await render({ items: withConflict() });

      const marked = rows().filter((row) => row.querySelector('.row__conflict'));
      expect(marked).toHaveLength(1);
      expect(text(marked[0])).toContain('Anna de Vries');
      expect(text(marked[0])).toContain('Toegang aangevraagd');
    });

    it('is explained in the panel, with a link for someone who manages access requests', async () => {
      await render({
        items: withConflict(),
        session: { ...managerSession, permissions: ['bookings.manage', 'access-requests.manage'] },
      });
      await open('Anna');

      const panel = text($('app-reservation-panel .conflicts'));
      expect(panel).toContain('goedgekeurd');
      const link = $<HTMLAnchorElement>('app-reservation-panel .conflicts a')!;
      expect(link.getAttribute('href')).toBe('/beheer/toegangsaanvragen/req-1');
    });

    it('names the access without a link for someone who may not open access requests', async () => {
      await render({ items: withConflict() });
      await open('Anna');

      expect(text($('app-reservation-panel .conflicts'))).toContain('goedgekeurd');
      expect($('app-reservation-panel .conflicts a')).toBeNull();
    });

    it('shows nothing on a reservation without conflicts', async () => {
      await render({ items: withConflict() });
      await open('Bram');

      expect($('app-reservation-panel .conflicts')).toBeNull();
      expect($('app-reservation-panel .conflicts-unavailable')).toBeNull();
    });

    it('says when the check could not be done, instead of showing no conflicts', async () => {
      await render({
        items: [reservation('r-anna', 'Anna de Vries', { accessConflictsUnavailable: true })],
      });
      await open('Anna');

      expect(text($('app-reservation-panel .conflicts-unavailable'))).toContain('niet');
      expect($('app-reservation-panel .conflicts')).toBeNull();
      expect($('[app-reservation-row] .row__conflict')).toBeNull();
    });
  });

  describe('a reservation', () => {
    it('shows the renter, the rental and the history of the reservation that was opened', async () => {
      await render();
      expect($('app-reservation-panel')).toBeNull();

      await open('Anna');

      const panel = text($('app-reservation-panel'));
      expect(panel).toContain('Anna de Vries');
      expect(panel).toContain('anna@example.org');
      expect(panel).toContain('0612345678');
      expect(panel).toContain('Groot gebouw');
      expect(panel).toContain('School');
      expect(panel).toContain('30 personen');
      expect(panel).toContain('Schoolreisje');
      expect(panel).toContain('Aangevraagd via het formulier');
      expect(panel).toContain('houdt geen dagdelen vast');
      expect(rows()[0].querySelector('a')!.getAttribute('aria-current')).toBe('true');
    });

    it('offers to approve or reject a request right away, and to cancel it apart from that', async () => {
      await render();
      await open('Anna');

      expect(text($('#reservation-action-title'))).toBe('Besluit');
      expect(Array.from(page.querySelectorAll('.choice')).map((el) => text(el))).toEqual([
        'Goedkeuren',
        'Afwijzen',
      ]);
      expect($$('.choice[aria-pressed="true"]')).toHaveLength(0);
      expect(text($('button[type="submit"]'))).toBe('Besluit opslaan');
      expect($<HTMLTextAreaElement>('#status-comment')!.value).toBe('');
      expect($<HTMLInputElement>('input[type="checkbox"]')!.checked).toBe(true);
      expect($$('.links button').map(text)).toEqual(['Reservering annuleren']);
    });

    it('offers to complete or cancel an approved reservation, and to take the latest change back', async () => {
      await render();
      await click(button('Goedgekeurd'));
      await open('Carla');

      const labels = Array.from(page.querySelectorAll('.actions button')).map((el) => text(el));
      expect(labels).toEqual(['Afronden', 'Annuleren', 'Laatste wijziging ongedaan maken']);
      expect(text($('app-reservation-panel'))).toContain('houdt de dagdelen vast');
      expect(text($('app-reservation-panel'))).toContain('Tot dan!');
      expect(text($('app-reservation-panel'))).toContain('Huurder gemaild');
    });

    it('has no way forward for a rejected reservation except taking the rejection back', async () => {
      await render();
      await click(button('Afgewezen'));
      await open('Daan');

      expect(Array.from(page.querySelectorAll('.actions button')).map((el) => text(el))).toEqual(
        [],
      );
      expect(text($('app-reservation-panel'))).toContain('geen volgende stap');
    });

    it('goes back to the list with the back link', async () => {
      await render();
      await open('Anna');
      expect($('.page')!.classList.contains('page--detail')).toBe(true);

      await back();

      expect($('.page')!.classList.contains('page--detail')).toBe(false);
      expect($('app-reservation-panel')).toBeNull();
    });

    it('goes back in history to the list it came from, so Back does not reopen the reservation', async () => {
      await render();
      const back = vi.spyOn(TestBed.inject(Location), 'back');
      await open('Anna');

      await click($('.back-link')!);

      expect(back).toHaveBeenCalledTimes(1);
    });

    it('replaces a directly opened reservation with the list instead of going back', async () => {
      await render({ url: '/beheer/reserveringen/r-anna' });
      const back = vi.spyOn(TestBed.inject(Location), 'back');

      await click($('.back-link')!);

      expect(back).not.toHaveBeenCalled();
      expect(TestBed.inject(Router).url).toBe('/beheer/reserveringen');
    });

    it('focuses the name of the reservation that is opened, and its row when the list is back', async () => {
      await render();
      await open('Anna');
      expect(document.activeElement).toBe($('#reservation-title'));

      const link = rows()[0].querySelector('a')!;
      const focus = vi.spyOn(link, 'focus');
      await back();

      expect(document.activeElement).toBe(link);
      expect(focus).toHaveBeenCalledWith({ preventScroll: true });
    });

    it('focuses the list caption when the reservation that was open left the tab', async () => {
      await render();
      await open('Anna');
      await click(button('Afwijzen'));
      await submit();

      await back();

      expect(document.activeElement).toBe($('.list__caption'));
    });
  });

  describe('changing the status', () => {
    it('approves with a comment and a mail, naming the revision it saw', async () => {
      await render();
      await open('Anna');
      await click(button('Goedkeuren'));

      await type('#status-comment', 'Prima, tot dan.');
      expect($<HTMLInputElement>('input[type="checkbox"]')!.checked).toBe(true);
      await submit();

      expect(service.statusCalls).toEqual([
        {
          id: 'r-anna',
          change: { status: 'approved', comment: 'Prima, tot dan.', notify: true },
          revision: 'r1',
        },
      ]);
      expect(toast()).toContain('Reservering van Anna de Vries is nu goedgekeurd.');
      expect(toast()).toContain('De huurder is per e-mail op de hoogte gebracht.');
      expect(tabCount('Aangevraagd')).toBe('1');
      expect(tabCount('Goedgekeurd')).toBe('2');
      expect(text($('app-reservation-panel .badge'))).toBe('Goedgekeurd');
      expect(caption()).toBe('1 aangevraagde reservering');
    });

    it('sends no mail unless it is ticked', async () => {
      await render();
      await open('Anna');
      await click(button('Goedkeuren'));
      await tick('input[type="checkbox"]', false);
      expect(text($('.status__mail'))).toContain('Er gaat geen e-mail naar de huurder.');
      await submit();

      expect(service.statusCalls[0].change.notify).toBe(false);
      expect(toast()).not.toContain('e-mail');
    });

    it('warns that approving takes the dayparts', async () => {
      await render();
      await open('Anna');
      await click(button('Goedkeuren'));
      expect(text($('.status'))).toContain('houden de dagdelen vast');

      await click(button('Afwijzen'));
      expect(text($('.status'))).not.toContain('houden de dagdelen vast');
    });

    it('does not save a comment that is too long', async () => {
      await render();
      await open('Anna');
      await click(button('Goedkeuren'));

      await type('#status-comment', 'x'.repeat(1001));
      expect(text($('.count'))).toBe('1001 van maximaal 1000 tekens');
      await submit();

      expect(service.statusCalls).toEqual([]);
    });

    it('takes the change back from the banner, on the revision the change returned, without a mail', async () => {
      await render();
      await open('Anna');
      await click(button('Goedkeuren'));
      await submit();
      const changed = service.items.find((item) => item.id === 'r-anna')!;

      await click(button('Ongedaan maken'));

      expect(service.statusCalls[1]).toEqual({
        id: 'r-anna',
        change: { status: 'requested', comment: '', notify: false },
        revision: changed.revision,
      });
      expect(toast()).toContain('De wijziging is ongedaan gemaakt');
      expect(toast()).toContain('weer aangevraagd');
      expect(toast()).toContain('Een verstuurde e-mail haal je met ongedaan maken niet terug.');
      expect(page.querySelector('.toast__undo')).toBeNull();
      expect(tabCount('Aangevraagd')).toBe('2');
    });

    it('takes the latest change back from the panel, with the form for a comment and a mail', async () => {
      await render();
      await click(button('Goedgekeurd'));
      await open('Carla');

      await click(button('Laatste wijziging ongedaan maken'));
      expect(text($('.status__target'))).toContain('Aangevraagd');
      await tick('input[type="checkbox"]', false);
      await submit();

      expect(service.statusCalls[0]).toEqual({
        id: 'r-carla',
        change: { status: 'requested', comment: '', notify: false },
        revision: 'r1',
      });
      expect(service.items.find((item) => item.id === 'r-carla')!.history.at(-1)!.event).toBe(
        'undone',
      );
    });

    it('tries a mail that was not accepted again, with the same change', async () => {
      const failedMail = reservation('r-eva', 'Eva Mol', {
        status: 'approved',
        history: [
          { event: 'submitted', at: '2026-11-01T10:00:00Z' },
          {
            event: 'status-changed',
            at: '2026-11-02T10:00:00Z',
            by: 'karin@scpp.nl',
            from: 'requested',
            to: 'approved',
            comment: 'Tot dan!',
            notified: false,
          },
        ],
      });
      await render({ items: [failedMail] });
      await click(button('Goedgekeurd'));
      await open('Eva');
      expect(text($('.mailfail'))).toContain('kon niet worden verstuurd');

      await click(button('E-mail opnieuw proberen'));

      expect(service.statusCalls[0]).toEqual({
        id: 'r-eva',
        change: { status: 'approved', comment: 'Tot dan!', notify: true },
        revision: 'r1',
      });
      expect(toast()).toContain('De huurder is per e-mail op de hoogte gebracht.');
    });

    it('says when the mail to the renter could not be sent, after a change that was saved', async () => {
      await render();
      const original = service.setStatus.bind(service);
      service.setStatus = async (id, change, revision) => {
        const updated = await original(id, change, revision);
        const history = [...updated.history];
        history[history.length - 1] = { ...history[history.length - 1], notified: false };
        service.items = service.items.map((item) =>
          item.id === id ? { ...updated, history } : item,
        );
        return { ...updated, history };
      };
      await open('Anna');
      await click(button('Goedkeuren'));
      await submit();

      expect(toast()).toContain('Reservering van Anna de Vries is nu goedgekeurd.');
      expect(toast()).toContain('De e-mail aan de huurder kon niet worden verstuurd.');
    });

    it('closes the banner', async () => {
      await render();
      await open('Anna');
      await click(button('Afwijzen'));
      await submit();
      expect(toast()).toContain('is nu afgewezen');

      await click($<HTMLButtonElement>('.toast__close')!);

      expect($('.toast')).toBeNull();
    });
  });

  describe('deciding on a request', () => {
    const pressed = () => $$('.choice[aria-pressed="true"]').map(text);

    it('asks for a choice before it saves anything', async () => {
      await render();
      await open('Anna');
      await type('#status-comment', 'Even kijken.');
      await submit();

      expect(text($('.status__choose'))).toBe(
        'Kies eerst of je de reservering goedkeurt of afwijst.',
      );
      expect(service.statusCalls).toEqual([]);

      await click(button('Goedkeuren'));
      expect($('.status__choose')).toBeNull();
      expect($<HTMLTextAreaElement>('#status-comment')!.value).toBe('Even kijken.');
    });

    it('rejects, keeping what was typed when the choice changes', async () => {
      await render();
      await open('Anna');
      await click(button('Goedkeuren'));
      await type('#status-comment', 'Helaas, het gebouw is bezet.');
      await tick('input[type="checkbox"]', false);
      await click(button('Afwijzen'));

      expect(pressed()).toEqual(['Afwijzen']);
      await submit();

      expect(service.statusCalls).toEqual([
        {
          id: 'r-anna',
          change: { status: 'rejected', comment: 'Helaas, het gebouw is bezet.', notify: false },
          revision: 'r1',
        },
      ]);
      expect(toast()).toContain('is nu afgewezen');
      expect(text($('#reservation-action-title'))).toBe('Volgende stap');
    });

    it('cancels through a form of its own, which can be closed again', async () => {
      await render();
      await open('Anna');
      await click(button('Reservering annuleren'));

      expect(text($('.status__target'))).toContain('Geannuleerd');
      expect($$('.choice')).toHaveLength(0);
      await click(button('Annuleren'));
      expect($$('.choice')).toHaveLength(2);
      expect(service.statusCalls).toEqual([]);

      await click(button('Reservering annuleren'));
      await type('#status-comment', 'Afgezegd.');
      await submit();

      expect(service.statusCalls[0].change).toEqual({
        status: 'cancelled',
        comment: 'Afgezegd.',
        notify: true,
      });
      // Cancelled, which can still be taken back.
      expect(text($('#reservation-action-title'))).toBe('Volgende stap');
      expect($$('.actions button').map(text)).toEqual(['Laatste wijziging ongedaan maken']);
    });

    it.each([
      ['approved', ['Afronden', 'Annuleren']],
      ['completed', ['Annuleren']],
      ['rejected', []],
      ['cancelled', []],
    ] as const)('offers the next steps of a reservation that is %s', async (status, labels) => {
      await render({
        items: [reservation('r-eva', 'Eva Mol', { status })],
        url: '/beheer/reserveringen/r-eva',
      });

      expect(text($('#reservation-action-title'))).toBe('Volgende stap');
      expect($('app-reservation-panel form')).toBeNull();
      expect($$('.actions button').map(text)).toEqual(labels);
      expect(text($('app-reservation-panel')).includes('Rond af zodra')).toBe(status === 'approved');
      expect(text($('app-reservation-panel')).includes('geen volgende stap')).toBe(
        labels.length === 0,
      );
    });
  });

  describe('when a change is refused', () => {
    async function approveAnna(error: Error) {
      await render();
      await open('Anna');
      await click(button('Goedkeuren'));
      service.failNext(error);
      // When somebody else was first, the list has the reservation as they left it: a newer revision.
      if (error instanceof ReservationStaleError || error instanceof ReservationTransitionError) {
        service.items = service.items.map((item) =>
          item.id === 'r-anna' ? { ...item, revision: 'r9' } : item,
        );
      }
      await submit();
    }

    it('says which dayparts are held when another reservation has them, and saves nothing', async () => {
      await approveAnna(new ReservationSlotTakenError(['ochtend', 'middag']));

      expect(alert()).toContain(
        'Een andere reservering houdt al een van deze dagdelen vast: ochtend en middag.',
      );
      expect(service.items.find((item) => item.id === 'r-anna')!.status).toBe('requested');
      // The form stays, so the choice can be made again.
      expect($('.status')).toBeTruthy();
      expect(service.listCalls).toBe(1);
    });

    it('looks at the list again when somebody else changed the reservation (412)', async () => {
      await approveAnna(new ReservationStaleError());

      expect(alert()).toContain('net door iemand anders gewijzigd');
      expect(service.listCalls).toBe(2);
      // The reservation is a newer one: the choice made for the old one is not kept.
      expect($$('.choice[aria-pressed="true"]')).toHaveLength(0);
    });

    it('looks at the list again when the status cannot move any more (409)', async () => {
      await approveAnna(new ReservationTransitionError());

      expect(alert()).toContain('kan niet naar die status');
      expect(service.listCalls).toBe(2);
    });

    it('says when the reservation is gone, and shows the list without it', async () => {
      await render();
      await open('Anna');
      await click(button('Goedkeuren'));
      service.items = service.items.filter((item) => item.id !== 'r-anna');
      service.failNext(new ReservationNotFoundError());
      await submit();

      expect(alert()).toContain('bestaat niet meer');
      expect(text($('#reservation-not-found'))).toBe('Deze reservering bestaat niet meer');
      expect(rows()).toHaveLength(1);
    });

    it('says when nothing could be confirmed (503), and refreshes the list', async () => {
      await approveAnna(new ReservationUnavailableError('trace'));

      expect(alert()).toContain('Het opslaan kon niet worden bevestigd');
      expect(service.listCalls).toBe(2);
    });

    it('offers to sign in again, in a new tab, when the session ended (to the list for an id the auth API would not accept)', async () => {
      await approveAnna(new SessionExpiredError());

      expect(alert()).toContain('Je bent niet meer ingelogd');
      const link = $<HTMLAnchorElement>('.alert a')!;
      expect(link.getAttribute('href')).toBe(
        'https://auth.example.nl/auth/google?return=%2Fbeheer%2Freserveringen',
      );
      expect(link.getAttribute('target')).toBe('_blank');
    });

    it('leads back to the open reservation when signing in again', async () => {
      const id = '0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f';
      await render({
        items: [reservation(id, 'Anna de Vries', { date: '2027-03-13' })],
        url: `/beheer/reserveringen/${id}`,
      });
      await click(button('Goedkeuren'));
      service.failNext(new SessionExpiredError());
      await submit();

      expect(alert()).toContain('Je bent niet meer ingelogd');
      expect($<HTMLAnchorElement>('.alert a')!.getAttribute('href')).toBe(
        `https://auth.example.nl/auth/google?return=%2Fbeheer%2Freserveringen%2F${id}`,
      );
    });

    it('says when the permission was taken away', async () => {
      await approveAnna(new ReservationForbiddenError());

      expect(alert()).toContain('Je mag reserveringen niet meer wijzigen');
    });

    it('stops changes until the list is refreshed when it cannot be refreshed after a failure', async () => {
      await render();
      await open('Anna');
      await click(button('Goedkeuren'));
      service.failNext(new ReservationUnavailableError(null));
      service.failList(new ReservationUnavailableError(null));
      await submit();

      expect(text($('.page-alert'))).toContain('De lijst kon niet worden bijgewerkt');
      expect(text($('.status'))).toContain('Werk eerst de lijst bij');
      const calls = service.statusCalls.length;
      await submit();
      expect(service.statusCalls).toHaveLength(calls);

      await click(button('Lijst bijwerken'));
      expect($('.page-alert')).toBeNull();
      expect(text($('.status'))).not.toContain('Werk eerst de lijst bij');
    });
  });

  describe('signing in again from the address for adding', () => {
    it('leads back to the list, which the auth API knows', async () => {
      await render({ url: '/beheer/reserveringen/nieuw' });
      await click(button('Reservering toevoegen'));
      await type('#res-name', 'Els Peters');
      await type('#res-email', 'els@example.org');
      await choose('#res-building', 'klein');
      await choose('#res-group', 'family');
      await type('#res-date', future);
      await type('#res-guests', '20');
      await tick('.dayparts label:nth-child(3) input', true);
      service.failNext(new SessionExpiredError());
      await submit();

      expect($<HTMLAnchorElement>('.alert a')!.getAttribute('href')).toBe(
        'https://auth.example.nl/auth/google?return=%2Fbeheer%2Freserveringen',
      );
    });
  });

  describe('editing', () => {
    async function startEdit(name = 'Anna') {
      await open(name);
      await click(button('Gegevens wijzigen'));
    }

    it('fills the form with the details the reservation has', async () => {
      await render();
      await startEdit();

      expect($<HTMLInputElement>('#res-name')!.value).toBe('Anna de Vries');
      expect($<HTMLInputElement>('#res-email')!.value).toBe('anna@example.org');
      expect($<HTMLSelectElement>('#res-building')!.value).toBe('groot');
      expect($<HTMLSelectElement>('#res-group')!.value).toBe('school');
      expect($<HTMLInputElement>('#res-date')!.value).toBe('2027-03-13');
      expect($<HTMLInputElement>('#res-guests')!.value).toBe('30');
      expect(
        Array.from(page.querySelectorAll<HTMLInputElement>('.dayparts input')).map(
          (el) => el.checked,
        ),
      ).toEqual([true, true, false]);
      expect($('#res-status')).toBeNull();
    });

    it('offers the buildings that can be rented now, and not the outdoor area', async () => {
      await render();
      await startEdit();

      const values = Array.from(page.querySelectorAll<HTMLOptionElement>('#res-building option')).map(
        (option) => option.value,
      );
      expect(values).toEqual(['', 'groot', 'klein', 'beide']);
    });

    it('still shows an old reservation for the outdoor area, and saves it unchanged', async () => {
      await render({
        items: [reservation('r-anna', 'Anna de Vries', { date: '2027-03-13', building: 'terrein' })],
      });
      expect(text(rows()[0])).toContain('Alleen het buitenterrein');
      await open('Anna');
      expect(text($('app-reservation-panel'))).toContain('Alleen het buitenterrein');

      await click(button('Gegevens wijzigen'));
      const options = Array.from(
        page.querySelectorAll<HTMLOptionElement>('#res-building option'),
      ).map((option) => [option.value, option.textContent?.trim()]);
      expect(options).toEqual([
        ['', 'Kies…'],
        ['groot', 'Groot gebouw'],
        ['klein', 'Klein gebouw'],
        ['beide', 'Beide gebouwen'],
        ['terrein', 'Alleen het buitenterrein'],
      ]);
      expect($<HTMLSelectElement>('#res-building')!.value).toBe('terrein');

      await type('#res-guests', '12');
      await submit();

      expect(service.editCalls).toHaveLength(1);
      expect(service.editCalls[0].details).toMatchObject({ building: 'terrein', guests: 12 });
      expect(toast()).toContain('De gegevens van Anna de Vries zijn gewijzigd.');
    });

    it('shows and saves a reservation for both buildings', async () => {
      await render({
        items: [reservation('r-anna', 'Anna de Vries', { date: '2027-03-13', building: 'beide' })],
      });
      await open('Anna');
      expect(text($('app-reservation-panel'))).toContain('Beide gebouwen');

      await click(button('Gegevens wijzigen'));
      expect($<HTMLSelectElement>('#res-building')!.value).toBe('beide');
      await submit();

      expect(service.editCalls[0].details).toMatchObject({ building: 'beide' });
    });

    it('replaces all details, naming the revision, and shows the result', async () => {
      await render();
      await startEdit();

      await type('#res-guests', '65');
      await type('#res-remarks', 'Alleen de ochtend');
      await tick('.dayparts label:nth-child(2) input', false);
      await submit();

      expect(service.editCalls).toEqual([
        {
          id: 'r-anna',
          revision: 'r1',
          details: {
            name: 'Anna de Vries',
            organisation: 'Basisschool De Bosrand',
            email: 'anna@example.org',
            phone: '0612345678',
            building: 'groot',
            groupType: 'school',
            date: '2027-03-13',
            dayparts: ['ochtend'],
            guests: 65,
            remarks: 'Alleen de ochtend',
          },
        },
      ]);
      expect(toast()).toContain('De gegevens van Anna de Vries zijn gewijzigd.');
      expect(text($('app-reservation-panel'))).toContain('65 personen');
      expect(text($('app-reservation-panel'))).toContain('wijzigde de gegevens');
      expect($('app-reservation-form')).toBeNull();
    });

    it('refuses dagdelen with a gap between them', async () => {
      await render();
      await startEdit();

      await tick('.dayparts label:nth-child(2) input', false);
      await tick('.dayparts label:nth-child(3) input', true);
      await submit();

      expect(service.editCalls).toEqual([]);
      expect(text($('app-reservation-form'))).toContain('Kies dagdelen die op elkaar aansluiten');
    });

    it('checks the input before sending anything', async () => {
      await render();
      await startEdit();

      await type('#res-name', '  ');
      await type('#res-email', 'geen-adres');
      await type('#res-guests', '66');
      await tick('.dayparts label:nth-child(1) input', false);
      await tick('.dayparts label:nth-child(2) input', false);
      await submit();

      expect(service.editCalls).toEqual([]);
      const form = text($('app-reservation-form'));
      expect(form).toContain('Vul een naam in.');
      expect(form).toContain('Vul een geldig e-mailadres in.');
      expect(form).toContain('Vul een aantal tussen 1 en 65 in.');
      expect(form).toContain('Kies minstens één dagdeel.');
      expect(form).toContain('Controleer de gegevens.');
      expect($('#res-name')!.getAttribute('aria-invalid')).toBe('true');
    });

    it('refuses text over its limit, saying so next to the field', async () => {
      await render();
      await startEdit();

      await type('#res-name', 'a'.repeat(201));
      await type('#res-organisation', 'a'.repeat(201));
      await type('#res-phone', '1'.repeat(51));
      await type('#res-remarks', 'a'.repeat(2001));
      await submit();

      expect(service.editCalls).toEqual([]);
      expect(text($('#res-name-error'))).toBe('Gebruik maximaal 200 tekens.');
      expect(text($('#res-organisation-error'))).toBe('Gebruik maximaal 200 tekens.');
      expect(text($('#res-phone-error'))).toBe('Gebruik maximaal 50 tekens.');
      expect(text($('#res-remarks-error'))).toBe('Gebruik maximaal 2000 tekens.');
      for (const field of ['name', 'organisation', 'phone', 'remarks']) {
        expect($(`#res-${field}`)!.getAttribute('aria-invalid')).toBe('true');
        expect($(`#res-${field}`)!.getAttribute('aria-describedby')).toBe(`res-${field}-error`);
        expect($(`#res-${field}`)!.hasAttribute('maxlength')).toBe(false);
      }
    });

    it('saves text at its limit, not counting the spaces around it that are not sent', async () => {
      await render();
      await startEdit();

      await type('#res-name', ` ${'a'.repeat(200)} `);
      await type('#res-organisation', 'a'.repeat(200));
      await type('#res-phone', '1'.repeat(50));
      await type('#res-remarks', `${'a'.repeat(2000)}\n`);
      await submit();

      expect(service.editCalls[0].details).toMatchObject({
        name: 'a'.repeat(200),
        organisation: 'a'.repeat(200),
        phone: '1'.repeat(50),
        remarks: 'a'.repeat(2000),
      });
    });

    it('lets the date stay as it is when that is in the past, and refuses a new date in the past', async () => {
      const old = reservation('r-old', 'Oud Gast', { date: '2020-06-06' });
      await render({ items: [old] });
      await click(button('Alle'));
      await startEdit('Oud');

      await type('#res-guests', '10');
      await submit();
      expect(service.editCalls).toHaveLength(1);

      await click(button('Gegevens wijzigen'));
      await type('#res-date', '2020-07-07');
      await submit();
      expect(service.editCalls).toHaveLength(1);
      expect(text($('app-reservation-form'))).toContain(
        'Kies vandaag of een datum in de toekomst.',
      );
    });

    it('shows what the API refused next to the field', async () => {
      await render();
      await startEdit();
      service.failNext(
        new ReservationValidationError({ email: ['A valid email address is required.'] }),
      );
      await submit();

      expect(alert()).toContain('De gegevens zijn niet aangenomen.');
      expect(text($('app-reservation-form'))).toContain('A valid email address is required.');
      expect($('app-reservation-form')).toBeTruthy();
    });

    it('says which dayparts are held, and keeps the form so the choice can change', async () => {
      await render();
      await startEdit();
      await tick('.dayparts label:nth-child(3) input', true);
      service.failNext(new ReservationSlotTakenError(['avond']));
      await submit();

      expect(alert()).toContain('avond');
      expect(alert()).toContain('Er is niets opgeslagen.');
      expect($('app-reservation-form')).toBeTruthy();
    });

    it('closes the form for the reservation as it is now when someone else changed it first', async () => {
      await render();
      await startEdit();
      service.failNext(new ReservationStaleError());
      await submit();

      expect(alert()).toContain('net door iemand anders gewijzigd');
      expect($('app-reservation-form')).toBeNull();
      expect($('app-reservation-panel')).toBeTruthy();
    });

    it('keeps saving on the revision the form was opened on, even when the list moved on meanwhile', async () => {
      await render();
      await startEdit();
      await type('#res-guests', '12');
      // The save cannot be confirmed; meanwhile somebody else changed the reservation, which the reload shows.
      service.beforeChange = () => {
        service.beforeChange = null;
        service.items = service.items.map((item) =>
          item.id === 'r-anna' ? { ...item, remarks: 'Door iemand anders', revision: 'r9' } : item,
        );
      };
      service.failNext(new ReservationUnavailableError(null));
      await submit();
      expect(alert()).toContain('Het opslaan kon niet worden bevestigd.');
      expect($('app-reservation-form')).toBeTruthy();

      await submit();

      // The second save is still a change to r1, so it cannot overwrite the change made in between.
      expect(service.editCalls.map((call) => call.revision)).toEqual(['r1', 'r1']);
      expect(alert()).toContain('net door iemand anders gewijzigd');
      expect($('app-reservation-form')).toBeNull();
      expect(text($('app-reservation-panel'))).toContain('Door iemand anders');
    });

    it('opens the next edit on the revision the reservation has then', async () => {
      await render();
      await startEdit();
      await type('#res-guests', '12');
      await submit();
      await click(button('Gegevens wijzigen'));
      await type('#res-guests', '14');
      await submit();

      expect(service.editCalls.map((call) => call.revision)).toEqual(['r1', 'r2']);
      expect(text($('app-reservation-panel'))).toContain('14 personen');
    });

    it('puts the reservation where its new date belongs in the list', async () => {
      await render();
      await click(button('Alle'));
      expect(rows().map((row) => text(row))[0]).toContain('Anna');
      await open('Anna');
      await click(button('Gegevens wijzigen'));

      await type('#res-date', future);
      await submit();

      const names = rows().map((row) => text(row));
      expect(names).toHaveLength(4);
      // Daan (March 2027), Bram (April), Carla (May), and now Anna (2031) last.
      expect(names.map((name) => name.slice(0, 4))).toEqual(['Daan', 'Bram', 'Carl', 'Anna']);
    });

    it('cancels without saving', async () => {
      await render();
      await startEdit();

      await click(button('Annuleren'));

      expect($('app-reservation-form')).toBeNull();
      expect(service.editCalls).toEqual([]);
    });
  });

  describe('adding a reservation', () => {
    async function fill(status = 'requested') {
      await click(button('Reservering toevoegen'));
      await choose('#res-status', status);
      await type('#res-name', 'Els Peters');
      await type('#res-email', 'els@example.org');
      await type('#res-phone', '0611111111');
      await choose('#res-building', 'klein');
      await choose('#res-group', 'family');
      await type('#res-date', future);
      await type('#res-guests', '20');
      await tick('.dayparts label:nth-child(3) input', true);
    }

    it('starts empty, with the status the reservation begins as', async () => {
      await render();
      await click(button('Reservering toevoegen'));

      expect(text($('app-reservation-form h1'))).toBe('Reservering toevoegen');
      expect($<HTMLInputElement>('#res-name')!.value).toBe('');
      expect(Array.from(page.querySelectorAll('#res-status option')).map((el) => text(el))).toEqual(
        ['Aangevraagd', 'Goedgekeurd (houdt de dagdelen vast)'],
      );
      expect($<HTMLSelectElement>('#res-status')!.value).toBe('requested');
    });

    it('adds it as approved, shows it and says what happened, without any mail', async () => {
      await render();
      await fill('approved');
      await submit();

      expect(service.addCalls).toEqual([
        {
          submissionId: expect.any(String),
          status: 'approved',
          name: 'Els Peters',
          organisation: '',
          email: 'els@example.org',
          phone: '0611111111',
          building: 'klein',
          groupType: 'family',
          date: future,
          dayparts: ['avond'],
          guests: 20,
          remarks: '',
        },
      ]);
      expect(toast()).toContain('De reservering van Els Peters is toegevoegd als goedgekeurd.');
      // The list shows the tab of its status, with the new reservation, open.
      expect(caption()).toBe('2 goedgekeurde reserveringen');
      expect(text($('#reservation-title'))).toBe('Els Peters');
      expect(text($('app-reservation-panel'))).toContain('Door beheer toegevoegd');
      expect($('.toast__undo')).toBeNull();
    });

    it('adds it as requested by default', async () => {
      await render();
      await fill();
      await submit();

      expect(service.addCalls[0].status).toBe('requested');
      expect(caption()).toBe('3 aangevraagde reserveringen');
    });

    it('refuses text over its limit before sending it', async () => {
      await render();
      await fill();
      await type('#res-name', 'a'.repeat(201));
      await type('#res-organisation', 'a'.repeat(201));
      await type('#res-phone', '1'.repeat(51));
      await type('#res-remarks', 'a'.repeat(2001));
      await submit();

      expect(service.addCalls).toEqual([]);
      expect(text($('#res-name-error'))).toBe('Gebruik maximaal 200 tekens.');
      expect(text($('#res-organisation-error'))).toBe('Gebruik maximaal 200 tekens.');
      expect(text($('#res-phone-error'))).toBe('Gebruik maximaal 50 tekens.');
      expect(text($('#res-remarks-error'))).toBe('Gebruik maximaal 2000 tekens.');
    });

    it('adds text that is exactly at each limit', async () => {
      await render();
      await fill();
      await type('#res-name', 'a'.repeat(200));
      await type('#res-organisation', 'a'.repeat(200));
      await type('#res-phone', '1'.repeat(50));
      await type('#res-remarks', 'a'.repeat(2000));
      await submit();

      expect(service.addCalls[0]).toMatchObject({
        name: 'a'.repeat(200),
        organisation: 'a'.repeat(200),
        phone: '1'.repeat(50),
        remarks: 'a'.repeat(2000),
      });
    });

    it('refuses a date in the past before sending it', async () => {
      await render();
      await fill();
      await type('#res-date', '2020-01-01');
      await submit();

      expect(service.addCalls).toEqual([]);
      expect(text($('app-reservation-form'))).toContain(
        'Kies vandaag of een datum in de toekomst.',
      );
    });

    it('says which dayparts are held when it is added as approved', async () => {
      await render();
      await fill('approved');
      service.failNext(new ReservationSlotTakenError(['avond']));
      await submit();

      expect(alert()).toContain('avond');
      expect(rows()).toHaveLength(2);
      expect($('app-reservation-form')).toBeTruthy();
    });

    it('keeps the same submission id when the save could not be confirmed, so the retry cannot add twice', async () => {
      await render();
      await fill('approved');
      // The API stored it, but the answer was lost.
      service.failNext(new ReservationUnavailableError(null));
      await submit();
      expect(alert()).toContain('Het opslaan kon niet worden bevestigd.');
      await submit();

      expect(service.addCalls).toHaveLength(2);
      expect(service.addCalls[1].submissionId).toBe(service.addCalls[0].submissionId);
      expect(service.addCalls[0].submissionId).toMatch(
        /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/,
      );
      expect(toast()).toContain('toegevoegd als goedgekeurd');
    });

    it('leads back to the list, not to the reservation that was open, when signing in again while adding', async () => {
      const id = '0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f';
      await render({
        items: [reservation(id, 'Anna de Vries', { date: '2027-03-13' })],
        url: `/beheer/reserveringen/${id}`,
      });
      await fill();
      service.failNext(new SessionExpiredError());
      await submit();

      expect(alert()).toContain('Je bent niet meer ingelogd');
      expect($<HTMLAnchorElement>('.alert a')!.getAttribute('href')).toBe(
        'https://auth.example.nl/auth/google?return=%2Fbeheer%2Freserveringen',
      );
    });

    it('adds one reservation when the first save was stored but its answer was lost', async () => {
      await render();
      await fill('approved');
      const lost = new ReservationUnavailableError(null);
      const add = service.add.bind(service);
      service.add = async (request) => {
        await add(request);
        throw lost;
      };
      await submit();
      service.add = add;
      await submit();

      expect(service.items.filter((item) => item.renter.name === 'Els Peters')).toHaveLength(1);
      expect(caption()).toBe('2 goedgekeurde reserveringen');
    });

    it('uses a new submission id for the next reservation', async () => {
      await render();
      await fill();
      await submit();
      await click(button('Reservering toevoegen'));
      await type('#res-name', 'Tim Kok');
      await type('#res-email', 'tim@example.org');
      await type('#res-phone', '0622222222');
      await choose('#res-building', 'klein');
      await choose('#res-group', 'family');
      await type('#res-date', future);
      await type('#res-guests', '8');
      await tick('.dayparts label:nth-child(1) input', true);
      await submit();

      expect(service.addCalls).toHaveLength(2);
      expect(service.addCalls[1].submissionId).not.toBe(service.addCalls[0].submissionId);
    });

    it('starts over with a new id when the id belongs to another reservation', async () => {
      await render();
      await fill();
      service.failNext(new ReservationSubmissionConflictError());
      await submit();

      expect(alert()).toContain('Er bestaat al een reservering die bij dit formulier hoort');
      expect($('app-reservation-form')).toBeTruthy();
      await submit();
      expect(service.addCalls[1].submissionId).not.toBe(service.addCalls[0].submissionId);
    });

    it('places the added reservation in date order', async () => {
      await render();
      await fill();
      await type('#res-date', '2027-03-01');
      await submit();

      expect(rows().map((row) => text(row))[0]).toContain('Els');
    });

    it('cancels without adding, back to the list', async () => {
      await render();
      await click(button('Reservering toevoegen'));
      expect(TestBed.inject(Router).url).toBe('/beheer/reserveringen/nieuw');

      await click(button('Annuleren'));
      await listShown();

      expect($('app-reservation-form')).toBeNull();
      expect($('.page')!.classList.contains('page--detail')).toBe(false);
      expect(service.addCalls).toEqual([]);
      expect(document.activeElement).toBe($('.intro__add'));
    });

    it('opens from its own address, and cancelling replaces that with the list', async () => {
      await render({ url: '/beheer/reserveringen/nieuw' });
      const back = vi.spyOn(TestBed.inject(Location), 'back');

      expect(text($('app-reservation-form h1'))).toBe('Reservering toevoegen');
      expect($('.page')!.classList.contains('page--detail')).toBe(true);
      expect(document.activeElement).toBe($('app-reservation-form h1'));

      await click(button('Annuleren'));

      expect(back).not.toHaveBeenCalled();
      expect(TestBed.inject(Router).url).toBe('/beheer/reserveringen');
      expect($('app-reservation-form')).toBeNull();
    });

    it('leaves with the back link and with the Back of the browser', async () => {
      await render();
      await click(button('Reservering toevoegen'));
      await back();
      expect($('app-reservation-form')).toBeNull();

      await click(button('Reservering toevoegen'));
      TestBed.inject(Location).back();
      await listShown();
      expect($('app-reservation-form')).toBeNull();
    });

    it('takes the address of the new reservation in place of the form, so Back returns to the list', async () => {
      await render();
      const replace = vi.spyOn(TestBed.inject(Location), 'replaceState');
      await fill();
      await submit();

      const id = service.items.find((item) => item.renter.name === 'Els Peters')!.id;
      expect(TestBed.inject(Router).url).toBe(`/beheer/reserveringen/${id}`);
      expect(replace).toHaveBeenCalledTimes(1);

      await back();
      expect($('app-reservation-form')).toBeNull();
      expect($('app-reservation-panel')).toBeNull();
    });
  });

  describe('when the list cannot be shown', () => {
    it('explains that this account may not manage reservations, without asking the API', async () => {
      await render({ session: managerSession });

      expect(text($('.state'))).toContain('Je mag geen reserveringen beheren');
      expect(text($('.state'))).toContain('jan@scpp.nl');
      expect(service.listCalls).toBe(0);
      expect(button('Reservering toevoegen')).toBeUndefined();
    });

    it('says the API refused the list (403)', async () => {
      await render({ configure: (fake) => fake.failList(new ReservationForbiddenError()) });

      expect(text($('.state'))).toContain('Je mag geen reserveringen beheren');
    });

    it('offers to try again, with the code to quote, when the list could not be loaded', async () => {
      await render({
        configure: (fake) => fake.failList(new ReservationUnavailableError('4bf92f35')),
      });

      expect(text($('.state'))).toContain('De reserveringen konden niet worden geladen');
      expect(text($('.state__code'))).toBe('Code: 4bf92f35');
      expect(button('Reservering toevoegen')).toBeUndefined();

      await click(button('Opnieuw proberen'));

      expect($('.state')).toBeNull();
      expect(rows()).toHaveLength(2);
    });
  });
  describe('the digital key of an open reservation', () => {
    const summary: ReservationWebKey = { enabled: true, status: 'ready', emailStatus: 'none' };
    const keyed = (patch: Partial<Reservation> = {}) =>
      reservation('r-carla', 'Carla Wolters', { status: 'approved', date: '2099-06-04', webKey: summary, ...patch });
    const detailed = (reservation: Reservation, end: string): Reservation => ({
      ...reservation,
      webKey: {
        ...summary,
        doors: ['large-front-door'],
        periods: [{ start: '2099-06-04T06:00:00Z', end }],
        url: 'https://keys.example.org/abc',
      },
    });

    /** The timers are replaced only now: the list is loaded, and what the open reservation sets up is on the fake clock. */
    async function openWithClock(item: Reservation, end = '2099-06-04T15:00:00Z') {
      await render({ items: [item] });
      await click(button('Goedgekeurd'));
      const get = vi.spyOn(service, 'get').mockResolvedValue(detailed(item, end));
      vi.useFakeTimers();
      $<HTMLAnchorElement>('[app-reservation-row] a')!.click();
      await advance(1);
      return get;
    }

    async function advance(ms: number) {
      await vi.advanceTimersByTimeAsync(ms);
      await harness.fixture.whenStable();
      harness.detectChanges();
    }

    it('is read once, not again while the reservation stays open', async () => {
      const get = await openWithClock(keyed());

      expect(get).toHaveBeenCalledExactlyOnceWith('r-carla');
      expect(text($('app-reservation-key'))).toContain('keys.example.org/abc');

      await advance(60_000);

      expect(get).toHaveBeenCalledTimes(1);
      expect(service.listCalls).toBe(1);
    });

    it('does not close the comment form that is being filled in', async () => {
      const get = await openWithClock(keyed());
      $<HTMLButtonElement>('.actions button')!.click();
      await advance(1);
      expect(text($('.status__target'))).toContain('Afgerond');
      const field = $<HTMLTextAreaElement>('#status-comment')!;
      field.value = 'Tot ziens';
      field.dispatchEvent(new Event('input'));
      await advance(1);

      await advance(60_000);

      expect($('#status-comment')?.isConnected).toBe(true);
      expect($<HTMLTextAreaElement>('#status-comment')!.value).toBe('Tot ziens');
      expect(get).toHaveBeenCalledTimes(1);
    });

    it('is hidden and shown as expired when the rental is over, without asking the API again', async () => {
      const end = new Date(Date.now() + 120_000).toISOString();
      const get = await openWithClock(keyed(), end);
      expect($('app-reservation-key .key-url')).not.toBeNull();
      expect(text($('app-reservation-key .key-status'))).toBe('Klaar');

      await advance(119_000);
      expect($('app-reservation-key .key-url')).not.toBeNull();

      await advance(2_000);
      expect($('app-reservation-key .key-url')).toBeNull();
      expect(text($('app-reservation-key .key-status'))).toBe('Verlopen');
      expect(get).toHaveBeenCalledTimes(1);
    });
  });

  describe('the key of a reservation that is open across the end of the rental', () => {
    const summary: ReservationWebKey = { enabled: true, status: 'ready', emailStatus: 'none' };

    it('stops saying the key is mailed automatically once it has expired, and the form stays open', async () => {
      const item = reservation('r-carla', 'Carla Wolters', { status: 'approved', date: '2099-06-04', webKey: summary });
      await render({ items: [item] });
      await click(button('Goedgekeurd'));
      const end = new Date(Date.now() + 120_000).toISOString();
      vi.spyOn(service, 'get').mockResolvedValue({
        ...item,
        webKey: { ...summary, doors: ['large-front-door'], periods: [{ start: '2099-06-04T06:00:00Z', end }], url: 'https://keys.example.org/abc' },
      });
      vi.useFakeTimers();
      $<HTMLAnchorElement>('[app-reservation-row] a')!.click();
      await vi.advanceTimersByTimeAsync(1);
      await harness.fixture.whenStable();
      harness.detectChanges();
      $<HTMLButtonElement>('.actions button')!.click();
      await vi.advanceTimersByTimeAsync(1);
      harness.detectChanges();
      expect(text($('.status__target'))).toContain('Afgerond');
      expect(text($('app-reservation-panel'))).toContain('De digitale sleutel wordt automatisch gemaild');
      expect($('input[type="checkbox"]')).toBeNull();
      const field = $<HTMLTextAreaElement>('#status-comment')!;
      field.value = 'Tot ziens';
      field.dispatchEvent(new Event('input'));

      await vi.advanceTimersByTimeAsync(121_000);
      await harness.fixture.whenStable();
      harness.detectChanges();

      expect(text($('app-reservation-key .key-status'))).toBe('Verlopen');
      expect(text($('app-reservation-panel'))).not.toContain('automatisch gemaild');
      expect($('input[type="checkbox"]')).not.toBeNull();
      expect($<HTMLTextAreaElement>('#status-comment')!.value).toBe('Tot ziens');
      expect(text($('[app-reservation-row]'))).toContain('Verlopen');
    });
  });

  describe('a key that was caught while it was being worked on', () => {
    const working = { enabled: true, status: 'pending', emailStatus: 'none' } as const;
    const item = () => reservation('r-carla', 'Carla Wolters', { status: 'approved', date: '2099-06-04', webKey: working });

    /** The answers of the one-time reads of the open reservation, in order; the last one repeats. */
    async function openWith(answers: readonly ReservationWebKey[]) {
      await render({ items: [item()] });
      await click(button('Goedgekeurd'));
      let call = 0;
      const get = vi.spyOn(service, 'get').mockImplementation(async () => ({
        ...item(),
        webKey: answers[Math.min(call++, answers.length - 1)],
      }));
      vi.useFakeTimers();
      $<HTMLAnchorElement>('[app-reservation-row] a')!.click();
      await advance(1);
      return get;
    }

    async function advance(ms: number) {
      await vi.advanceTimersByTimeAsync(ms);
      await harness.fixture.whenStable();
      harness.detectChanges();
    }

    it('is read again after the claim ran out, so that abandoned work can be acted on, without closing the form', async () => {
      const get = await openWith([working, { ...working, status: 'failed' }]);
      expect(text($('app-reservation-key .key-status'))).toContain('Sleutel wordt aangemaakt');
      $<HTMLButtonElement>('.actions button')!.click();
      await advance(1);
      const field = $<HTMLTextAreaElement>('#status-comment')!;
      field.value = 'Tot ziens';
      field.dispatchEvent(new Event('input'));
      await advance(1);

      await advance(30_000);
      expect(get).toHaveBeenCalledTimes(1);
      await advance(6_000);

      expect(get).toHaveBeenCalledTimes(2);
      expect(text($('app-reservation-key .key-status'))).toBe('Mislukt');
      expect($('app-reservation-key .key-retry')).not.toBeNull();
      expect($('#status-comment')?.isConnected).toBe(true);
      expect($<HTMLTextAreaElement>('#status-comment')!.value).toBe('Tot ziens');

      await advance(300_000);
      expect(get).toHaveBeenCalledTimes(2);
    });

    it.each([
      ['a key that is being revoked', { enabled: true, status: 'revoking', emailStatus: 'none' }],
      ['a mail that is being sent', { enabled: true, status: 'ready', emailStatus: 'sending' }],
    ] as const)('is read again for %s', async (_name, transient) => {
      const get = await openWith([transient, { ...transient, status: 'ready', emailStatus: 'review' }]);

      await advance(35_000);

      expect(get).toHaveBeenCalledTimes(2);
      await advance(300_000);
      expect(get).toHaveBeenCalledTimes(2);
    });

    it('looks a few times at most when the work stays on', async () => {
      const get = await openWith([working]);

      await advance(600_000);

      expect(get).toHaveBeenCalledTimes(4);
    });

    it('is not read again for a key that is not being worked on', async () => {
      const get = await openWith([{ enabled: true, status: 'ready', emailStatus: 'sent' }]);

      await advance(600_000);

      expect(get).toHaveBeenCalledTimes(1);
    });

    it('is not read again once another page is open', async () => {
      const get = await openWith([working]);

      await harness.navigateByUrl('/beheer/reserveringen');
      await advance(600_000);

      expect(get).toHaveBeenCalledTimes(1);
    });
  });

  describe('the hint about the key when approving', () => {
    const withKey = (patch: Partial<Reservation>) => [
      reservation('r-anna', 'Anna de Vries', {
        webKey: { enabled: true, status: 'not-issued', emailStatus: 'none' },
        ...patch,
      }),
    ];
    const hint = () => text($('.status__keyhint'));

    it('says the key is made now and sent when completing, when the reservation needs one', async () => {
      await render({ items: withKey({}) });
      await open('Anna');
      await click(button('Goedkeuren'));

      expect(hint()).toContain('Bij goedkeuren wordt de digitale sleutel aangemaakt.');
      expect(hint()).toContain('de huurder krijgt hem pas als je de reservering afrondt');
    });

    it.each([
      ['has no key', { webKey: undefined }],
      ['is for the grounds only', { building: 'terrein' as const }],
      ['has digital keys switched off', { webKey: { enabled: false, status: 'disabled' as const, emailStatus: 'none' as const } }],
    ])('is not shown when the reservation %s', async (_name, patch) => {
      await render({ items: withKey(patch) });
      await open('Anna');
      await click(button('Goedkeuren'));

      expect($('.status__keyhint')).toBeNull();
    });
  });

  describe('while a save is under way', () => {
    /** Holds back the answer of one call to the service until it is released. */
    function held<K extends 'setStatus' | 'add' | 'edit'>(method: K) {
      let release!: () => void;
      const gate = new Promise<void>((resolve) => (release = resolve));
      const real = (service[method] as (...args: unknown[]) => Promise<Reservation>).bind(service);
      vi.spyOn(service, method).mockImplementation((async (...args: unknown[]) => {
        await gate;
        return real(...args);
      }) as never);
      return async () => {
        release();
        await settle(harness);
      };
    }

    const comment = () => $<HTMLTextAreaElement>('#status-comment')!;

    async function fill(status = 'requested') {
      await click(button('Reservering toevoegen'));
      await choose('#res-status', status);
      await type('#res-name', 'Els Peters');
      await type('#res-email', 'els@example.org');
      await choose('#res-building', 'klein');
      await choose('#res-group', 'family');
      await type('#res-date', future);
      await type('#res-guests', '20');
      await tick('.dayparts label:nth-child(3) input', true);
    }

    async function typeElsewhere() {
      await open('Bram');
      await type('#status-comment', 'Halverwege');
      comment().focus();
    }

    function expectLeftAlone() {
      expect(TestBed.inject(Router).url).toBe('/beheer/reserveringen/r-bram');
      expect(comment().value).toBe('Halverwege');
      expect(document.activeElement).toBe(comment());
    }

    it('does not let the decision that was sent be switched', async () => {
      await render({ url: '/beheer/reserveringen/r-anna' });
      const release = held('setStatus');
      await click($('.choice--approved')!);
      await submit();

      const choices = $$('.choice') as HTMLButtonElement[];
      expect(choices.map((choice) => choice.disabled)).toEqual([true, true]);
      await click($('.choice--rejected')!);
      expect($('.choice--approved')!.getAttribute('aria-pressed')).toBe('true');

      await release();
      expect(service.statusCalls[0].change.status).toBe('approved');
    });

    it('leaves the reservation alone that was opened after the empty form was left', async () => {
      await render();
      const release = held('add');
      await fill('approved');
      await submit();
      await back();
      await typeElsewhere();

      await release();

      expectLeftAlone();
      expect(toast()).toContain('Els Peters is toegevoegd');
      await back();
      expect(button('Aangevraagd').getAttribute('aria-pressed')).toBe('true');
      expect(tabCount('Goedgekeurd')).toBe('2');
    });

    it('keeps a new empty form that was opened meanwhile', async () => {
      await render();
      const release = held('add');
      await fill();
      await submit();
      await back();
      // The button waits for the save; the history of the browser does not.
      await harness.navigateByUrl('/beheer/reserveringen/nieuw');
      await settle(harness);
      await type('#res-name', 'Fatma Kaya');

      await release();

      expect(TestBed.inject(Router).url).toBe('/beheer/reserveringen/nieuw');
      expect($<HTMLInputElement>('#res-name')!.value).toBe('Fatma Kaya');
      expect(toast()).toContain('Els Peters is toegevoegd');
    });

    it('leaves the reservation alone that was opened while another one was being edited', async () => {
      await render({ url: '/beheer/reserveringen/r-anna' });
      const release = held('edit');
      await click(button('Gegevens wijzigen'));
      await type('#res-name', 'Anna Visser');
      await submit();
      await back();
      await typeElsewhere();

      await release();

      expectLeftAlone();
      expect(toast()).toContain('Anna Visser');
    });
  });

  describe('back on the list after using the arrows', () => {
    it('focuses the row the list was left from, and brings it into view', async () => {
      await render();
      await open('Anna');
      await click($('.pager__next')!);
      const link = rows()[0].querySelector('a')!;
      const scroll = vi.fn();
      link.scrollIntoView = scroll;

      await back();

      expect(document.activeElement).toBe(link);
      await vi.waitFor(() =>
        expect(scroll).toHaveBeenCalledWith({ block: 'nearest', behavior: 'instant' }),
      );
    });
  });
});
