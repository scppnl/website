import { Location } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { Meta } from '@angular/platform-browser';
import {
  provideRouter,
  Router,
  Routes,
  TitleStrategy,
  withComponentInputBinding,
} from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { AccessLock, AccessRequest } from '../../access-requests/access-request';
import {
  BoldUnavailableError,
  BoldUserAmbiguousError,
  BoldUserChangedError,
  BoldUserNotFoundError,
  ConflictError,
  ForbiddenError,
  LockAccessFailedError,
  NotFoundError,
  PeriodNotSupportedError,
  UnavailableError,
  ValidationError,
} from '../../access-requests/access-request-errors';
import { FakeAccessRequestService } from '../../access-requests/access-request-testing';
import { AccessRequestService } from '../../access-requests/access-request.service';
import { ACCESS_API_BASE_URL } from '../../lock-access/access-api-config';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { AuthSession } from '../../auth/auth-session';
import { managerSession, provideSessionStatus, testSession } from '../../auth/auth-session-testing';
import { SessionExpiredError } from '../../lock-access/lock-access-request.service';
import { SeoTitleStrategy } from '../../seo-title-strategy';

function routesWith(service: () => AccessRequestService): Routes {
  const beheer = routes.find((route) => route.path === 'beheer')!;
  return [
    {
      ...beheer,
      children: beheer.children!.map((child) =>
        child.path === 'toegangsaanvragen'
          ? { ...child, providers: [{ provide: AccessRequestService, useFactory: service }] }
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

describe('foundation /beheer/toegangsaanvragen page', () => {
  let harness: RouterTestingHarness;
  let page: HTMLElement;
  let service: FakeAccessRequestService;

  interface RenderOptions {
    readonly configure?: (service: FakeAccessRequestService) => void;
    readonly session?: AuthSession;
  }

  async function render(url = '/beheer/toegangsaanvragen', options: RenderOptions = {}) {
    service = new FakeAccessRequestService();
    options.configure?.(service);
    TestBed.configureTestingModule({
      providers: [
        provideRouter(
          routesWith(() => service),
          withComponentInputBinding(),
        ),
        { provide: TitleStrategy, useClass: SeoTitleStrategy },
        { provide: AUTH_API_BASE_URL, useValue: 'https://auth.example.nl' },
        // For the policy page, which some tests leave for: without an API it says it cannot load.
        { provide: ACCESS_API_BASE_URL, useValue: '' },
        provideSessionStatus('signed-in', options.session ?? managerSession),
      ],
    });
    harness = await RouterTestingHarness.create(url);
    // The harness does not do the initial navigation that makes the router follow the history.
    TestBed.inject(Router).setUpLocationChangeListener();
    await settle(harness);
    page = harness.routeNativeElement as HTMLElement;
  }

  const text = (el: Element | null | undefined) =>
    (el?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const $ = <T extends HTMLElement>(selector: string) => page.querySelector<T>(selector);
  const $$ = (selector: string) => Array.from(page.querySelectorAll<HTMLElement>(selector));
  const rows = () => Array.from(page.querySelectorAll<HTMLElement>('[app-access-request-row]'));
  const caption = () => text($('.list__caption'));
  const url = () => TestBed.inject(Router).url;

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

  async function open(id: string) {
    await harness.navigateByUrl(`/beheer/toegangsaanvragen/${id}`);
    await settle(harness);
  }

  const submit = () => click($<HTMLButtonElement>('button[type="submit"]')!);

  /** The back link goes back in history, which jsdom and the router follow a moment later. */
  async function back() {
    await click($<HTMLAnchorElement>('.back-link')!);
    await vi.waitFor(() => expect(TestBed.inject(Router).url).toBe('/beheer/toegangsaanvragen'));
    await settle(harness);
  }

  it('is prerenderable: the heading is there before any data, and the page is not indexed', async () => {
    await render();
    expect(text($('h1'))).toBe('Toegangsaanvragen');
    expect(TestBed.inject(Meta).getTag('name="robots"')?.content).toBe('noindex');
  });

  it('lists the open requests first, soonest start on top, with a count per status', async () => {
    await render();

    expect(caption()).toBe('6 openstaande aanvragen, eerstvolgende starttijd bovenaan');
    expect(rows()).toHaveLength(6);
    expect(text(rows()[0])).toContain('Daan Smit');
    expect(tabCount('Openstaand')).toBe('6');
    expect(tabCount('Goedgekeurd')).toBe('3');
    expect(tabCount('Afgewezen')).toBe('1');
    expect(tabCount('Alle')).toBe('10');
    expect(button('Openstaand').getAttribute('aria-pressed')).toBe('true');
  });

  it('shows who has more open requests, and an address without a name', async () => {
    await render();
    const list = text($('.list'));
    expect(list).toContain('3 aanvragen');
    expect(list).toContain('Alle sloten');
    expect(list).toContain('materiaalmeester@scpp.nl');
    expect(list).toContain('Naam niet gevonden');
  });

  it('shows the category in the list and details and matches it in search', async () => {
    await render('/beheer/toegangsaanvragen', {
      configure: (service) =>
        service.replace(
          service.stored.map((request) =>
            request.id === 'm1'
              ? { ...request, category: 'voorbereiden-opruimen-programma' }
              : request,
          ),
        ),
    });
    expect(rows().map(text).join(' ')).toContain('Niet opgegeven');
    await click(button('Alle'));
    await type('input[type="search"]', 'Voorbereiden/opruimen');
    expect(rows()).toHaveLength(1);
    expect(text(rows()[0])).toContain('Voorbereiden/opruimen programma');
    await open('m1');
    const category = $$('.facts dt').find((term) => text(term) === 'Categorie');
    expect(text(category?.nextElementSibling)).toBe('Voorbereiden/opruimen programma');
  });

  it('shows an unfamiliar category from a newer API in the list and details', async () => {
    await render('/beheer/toegangsaanvragen', {
      configure: (service) =>
        service.replace(
          service.stored.map((request) =>
            request.id === 'm1' ? { ...request, category: 'nieuw-programma' } : request,
          ),
        ),
    });
    expect(rows().map(text).join(' ')).toContain('nieuw-programma');
    await open('m1');
    const category = $$('.facts dt').find((term) => text(term) === 'Categorie');
    expect(text(category?.nextElementSibling)).toBe('nieuw-programma');
  });

  it('switches status', async () => {
    await render();
    await click(button('Goedgekeurd'));

    expect(caption()).toBe('3 goedgekeurde aanvragen');
    expect(rows().map((row) => text(row))[0]).toContain('Wouter Bos');
    expect(button('Goedgekeurd').getAttribute('aria-pressed')).toBe('true');
  });

  it('searches and filters on a lock, and explains an empty result', async () => {
    await render();
    await click(button('Alle'));

    await type('input[type="search"]', 'mila');
    expect(rows()).toHaveLength(3);

    await type('input[type="search"]', 'bestaat niet');
    expect(rows()).toHaveLength(0);
    expect(text($('.empty'))).toContain('Geen aanvragen gevonden');

    await type('input[type="search"]', '');
    const select = $<HTMLSelectElement>('select')!;
    select.value = 'Voordeur kleine gebouw';
    select.dispatchEvent(new Event('change'));
    await settle(harness);
    // Requests for every lock match any lock; Daan only asks for the warehouse doors.
    const names = rows().map((row) => text(row));
    expect(names).toHaveLength(5);
    expect(names.join(' ')).toContain('Lotte Jansen');
    expect(names.join(' ')).toContain('Wouter Bos');
    expect(names.join(' ')).not.toContain('Daan Smit');
  });

  it('focuses the row it opened when the list is back, without moving the page', async () => {
    await render();
    await click(rows()[1].querySelector('a')!);
    const link = rows()[1].querySelector('a')!;
    const focus = vi.spyOn(link, 'focus');

    await back();

    expect(document.activeElement).toBe(link);
    expect(focus).toHaveBeenCalledWith({ preventScroll: true });
  });

  it('focuses the list caption when the request that was open left the tab', async () => {
    await render('/beheer/toegangsaanvragen/d1');
    await click(button('Goedkeuren'));
    await submit();

    await back();

    expect(document.activeElement).toBe($('.list__caption'));
  });

  it('says everything is done when no request is open', async () => {
    await render();
    await open('d1');
    for (const id of ['d1', 'd2', 'd3', 'm1', 'm2', 'm3']) {
      await open(id);
      await click(button('Goedkeuren'));
      await submit();
    }
    await click(button('Openstaand'));
    expect(text($('.empty'))).toContain('Alles is afgehandeld');
  });

  it('opens a request through its link and shows it in the address', async () => {
    await render();
    expect($('app-access-request-panel')).toBeNull();

    await click(rows()[0].querySelector('a')!);

    expect(url()).toContain('/beheer/toegangsaanvragen/d1');
    expect(text($('#panel-title'))).toBe('Daan Smit');
    expect(rows()[0].querySelector('a')!.getAttribute('aria-current')).toBe('true');
  });

  it('opens the request named in the address and ignores an unknown one', async () => {
    await render('/beheer/toegangsaanvragen/m2');
    expect(text($('#panel-title'))).toBe('Mila Koster');

    await open('onbekend');
    expect($('app-access-request-panel')).toBeNull();
    expect($('.detail__empty')).toBeTruthy();
  });

  describe('a link to one request', () => {
    it('says so when the request does not exist, and offers the list', async () => {
      await render('/beheer/toegangsaanvragen/BestaatNiet0123456789');

      const message = $('.detail__empty')!;
      expect(text(message)).toContain('Aanvraag niet gevonden');
      expect(message.getAttribute('role')).toBe('alert');
      expect($('.page')!.classList).toContain('page--detail');

      await click(message.querySelector<HTMLElement>('a')!);
      expect(url()).toBe('/beheer/toegangsaanvragen');
      expect($('.detail__empty')).toBeNull();
      expect($('.page')!.classList).not.toContain('page--detail');
    });

    it('replaces the address of a missing request when a row is chosen, so Back never returns to it', async () => {
      await render('/beheer/toegangsaanvragen/BestaatNiet0123456789');

      await click(rows()[0].querySelector('a')!);
      expect(url()).toBe('/beheer/toegangsaanvragen/d1');
      await click($<HTMLAnchorElement>('.back-link')!);

      expect(url()).toBe('/beheer/toegangsaanvragen');
      expect($('#request-not-found')).toBeNull();
    });

    it('lets the request in the path win over a stale ?aanvraag=', async () => {
      await render('/beheer/toegangsaanvragen/d1?aanvraag=m1');

      expect(text($('#panel-title'))).toBe('Daan Smit');
      expect(url()).toContain('/beheer/toegangsaanvragen/d1');
    });

    it('does not say a request is missing while the list is loading', async () => {
      await render();
      expect($('#request-not-found')).toBeNull();
    });

    it('opens on the status the request has, so its row is in the list', async () => {
      await render('/beheer/toegangsaanvragen/a1');

      expect(button('Goedgekeurd').getAttribute('aria-pressed')).toBe('true');
      expect(rows().some((row) => text(row).includes('Lotte Jansen'))).toBe(true);
      expect(text($('#panel-title'))).toBe('Lotte Jansen');
      expect(
        rows().find((row) => row.querySelector('a')!.getAttribute('aria-current') === 'true'),
      ).toBeTruthy();
    });

    it('leaves the status alone when another request is opened afterwards', async () => {
      await render('/beheer/toegangsaanvragen/a1');
      expect(button('Goedgekeurd').getAttribute('aria-pressed')).toBe('true');

      await click(button('Openstaand'));
      await open('d1');

      expect(button('Openstaand').getAttribute('aria-pressed')).toBe('true');
    });

    it('keeps the page, and the filters in it, when another request is opened', async () => {
      await render();
      await type('input[type="search"]', 'mila');
      const list = $('.list');

      await open('m1');

      expect($('.list')).toBe(list);
      expect(($('input[type="search"]') as HTMLInputElement).value).toBe('mila');
      expect(url()).toBe('/beheer/toegangsaanvragen/m1');
    });

    it('sends an older link with the request in the query to its own address', async () => {
      await render('/beheer/toegangsaanvragen/m2');

      expect(url()).toBe('/beheer/toegangsaanvragen/m2');
      expect(text($('#panel-title'))).toBe('Mila Koster');
    });

    it('is not indexed', async () => {
      await render('/beheer/toegangsaanvragen/m2');
      expect(TestBed.inject(Meta).getTag('name="robots"')?.content).toBe('noindex');
    });
  });

  describe('copying the link to a request', () => {
    const copy = () =>
      Array.from(page.querySelectorAll<HTMLButtonElement>('.panel__copy')).find((el) =>
        text(el).startsWith('Link kopiëren'),
      )!;

    const provideClipboard = (writeText: () => Promise<void>) =>
      Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true });
    afterEach(() => Reflect.deleteProperty(navigator, 'clipboard'));

    it('puts the whole address of the open request on the clipboard and says so', async () => {
      const writeText = vi.fn().mockResolvedValue(undefined);
      provideClipboard(writeText);
      await render('/beheer/toegangsaanvragen/m2');

      await click(copy());

      expect(writeText).toHaveBeenCalledOnce();
      expect(writeText.mock.calls[0][0]).toMatch(
        /^https?:\/\/[^/]+\/beheer\/toegangsaanvragen\/m2$/,
      );
      expect(text($('.panel__copied'))).toBe('Link gekopieerd');
      expect($('.panel__copied')!.getAttribute('role')).toBe('status');

      await open('m1');
      expect(text($('.panel__copied'))).toBe('');

      // Back at the first request, the earlier copy is not claimed again: the clipboard may have changed since.
      await open('m2');
      expect(text($('.panel__copied'))).toBe('');
      expect(copy().querySelector('app-icon')!.innerHTML).not.toContain('M20 6L9 17l-5-5');
    });

    it('tells the manager to copy the address from the address bar when copying is refused', async () => {
      const writeText = vi.fn().mockRejectedValue(new Error('denied'));
      provideClipboard(writeText);
      await render('/beheer/toegangsaanvragen/m2');

      await click(copy());

      expect(text($('.panel__copied'))).toContain('Kopiëren lukte niet');
    });
  });

  it('shows the details, and who else has access in the same period', async () => {
    await render('/beheer/toegangsaanvragen/m2');
    const panel = text($('app-access-request-panel'));

    expect(text($('.decision__outcome legend'))).toBe('Besluit');
    expect(panel).toContain('Sloten · alle vier');
    expect(panel).toContain('Winterkamp welpen.');
    expect(panel).toContain('Ook toegang in deze periode');
    expect(panel).toContain('Wouter Bos');
  });

  it('warns on a request that overlaps a rented period, in the list and in the details', async () => {
    const reserved = [
      {
        start: '2026-12-28T06:00:00.000Z',
        end: '2026-12-28T17:00:00.000Z',
        bookingIds: ['b-1'],
      },
    ];
    await render('/beheer/toegangsaanvragen/m2', {
      configure: (fake) => {
        const all = fake.stored;
        fake.replace(
          all.map((request) =>
            request.id === 'm2' ? { ...request, reservedPeriods: reserved } : request,
          ),
        );
      },
    });

    const warned = rows().filter((row) => text(row).includes('Clubhuis verhuurd'));
    expect(warned).toHaveLength(1);
    expect(text(warned[0])).toContain('Mila Koster');

    const panel = text($('app-access-request-panel .reserved'));
    expect(panel).toContain('Let op: het clubhuis is in deze periode verhuurd');
    expect(panel).toContain('Er is niets gewijzigd');
    expect($$('app-access-request-panel .reserved__list li')).toHaveLength(1);
  });

  describe('the reservations behind a rented period', () => {
    const withReserved = (service: FakeAccessRequestService) =>
      service.replace(
        service.stored.map((request) =>
          request.id === 'm2'
            ? {
                ...request,
                reservedPeriods: [
                  {
                    start: '2026-12-28T06:00:00.000Z',
                    end: '2026-12-28T17:00:00.000Z',
                    bookingIds: ['b-1', 'b-2'],
                  },
                ],
              }
            : request,
        ),
      );

    it('link to each reservation for someone who manages reservations', async () => {
      await render('/beheer/toegangsaanvragen/m2', {
        configure: withReserved,
        session: { ...managerSession, permissions: ['access-requests.manage', 'bookings.manage'] },
      });

      const links = $$('app-access-request-panel .reserved__list a');
      expect(links.map((link) => link.getAttribute('href'))).toEqual([
        '/beheer/reserveringen/b-1',
        '/beheer/reserveringen/b-2',
      ]);
      expect(links.map((link) => text(link))).toEqual([
        'Reservering bekijken 1',
        'Reservering bekijken 2',
      ]);
    });

    it('name the period without a link for someone who may not', async () => {
      await render('/beheer/toegangsaanvragen/m2', { configure: withReserved });

      expect(text($('app-access-request-panel .reserved__list'))).toContain('28');
      expect($$('app-access-request-panel .reserved__list a')).toHaveLength(0);
    });
  });

  it('says when the rented periods could not be checked, instead of showing no warning', async () => {
    await render('/beheer/toegangsaanvragen/m2', {
      configure: (fake) => {
        fake.replace(
          fake.stored.map((request) =>
            request.id === 'm2'
              ? { ...request, reservedPeriodsUnavailable: true as const }
              : request,
          ),
        );
      },
    });

    expect(text($('app-access-request-panel .reserved-unavailable'))).toContain('niet');
    expect($('app-access-request-panel .reserved')).toBeNull();
    expect($('[app-access-request-row] .row__reserved')).toBeNull();
  });

  it('shows no warning on a request without rented periods, and keeps the decision form', async () => {
    await render('/beheer/toegangsaanvragen/m2');

    expect($('[app-access-request-row] .row__reserved')).toBeNull();
    expect($('app-access-request-panel .reserved')).toBeNull();
    expect($('app-access-decision-form')).toBeTruthy();
  });

  it('needs a choice before it saves', async () => {
    await render('/beheer/toegangsaanvragen/d1');
    await submit();

    expect(text($('[role="alert"]'))).toContain(
      'Kies eerst of je de aanvraag goedkeurt of afwijst.',
    );
    expect($('.toast')).toBeNull();
  });

  it('needs an explanation for a rejection, but not for an approval', async () => {
    await render('/beheer/toegangsaanvragen/d1');
    await click(button('Afwijzen'));
    expect(text($('label[for="decision-comment"]'))).toContain('(verplicht)');
    await submit();

    expect(text($('[role="alert"]'))).toContain('Geef een toelichting bij een afwijzing.');
    expect($('#decision-comment')!.getAttribute('aria-invalid')).toBe('true');
    expect($('.toast')).toBeNull();

    await type('#decision-comment', 'Het magazijn is dan dicht.');
    expect($('[role="alert"]')).toBeNull();

    await click(button('Goedkeuren'));
    await type('#decision-comment', '');
    expect(text($('label[for="decision-comment"]'))).toContain('(optioneel)');
    await submit();
    expect($('.toast')).toBeTruthy();
  });

  it('rejects a whole series at once and can take it back', async () => {
    await render('/beheer/toegangsaanvragen/m2');
    await click(button('Afwijzen'));

    const series = $<HTMLInputElement>('.series input[type="checkbox"]')!;
    expect(text($('.series'))).toContain('Ook de 2 andere openstaande aanvragen van Mila afwijzen');
    expect(text($('button[type="submit"]'))).toBe('Afwijzen en opslaan');
    series.click();
    await settle(harness);
    expect(text($('button[type="submit"]'))).toBe('Afwijzen (3) en opslaan');

    await type('#decision-comment', 'Het hele weekend is verhuurd.');
    await submit();

    expect(text($('.toast'))).toContain('3 aanvragen van Mila Koster afgewezen.');
    // One mail per request, and the page only says so because every answer said it was sent.
    expect(service.notifies).toEqual([true, true, true]);
    expect(text($('.toast'))).toContain('E-mail verstuurd naar Mila.');
    expect(text($('.toast'))).toContain('haal je met ongedaan maken niet terug');
    expect(text($('app-access-request-panel'))).toContain('e-mail verstuurd');
    expect(service.calls).toEqual(['list', 'decide:m2', 'decide:m1', 'decide:m3']);
    expect(tabCount('Openstaand')).toBe('3');
    expect(tabCount('Afgewezen')).toBe('4');
    expect(text($('app-access-request-panel'))).toContain('Afgewezen door Jan Jansen');
    expect(text($('app-access-request-panel'))).toContain('Het hele weekend is verhuurd.');

    // "Ongedaan maken" opens the form with the opposite decision for the whole series: nothing is sent yet.
    await click(button('Ongedaan maken'));
    expect(service.calls).toHaveLength(4);
    expect($('.toast')).toBeNull();
    expect(text($('.series'))).toContain('Ook de 2 andere aanvragen van Mila goedkeuren');
    expect(button('Goedkeuren').getAttribute('aria-pressed')).toBe('true');
    expect(text($('button[type="submit"]'))).toBe('Goedkeuren (3) en opslaan');

    await submit();
    expect(service.calls.slice(4)).toEqual(['decide:m2', 'decide:m1', 'decide:m3']);
    expect(text($('.toast'))).toContain('3 aanvragen van Mila Koster goedgekeurd.');
    expect(tabCount('Openstaand')).toBe('3');
    expect(tabCount('Goedgekeurd')).toBe('6');
    expect(tabCount('Afgewezen')).toBe('1');
    expect(url()).toContain('/beheer/toegangsaanvragen/m2');
  });

  it('offers the e-mail, ticked, and says what happens', async () => {
    await render('/beheer/toegangsaanvragen/d1');
    const box = $<HTMLInputElement>('.mail input')!;

    expect(box.disabled).toBe(false);
    expect(box.checked).toBe(true);
    expect(text($(`#${box.getAttribute('aria-describedby')}`))).toContain(
      'Daan krijgt direct een e-mail.',
    );
    expect(text($('#decision-comment-hint'))).toContain('De aanvrager krijgt dit in de e-mail.');

    await click(button('Goedkeuren'));
    await submit();
    expect(service.notifies).toEqual([true]);
    expect(text($('.toast'))).toContain('Aanvraag van Daan Smit goedgekeurd.');
    expect(text($('.toast'))).toContain('E-mail verstuurd naar Daan.');
    expect(text($('app-access-request-panel'))).toContain(
      'Goedgekeurd door Jan Jansen · e-mail verstuurd',
    );
  });

  it('sends no e-mail when the box is turned off, and says the manager has to tell them', async () => {
    await render('/beheer/toegangsaanvragen/d1');
    const box = $<HTMLInputElement>('.mail input')!;

    box.click();
    await settle(harness);
    expect(box.checked).toBe(false);
    expect(text($(`#${box.getAttribute('aria-describedby')}`))).toBe(
      'Er wordt geen e-mail verstuurd. Laat Daan het besluit zelf weten.',
    );
    expect(text($('#decision-comment-hint'))).toContain('De aanvrager ziet dit niet vanzelf');

    await click(button('Goedkeuren'));
    await submit();
    expect(service.notifies).toEqual([false]);
    expect(text($('.toast'))).toContain(
      'Er is geen e-mail verstuurd: laat Daan het besluit zelf weten.',
    );
    expect(text($('.toast'))).not.toContain('haal je');
    expect(text($('app-access-request-panel'))).not.toContain('e-mail verstuurd');
  });

  it('shows that the unchanged decision was already mailed when the box is turned off', async () => {
    await render('/beheer/toegangsaanvragen/a1');
    await click(button('Besluit herzien'));
    await click($<HTMLInputElement>('.mail input')!);
    await submit();

    expect(service.notifies).toEqual([false]);
    expect(text($('.toast'))).toContain('E-mail was al verstuurd naar Lotte.');
    expect(text($('.toast'))).not.toContain('het besluit zelf weten');
  });

  it('says when the e-mail could not be sent, because the decision is saved all the same', async () => {
    await render('/beheer/toegangsaanvragen/d1');
    service.failMail('d1');

    await click(button('Goedkeuren'));
    await submit();

    expect(text($('.toast'))).toContain('Aanvraag van Daan Smit goedgekeurd.');
    expect(text($('.toast'))).toContain(
      'De e-mail kon niet worden verstuurd: laat Daan het besluit zelf weten.',
    );
    expect(text($('.toast'))).not.toContain('E-mail verstuurd naar');
    expect(text($('app-access-request-panel'))).not.toContain('e-mail verstuurd');
  });

  it('says how many e-mails of a series went out when some did not', async () => {
    await render('/beheer/toegangsaanvragen/m2');
    service.failMail('m1');

    await click(button('Goedkeuren'));
    $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
    await settle(harness);
    expect(text($('#decision-mail-note'))).toBe(
      'Mila krijgt per aanvraag een e-mail: 3 in totaal.',
    );
    await submit();

    expect(text($('.toast'))).toContain('3 aanvragen van Mila Koster goedgekeurd.');
    expect(text($('.toast'))).toContain(
      'Niet alle e-mails konden worden verstuurd (2 van 3): laat Mila het besluit zelf weten.',
    );
  });

  it('mails the other way round only when asked: the box follows whether the decision was mailed', async () => {
    await render('/beheer/toegangsaanvragen/a1');
    await click(button('Besluit herzien'));
    await click(button('Afwijzen'));
    await type('#decision-comment', 'Toch niet.');
    await submit();
    expect(service.notifies).toEqual([true]);

    await click(button('Ongedaan maken'));

    // The rejection was mailed, so taking it back is mailed too, until the manager turns it off.
    const box = $<HTMLInputElement>('.mail input')!;
    expect(box.checked).toBe(true);
    box.click();
    await settle(harness);
    await submit();
    expect(service.notifies).toEqual([true, false]);
    expect(text($('.toast'))).toContain(
      'Er is geen e-mail verstuurd: laat Lotte het besluit zelf weten.',
    );
  });

  it('asks nothing about a name it does not have', async () => {
    await render('/beheer/toegangsaanvragen/d3');

    expect(text($('#panel-title'))).toBe('materiaalmeester@scpp.nl');
    expect(text($('app-access-request-panel'))).toContain(
      'Bij dit e-mailadres is geen naam gevonden.',
    );
    expect(text($('.mail .check--plain'))).toBe(
      'Stuur de aanvrager een e-mail met het besluit en de toelichting',
    );
  });

  it('shows a decided request as a record, and lets the decision be reconsidered', async () => {
    await render('/beheer/toegangsaanvragen/a1');
    const panel = () => text($('app-access-request-panel'));

    expect(panel()).toContain('Goedgekeurd door Karin Willems');
    expect(panel()).toContain('Akkoord. Wil je na afloop de verwarming terugzetten');
    expect(panel()).toContain('Ingediend via het formulier');
    expect($('form')).toBeNull();

    await click(button('Besluit herzien'));
    expect(panel()).toContain('Besluit herzien');
    expect($<HTMLTextAreaElement>('#decision-comment')!.value).toContain('Akkoord.');
    expect(button('Goedkeuren').getAttribute('aria-pressed')).toBe('true');

    await click(button('Annuleren'));
    expect($('form')).toBeNull();

    await click(button('Besluit herzien'));
    await click(button('Afwijzen'));
    await type('#decision-comment', 'De vergadering is verplaatst.');
    await submit();
    expect(panel()).toContain('Afgewezen door Jan Jansen');
    expect(panel()).toContain('Herzien naar afgewezen door Jan Jansen');
  });

  it('says that the access policy approved a request, which a manager can revise like any decision', async () => {
    await render('/beheer/toegangsaanvragen/a1', {
      configure: (service) =>
        service.replace(
          service.stored.map((request) =>
            request.id === 'a1'
              ? {
                  ...request,
                  automatic: true as const,
                  decidedBy: 'Toegangsbeleid',
                  comment: '',
                  history: request.history.map((entry) =>
                    entry.event === 'approved'
                      ? { ...entry, by: 'Toegangsbeleid', automatic: true as const }
                      : entry,
                  ),
                }
              : request,
          ),
        ),
    });
    const panel = () => text($('app-access-request-panel'));

    expect(text($('.record__title'))).toBe('Automatisch goedgekeurd volgens het toegangsbeleid');
    expect(panel()).toContain(
      'Automatisch goedgekeurd volgens het toegangsbeleid · e-mail verstuurd',
    );
    expect(panel()).not.toContain('door Toegangsbeleid');

    await click(button('Besluit herzien'));
    await click(button('Afwijzen'));
    await type('#decision-comment', 'Het gebouw is toch verhuurd.');
    await submit();
    expect(text($('.record__title'))).toBe('Afgewezen door Jan Jansen');
    expect(panel()).toContain('Automatisch goedgekeurd volgens het toegangsbeleid');
    expect(panel()).toContain('Herzien naar afgewezen door Jan Jansen');
  });

  it('says so when a decision came without explanation', async () => {
    await render('/beheer/toegangsaanvragen/a3');
    expect(text($('app-access-request-panel'))).toContain('Geen toelichting gegeven.');
  });

  it('continues with the next open request', async () => {
    await render('/beheer/toegangsaanvragen/x1');
    await click(button('Volgende openstaande'));

    expect(url()).toContain('/beheer/toegangsaanvragen/d1');
    expect(text($('#panel-title'))).toBe('Daan Smit');
  });

  it('leaves the details with the back link, for the one-screen layout', async () => {
    await render('/beheer/toegangsaanvragen/d1');
    expect($('.page')!.classList).toContain('page--detail');

    await click($<HTMLAnchorElement>('.back-link')!);
    expect(url()).toBe('/beheer/toegangsaanvragen');
    expect($('.page')!.classList).not.toContain('page--detail');
  });
  it('shows the locks and overlaps of every request a series decision includes', async () => {
    // m1 itself overlaps nobody, but m2 in the same series overlaps Wouter Bos.
    await render('/beheer/toegangsaanvragen/m1');
    expect(text($('app-access-request-panel .overlaps'))).toBe('');

    const series = text($('.siblings'));
    expect(series).toContain('Alle sloten');
    expect(series).toContain('Ook toegang: Wouter Bos');
    expect(series).toContain('Voordeur kleine gebouw, Magazijn buitendeur');
  });

  describe('the other requests of a series', () => {
    const card = () => $('app-access-request-panel .siblings')!;
    const box = () => $<HTMLInputElement>('.series input[type="checkbox"]')!;
    const overlaps = () => $$('.siblings__overlap').map(text);

    it('are listed beside the form, with the overlap of each, before the series is approved', async () => {
      await render('/beheer/toegangsaanvragen/m1');

      expect(text(card().querySelector('h2'))).toBe('Nog 2 openstaande aanvragen van Mila');
      expect(card().querySelectorAll('li')).toHaveLength(2);
      expect(overlaps()).toHaveLength(1);
      expect(overlaps()[0]).toContain('Ook toegang: Wouter Bos');
      expect(text($('.series'))).toBe('Ook de 2 andere openstaande aanvragen van Mila toepassen');
      // The form holds the box only: the requests are not listed a second time.
      expect($('app-access-decision-form ul')).toBeNull();
    });

    it('show their overlap again when a rejection of the series is taken back', async () => {
      await render('/beheer/toegangsaanvragen/m1');
      await click(button('Afwijzen'));
      await click(box());
      await type('#decision-comment', 'Dicht.');
      await submit();
      expect($('.siblings')).toBeNull();

      await click(button('Ongedaan maken'));

      expect(box().checked).toBe(true);
      expect(text(card().querySelector('h2'))).toBe('Nog 2 andere aanvragen van Mila');
      expect(card().querySelectorAll('li')).toHaveLength(2);
      expect(overlaps()).toHaveLength(1);
      expect(overlaps()[0]).toContain('Ook toegang: Wouter Bos');
      expect(text($('.series'))).toBe('Ook de 2 andere aanvragen van Mila goedkeuren');
    });

    const statusOf = (id: string) => service.stored.find((request) => request.id === id)!.status;

    it('stay listed, with their overlaps, beside a request that was just decided on its own', async () => {
      await render('/beheer/toegangsaanvragen/m1');
      await click(button('Goedkeuren'));
      await submit();

      expect($('form')).toBeNull();
      expect($('.series')).toBeNull();
      expect(text(card().querySelector('h2'))).toBe('Nog 2 openstaande aanvragen van Mila');
      expect(card().querySelectorAll('li')).toHaveLength(2);
      expect(overlaps()).toHaveLength(1);
      expect(overlaps()[0]).toContain('Ook toegang: Wouter Bos');
      expect([statusOf('m2'), statusOf('m3')]).toEqual(['pending', 'pending']);
    });

    it('are not offered again when that decision is reconsidered, and are left as they are', async () => {
      await render('/beheer/toegangsaanvragen/m1');
      await click(button('Goedkeuren'));
      await submit();

      await click(button('Besluit herzien'));
      expect($('.siblings')).toBeNull();
      expect($('.series')).toBeNull();
      await click(button('Annuleren'));
      expect(card().querySelectorAll('li')).toHaveLength(2);

      await click(button('Besluit herzien'));
      await click(button('Afwijzen'));
      await type('#decision-comment', 'Toch niet.');
      await submit();

      expect(statusOf('m1')).toBe('rejected');
      expect([statusOf('m2'), statusOf('m3')]).toEqual(['pending', 'pending']);
      expect(card().querySelectorAll('li')).toHaveLength(2);
    });

    it('are not listed beside a decided request of someone with nothing else open', async () => {
      await render('/beheer/toegangsaanvragen/a1');
      expect($('.siblings')).toBeNull();
      expect($('.series')).toBeNull();
    });
  });

  it('no longer says it shows example data', async () => {
    await render('/beheer/toegangsaanvragen/d1');
    expect(text(page)).not.toContain('Voorbeeldgegevens');
    expect($('.notice')).toBeNull();
  });

  it('goes back in history to the list it came from, so Back does not reopen the details', async () => {
    await render();
    const location = TestBed.inject(Location);
    const back = vi.spyOn(location, 'back');

    await click(rows()[0].querySelector('a')!);
    expect(url()).toContain('/beheer/toegangsaanvragen/d1');
    await click($<HTMLAnchorElement>('.back-link')!);

    expect(back).toHaveBeenCalledTimes(1);
  });

  it('keeps the list mark when switching requests, and not for a direct link', async () => {
    await render('/beheer/toegangsaanvragen/d1');
    const location = TestBed.inject(Location);
    const back = vi.spyOn(location, 'back');

    // Switching rows replaces this directly opened entry; it must not claim to come from the list.
    await click(rows()[1].querySelector('a')!);
    expect(url()).toContain('/beheer/toegangsaanvragen/d2');
    await click($<HTMLAnchorElement>('.back-link')!);

    expect(back).not.toHaveBeenCalled();
    expect(url()).toBe('/beheer/toegangsaanvragen');
  });
  describe('the list as a table', () => {
    it('names its columns and rows for screen readers, also where the rows are shown as cards', async () => {
      await render();

      expect($('table')!.getAttribute('role')).toBe('table');
      expect($$('th[role="columnheader"]').map(text)).toEqual([
        'Aanvrager',
        'Periode',
        'Sloten',
        'Categorie en reden',
        'Let op',
      ]);
      expect(rows().every((row) => row.getAttribute('role') === 'row')).toBe(true);
      expect(rows()[0].querySelectorAll('td[role="cell"]')).toHaveLength(5);
      // One link per row, so one tab stop.
      expect(rows()[0].querySelectorAll('a, button')).toHaveLength(1);
    });

    it('shows the status only in the tab that holds all of them', async () => {
      await render();
      expect($$('app-access-status-badge')).toHaveLength(0);

      await click(button('Alle'));
      expect(rows()).toHaveLength(10);
      expect($$('app-access-status-badge')).toHaveLength(10);
    });
  });

  describe('the arrows to the previous and next request', () => {
    const position = () => text($('.pager__position'));
    const previous = () => $('.pager__previous')!;
    const next = () => $('.pager__next')!;
    const href = (element: HTMLElement) => element.getAttribute('href');

    it('count the open tab in the order of the list, with a disabled arrow at each end', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      expect(position()).toBe('1 van 6 openstaand');
      expect(previous().getAttribute('aria-disabled')).toBe('true');
      expect(href(previous())).toBeNull();
      expect(href(next())).toBe('/beheer/toegangsaanvragen/d2');
      expect(next().getAttribute('aria-label')).toBe('Volgende aanvraag');

      await click(next());
      expect(position()).toBe('2 van 6 openstaand');
      expect(href(previous())).toBe('/beheer/toegangsaanvragen/d1');
      expect(document.activeElement).toBe($('#panel-title'));

      await open('m3');
      expect(position()).toBe('6 van 6 openstaand');
      expect(next().getAttribute('aria-disabled')).toBe('true');
      expect(href(previous())).toBe('/beheer/toegangsaanvragen/m2');
    });

    it('follow the search and the lock filter', async () => {
      await render();
      await type('input[type="search"]', 'winterkamp');
      await click(rows()[0].querySelector('a')!);
      expect(position()).toBe('1 van 3 openstaand');
      expect(href(next())).toBe('/beheer/toegangsaanvragen/m2');

      await back();
      await type('input[type="search"]', '');
      const select = $<HTMLSelectElement>('.search__lock select')!;
      select.value = 'Voordeur grote gebouw';
      select.dispatchEvent(new Event('change'));
      await settle(harness);
      await click(rows()[0].querySelector('a')!);
      expect(position()).toBe('1 van 4 openstaand');
      expect(href(next())).toBe('/beheer/toegangsaanvragen/m1');
    });

    it('say nothing of a status in the tab with all of them', async () => {
      await render();
      await click(button('Alle'));
      await click(rows()[0].querySelector('a')!);

      expect(position()).toBe('1 van 10');
    });

    it('are gone once a decision moves the request out of the tab', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await click(button('Goedkeuren'));
      await submit();

      expect($('app-item-pager')).toBeNull();
    });

    it('replace the address, so Back still returns to the list', async () => {
      await render();
      await click(rows()[0].querySelector('a')!);
      const replace = vi.spyOn(TestBed.inject(Location), 'replaceState');

      await click(next());
      await click(next());
      expect(url()).toContain('/beheer/toegangsaanvragen/d3');
      expect(replace).toHaveBeenCalledTimes(2);

      await back();
      expect(url()).toBe('/beheer/toegangsaanvragen');
    });
  });

  describe('your own requests', () => {
    /** Earlier than every example, so it is the first open request. */
    const ownRequest = (patch: Partial<AccessRequest> = {}): AccessRequest => ({
      id: 'own1',
      revision: 'own1-r1',
      name: 'Jan Jansen',
      email: 'jan@scpp.nl',
      locks: ['Voordeur grote gebouw'],
      start: '2000-01-01T10:00:00.000Z',
      end: '2000-01-01T11:00:00.000Z',
      submittedAt: '1999-12-31T10:00:00.000Z',
      reason: 'Opbouw van het bestuursweekend.',
      status: 'pending',
      history: [{ event: 'submitted', at: '1999-12-31T10:00:00.000Z', revised: false }],
      ...patch,
    });
    const withOwn =
      (...own: AccessRequest[]) =>
      (fake: FakeAccessRequestService) =>
        fake.replace([...fake.stored, ...own]);

    it('marks the request and gives nobody a form to decide it', async () => {
      await render('/beheer/toegangsaanvragen/own1', { configure: withOwn(ownRequest()) });

      expect(text(rows()[0])).toContain('Eigen aanvraag');
      expect(text(rows()[1])).not.toContain('Eigen aanvraag');
      const panel = text($('app-access-request-panel'));
      expect(panel).toContain(
        'Dit is je eigen aanvraag. Een ander bestuurslid moet hierover beslissen.',
      );
      expect($('form')).toBeNull();
      expect(panel).not.toContain('Besluit herzien');
    });

    it('does not let a decided request of your own be reconsidered either', async () => {
      const decided = ownRequest({
        id: 'own2',
        status: 'approved',
        decidedBy: 'Karin Willems',
        decidedAt: '1999-12-31T12:00:00.000Z',
        comment: '',
        notified: false,
      });
      await render('/beheer/toegangsaanvragen/own2', { configure: withOwn(decided) });
      const panel = text($('app-access-request-panel'));

      expect(panel).toContain('Dit is je eigen aanvraag.');
      expect(panel).toContain('Goedgekeurd door Karin Willems');
      expect(panel).not.toContain('Besluit herzien');
      expect($('form')).toBeNull();
    });

    it('lists nothing beside a decided request of your own, also with another one still open', async () => {
      const decided = ownRequest({
        id: 'own2',
        status: 'approved',
        decidedBy: 'Karin Willems',
        decidedAt: '1999-12-31T12:00:00.000Z',
        comment: '',
        notified: false,
      });
      await render('/beheer/toegangsaanvragen/own2', {
        configure: withOwn(ownRequest(), decided),
      });

      expect($('.record')).not.toBeNull();
      expect($('.siblings')).toBeNull();
    });

    it('skips it when continuing with the next open request', async () => {
      await render('/beheer/toegangsaanvragen/x1', { configure: withOwn(ownRequest()) });
      await click(button('Volgende openstaande'));

      expect(url()).toContain('/beheer/toegangsaanvragen/d1');
    });
  });

  describe('without the permission, or without the API', () => {
    it('refuses someone who may not manage requests, without asking the API', async () => {
      await render('/beheer/toegangsaanvragen', { session: testSession });

      expect(text($('h1'))).toBe('Toegangsaanvragen');
      expect(text($('.state'))).toContain('Je mag geen toegangsaanvragen beheren');
      expect(text($('.state'))).toContain('jan@scpp.nl');
      expect(service.calls).toEqual([]);
      expect($('.tabs')).toBeNull();
      expect(rows()).toHaveLength(0);
    });

    it('shows the same when the API refuses the list', async () => {
      await render('/beheer/toegangsaanvragen', {
        configure: (fake) => fake.fail('list', new ForbiddenError()),
      });

      expect(text($('.state'))).toContain('Je mag geen toegangsaanvragen beheren');
      expect($('.tabs')).toBeNull();
    });

    it('says the list could not be loaded, quotes the trace id and tries again', async () => {
      await render('/beheer/toegangsaanvragen', {
        configure: (fake) => fake.fail('list', new UnavailableError('4bf6a1c2')),
      });

      expect(text($('.state'))).toContain('De aanvragen konden niet worden geladen');
      expect(text($('.state'))).toContain('geef dan deze code door');
      expect(text($('.state__code'))).toBe('Code: 4bf6a1c2');
      expect($('.tabs')).toBeNull();
      expect($('input[type="search"]')).toBeNull();

      await click(button('Opnieuw proberen'));
      expect($('.state')).toBeNull();
      expect(rows()).toHaveLength(6);
      expect($('.tabs')).toBeTruthy();
    });

    it('does not ask for a code it does not have', async () => {
      await render('/beheer/toegangsaanvragen', {
        configure: (fake) => fake.fail('list', new UnavailableError(null)),
      });

      expect(text($('.state'))).toContain('De aanvragen konden niet worden geladen');
      expect(text($('.state'))).not.toContain('code');
      expect($('.state__code')).toBeNull();
    });
  });

  describe('when saving a decision goes wrong', () => {
    const decideD1 = async () => {
      await click(button('Goedkeuren'));
      await submit();
    };

    it('refreshes the list and says so when somebody else decided first', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.fail('decide:d1', new ConflictError(), () =>
            fake.replace(
              fake.stored.map((request) =>
                request.id === 'd1'
                  ? {
                      ...request,
                      status: 'approved',
                      decidedBy: 'Karin Willems',
                      decidedAt: '2026-11-20T10:00:00.000Z',
                      comment: '',
                      notified: false,
                    }
                  : request,
              ),
            ),
          ),
      });
      await decideD1();

      expect(text($('.alert'))).toBe(
        'Deze aanvraag is net door iemand anders gewijzigd. De lijst is bijgewerkt: bekijk de aanvraag en neem zo nodig opnieuw een besluit.',
      );
      expect(tabCount('Openstaand')).toBe('5');
      expect(text($('app-access-request-panel'))).toContain('Goedgekeurd door Karin Willems');
      expect($('form')).toBeNull();
      expect($('.toast')).toBeNull();
    });

    it('refreshes the list and says so when the request is gone', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.fail('decide:d1', new NotFoundError(), () =>
            fake.replace(fake.stored.filter((request) => request.id !== 'd1')),
          ),
      });
      await decideD1();

      expect(text($('.alert'))).toBe('Deze aanvraag bestaat niet meer. De lijst is bijgewerkt.');
      expect(rows()).toHaveLength(5);
      expect($('.detail__empty')).toBeTruthy();
    });

    it('keeps the form and nothing saved when the API is down, and saves on a second try', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) => fake.fail('decide:d1', new UnavailableError('t1')),
      });
      await decideD1();

      expect(text($('.decision__alert'))).toBe(
        'Het opslaan kon niet worden bevestigd. Controleer de aanvraag in de lijst en probeer het daarna nog eens.',
      );
      expect($('form')).toBeTruthy();
      expect($('.toast')).toBeNull();
      expect(tabCount('Openstaand')).toBe('6');

      await submit();
      expect($('.toast')).toBeTruthy();
      expect(tabCount('Openstaand')).toBe('5');
    });

    it('offers to sign in again in a new tab when the session has ended', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) => fake.fail('decide:d1', new SessionExpiredError()),
      });
      await decideD1();

      expect(text($('.decision__alert'))).toContain('Je bent niet meer ingelogd');
      const link = $<HTMLAnchorElement>('.decision__alert a')!;
      expect(link.getAttribute('href')).toBe(
        'https://auth.example.nl/auth/google?return=%2Fbeheer%2Ftoegangsaanvragen',
      );
      expect(link.getAttribute('target')).toBe('_blank');
      expect($('form')).toBeTruthy();
    });

    it('says so when the API refuses the decision', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) => fake.fail('decide:d1', new ForbiddenError()),
      });
      await decideD1();

      expect(text($('.decision__alert'))).toContain('Je mag dit besluit niet nemen.');
      expect($('form')).toBeTruthy();
    });

    it('reports a series that was only partly saved, with a link to the one that was not', async () => {
      await render('/beheer/toegangsaanvragen/m2', {
        configure: (fake) => fake.fail('decide:m3', new UnavailableError(null)),
      });
      await click(button('Afwijzen'));
      $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
      await settle(harness);
      await type('#decision-comment', 'Het hele weekend is verhuurd.');
      await submit();

      const toast = $('.toast')!;
      expect(toast.classList).toContain('toast--partial');
      expect(text(toast)).toContain('2 van 3 aanvragen van Mila Koster afgewezen.');
      expect(text(toast)).toContain('Niet opgeslagen:');
      expect(toast.querySelector('a')!.getAttribute('href')).toContain(
        '/beheer/toegangsaanvragen/m3',
      );
      expect(tabCount('Openstaand')).toBe('4');
      expect(tabCount('Afgewezen')).toBe('3');

      // What was saved can still be taken back, and only that.
      await click(button('Ongedaan maken'));
      expect(text($('.series'))).toContain('Ook de andere aanvraag van Mila goedkeuren');
      await submit();
      expect(service.calls.slice(-2)).toEqual(['decide:m2', 'decide:m1']);
      expect(tabCount('Goedgekeurd')).toBe('5');
      expect(tabCount('Afgewezen')).toBe('1');
    });

    it('refuses a decision based on a screen that a colleague has changed since, and shows what changed', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      // Another manager rejects the request while this one has it open.
      service.replace(
        service.stored.map((request) =>
          request.id === 'd1'
            ? {
                ...request,
                status: 'rejected',
                decidedBy: 'Karin Willems',
                decidedAt: '2026-11-20T10:00:00.000Z',
                comment: 'Dicht.',
                notified: false,
              }
            : request,
        ),
      );
      await decideD1();

      expect(text($('.alert'))).toContain('Deze aanvraag is net door iemand anders gewijzigd.');
      expect(service.stored.find((request) => request.id === 'd1')?.status).toBe('rejected');
      expect(text($('app-access-request-panel'))).toContain('Afgewezen door Karin Willems');
      expect($('form')).toBeNull();
      expect($('.toast')).toBeNull();
    });

    it('closes a stale reconsideration and shows the decision it conflicted with', async () => {
      await render('/beheer/toegangsaanvragen/a1');
      await click(button('Besluit herzien'));
      await type('#decision-comment', 'Mijn oude besluit.');
      service.replace(
        service.stored.map((request) =>
          request.id === 'a1'
            ? { ...request, status: 'rejected', comment: 'Een ander besluit.' }
            : request,
        ),
      );

      await submit();

      expect($('form')).toBeNull();
      expect(text($('app-access-request-panel'))).toContain('Een ander besluit.');
      await click(button('Besluit herzien'));
      expect($<HTMLTextAreaElement>('#decision-comment')!.value).toBe('Een ander besluit.');
    });

    it('does not claim the list is up to date when it could not be read again, and waits for a retry', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      service.replace(
        service.stored.map((request) =>
          request.id === 'd1' ? { ...request, reason: 'Anders dan eerst.' } : request,
        ),
      );
      service.fail('list', new UnavailableError(null));
      await decideD1();

      expect($('.alert:not(#list-stale)')).toBeNull();
      expect(text($('#list-stale'))).toContain('De lijst kon niet worden bijgewerkt');
      expect(text(page)).not.toContain('De lijst is bijgewerkt');
      // The form stays but cannot save against the old snapshot.
      expect($('form')).toBeTruthy();
      expect($('button[type="submit"]')!.getAttribute('aria-disabled')).toBe('true');
      expect(text($('form'))).toContain('Werk eerst de lijst bij');
      const callsBefore = service.calls.length;
      await submit();
      expect(service.calls).toHaveLength(callsBefore);

      await click(button('Lijst bijwerken'));
      expect($('#list-stale')).toBeNull();
      expect(text($('app-access-request-panel'))).toContain('Anders dan eerst.');
      expect($('button[type="submit"]')!.getAttribute('aria-disabled')).toBe('false');
    });

    it.each([false, true])(
      'keeps a removed member out of the retry links (refresh fails: %s)',
      async (refreshFails) => {
        await render('/beheer/toegangsaanvragen/m2', {
          configure: (fake) =>
            fake.fail('decide:m3', new NotFoundError(), () =>
              fake.replace(fake.stored.filter((request) => request.id !== 'm3')),
            ),
        });
        if (refreshFails) service.fail('list', new UnavailableError(null));
        await click(button('Afwijzen'));
        $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
        await settle(harness);
        await type('#decision-comment', 'Het hele weekend is verhuurd.');
        await submit();

        if (refreshFails) {
          expect($('.toast a')).toBeNull();
          await click(button('Lijst bijwerken'));
        }
        const toast = $('.toast')!;
        expect(text(toast)).toContain('2 van 3 aanvragen van Mila Koster afgewezen.');
        expect(text(toast)).toContain('Niet opgeslagen:');
        expect(text(toast)).toContain('(verwijderd)');
        expect(toast.querySelector('a')).toBeNull();
        expect(text(toast)).not.toContain('Open die aanvraag');
      },
    );

    it('still links to a member of a series that exists but was not saved', async () => {
      await render('/beheer/toegangsaanvragen/m2', {
        configure: (fake) =>
          fake.fail('decide:m3', new ConflictError(), () =>
            fake.replace(
              fake.stored.map((request) =>
                request.id === 'm3' ? { ...request, reason: 'Gewijzigd.' } : request,
              ),
            ),
          ),
      });
      await click(button('Afwijzen'));
      $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
      await settle(harness);
      await type('#decision-comment', 'Het hele weekend is verhuurd.');
      await submit();

      const link = $('.toast a')!;
      expect(link.getAttribute('href')).toContain('/beheer/toegangsaanvragen/m3');
      expect(text($('.toast'))).not.toContain('(verwijderd)');
    });

    it('keeps an explanation that is too long from being sent, and says how much has to go', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await click(button('Afwijzen'));
      await type('#decision-comment', ` ${'x'.repeat(1001)} `);

      expect(text($('#decision-comment-count'))).toBe('1001 van maximaal 1000 tekens');
      expect(text($('#decision-comment-error'))).toBe(
        'De toelichting is 1 teken te lang: maak hem korter dan 1000 tekens.',
      );
      expect($('#decision-comment')!.getAttribute('aria-invalid')).toBe('true');
      await submit();
      expect(service.calls).toEqual(['list']);

      await type('#decision-comment', 'x'.repeat(1000));
      expect($('#decision-comment-error')).toBeNull();
      await submit();
      expect($('.toast')).toBeTruthy();
    });

    it('shows the API refusing the explanation beside it, not as a failure to save', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.fail('decide:d1', new ValidationError({ comment: ['Keep the comment short.'] })),
      });
      await click(button('Goedkeuren'));
      await type('#decision-comment', 'Akkoord.');
      await submit();

      expect($('.decision__alert')).toBeNull();
      expect(text($('#decision-comment-error'))).toContain('De toelichting is te lang');
      expect($('form')).toBeTruthy();
    });
  });

  describe('when Bold is involved in a decision', () => {
    const decideD1 = async () => {
      await click(button('Goedkeuren'));
      await submit();
    };
    const approvedWithFailedLock = (fake: FakeAccessRequestService) =>
      fake.replace(
        fake.stored.map((request) =>
          request.id === 'd1'
            ? {
                ...request,
                status: 'approved',
                decidedBy: 'Jan Jansen',
                decidedAt: '2026-11-20T10:00:00.000Z',
                comment: '',
                notified: false,
                lockAccess: [
                  { lock: 'Magazijn binnendeur', state: 'granted' },
                  { lock: 'Magazijn buitendeur', state: 'failed' },
                ],
              }
            : request,
        ),
      );
    const retryButton = () =>
      Array.from($$('.lockaccess button')).find((el) => text(el) === 'Opnieuw proberen');
    const lockStates = () => $$('.lockaccess__item').map(text);

    it.each([
      [
        'a requester Bold does not know',
        new BoldUserNotFoundError(),
        'Er is geen Bold-account met het e-mailadres van de aanvrager, dus de toegang kan niet worden gezet. Vraag de aanvrager om Bold met dit e-mailadres te gebruiken. Er is niets opgeslagen.',
      ],
      [
        'a requester with several Bold accounts',
        new BoldUserAmbiguousError(),
        'Meerdere Bold-accounts hebben het e-mailadres van de aanvrager, dus de toegang kan niet worden gezet. Er is niets opgeslagen. Vraag de beheerder van Bold om dit na te kijken.',
      ],
      [
        'Bold being down',
        new BoldUnavailableError(),
        'Bold is nu niet bereikbaar. Er is niets opgeslagen. Probeer het zo nog eens.',
      ],
      [
        'a Bold account that changed since the first approval',
        new BoldUserChangedError(),
        'Het Bold-account bij dit e-mailadres is gewijzigd. Wijs de aanvraag eerst af, zodat de oude toegang verdwijnt, en keur daarna opnieuw goed. Er is niets opgeslagen.',
      ],
      [
        'a period in the hour that occurs twice',
        new PeriodNotSupportedError(),
        'Deze periode begint of eindigt in het dubbele uur bij het einde van de zomertijd, en daar kan Bold niet mee overweg. Wijs de aanvraag af en vraag de aanvrager een ander tijdstip te kiezen. Er is niets opgeslagen.',
      ],
    ])('says in the form that nothing was saved for %s', async (_, error, message) => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) => fake.fail('decide:d1', error),
      });
      await decideD1();

      expect(text($('.decision__alert'))).toBe(message);
      expect($('form')).toBeTruthy();
      expect($('.toast')).toBeNull();
      expect($('.alert:not(.decision__alert)')).toBeNull();
      expect(tabCount('Openstaand')).toBe('6');
    });

    it('keeps the decision when a lock could not be set, shows which one, and says to try again', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.fail('decide:d1', new LockAccessFailedError(), () => approvedWithFailedLock(fake)),
      });
      await decideD1();

      expect(text($('.alert'))).toBe(
        'Het besluit is opgeslagen, maar de toegang in Bold is nog niet bijgewerkt. Open de aanvraag en kies "Opnieuw proberen" bij de toegang in Bold.',
      );
      expect($('.toast')).toBeNull();
      expect(tabCount('Openstaand')).toBe('5');
      expect($('form')).toBeNull();
      expect(text($('app-access-request-panel'))).toContain('Goedgekeurd door Jan Jansen');
      expect(lockStates()).toEqual([
        'Magazijn binnendeur: staat klaar',
        'Magazijn buitendeur: bijwerken mislukt',
      ]);
      expect(text($('.lockaccess'))).toContain(
        'Een goedkeuring wordt pas gemaild als de toegang klaarstaat.',
      );
    });

    it('does not say nothing was saved when the answer to an approval is lost and the list shows it was saved', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.fail('decide:d1', new UnavailableError('t1'), () => approvedWithFailedLock(fake)),
      });
      await decideD1();

      expect(text($('.alert'))).toContain('Het besluit is opgeslagen');
      expect($('.decision__alert')).toBeNull();
      expect(tabCount('Openstaand')).toBe('5');
      expect(lockStates()).toEqual([
        'Magazijn binnendeur: staat klaar',
        'Magazijn buitendeur: bijwerken mislukt',
      ]);

      // The retry names the revision that was read again, so the API does not refuse it as out of date.
      await click(retryButton()!);
      expect(service.calls).toEqual(['list', 'decide:d1', 'list', 'sync:d1']);
      expect(text($('.toast'))).toContain('De toegang in Bold is bijgewerkt.');
    });

    it('reports an approval whose answer was lost as saved when the list shows it is in line', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.fail('decide:d1', new UnavailableError(null), () =>
            storeAs(fake, 'd1', {
              status: 'approved',
              comment: '',
              notified: false,
              lockAccess: [
                { lock: 'Magazijn binnendeur', state: 'granted' },
                { lock: 'Magazijn buitendeur', state: 'granted' },
              ],
            }),
          ),
      });
      await decideD1();

      expect($('.decision__alert')).toBeNull();
      expect($('.toast')).toBeTruthy();
      expect(text($('.toast'))).toContain('goedgekeurd');
      expect(tabCount('Openstaand')).toBe('5');
      expect(button('Ongedaan maken')).toBeTruthy();
    });

    it('says a colleague decided when the answer is lost and the list shows another decision', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.fail('decide:d1', new UnavailableError(null), () =>
            storeAs(fake, 'd1', { status: 'rejected', comment: 'Dicht.', notified: false }),
          ),
      });
      await decideD1();

      expect(text($('.alert'))).toContain('Deze aanvraag is net door iemand anders gewijzigd.');
      expect($('.toast')).toBeNull();
    });

    it('asks Bold again with the retry button, and says the access is in line when that works', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.fail('decide:d1', new LockAccessFailedError(), () => approvedWithFailedLock(fake)),
      });
      await decideD1();

      await click(retryButton()!);

      expect(service.calls).toEqual(['list', 'decide:d1', 'list', 'sync:d1']);
      expect($('.alert')).toBeNull();
      expect(text($('.toast'))).toContain('De toegang in Bold is bijgewerkt.');
      expect(text($('.toast'))).toContain('De aanvrager is nog niet gemaild');
      expect(lockStates()).toEqual([
        'Magazijn binnendeur: staat klaar',
        'Magazijn buitendeur: staat klaar',
      ]);
      expect(retryButton()).toBeUndefined();
      expect($('.lockaccess--failed')).toBeNull();
    });

    it('keeps the retry in view when Bold is still not in line, and when it cannot be reached', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) => {
          fake.fail('decide:d1', new LockAccessFailedError(), () => approvedWithFailedLock(fake));
          fake.fail('sync:d1', new LockAccessFailedError());
          fake.fail('sync:d1', new BoldUnavailableError());
        },
      });
      await decideD1();

      await click(retryButton()!);
      expect(text($('.alert'))).toContain('de toegang in Bold is nog niet bijgewerkt');
      expect(retryButton()).toBeTruthy();

      await click(retryButton()!);
      expect(text($('.alert'))).toBe(
        'Bold is nu niet bereikbaar. Er is niets opgeslagen. Probeer het zo nog eens.',
      );
      expect(retryButton()).toBeTruthy();

      await click(retryButton()!);
      expect($('.alert')).toBeNull();
      expect(retryButton()).toBeUndefined();
    });

    const storeAs = (
      fake: FakeAccessRequestService,
      id: string,
      patch: Partial<AccessRequest>,
    ): void =>
      fake.replace(
        fake.stored.map((request) => (request.id === id ? { ...request, ...patch } : request)),
      );

    it('offers the retry and says "nog niet ingesteld" when no record of the locks was written', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.fail('decide:d1', new LockAccessFailedError(), () =>
            storeAs(fake, 'd1', {
              status: 'approved',
              comment: '',
              notified: false,
              lockAccess: [],
            }),
          ),
      });
      await decideD1();

      expect(lockStates()).toEqual([
        'Magazijn binnendeur: nog niet ingesteld',
        'Magazijn buitendeur: nog niet ingesteld',
      ]);
      expect(retryButton()).toBeTruthy();
    });

    it('offers the retry on a rejected request that still shows access', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.fail('decide:d1', new LockAccessFailedError(), () =>
            storeAs(fake, 'd1', {
              status: 'rejected',
              comment: 'Nee.',
              notified: false,
              lockAccess: [
                { lock: 'Magazijn binnendeur', state: 'granted' },
                { lock: 'Magazijn buitendeur', state: 'removed' },
              ],
            }),
          ),
      });
      await click(button('Afwijzen'));
      await type('#decision-comment', 'Nee.');
      await submit();

      expect(retryButton()).toBeTruthy();
      expect(text($('.lockaccess'))).toContain('Magazijn binnendeur: staat klaar');
    });

    it('shows an approval that ended as expired, not as ready, and offers no retry', async () => {
      await render('/beheer/toegangsaanvragen/past1', {
        configure: (fake) =>
          fake.replace([
            ...fake.stored,
            {
              id: 'past1',
              revision: 'past1-r1',
              name: 'Lotte Jansen',
              email: 'lotte@scpp.nl',
              locks: ['Voordeur grote gebouw'],
              start: '2000-01-01T10:00:00.000Z',
              end: '2000-01-01T11:00:00.000Z',
              submittedAt: '1999-12-31T10:00:00.000Z',
              reason: 'Opbouw van het winterkamp.',
              status: 'approved',
              decidedBy: 'Karin Willems',
              decidedAt: '2000-01-01T08:00:00.000Z',
              comment: '',
              notified: true,
              lockAccess: [{ lock: 'Voordeur grote gebouw', state: 'granted' }],
              history: [{ event: 'submitted', at: '1999-12-31T10:00:00.000Z', revised: false }],
            },
          ]),
      });

      // Bold lets the share expire at the end and nothing updates the stored row, so the row says granted: the page must not.
      expect(lockStates()).toEqual(['Voordeur grote gebouw: verlopen']);
      expect($('.lockaccess__item--granted')).toBeNull();
      expect(retryButton()).toBeUndefined();
      expect($('.lockaccess--failed')).toBeNull();
    });

    const approvalEndingAt = (end: string) => ({
      id: 'live1',
      revision: 'live1-r1',
      name: 'Noor Vermeer',
      email: 'noor@scpp.nl',
      locks: ['Voordeur grote gebouw'] as AccessLock[],
      start: '2026-12-08T08:00:00.000Z',
      end,
      submittedAt: '2026-12-07T10:00:00.000Z',
      reason: 'Opbouw van het winterkamp.',
      status: 'approved' as const,
      decidedBy: 'Karin Willems',
      decidedAt: '2026-12-07T12:00:00.000Z',
      comment: '',
      notified: true,
      lockAccess: [{ lock: 'Voordeur grote gebouw' as AccessLock, state: 'granted' as const }],
      history: [{ event: 'submitted' as const, at: '2026-12-07T10:00:00.000Z', revised: false }],
    });

    it('reads the clock when a request is opened, not only when the list was read', async () => {
      vi.useFakeTimers({ shouldAdvanceTime: true });
      try {
        vi.setSystemTime(new Date('2026-12-08T10:59:00Z'));
        await render('/beheer/toegangsaanvragen', {
          configure: (fake) =>
            fake.replace([...fake.stored, approvalEndingAt('2026-12-08T11:00:00.000Z')]),
        });

        // Two minutes after the list was read the share has run out.
        await click(button('Goedgekeurd'));
        vi.setSystemTime(new Date('2026-12-08T11:01:00Z'));
        await click(
          rows()
            .find((row) => text(row).includes('Noor Vermeer'))!
            .querySelector('a')!,
        );

        expect(lockStates()).toEqual(['Voordeur grote gebouw: verlopen']);
      } finally {
        vi.useRealTimers();
      }
    });

    it('turns ready into expired when the period ends while the request is open', async () => {
      vi.useFakeTimers({ shouldAdvanceTime: true });
      try {
        vi.setSystemTime(new Date('2026-12-08T10:59:30Z'));
        await render('/beheer/toegangsaanvragen/live1', {
          configure: (fake) =>
            fake.replace([...fake.stored, approvalEndingAt('2026-12-08T11:00:00.000Z')]),
        });
        expect(lockStates()).toEqual(['Voordeur grote gebouw: staat klaar']);

        await vi.advanceTimersByTimeAsync(31_000);
        await settle(harness);

        expect(lockStates()).toEqual(['Voordeur grote gebouw: verlopen']);
        expect(retryButton()).toBeUndefined();
      } finally {
        vi.useRealTimers();
      }
    });

    it('offers the retry on an approval that is running and has no lock access at all', async () => {
      await render('/beheer/toegangsaanvragen/a1');

      expect(lockStates()).toEqual(['Voordeur kleine gebouw: nog niet ingesteld']);
      expect(retryButton()).toBeTruthy();
    });

    it('keeps a series that is saved but not in line in the message, with a link and "Ongedaan maken"', async () => {
      await render('/beheer/toegangsaanvragen/m2', {
        configure: (fake) =>
          fake.fail('decide:m3', new LockAccessFailedError(), () =>
            storeAs(fake, 'm3', {
              status: 'rejected',
              comment: 'Het hele weekend is verhuurd.',
              notified: false,
              lockAccess: [{ lock: 'Voordeur kleine gebouw', state: 'failed' }],
            }),
          ),
      });
      await click(button('Afwijzen'));
      $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
      await settle(harness);
      await type('#decision-comment', 'Het hele weekend is verhuurd.');
      await submit();

      const toast = $('.toast')!;
      expect(toast.classList).toContain('toast--partial');
      expect(text(toast)).toContain('3 aanvragen van Mila Koster afgewezen.');
      expect(text(toast)).toContain('Toegang in Bold nog niet bijgewerkt');
      expect(toast.querySelector('a')!.getAttribute('href')).toContain(
        '/beheer/toegangsaanvragen/m3',
      );
      expect($('.alert')).toBeNull();
      expect(tabCount('Openstaand')).toBe('3');

      // All three decisions are ours to take back, the one that is not in line included.
      await click(button('Ongedaan maken'));
      await submit();
      expect(service.calls.slice(-3)).toEqual(['decide:m2', 'decide:m1', 'decide:m3']);
    });

    it('reports saved, not saved and not in line together', async () => {
      await render('/beheer/toegangsaanvragen/m2', {
        configure: (fake) => {
          fake.fail('decide:m1', new UnavailableError(null));
          fake.fail('decide:m3', new LockAccessFailedError(), () =>
            storeAs(fake, 'm3', {
              status: 'rejected',
              comment: 'Het hele weekend is verhuurd.',
              notified: false,
              lockAccess: [{ lock: 'Voordeur kleine gebouw', state: 'failed' }],
            }),
          );
        },
      });
      await click(button('Afwijzen'));
      $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
      await settle(harness);
      await type('#decision-comment', 'Het hele weekend is verhuurd.');
      await submit();

      const toast = $('.toast')!;
      expect(text(toast)).toContain('2 van 3 aanvragen van Mila Koster afgewezen.');
      expect(text(toast)).toContain('Niet opgeslagen:');
      expect(text(toast)).toContain('Toegang in Bold nog niet bijgewerkt');
      const links = Array.from(toast.querySelectorAll('a')).map((link) =>
        link.getAttribute('href'),
      );
      expect(links.some((href) => href?.endsWith('/m1'))).toBe(true);
      expect(links.some((href) => href?.endsWith('/m3'))).toBe(true);
      expect(button('Ongedaan maken')).toBeTruthy();
    });

    it('offers no retry on a request of your own, which somebody else has to settle', async () => {
      await render('/beheer/toegangsaanvragen/own1', {
        configure: (fake) =>
          fake.replace([
            ...fake.stored,
            {
              id: 'own1',
              revision: 'own1-r1',
              name: 'Jan Jansen',
              email: 'jan@scpp.nl',
              locks: ['Voordeur grote gebouw'],
              start: '2000-01-01T10:00:00.000Z',
              end: '2000-01-01T11:00:00.000Z',
              submittedAt: '1999-12-31T10:00:00.000Z',
              reason: 'Opbouw van het bestuursweekend.',
              status: 'approved',
              decidedBy: 'Karin Willems',
              decidedAt: '2000-01-01T08:00:00.000Z',
              comment: '',
              notified: false,
              lockAccess: [{ lock: 'Voordeur grote gebouw', state: 'failed' }],
              history: [{ event: 'submitted', at: '1999-12-31T10:00:00.000Z', revised: false }],
            },
          ]),
      });

      expect(lockStates()).toEqual(['Voordeur grote gebouw: bijwerken mislukt']);
      expect(retryButton()).toBeUndefined();
    });

    it('shows no lock access for an open request that never reached Bold', async () => {
      await render('/beheer/toegangsaanvragen/d2');
      expect($('.lockaccess')).toBeNull();
    });

    it('says so when a reversal is saved but Bold is not in line yet', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await decideD1();
      service.fail('decide:d1', new LockAccessFailedError(), () =>
        storeAs(service, 'd1', {
          status: 'rejected',
          comment: 'Toch niet.',
          notified: false,
          lockAccess: [
            { lock: 'Magazijn binnendeur', state: 'failed' },
            { lock: 'Magazijn buitendeur', state: 'removed' },
          ],
        }),
      );
      await click(button('Ongedaan maken'));
      await type('#decision-comment', 'Toch niet.');
      await submit();

      expect($('.toast')).toBeNull();
      expect(text($('.alert'))).toContain('de toegang in Bold is nog niet bijgewerkt');
      expect(tabCount('Openstaand')).toBe('5');
      expect(lockStates()).toEqual([
        'Magazijn binnendeur: bijwerken mislukt',
        'Magazijn buitendeur: geen toegang',
      ]);
    });
  });

  describe('undoing a decision', () => {
    const approveD1 = async () => {
      await click(button('Goedkeuren'));
      await submit();
    };
    const eyebrow = () => text($('app-access-request-panel .eyebrow'));
    const rejectedByColleague = (id: string) =>
      service.replace(
        service.stored.map((request) =>
          request.id === id
            ? {
                ...request,
                status: 'rejected',
                decidedBy: 'Karin Willems',
                decidedAt: '2026-11-20T10:00:00.000Z',
                comment: 'Dicht.',
                notified: false,
              }
            : request,
        ),
      );

    it('opens the form with the opposite decision instead of acting, and says what saving it does', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      await click(button('Ongedaan maken'));

      // Nothing is sent: the manager checks the form first.
      expect(service.calls).toEqual(['list', 'decide:d1']);
      expect($('.toast')).toBeNull();
      expect(eyebrow()).toBe('Besluit terugdraaien');
      expect(text($('.reversal'))).toContain('Je draait het besluit van zojuist terug.');
      expect(text($('.reversal'))).toContain('tegenovergestelde besluit: afwijzen');
      // A first approval can only be taken back as a rejection, and the form says the request does not become open again.
      expect(text($('.reversal__warning'))).toContain(
        'De aanvraag gaat niet terug naar openstaand',
      );
      expect(button('Afwijzen').getAttribute('aria-pressed')).toBe('true');
      expect($<HTMLTextAreaElement>('#decision-comment')!.value).toBe('');
      expect(text($('button[type="submit"]'))).toBe('Afwijzen en opslaan');
      expect(url()).toContain('/beheer/toegangsaanvragen/d1');
    });

    it('rejects when the rejection is confirmed, with the explanation the manager gives', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      await click(button('Ongedaan maken'));
      await type('#decision-comment', 'Het magazijn is dicht.');
      await submit();

      expect(service.calls).toEqual(['list', 'decide:d1', 'decide:d1']);
      expect(text($('.toast'))).toContain('Aanvraag van Daan Smit afgewezen.');
      expect(text($('app-access-request-panel'))).toContain('Afgewezen door Jan Jansen');
      expect(text($('app-access-request-panel'))).toContain('Het magazijn is dicht.');
      expect(tabCount('Openstaand')).toBe('5');
      expect(tabCount('Afgewezen')).toBe('2');
      // The result can be taken back again.
      expect(button('Ongedaan maken')).toBeTruthy();
    });

    it('still needs an explanation for a rejection', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      await click(button('Ongedaan maken'));
      await submit();

      expect(service.calls).toEqual(['list', 'decide:d1']);
      expect(text($('.error'))).toContain('Geef een toelichting bij een afwijzing.');
    });

    it('prefills an approval when it takes a rejection back, without the warning', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await click(button('Afwijzen'));
      await type('#decision-comment', 'Het magazijn is dicht.');
      await submit();
      await click(button('Ongedaan maken'));

      expect(button('Goedkeuren').getAttribute('aria-pressed')).toBe('true');
      expect($('.reversal__warning')).toBeNull();
      expect(text($('label[for="decision-comment"]'))).toContain('(optioneel)');
      expect($<HTMLTextAreaElement>('#decision-comment')!.value).toBe('');
      await submit();
      expect(text($('app-access-request-panel'))).toContain('Goedgekeurd door Jan Jansen');
      expect(tabCount('Goedgekeurd')).toBe('4');
    });

    it('puts the earlier decision and its explanation in the form when it takes back a revision', async () => {
      await render('/beheer/toegangsaanvragen/a1');
      await click(button('Besluit herzien'));
      await click(button('Afwijzen'));
      await type('#decision-comment', 'De vergadering is verplaatst.');
      await submit();
      expect(text($('app-access-request-panel'))).toContain('Afgewezen door Jan Jansen');

      await click(button('Ongedaan maken'));

      expect(button('Goedkeuren').getAttribute('aria-pressed')).toBe('true');
      expect($<HTMLTextAreaElement>('#decision-comment')!.value).toContain(
        'Akkoord. Wil je na afloop de verwarming terugzetten',
      );
      // It was an earlier decision that is put back, not a rejection of a new request.
      expect($('.reversal__warning')).toBeNull();
      await submit();
      expect(service.calls).toEqual(['list', 'decide:a1', 'decide:a1']);
      const panel = text($('app-access-request-panel'));
      expect(panel).toContain('Goedgekeurd door Jan Jansen');
      expect(panel).toContain('Akkoord. Wil je na afloop de verwarming terugzetten');
    });

    it('asks for the e-mail only when the decision it takes back was mailed', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      $<HTMLInputElement>('.mail input')!.click();
      await settle(harness);
      await approveD1();
      await click(button('Ongedaan maken'));

      expect($<HTMLInputElement>('.mail input')!.checked).toBe(false);
      expect(text($('#decision-mail-note'))).toBe(
        'Er wordt geen e-mail verstuurd. Laat Daan het besluit zelf weten.',
      );
    });

    it('brings the banner back unchanged when the form is cancelled', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      await click(button('Ongedaan maken'));
      await click(button('Annuleren'));

      expect(service.calls).toEqual(['list', 'decide:d1']);
      expect($('form')).toBeNull();
      expect(text($('.toast'))).toContain('Aanvraag van Daan Smit goedgekeurd.');
      expect(text($('app-access-request-panel'))).toContain('Goedgekeurd door Jan Jansen');
      expect(button('Ongedaan maken')).toBeTruthy();
    });

    it('takes back a whole series, or only the open request when the box is turned off', async () => {
      await render('/beheer/toegangsaanvragen/m2');
      await click(button('Afwijzen'));
      $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
      await settle(harness);
      await type('#decision-comment', 'Het hele weekend is verhuurd.');
      await submit();
      await click(button('Ongedaan maken'));

      const box = $<HTMLInputElement>('.series input[type="checkbox"]')!;
      expect(box.checked).toBe(true);
      box.click();
      await settle(harness);
      expect(text($('button[type="submit"]'))).toBe('Goedkeuren en opslaan');
      await submit();

      expect(service.calls.slice(4)).toEqual(['decide:m2']);
      expect(text($('.toast'))).toContain('Aanvraag van Mila Koster goedgekeurd.');
      expect(tabCount('Afgewezen')).toBe('3');
    });

    it('lets the manager choose the same outcome again instead', async () => {
      await render('/beheer/toegangsaanvragen/a1');
      await click(button('Besluit herzien'));
      await click(button('Afwijzen'));
      await type('#decision-comment', 'Toch niet.');
      await submit();
      await click(button('Ongedaan maken'));
      await click(button('Afwijzen'));
      await type('#decision-comment', 'Echt niet.');
      await submit();

      expect(text($('app-access-request-panel'))).toContain('Echt niet.');
      expect(text($('app-access-request-panel'))).toContain('Afgewezen door Jan Jansen');
    });

    it('keeps the form, filled in, when saving cannot be confirmed, and saves on the next try', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      service.fail('decide:d1', new UnavailableError(null));
      await click(button('Ongedaan maken'));
      await type('#decision-comment', 'Het magazijn is dicht.');
      await submit();

      expect(text($('.decision__alert'))).toContain('Het opslaan kon niet worden bevestigd.');
      expect($<HTMLTextAreaElement>('#decision-comment')!.value).toBe('Het magazijn is dicht.');
      expect(eyebrow()).toBe('Besluit terugdraaien');

      await submit();
      expect(text($('.toast'))).toContain('Aanvraag van Daan Smit afgewezen.');
    });

    it("does not overwrite a colleague's later decision, and shows it", async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      rejectedByColleague('d1');
      await click(button('Ongedaan maken'));
      await type('#decision-comment', 'Het magazijn is dicht.');
      await submit();

      // The reversal named the revision the approval left, so the API refused it.
      expect(service.stored.find((request) => request.id === 'd1')?.comment).toBe('Dicht.');
      expect(text($('.alert'))).toContain('Deze aanvraag is net door iemand anders gewijzigd');
      expect(text($('app-access-request-panel'))).toContain('Afgewezen door Karin Willems');
      expect($('form')).toBeNull();
      expect($('.toast')).toBeNull();
    });

    it('says the list could not be read again when a reversal met a change and the list is out of reach', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      rejectedByColleague('d1');
      service.fail('list', new UnavailableError(null));
      await click(button('Ongedaan maken'));
      await type('#decision-comment', 'Het magazijn is dicht.');
      await submit();

      expect(text($('#list-stale'))).toContain('De lijst kon niet worden bijgewerkt');
    });

    it('goes to the decided request first when the banner is followed to another one', async () => {
      await render('/beheer/toegangsaanvragen/m2', {
        configure: (fake) => fake.fail('decide:m3', new UnavailableError(null)),
      });
      await click(button('Afwijzen'));
      $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
      await settle(harness);
      await type('#decision-comment', 'Het hele weekend is verhuurd.');
      await submit();

      // The banner names m3, which was not saved: following it keeps the banner.
      await click($('.toast a')!);
      expect(url()).toContain('/beheer/toegangsaanvragen/m3');
      expect($('.toast')).toBeTruthy();

      await click(button('Ongedaan maken'));
      expect(url()).toContain('/beheer/toegangsaanvragen/m2');
      expect(eyebrow()).toBe('Besluit terugdraaien');
      expect(text($('.series'))).toContain('Ook de andere aanvraag van Mila goedkeuren');
    });

    /** Rejects the whole Mila series from m2: the decision that the tests below take back. */
    const rejectSeries = async () => {
      await render('/beheer/toegangsaanvragen/m2');
      await click(button('Afwijzen'));
      $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
      await settle(harness);
      await type('#decision-comment', 'Het hele weekend is verhuurd.');
      await submit();
    };

    it("keeps the manager's choices when the list is read again after a failed save", async () => {
      await rejectSeries();
      await click(button('Ongedaan maken'));
      $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
      $<HTMLInputElement>('.mail input')!.click();
      await settle(harness);
      await type('#decision-comment', 'Toch akkoord.');
      service.fail('decide:m2', new UnavailableError(null));
      await submit();

      // The failed save reads the list again, which must not put the cleared boxes and the explanation back.
      expect(text($('.decision__alert'))).toContain('Het opslaan kon niet worden bevestigd.');
      expect($<HTMLInputElement>('.series input[type="checkbox"]')!.checked).toBe(false);
      expect($<HTMLInputElement>('.mail input')!.checked).toBe(false);
      expect($<HTMLTextAreaElement>('#decision-comment')!.value).toBe('Toch akkoord.');

      const before = service.calls.length;
      await submit();
      expect(service.calls.slice(before)).toEqual(['decide:m2']);
      expect(service.notifies.at(-1)).toBe(false);
    });

    it('keeps what a partly saved reversal did, also when the form is cancelled', async () => {
      await rejectSeries();
      await click(button('Ongedaan maken'));
      service.fail('decide:m2', new UnavailableError(null));
      await submit();

      expect(text($('.toast'))).toContain('2 van 3 aanvragen van Mila Koster goedgekeurd.');
      await click(button('Annuleren'));

      expect($('form')).toBeNull();
      expect(text($('.toast'))).toContain('2 van 3 aanvragen van Mila Koster goedgekeurd.');
      expect(text($('.toast'))).not.toContain('afgewezen');
    });

    it('tries only the requests that are still to do when a partly saved reversal is saved again', async () => {
      await rejectSeries();
      await click(button('Ongedaan maken'));
      service.fail('decide:m2', new UnavailableError(null));
      await submit();

      // The two that were saved are not part of the series any more: their revision has moved on.
      expect($('.series')).toBeNull();
      const before = service.calls.length;
      await submit();
      expect(service.calls.slice(before)).toEqual(['decide:m2']);
      expect(text($('.toast'))).toContain('Aanvraag van Mila Koster goedgekeurd.');
    });

    it('shows no message for a decision whose answer comes when another request is open', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      const real = service.decide.bind(service);
      let release!: () => void;
      const gate = new Promise<void>((resolve) => (release = resolve));
      vi.spyOn(service, 'decide').mockImplementation(async (...args) => {
        await gate;
        return real(...args);
      });
      await click(button('Goedkeuren'));
      $<HTMLButtonElement>('button[type="submit"]')!.click();
      await open('d2');
      release();
      await settle(harness);

      // The decision was saved, but what is on screen is d2: no banner, no "Ongedaan maken" over it.
      expect(service.stored.find((request) => request.id === 'd1')?.status).toBe('approved');
      expect(url()).toContain('/beheer/toegangsaanvragen/d2');
      expect($('.toast')).toBeNull();
      expect($('.alert')).toBeNull();
      expect(button('Ongedaan maken')).toBeFalsy();
    });

    it('leaves out a request that somebody else changed, also when nothing could be saved', async () => {
      await rejectSeries();
      await click(button('Ongedaan maken'));
      // A colleague decides m1 meanwhile, and the other two cannot be saved for the moment.
      service.replace(
        service.stored.map((request) =>
          request.id === 'm1' ? { ...request, comment: 'Anders.' } : request,
        ),
      );
      service.fail('decide:m2', new UnavailableError(null));
      service.fail('decide:m3', new UnavailableError(null));
      await submit();

      expect(text($('.series'))).toContain('Ook de andere aanvraag van Mila goedkeuren');
      const before = service.calls.length;
      await submit();
      // The changed request is not named again with its old revision: only m2 and m3 are tried.
      expect(service.calls.slice(before).sort()).toEqual(['decide:m2', 'decide:m3']);
    });

    it('does not leave the form while the decision is being sent, so the old banner cannot come back', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      await click(button('Ongedaan maken'));
      await type('#decision-comment', 'Het magazijn is dicht.');
      const real = service.decide.bind(service);
      let release!: () => void;
      const gate = new Promise<void>((resolve) => (release = resolve));
      vi.spyOn(service, 'decide').mockImplementation(async (...args) => {
        await gate;
        return real(...args);
      });
      $<HTMLButtonElement>('button[type="submit"]')!.click();
      await settle(harness);
      await click(button('Annuleren'));

      // Still the form: cancelling now would bring back "goedgekeurd" for a request that is being rejected.
      expect($('form')).toBeTruthy();
      expect($('.toast')).toBeNull();
      release();
      await settle(harness);
      expect(text($('.toast'))).toContain('Aanvraag van Daan Smit afgewezen.');
      expect(text($('.toast'))).not.toContain('goedgekeurd');
    });

    it('says what saving does for the outcome that is chosen, not for the one that was prefilled', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      await click(button('Ongedaan maken'));
      expect(text($('.reversal'))).toContain('tegenovergestelde besluit: afwijzen');
      expect($('.reversal__warning')).toBeTruthy();

      await click(button('Goedkeuren'));
      expect(text($('button[type="submit"]'))).toBe('Goedkeuren en opslaan');
      expect($('.reversal__warning')).toBeNull();
      expect(text($('.reversal'))).not.toContain('tegenovergestelde');
      expect(text($('.reversal'))).toContain('Je kiest goedkeuren');

      await click(button('Afwijzen'));
      expect($('.reversal__warning')).toBeTruthy();
      expect(text($('.reversal'))).toContain('tegenovergestelde besluit: afwijzen');
    });
  });

  describe('a save that is still running when the page is left and opened again', () => {
    function gate() {
      let release!: () => void;
      const opened = new Promise<void>((resolve) => (release = resolve));
      return { opened, release };
    }

    /** Holds back the decisions on the named requests until their gates are released. */
    function holdDecisions(...ids: string[]) {
      const gates = new Map(ids.map((id) => [id, gate()]));
      const real = service.decide.bind(service);
      vi.spyOn(service, 'decide').mockImplementation(async (...args) => {
        await gates.get(args[0])?.opened;
        return real(...args);
      });
      return (id: string) => gates.get(id)!.release();
    }

    async function approveSeries() {
      await click(button('Goedkeuren'));
      $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
      await settle(harness);
      await submit();
    }

    async function leaveAndReturn(elsewhere = '/beheer/toegangsbeleid') {
      await harness.navigateByUrl(elsewhere);
      await settle(harness);
      expect($('app-access-requests')).toBeNull();
      await harness.navigateByUrl('/beheer/toegangsaanvragen');
      await settle(harness);
    }

    const expectStillLoading = () => {
      expect(rows()).toHaveLength(0);
      expect($('app-access-request-panel')).toBeNull();
      expect(text($('.loading'))).toBeTruthy();
    };

    it('lists the requests only when the whole series is saved, with the saved statuses', async () => {
      await render('/beheer/toegangsaanvragen/m2');
      const release = holdDecisions('m2', 'm3');
      await approveSeries();
      await leaveAndReturn();

      expectStillLoading();
      expect(service.calls).toEqual(['list']);

      // The next request of the series has not been sent yet, or is still on its way: the list waits for the last one too.
      release('m2');
      await settle(harness);
      expectStillLoading();
      expect(service.calls).toEqual(['list', 'decide:m2', 'decide:m1']);

      release('m3');
      await settle(harness);
      expect(service.calls).toEqual(['list', 'decide:m2', 'decide:m1', 'decide:m3', 'list']);
      expect($('.loading')).toBeNull();
      expect(tabCount('Openstaand')).toBe('3');
      expect(tabCount('Goedgekeurd')).toBe('6');
      expect(rows()).toHaveLength(3);
    });

    it('also waits for the list that a failed save reads again, and then shows what is saved', async () => {
      await render('/beheer/toegangsaanvragen/m2', {
        configure: (fake) => {
          fake.fail('decide:m2', new UnavailableError(null));
          fake.fail('decide:m1', new UnavailableError(null));
          fake.fail('decide:m3', new UnavailableError(null));
        },
      });
      const release = holdDecisions('m2');
      await approveSeries();
      await leaveAndReturn('/beheer/reserveringen');
      expectStillLoading();

      // The read that the failed save makes fails as well.
      service.fail('list', new UnavailableError(null));
      release('m2');
      await settle(harness);

      expect(service.calls).toEqual([
        'list',
        'decide:m2',
        'decide:m1',
        'decide:m3',
        'list',
        'list',
      ]);
      expect($('.state[role="alert"]')).toBeNull();
      expect(tabCount('Openstaand')).toBe('6');
      expect(rows()).toHaveLength(6);
    });

    it('waits for a retry of the lock access', async () => {
      await render('/beheer/toegangsaanvragen/d1', {
        configure: (fake) =>
          fake.replace(
            fake.stored.map((request) =>
              request.id === 'd1'
                ? {
                    ...request,
                    status: 'approved' as const,
                    lockAccess: request.locks.map((lock) => ({ lock, state: 'failed' as const })),
                  }
                : request,
            ),
          ),
      });
      const retry = gate();
      const real = service.syncLockAccess.bind(service);
      vi.spyOn(service, 'syncLockAccess').mockImplementation(async (...args) => {
        await retry.opened;
        return real(...args);
      });
      await click(button('Opnieuw proberen'));
      await leaveAndReturn();

      expectStillLoading();
      expect(service.calls).toEqual(['list']);

      retry.release();
      await settle(harness);
      expect(service.calls).toEqual(['list', 'sync:d1', 'list']);
      expect(rows().length).toBeGreaterThan(0);
    });
  });

  describe('the decision banner', () => {
    const approveD1 = async () => {
      await click(button('Goedkeuren'));
      await submit();
    };
    const closeButton = () => $<HTMLButtonElement>('.toast .toast__close');

    it('has a close button, which only hides the message', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();

      expect(closeButton()!.getAttribute('aria-label')).toBe('Melding sluiten');
      await click(closeButton()!);

      expect($('.toast')).toBeNull();
      expect(text($('app-access-request-panel'))).toContain('Goedgekeurd door Jan Jansen');
      expect(tabCount('Goedgekeurd')).toBe('4');
      // Focus goes to the open request, not nowhere.
      expect(document.activeElement).toBe($('#panel-title'));
    });

    it('has the close button on every kind of banner', async () => {
      await render('/beheer/toegangsaanvragen/m2', {
        configure: (fake) => fake.fail('decide:m3', new UnavailableError(null)),
      });
      await click(button('Afwijzen'));
      $<HTMLInputElement>('.series input[type="checkbox"]')!.click();
      await settle(harness);
      await type('#decision-comment', 'Het hele weekend is verhuurd.');
      await submit();

      expect($('.toast')!.classList).toContain('toast--partial');
      expect(closeButton()).toBeTruthy();
    });

    it('closes with Escape', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();

      $('.toast')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      await settle(harness);
      expect($('.toast')).toBeNull();
    });

    it('closes by itself when going back to the list', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      expect($('.toast')).toBeTruthy();

      await click($<HTMLAnchorElement>('.back-link')!);
      expect(url()).toBe('/beheer/toegangsaanvragen');
      expect($('.toast')).toBeNull();
    });

    it('closes by itself when another request is opened', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();

      await open('d2');
      expect($('.toast')).toBeNull();
    });

    it('closes by itself when moving on to the next open request', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();

      await click($<HTMLAnchorElement>('a.btn--accent')!);
      expect(url()).not.toContain('/beheer/toegangsaanvragen/d1');
      expect($('.toast')).toBeNull();
    });

    it('stays when only the tab, the search or the lock filter changes', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();

      await click(button('Alle'));
      await type('input[type="search"]', 'daan');
      expect($('.toast')).toBeTruthy();
    });

    it('drops a reversal that was started when the manager moves on', async () => {
      await render('/beheer/toegangsaanvragen/d1');
      await approveD1();
      await click(button('Ongedaan maken'));
      expect($('form')).toBeTruthy();

      await open('d2');
      expect($('.toast')).toBeNull();
      await open('d1');
      // Back on the request, there is no form: nothing was taken back.
      expect($('form')).toBeNull();
      expect(text($('app-access-request-panel'))).toContain('Goedgekeurd door Jan Jansen');
      expect(service.calls).toEqual(['list', 'decide:d1']);
    });
  });

  describe('while a decision is under way', () => {
    it('does not let the outcome that was sent be switched', async () => {
      let release!: () => void;
      const gate = new Promise<void>((resolve) => (release = resolve));
      await render('/beheer/toegangsaanvragen/d1');
      const decide = service.decide.bind(service);
      vi.spyOn(service, 'decide').mockImplementation(async (...args) => {
        await gate;
        return decide(...args);
      });
      await click($('.choice--approved')!);
      await submit();

      const choices = $$('.choice') as HTMLButtonElement[];
      expect(choices.map((choice) => choice.disabled)).toEqual([true, true]);
      await click($('.choice--rejected')!);
      expect($('.choice--approved')!.getAttribute('aria-pressed')).toBe('true');

      release();
      await settle(harness);
    });
  });

  describe('back on the list after using the arrows', () => {
    it('focuses the row the list was left from, and brings it into view', async () => {
      await render();
      await click(rows()[0].querySelector('a')!);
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
