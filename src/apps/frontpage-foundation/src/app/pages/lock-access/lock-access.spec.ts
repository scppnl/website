import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import {
  BoldUserNotFoundError,
  CategoryBlockedError,
  PeriodReservedError,
} from '../../access-requests/access-request-errors';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { addDays, addMonths } from '../../lock-access/blocked-period';
import { BlockedPeriodsService } from '../../lock-access/blocked-periods.service';
import { LockAccessSubmission } from '../../lock-access/lock-access-request';
import {
  LockAccessRequestService,
  SessionExpiredError,
} from '../../lock-access/lock-access-request.service';
import { clubhouseNow } from '../../lock-access/period';
import { LockAccess } from './lock-access';

/** Far enough ahead that the "not in the past" rule never trips these tests. */
const DAY = '2099-06-04';
const NEXT_DAY = '2099-06-05';

describe('LockAccess', () => {
  const submit = vi.fn();
  const listBlocked = vi.fn();

  afterEach(() => vi.useRealTimers());

  beforeEach(async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2098-12-01T10:00:00Z'));
    vi.clearAllMocks();
    submit.mockResolvedValue({ outcome: 'pending', mailed: false });
    listBlocked.mockResolvedValue([]);
    await TestBed.configureTestingModule({
      imports: [LockAccess],
      providers: [
        provideRouter([]),
        { provide: LockAccessRequestService, useValue: { submit } },
        { provide: BlockedPeriodsService, useValue: { list: listBlocked } },
        { provide: AUTH_API_BASE_URL, useValue: 'https://auth.example.org' },
      ],
    }).compileComponents();
  });

  async function setup() {
    const fixture = TestBed.createComponent(LockAccess);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const stable = () => fixture.whenStable();
    const field = (selector: string) => element.querySelector(selector) as HTMLInputElement;
    const setValue = async (selector: string, value: string) => {
      const input = field(selector);
      input.value = value;
      input.dispatchEvent(new Event('input'));
      await stable();
    };
    const locks = () => Array.from(element.querySelectorAll<HTMLInputElement>('.lock input'));
    const toggleLock = async (index: number) => {
      locks()[index].click();
      await stable();
    };
    const choose = async (value: string) => {
      field(`[formControlName="category"][value="${value}"]`).click();
      await stable();
    };
    const setPeriod = async (start = '19:00', end = '21:30', date = DAY, endDate = date) => {
      await choose('kamp');
      await setValue('[formControlName="startDate"]', date);
      await setValue('[formControlName="startTime"]', start);
      await setValue('[formControlName="endDate"]', endDate);
      await setValue('[formControlName="endTime"]', end);
    };
    const fillValidForm = async () => {
      await toggleLock(2);
      await toggleLock(3);
      await setPeriod();
      await setValue('#reason', 'Tenten drogen en opbergen na het najaarskamp.');
    };
    const submitForm = async () => {
      (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
      await stable();
    };
    const click = async (text: string) => {
      const button = Array.from(element.querySelectorAll('button')).find((b) =>
        b.textContent?.includes(text),
      ) as HTMLButtonElement;
      button.click();
      await stable();
    };
    const text = (selector: string) =>
      (element.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
    return {
      fixture,
      element,
      field,
      locks,
      toggleLock,
      choose,
      setValue,
      setPeriod,
      fillValidForm,
      submitForm,
      click,
      text,
    };
  }

  it('has a single h1 and no errors before the first submit', async () => {
    const { element } = await setup();

    expect(element.querySelectorAll('h1').length).toBe(1);
    expect(element.querySelector('.summary')).toBeNull();
    expect(element.querySelector('app-member-bar')).toBeTruthy();
  });

  it('shows the form, not the sign-in check, once it runs in the browser', async () => {
    const { element } = await setup();

    expect(element.querySelector('form')).toBeTruthy();
    expect(element.querySelector('.checking')).toBeNull();
  });

  it('lists every problem of an empty form and does not submit', async () => {
    const { element, submitForm, text } = await setup();
    await submitForm();

    expect(text('.summary__title')).toBe('Nog 3 dingen voor je kunt versturen');
    expect(element.querySelectorAll('.summary li').length).toBe(3);
    expect(text('#field-locks .error')).toBe('Kies minstens één slot.');
    expect(text('#field-category .error')).toBe('Kies een categorie.');
    expect(element.querySelector('.period')?.hasAttribute('hidden')).toBe(true);
    expect(text('#field-reason .error')).toBe('Vertel kort waarvoor je toegang nodig hebt.');
    expect(submit).not.toHaveBeenCalled();
  });

  it('marks invalid fields and lets the summary links focus them', async () => {
    const { element, field, choose, submitForm } = await setup();
    await choose('kamp');
    await submitForm();

    expect(field('[formControlName="startDate"]').getAttribute('aria-invalid')).toBe('true');
    expect(field('#reason').getAttribute('aria-invalid')).toBe('true');
    const link = element.querySelector('.summary li:last-child a') as HTMLAnchorElement;
    const event = new MouseEvent('click', { bubbles: true, cancelable: true });
    link.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(true);
    expect(link.getAttribute('href')).toBe('/toegang-aanvragen#field-reason');
  });

  it('switches between choosing all locks and none', async () => {
    const { locks, click, text } = await setup();
    expect(text('.link-button')).toBe('Alle sloten kiezen');

    await click('Alle sloten kiezen');
    expect(locks().every((lock) => lock.checked)).toBe(true);
    expect(text('.link-button')).toBe('Alles deselecteren');

    await click('Alles deselecteren');
    expect(locks().some((lock) => lock.checked)).toBe(false);
  });

  it('refuses an end that is not after the start', async () => {
    const { toggleLock, setPeriod, setValue, submitForm, text } = await setup();
    await toggleLock(0);
    await setPeriod('21:30', '19:00');
    await setValue('#reason', 'Tenten drogen en opbergen.');
    await submitForm();

    expect(text('#field-end .error')).toBe('De eindtijd moet na de starttijd liggen.');
    expect(submit).not.toHaveBeenCalled();
  });

  it('refuses a start in the past', async () => {
    const { toggleLock, setPeriod, setValue, submitForm, text } = await setup();
    await toggleLock(0);
    await setPeriod('08:00', '09:00', '2020-01-01');
    await setValue('#reason', 'Tenten drogen en opbergen.');
    await submitForm();

    expect(text('#field-start .error')).toBe('De starttijd ligt in het verleden.');
  });

  it('refuses a start or an end in the hour that occurs twice when the clocks go back', async () => {
    const { toggleLock, setPeriod, setValue, submitForm, text, element } = await setup();
    await toggleLock(0);
    await setValue('#reason', 'Tenten drogen en opbergen.');

    await setPeriod('02:30', '08:00', '2099-10-25');
    await submitForm();
    expect(text('#field-start .error')).toContain('twee keer voor');
    expect(submit).not.toHaveBeenCalled();

    await setPeriod('01:00', '02:30', '2099-10-25');
    await submitForm();
    expect(text('#field-end .error')).toContain('twee keer voor');
    expect(element.querySelector('#field-start .error')).toBeNull();
    expect(submit).not.toHaveBeenCalled();
  });

  it('accepts a period that spans the repeated hour with ends outside it', async () => {
    const { toggleLock, setPeriod, setValue, submitForm, element } = await setup();
    await toggleLock(0);
    await setValue('#reason', 'Tenten drogen en opbergen.');
    await setPeriod('01:00', '08:00', '2099-10-25');
    await submitForm();

    expect(element.querySelector('#field-start .error')).toBeNull();
    expect(element.querySelector('#field-end .error')).toBeNull();
    expect(submit).toHaveBeenCalled();
  });

  it('wants a reason of at least ten characters and counts them', async () => {
    const { toggleLock, setPeriod, setValue, submitForm, text } = await setup();
    await toggleLock(0);
    await setPeriod();
    await setValue('#reason', 'te kort');
    expect(text('.reason__count')).toBe('7 / 500');
    await submitForm();

    expect(text('#field-reason .error')).toBe('Vertel kort waarvoor je toegang nodig hebt.');
    expect(submit).not.toHaveBeenCalled();
  });

  it('keeps a compatible camp end date and clears an earlier one', async () => {
    const { setValue, field, choose } = await setup();
    await choose('kamp');
    await setValue('[formControlName="startDate"]', DAY);
    expect(field('[formControlName="endDate"]').value).toBe('');

    await setValue('[formControlName="endDate"]', NEXT_DAY);
    await setValue('[formControlName="startDate"]', '2099-06-03');
    expect(field('[formControlName="endDate"]').value).toBe(NEXT_DAY);

    await setValue('[formControlName="startDate"]', '2099-06-10');
    expect(field('[formControlName="endDate"]').value).toBe('');
  });

  it('summarises the period once it is valid', async () => {
    const { setPeriod, text, element } = await setup();
    expect(element.querySelector('.period__summary')).toBeNull();

    await setPeriod();
    expect(text('.period__summary')).toBe('donderdag 4 juni, 19:00 – 21:30 · 2 uur en 30 minuten');
  });

  describe('late access warning', () => {
    it('stays away while the period ends at 22:00 or earlier', async () => {
      const { setPeriod, element } = await setup();
      await setPeriod('19:00', '21:30');
      expect(element.querySelector('.late')).toBeNull();

      await setPeriod('19:00', '22:00');
      expect(element.querySelector('.late')).toBeNull();
    });

    it('warns that requests after 22:00 are denied unless the comment explains them', async () => {
      const { setPeriod, text, element } = await setup();
      await setPeriod('19:00', '23:00');

      expect(text('.late__title')).toBe('Toegang na 22.00 uur wordt standaard geweigerd');
      expect(text('.late')).toContain('worden afgewezen');
      expect(text('.late')).toContain('waarom het niet vóór 22.00 uur kan');
      expect(text('.late')).toContain('weekendkamp');
      expect(text('.late-region')).toContain('Toegang na 22.00 uur');
    });

    it('keeps its live region on the page, so screen readers announce the warning', async () => {
      const { setPeriod, element } = await setup();
      const region = () => element.querySelector('.late-region');
      expect(region()?.getAttribute('role')).toBe('status');
      expect(region()?.querySelector('.late')).toBeNull();

      await setPeriod('19:00', '23:00');
      expect(region()?.querySelector('.late')).toBeTruthy();
    });

    it('links the warning to the reason field while it shows', async () => {
      const { setPeriod, field } = await setup();
      expect(field('#reason').getAttribute('aria-describedby')).toBe('reason-hint');

      await setPeriod('19:00', '23:00');
      expect(field('#reason').getAttribute('aria-describedby')).toBe('reason-hint late-hint');
    });

    it('warns for access in the small hours, before 08:00', async () => {
      const { setPeriod, element } = await setup();
      await setPeriod('00:30', '03:00');
      expect(element.querySelector('.late')).toBeTruthy();

      await setPeriod('08:00', '10:00');
      expect(element.querySelector('.late')).toBeNull();
    });

    it('warns for a period of several days, whose nights are after 22:00', async () => {
      const { setPeriod, element } = await setup();
      await setPeriod('18:00', '14:00', DAY, '2099-06-06');
      expect(element.querySelector('.late')).toBeTruthy();
    });

    it('goes away again when the period is moved before 22:00, and does not block sending', async () => {
      const { fillValidForm, setPeriod, setValue, submitForm, element } = await setup();
      await fillValidForm();
      await setPeriod('20:00', '23:00');
      expect(element.querySelector('.late')).toBeTruthy();

      await setValue('[formControlName="endTime"]', '21:45');
      expect(element.querySelector('.late')).toBeNull();

      await setValue('[formControlName="endTime"]', '23:00');
      await submitForm();
      expect(submit).toHaveBeenCalledTimes(1);
    });
  });

  it('submits the request, then shows what was sent', async () => {
    const { fillValidForm, submitForm, text, element } = await setup();
    await fillValidForm();
    await submitForm();

    // 19:00 and 21:30 in Amsterdam in June (UTC+2): the API receives instants, not wall-clock times.
    expect(submit).toHaveBeenCalledWith({
      category: 'kamp',
      locks: ['magazijn-binnendeur', 'magazijn-buitendeur'],
      start: `${DAY}T17:00:00.000Z`,
      end: `${DAY}T19:30:00.000Z`,
      reason: 'Tenten drogen en opbergen na het najaarskamp.',
    });
    expect(element.querySelector('form')).toBeNull();
    expect(text('.sent h2')).toBe('Aanvraag verstuurd');
    const details = text('.sent__details');
    expect(details).toContain('Kamp');
    expect(details).toContain('Magazijn binnendeur, Magazijn buitendeur');
    expect(details).toContain('Tenten drogen en opbergen na het najaarskamp.');
    // The confirmation still shows what the visitor typed: clubhouse time, not UTC.
    expect(details).toContain('19:00');
    expect(details).toContain('21:30');
    expect(text('.sent__status')).toContain('Openstaand');
    expect(text('.sent__status')).toContain('Ingediend vandaag om');
  });

  it.each([
    [
      'approved',
      true,
      'Aanvraag goedgekeurd',
      'Je krijgt de bevestiging ook per e-mail.',
      'Goedgekeurd',
    ],
    ['approved', false, 'Aanvraag goedgekeurd', 'Er is geen bevestigingsmail', 'Goedgekeurd'],
    [
      'approved-without-locks',
      false,
      'Aanvraag goedgekeurd',
      'staat nog niet klaar. Heb je die binnenkort nodig? Neem dan contact op met het bestuur.',
      'Goedgekeurd, sloten nog niet klaar',
    ],
    ['pending', false, 'Aanvraag verstuurd', 'Het bestuur bekijkt hem', 'Openstaand'],
    [
      'rejected',
      false,
      'Aanvraag afgewezen',
      'Een beheerder heeft je aanvraag meteen bekeken en afgewezen.',
      'Afgewezen',
    ],
    ['rejected', true, 'Aanvraag afgewezen', 'Je krijgt hierover ook een e-mail.', 'Afgewezen'],
  ])(
    'confirms a request that is %s (mailed: %s)',
    async (outcome, mailed, title, message, status) => {
      submit.mockResolvedValue({ outcome, mailed });
      const { fillValidForm, submitForm, text, element } = await setup();
      await fillValidForm();
      await submitForm();

      expect(text('.sent h2')).toBe(title);
      expect(text('.sent__head p')).toContain(message);
      expect(text('.sent__status .pill')).toBe(status);
      expect(element.querySelector('.pill--green') !== null).toBe(outcome === 'approved');
      expect(document.activeElement).toBe(element.querySelector('.sent h2'));
      if (!mailed) {
        expect(text('.sent__head p')).not.toContain('per e-mail.');
        expect(text('.sent__head p')).not.toContain('ook een e-mail');
      }
      // Nobody may have been told, and retrying the locks mails nobody, so neither is promised.
      if (outcome === 'approved-without-locks') {
        expect(text('.sent__head p')).not.toMatch(/e-mail|bericht gekregen/);
      }
      const rejected = outcome === 'rejected';
      expect(element.querySelector('.pill--red') !== null).toBe(rejected);
      expect(element.querySelector('.sent__icon--rejected') !== null).toBe(rejected);
    },
  );

  it('shows on the category that no requests are taken in it, until another is chosen', async () => {
    submit.mockRejectedValue(new CategoryBlockedError());
    const { fillValidForm, submitForm, choose, setPeriod, element, field, text } = await setup();
    await fillValidForm();
    await submitForm();

    expect(text('#field-category .error')).toContain('geen aanvragen aangenomen');
    expect(text('.summary')).toContain('geen aanvragen aangenomen');
    expect(document.activeElement).toBe(element.querySelector('.summary'));
    expect(field('#reason').value).toBe('Tenten drogen en opbergen na het najaarskamp.');

    await submitForm();
    expect(submit).toHaveBeenCalledOnce();

    await choose('overig');
    expect(element.querySelector('#field-category .error')).toBeNull();
    await setPeriod();
    expect(element.querySelector('#field-category .error')).toBeNull();
  });

  it('keeps the locks for a new period', async () => {
    const { fillValidForm, submitForm, click, locks, field, element } = await setup();
    await fillValidForm();
    await submitForm();
    await click('Zelfde sloten, andere periode');

    expect(element.querySelector('form')).toBeTruthy();
    expect(locks().map((lock) => lock.checked)).toEqual([false, false, true, true]);
    expect(field('[formControlName="startDate"]').value).toBe('');
    expect(field('#reason').value).toBe('');
    expect(element.querySelector('.summary')).toBeNull();
  });

  it('starts over with an empty form', async () => {
    const { fillValidForm, submitForm, click, locks, element } = await setup();
    await fillValidForm();
    await submitForm();
    await click('Nog een aanvraag indienen');

    expect(element.querySelector('form')).toBeTruthy();
    expect(locks().some((lock) => lock.checked)).toBe(false);
  });

  it('keeps the input and says so when sending fails', async () => {
    submit.mockRejectedValue(new Error('down'));
    const { fillValidForm, submitForm, element, field, text } = await setup();
    await fillValidForm();
    await submitForm();

    expect(text('.alert--error')).toBe('Het versturen is niet gelukt. Probeer het later opnieuw.');
    expect(element.querySelector('.sent')).toBeNull();
    expect(field('#reason').value).toBe('Tenten drogen en opbergen na het najaarskamp.');
    expect((element.querySelector('button[type="submit"]') as HTMLButtonElement).disabled).toBe(
      false,
    );
  });

  it('tells a member Bold does not know which address to fix, keeps the input and links the contact form', async () => {
    submit.mockRejectedValue(new BoldUserNotFoundError('jan@scpp.nl'));
    const { fillValidForm, submitForm, element, field, text } = await setup();
    await fillValidForm();
    await submitForm();

    const alert = text('.alert--error');
    expect(alert).toContain('Je aanvraag is niet verstuurd');
    expect(alert).toContain('Bold kent geen account');
    expect(alert).toContain('(jan@scpp.nl)');
    expect(alert).toContain('Gebruik in Bold hetzelfde e-mailadres');
    expect(alert).not.toContain('Het versturen is niet gelukt');
    const link = element.querySelector('.alert--error a') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('/contact');
    expect(link.target).toBe('_blank');
    expect(link.rel).toContain('noopener');
    expect(element.querySelector('.sent')).toBeNull();
    expect(field('#reason').value).toBe('Tenten drogen en opbergen na het najaarskamp.');
    expect((element.querySelector('button[type="submit"]') as HTMLButtonElement).disabled).toBe(
      false,
    );
  });

  it('names the account of the rejected request, not another one this tab knows of', async () => {
    // Signing in again in a second tab may have changed the account: only what the request was made with is told.
    submit.mockRejectedValue(new BoldUserNotFoundError('nieuw.account@scpp.nl'));
    const { fillValidForm, submitForm, text } = await setup();
    await fillValidForm();
    await submitForm();

    expect(text('.alert--error')).toContain('(nieuw.account@scpp.nl)');
    expect(text('.alert--error')).not.toContain('jan@scpp.nl');
  });

  it('gives the message without an address when the account of the request is not known', async () => {
    submit.mockRejectedValue(new BoldUserNotFoundError());
    const { fillValidForm, submitForm, text } = await setup();
    await fillValidForm();
    await submitForm();

    const alert = text('.alert--error');
    expect(alert).toContain('Bold kent geen account met het e-mailadres waarmee je bent ingelogd.');
    expect(alert).not.toContain('@');
  });

  it.each([
    ['Bold does not know the member', new BoldUserNotFoundError('jan@scpp.nl')],
    ['sending fails', new Error('down')],
    ['the session has ended', new SessionExpiredError()],
  ])('moves focus to the message when %s, so it is seen below a long form', async (_, error) => {
    submit.mockRejectedValue(error);
    const { fillValidForm, submitForm, element } = await setup();
    await fillValidForm();
    await submitForm();

    expect(document.activeElement).toBe(element.querySelector('.alert--error'));
  });

  it('sends winter times as UTC+1', async () => {
    const { toggleLock, setPeriod, setValue, submitForm } = await setup();
    await toggleLock(0);
    await setPeriod('19:00', '21:30', '2099-01-15');
    await setValue('#reason', 'Tenten drogen en opbergen na het najaarskamp.');
    await submitForm();

    expect(submit).toHaveBeenCalledWith(
      expect.objectContaining({
        start: '2099-01-15T18:00:00.000Z',
        end: '2099-01-15T20:30:00.000Z',
      }),
    );
  });

  it('asks to sign in again, in a new tab, and keeps the input when the session has ended', async () => {
    submit.mockRejectedValue(new SessionExpiredError());
    const { fillValidForm, submitForm, element, field, text } = await setup();
    await fillValidForm();
    await submitForm();

    expect(text('.alert--error')).toContain('Je bent niet meer ingelogd');
    expect(text('.alert--error')).not.toContain('Het versturen is niet gelukt');
    const link = element.querySelector('.alert--error a') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe(
      'https://auth.example.org/auth/google?return=%2Ftoegang-aanvragen',
    );
    expect(link.target).toBe('_blank');
    expect(link.rel).toContain('noopener');
    expect(element.querySelector('.sent')).toBeNull();
    expect(field('#reason').value).toBe('Tenten drogen en opbergen na het najaarskamp.');
    expect((element.querySelector('button[type="submit"]') as HTMLButtonElement).disabled).toBe(
      false,
    );
  });

  it('names the lock group with a legend that is the first child of its fieldset', async () => {
    const { element } = await setup();
    const fieldset = element.querySelector('#field-locks') as HTMLFieldSetElement;

    expect(fieldset.firstElementChild?.tagName).toBe('LEGEND');
    expect(fieldset.firstElementChild?.textContent?.trim()).toBe('Sloten');
  });

  it('has one date for each non-camp category and removes the camp end date', async () => {
    const { choose, element, setPeriod, field, toggleLock, setValue, submitForm } = await setup();
    for (const category of [
      'draaidag',
      'afwijkende-draaidag',
      'ophalen-uitleen-materiaal',
      'voorbereiden-opruimen-programma',
      'overig',
    ]) {
      await setPeriod('14:00', '18:00', DAY, NEXT_DAY);
      await choose(category);
      expect(element.querySelector('[formControlName="endDate"]')).toBeNull();
      expect(field('[formControlName="startTime"]').value).toBe('14:00');
      if (category === 'draaidag') {
        expect(element.querySelector('#saturday-value')?.textContent).toBe('Kies een datum');
      } else {
        expect(field('[formControlName="startDate"]').value).toBe(DAY);
      }
    }
    await toggleLock(0);
    await setValue('#reason', 'We ruimen het materiaal op.');
    await submitForm();
    expect(submit).toHaveBeenCalledWith(
      expect.objectContaining({
        category: 'overig',
        start: `${DAY}T12:00:00.000Z`,
        end: `${DAY}T16:00:00.000Z`,
      }),
    );
  });

  it('interprets 00:00 as the end of the selected day for a one-day request', async () => {
    const { fillValidForm, choose, setValue, text, submitForm } = await setup();
    await fillValidForm();
    await choose('afwijkende-draaidag');
    await setValue('[formControlName="endTime"]', '00:00');

    expect(text('#end-midnight-hint')).toBe('00:00 is het einde van de gekozen dag.');
    expect(text('.period__summary')).toContain('5 uur');
    expect(text('.late')).toContain('22.00 uur');
    await submitForm();

    expect(submit).toHaveBeenCalledWith(
      expect.objectContaining({ category: 'afwijkende-draaidag', end: `${DAY}T22:00:00.000Z` }),
    );
  });

  it('presents field errors from the API and preserves the request while it is corrected', async () => {
    submit.mockRejectedValueOnce(
      new HttpErrorResponse({
        status: 400,
        error: {
          error: {
            code: 'validation-failed',
            fields: { start: ['Invalid start.'], end: ['Invalid period.'] },
          },
        },
      }),
    );
    const { fillValidForm, submitForm, text, field, setValue } = await setup();
    await fillValidForm();
    await submitForm();
    expect(text('#start-error')).toBe('Controleer de startdatum en starttijd.');
    expect(text('#end-error')).toBe('Controleer de eindtijd en bij een kamp ook de einddatum.');
    expect(field('#reason').value).toContain('Tenten drogen');
    await setValue('[formControlName="endTime"]', '21:00');
    expect(text('#end-error')).toBe('');
    await submitForm();
    expect(text('.sent h2')).toBe('Aanvraag verstuurd');
  });

  it('confirms what was sent, even if the form changes while sending', async () => {
    let finish!: (answer: LockAccessSubmission) => void;
    submit.mockReturnValue(new Promise<LockAccessSubmission>((resolve) => (finish = resolve)));
    const { fixture, fillValidForm, submitForm, element, text } = await setup();
    await fillValidForm();
    await submitForm();

    const toggle = element.querySelector('.locks__all') as HTMLButtonElement;
    expect(toggle.disabled).toBe(true);
    // Even a change that slips past the disabled controls must not reach the confirmation.
    const component = fixture.componentInstance as unknown as {
      form: { controls: { locks: { setValue(value: Record<string, boolean>): void } } };
    };
    component.form.controls.locks.setValue({
      'voordeur-grote-gebouw': true,
      'voordeur-kleine-gebouw': true,
      'magazijn-binnendeur': true,
      'magazijn-buitendeur': true,
    });
    finish({ outcome: 'pending', mailed: false });
    await fixture.whenStable();

    expect(submit.mock.calls[0][0].locks).toEqual(['magazijn-binnendeur', 'magazijn-buitendeur']);
    const details = text('.sent__details');
    expect(details).toContain('Kamp');
    expect(details).toContain('Magazijn binnendeur, Magazijn buitendeur');
    expect(details).not.toContain('Voordeur');
  });

  it('re-checks the start against the clock on every submit', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    // 18:59 at the clubhouse (summer time, UTC+2).
    vi.setSystemTime(new Date('2099-06-04T16:59:00Z'));
    const { fixture, element, toggleLock, setPeriod, setValue, submitForm, text } = await setup();
    await submitForm();
    await toggleLock(0);
    await setPeriod('19:00', '21:30');
    await setValue('#reason', 'Tenten drogen en opbergen.');
    expect(element.querySelector('.summary')).toBeNull();

    // A minute later the same start has passed, without any edit in between.
    vi.setSystemTime(new Date('2099-06-04T17:01:00Z'));
    await submitForm();
    await fixture.whenStable();

    expect(text('#field-start .error')).toBe('De starttijd ligt in het verleden.');
    expect(text('.summary__title')).toBe('Nog één ding voor je kunt versturen');
    expect(document.activeElement).toBe(element.querySelector('.summary'));
    expect(submit).not.toHaveBeenCalled();
  });

  it('checks a past start in clubhouse time, whatever the browser time zone', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    // 10:15 at the clubhouse in winter (UTC+1), so 10:00 that day has passed.
    vi.setSystemTime(new Date('2099-01-15T09:15:00Z'));
    const { toggleLock, setPeriod, setValue, submitForm, text } = await setup();
    await toggleLock(0);
    await setPeriod('10:00', '12:00', '2099-01-15');
    await setValue('#reason', 'Tenten drogen en opbergen.');
    await submitForm();

    expect(text('#field-start .error')).toBe('De starttijd ligt in het verleden.');
    expect(submit).not.toHaveBeenCalled();
  });
  describe('blocked periods', () => {
    const rented = {
      start: new Date('2099-06-04T05:00:00Z'),
      end: new Date('2099-06-04T16:00:00Z'),
    };

    it('loads the blocked periods of the coming three months when the form shows', async () => {
      await setup();

      const today = clubhouseNow().date;
      expect(listBlocked).toHaveBeenCalledTimes(1);
      expect(listBlocked).toHaveBeenCalledWith(today, addMonths(today, 3));
    });

    it('shows nothing about the rented times before a period is picked, or for a free one', async () => {
      listBlocked.mockResolvedValue([
        rented,
        { start: new Date('2099-06-11T05:00:00Z'), end: new Date('2099-06-11T11:00:00Z') },
      ]);
      const { element, setPeriod, text } = await setup();

      expect(element.querySelector('.reserved')).toBeNull();
      expect(element.querySelector('.reserved__list')).toBeNull();
      expect(text('.blocked')).not.toContain('verhuurd');

      await setPeriod('19:00', '21:30');

      expect(element.querySelector('.reserved')).toBeNull();
      expect(text('.blocked')).not.toContain('verhuurd');
    });

    it('warns as soon as the period overlaps a rental, naming only the overlapping times', async () => {
      listBlocked.mockResolvedValue([
        rented,
        { start: new Date('2099-06-11T05:00:00Z'), end: new Date('2099-06-11T11:00:00Z') },
      ]);
      const { element, setPeriod, text } = await setup();

      await setPeriod('17:00', '19:00');

      expect(text('.reserved__title')).toBe('Het clubhuis is in deze periode verhuurd');
      const items = Array.from(element.querySelectorAll('.reserved__list li')).map((item) =>
        (item.textContent ?? '').trim(),
      );
      expect(items).toEqual(['do 4 jun 2099, 07:00 – 18:00']);
      // Nothing was submitted yet, so it is a warning and not yet the reason a send was refused.
      expect(element.querySelector('.reserved--error')).toBeNull();
      expect(element.querySelector('.summary')).toBeNull();
    });

    it('announces only the title and how many rentals overlap, not the list of times', async () => {
      listBlocked.mockResolvedValue([
        rented,
        { start: new Date('2099-06-11T05:00:00Z'), end: new Date('2099-06-11T11:00:00Z') },
        { start: new Date('2099-06-18T05:00:00Z'), end: new Date('2099-06-18T11:00:00Z') },
      ]);
      const { element, setPeriod, text } = await setup();
      const announced = () =>
        Array.from(element.querySelectorAll('.blocked__region p')).map((p) =>
          p.textContent?.trim(),
        );

      await setPeriod('17:00', '19:00');
      expect(announced()).toEqual([
        'Het clubhuis is in deze periode verhuurd',
        'Je periode overlapt met 1 verhuurde tijd.',
      ]);

      await setPeriod('17:00', '19:00', DAY, '2099-06-30');
      expect(announced()).toEqual([
        'Het clubhuis is in deze periode verhuurd',
        'Je periode overlapt met 3 verhuurde tijden.',
      ]);
      // The times are in the same visible box, outside the live region.
      expect(element.querySelectorAll('.reserved .reserved__list li').length).toBe(3);
      expect(element.querySelector('.blocked__region .reserved__list')).toBeNull();
      expect(text('.blocked__region')).not.toContain('07:00');
    });

    it('keeps the live region on the page while nothing overlaps, so the warning is announced', async () => {
      listBlocked.mockResolvedValue([rented]);
      const { element, setPeriod } = await setup();
      const region = element.querySelector('.blocked__region');
      expect(region?.getAttribute('role')).toBe('status');
      expect(region?.textContent?.trim()).toBe('');

      await setPeriod('17:00', '19:00');
      expect(element.querySelector('.blocked__region')).toBe(region);
      expect(region?.textContent).toContain('verhuurd');

      await setPeriod('19:00', '21:30');
      expect(element.querySelector('.blocked__region')).toBe(region);
      expect(region?.textContent?.trim()).toBe('');
    });

    it('refuses a period that overlaps one, shows the error and does not submit', async () => {
      listBlocked.mockResolvedValue([rented]);
      const { element, toggleLock, setPeriod, setValue, submitForm, text } = await setup();
      await toggleLock(0);
      await setPeriod('17:00', '19:00');
      await setValue('#reason', 'Tenten drogen en opbergen.');
      expect(element.querySelector('.reserved--error')).toBeNull();

      await submitForm();

      expect(submit).not.toHaveBeenCalled();
      expect(element.querySelector('.reserved--error')).toBeTruthy();
      expect(text('.summary')).toContain('In deze periode is het clubhuis verhuurd');
      expect(text('.summary__title')).toBe('Nog één ding voor je kunt versturen');
      expect(document.activeElement).toBe(element.querySelector('.summary'));
      expect(element.querySelector('.alert--error')).toBeNull();
    });

    it('links the error in the summary to the blocked periods', async () => {
      listBlocked.mockResolvedValue([rented]);
      const { element, toggleLock, setPeriod, setValue, submitForm } = await setup();
      await toggleLock(0);
      await setPeriod('17:00', '19:00');
      await setValue('#reason', 'Tenten drogen en opbergen.');
      await submitForm();

      (element.querySelector('.summary a') as HTMLAnchorElement).click();

      expect(document.activeElement).toBe(element.querySelector('#field-period'));
    });

    it('lets a period through that starts when a blocked period ends', async () => {
      listBlocked.mockResolvedValue([rented]);
      const { toggleLock, setPeriod, setValue, submitForm } = await setup();
      await toggleLock(0);
      await setValue('#reason', 'Tenten drogen en opbergen.');

      await setPeriod('18:00', '20:00');
      await submitForm();
      expect(submit).toHaveBeenCalledTimes(1);
    });

    it('lets a period through that ends where a blocked period starts', async () => {
      listBlocked.mockResolvedValue([rented]);
      const { toggleLock, setPeriod, setValue, submitForm } = await setup();
      await toggleLock(0);
      await setValue('#reason', 'Tenten drogen en opbergen.');

      await setPeriod('05:00', '07:00');
      await submitForm();

      expect(submit).toHaveBeenCalledTimes(1);
    });

    it('takes the error away when the period changes to a free one', async () => {
      listBlocked.mockResolvedValue([rented]);
      const { element, toggleLock, setPeriod, setValue, submitForm } = await setup();
      await toggleLock(0);
      await setPeriod('17:00', '19:00');
      await setValue('#reason', 'Tenten drogen en opbergen.');
      await submitForm();
      expect(element.querySelector('.reserved--error')).toBeTruthy();

      await setPeriod('18:00', '20:00');

      expect(element.querySelector('.reserved')).toBeNull();
      expect(element.querySelector('.summary')).toBeNull();
    });

    it('loads the periods the chosen period covers when it reaches past the loaded ones', async () => {
      const { setPeriod } = await setup();
      const today = clubhouseNow().date;
      listBlocked.mockClear();

      await setPeriod('19:00', '21:30', addDays(today, 5));
      expect(listBlocked).not.toHaveBeenCalled();

      await setPeriod('19:00', '21:30', addDays(today, 5), addDays(today, 200));
      expect(listBlocked).toHaveBeenCalledTimes(1);
      expect(listBlocked).toHaveBeenLastCalledWith(today, addDays(today, 200));
    });

    it('asks for no more than the access API gives, and not again for a period further away', async () => {
      const { setPeriod } = await setup();
      const today = clubhouseNow().date;
      listBlocked.mockClear();

      const far = addDays(today, 800);
      await setPeriod('19:00', '21:30', far);
      await setPeriod('20:00', '22:30', far);

      expect(listBlocked).toHaveBeenCalledTimes(1);
      expect(listBlocked).toHaveBeenCalledWith(today, addDays(today, 731));
    });

    it('refuses a period that overlaps one that its own load brought in', async () => {
      const { element, toggleLock, setPeriod, setValue, submitForm } = await setup();
      listBlocked.mockResolvedValue([rented]);
      await toggleLock(0);
      await setPeriod('17:00', '19:00');
      await setValue('#reason', 'Tenten drogen en opbergen.');

      await submitForm();

      expect(submit).not.toHaveBeenCalled();
      expect(element.querySelector('.reserved--error')).toBeTruthy();
    });

    it('shows the same error when the API refuses a period the list did not show, and loads the list again', async () => {
      submit.mockRejectedValue(new PeriodReservedError());
      const { element, fillValidForm, submitForm, text, setPeriod } = await setup();
      await fillValidForm();
      listBlocked.mockClear();
      listBlocked.mockResolvedValue([
        { start: new Date('2099-06-04T15:00:00Z'), end: new Date('2099-06-04T21:00:00Z') },
      ]);

      await submitForm();

      expect(submit).toHaveBeenCalledTimes(1);
      expect(element.querySelector('.reserved--error')).toBeTruthy();
      expect(text('.summary')).toContain('In deze periode is het clubhuis verhuurd');
      expect(text('.summary__title')).toBe('Nog één ding voor je kunt versturen');
      expect(document.activeElement).toBe(element.querySelector('.summary'));
      expect(element.querySelector('.alert--error')).toBeNull();
      expect(element.querySelector('.sent')).toBeNull();
      expect(listBlocked).toHaveBeenCalled();
      expect(text('.reserved__list')).toBe('do 4 jun 2099, 17:00 – 23:00');
      expect(element.querySelector('form')).toBeTruthy();

      await setPeriod('06:00', '08:00');
      expect(element.querySelector('.reserved')).toBeNull();
    });

    it('does not say the request can be sent while the period is refused, only while it is free', async () => {
      submit.mockRejectedValue(new PeriodReservedError());
      const { element, fillValidForm, submitForm, setPeriod, text } = await setup();
      await fillValidForm();
      // The list cannot be loaded again after the refusal.
      listBlocked.mockRejectedValue(new Error('down'));

      await submitForm();

      expect(element.querySelector('.reserved--error')).toBeTruthy();
      expect(element.querySelector('.blocked__failed')).toBeNull();
      expect(text('.blocked')).not.toContain('Je kunt je aanvraag wel versturen');

      await setPeriod('06:00', '08:00');

      expect(element.querySelector('.reserved')).toBeNull();
      expect(text('.blocked__failed')).toContain('De verhuurde tijden konden niet worden geladen.');
    });

    it('keeps the error for the refused period while the form holds it, even when the list shows nothing', async () => {
      submit.mockRejectedValue(new PeriodReservedError());
      const { element, fillValidForm, submitForm } = await setup();
      await fillValidForm();

      await submitForm();
      await submitForm();

      expect(submit).toHaveBeenCalledTimes(1);
      expect(element.querySelector('.reserved--error')).toBeTruthy();
      expect(element.querySelector('.reserved__list')).toBeNull();
    });

    it('works without the blocked periods and says so quietly when they cannot be loaded', async () => {
      listBlocked.mockRejectedValue(new Error('down'));
      const { element, fillValidForm, submitForm, text } = await setup();

      expect(text('.blocked__failed')).toContain('De verhuurde tijden konden niet worden geladen.');
      expect(element.querySelector('.blocked [role="status"]')).toBeTruthy();
      expect(element.querySelector('.alert')).toBeNull();
      expect(element.querySelector('.summary')).toBeNull();

      await fillValidForm();
      await submitForm();

      expect(submit).toHaveBeenCalledTimes(1);
      expect(element.querySelector('.sent')).toBeTruthy();
    });

    it('does not ask again for every change after a failed load', async () => {
      listBlocked.mockRejectedValue(new Error('down'));
      const { setPeriod } = await setup();
      listBlocked.mockClear();

      await setPeriod('19:00', '21:30', DAY, NEXT_DAY);

      expect(listBlocked).not.toHaveBeenCalled();
    });

    it('does not hold a list that could not be refreshed against the member', async () => {
      listBlocked.mockResolvedValue([rented]);
      const { element, toggleLock, setPeriod, setValue, submitForm, text } = await setup();
      listBlocked.mockRejectedValue(new Error('down'));
      // This end lies past the three months that were loaded, so the list is asked for again, and that fails.
      await setPeriod('06:00', '08:00', DAY, NEXT_DAY);
      expect(text('.blocked__failed')).toContain('De verhuurde tijden konden niet worden geladen.');
      // Back to the hours the old list had as rented: the page says the access API will check, and it must.
      await setPeriod('17:00', '19:00');
      await toggleLock(0);
      await setValue('#reason', 'Tenten drogen en opbergen.');

      await submitForm();

      expect(element.querySelector('.reserved')).toBeNull();
      expect(submit).toHaveBeenCalledTimes(1);
      expect(element.querySelector('.sent')).toBeTruthy();
    });

    it('forgets the refusal when the period changes, so a period that was released can be sent again', async () => {
      submit.mockRejectedValueOnce(new PeriodReservedError());
      const { element, fillValidForm, submitForm, setPeriod } = await setup();
      await fillValidForm();
      await submitForm();
      expect(element.querySelector('.reserved--error')).toBeTruthy();

      await setPeriod('06:00', '08:00');
      expect(element.querySelector('.reserved')).toBeNull();

      // The booking was released in the meantime: back at the refused period, the list shows nothing and nothing refuses it.
      await setPeriod();
      expect(element.querySelector('.reserved')).toBeNull();
      await submitForm();

      expect(submit).toHaveBeenCalledTimes(2);
      expect(element.querySelector('.sent')).toBeTruthy();
    });

    it('still names the periods in clubhouse time when the visitor is in another time zone', async () => {
      // The list is formatted in Europe/Amsterdam, not in the zone of the machine the tests run on.
      listBlocked.mockResolvedValue([
        { start: new Date('2099-06-04T22:30:00Z'), end: new Date('2099-06-05T04:00:00Z') },
      ]);
      const { setPeriod, text } = await setup();

      await setPeriod('01:00', '03:00', NEXT_DAY);

      expect(text('.reserved__list')).toBe('vr 5 jun 2099, 00:30 – 06:00');
    });
  });
});
