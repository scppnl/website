import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import {
  BookingSlotUnavailableError,
  BookingSubmissionConflictError,
} from '../../booking/booking-errors';
import { BookingRequestService } from '../../booking/booking-request.service';
import { BOOKING_TURNSTILE_SITE_KEY } from '../../booking/booking-turnstile';
import { TurnstileLoader, WidgetOptions } from '../../contact/turnstile-loader';
import { Booking } from './booking';

/** Far enough ahead that the "not in the past" rule never trips these tests. */
const RENTAL_DATE = '2099-06-04';
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;

describe('Booking', () => {
  const submit = vi.fn().mockResolvedValue(undefined);
  const takenDayparts = vi.fn().mockResolvedValue([]);
  let options: WidgetOptions;
  const api = {
    render: vi.fn((_element: HTMLElement, value: WidgetOptions) => {
      options = value;
      return 'booking-widget';
    }),
    reset: vi.fn(),
    remove: vi.fn(),
  };

  beforeEach(async () => {
    vi.clearAllMocks();
    submit.mockResolvedValue(undefined);
    takenDayparts.mockResolvedValue([]);
    await TestBed.configureTestingModule({
      imports: [Booking],
      providers: [
        provideRouter([]),
        { provide: BookingRequestService, useValue: { submit, takenDayparts, available: true } },
        { provide: BOOKING_TURNSTILE_SITE_KEY, useValue: 'booking-key' },
        { provide: TurnstileLoader, useValue: { load: async () => api } },
      ],
    }).compileComponents();
  });

  async function setup() {
    const fixture = TestBed.createComponent(Booking);
    await fixture.whenStable();
    options.callback('fresh-token');
    const element = fixture.nativeElement as HTMLElement;
    const setValue = (id: string, value: string) => {
      const input = element.querySelector(`#${id}`) as HTMLInputElement | HTMLSelectElement;
      input.value = value;
      input.dispatchEvent(new Event(input instanceof HTMLSelectElement ? 'change' : 'input'));
    };
    const chooseBuilding = (id: string) =>
      (element.querySelector(`input[name="building"][value="${id}"]`) as HTMLInputElement).click();
    /** The dagdelen in day order: 0 is ochtend, 1 is middag, 2 is avond. */
    const toggleDaypart = (index: number) =>
      (element.querySelectorAll('.daypart-card input')[index] as HTMLInputElement).click();
    const fillValidForm = () => {
      setValue('name', 'Jan Jansen');
      setValue('email', 'jan@example.nl');
      chooseBuilding('beide');
      setValue('groupType', 'business');
      setValue('guests', '20');
      setValue('date', RENTAL_DATE);
      toggleDaypart(0);
      toggleDaypart(1);
      (element.querySelector('#acceptRules') as HTMLInputElement).click();
    };
    const submitForm = async () => {
      (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
      await fixture.whenStable();
    };
    const text = (selector: string) =>
      (element.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
    return {
      fixture,
      element,
      setValue,
      chooseBuilding,
      toggleDaypart,
      fillValidForm,
      submitForm,
      text,
    };
  }

  it('shows required-field errors and does not submit an empty form', async () => {
    const { element, submitForm } = await setup();
    await submitForm();

    expect(element.querySelectorAll('.error').length).toBeGreaterThan(0);
    expect(submit).not.toHaveBeenCalled();
  });

  it('requires a building choice', async () => {
    const { element, setValue, submitForm } = await setup();
    setValue('name', 'Jan Jansen');
    await submitForm();

    expect(element.textContent).toContain('Kies het gebouw dat u wilt huren.');
    expect(element.querySelector('input[name="building"]:checked')).toBeNull();
    expect(submit).not.toHaveBeenCalled();
  });

  it('requires at least one dagdeel', async () => {
    const { element, fillValidForm, toggleDaypart, submitForm } = await setup();
    fillValidForm();
    toggleDaypart(0);
    toggleDaypart(1);
    await submitForm();

    expect(element.textContent).toContain('Kies minstens één dagdeel.');
    expect(submit).not.toHaveBeenCalled();
  });

  it('rejects a date in the past', async () => {
    const { element, fillValidForm, setValue, submitForm } = await setup();
    fillValidForm();
    setValue('date', '2001-01-01');
    await submitForm();

    expect(element.textContent).toContain('Kies een datum in de toekomst.');
    expect(submit).not.toHaveBeenCalled();
  });

  it('rejects more guests than the clubhouse holds', async () => {
    const { element, fillValidForm, setValue, submitForm } = await setup();
    fillValidForm();
    setValue('guests', '46');
    await submitForm();

    expect(element.textContent).toContain(
      'Er kunnen maximaal 45 personen tegelijk op het terrein.',
    );
    expect(submit).not.toHaveBeenCalled();
  });

  describe('price calculator', () => {
    it('asks for a building and a dagdeel before it shows a price', async () => {
      const { fixture, text, chooseBuilding, toggleDaypart } = await setup();
      expect(text('.summary__calc .price-total__amount')).toBe('€ –');
      expect(text('.summary__calc .price-hint')).toContain(
        'Kies een gebouw en minstens één dagdeel',
      );

      chooseBuilding('groot');
      await fixture.whenStable();
      expect(text('.summary__calc .price-hint')).toContain('Kies nog minstens één dagdeel');

      toggleDaypart(0);
      await fixture.whenStable();
      expect(text('.summary__calc .price-total__amount')).toBe('€ 75,00');
    });

    it('works out the rent while the renter chooses, without a deposit', async () => {
      const { fixture, text, chooseBuilding, toggleDaypart, setValue } = await setup();
      chooseBuilding('groot');
      setValue('date', RENTAL_DATE);
      toggleDaypart(0);
      toggleDaypart(1);
      await fixture.whenStable();

      const summary = text('.summary__calc');
      expect(text('.summary__calc .price-total__amount')).toBe('€ 150,00');
      expect(summary).toContain('2 dagdelen × € 75,00');
      expect(text('.summary__calc .price-row--muted')).toContain('Gas, water en elektra');
      expect(text('.summary__calc .price-row--muted')).toContain('inbegrepen');
      expect(summary).toContain('Dit is het volledige bedrag');
      expect(summary.replace(/geen borg/gi, '')).not.toMatch(/borg|€ 250/i);
      expect(summary).toContain('08:00 – 17:00');
      expect(summary).toContain('Huur € 150,00');
      expect(summary).not.toContain('Na oplevering');
      const timeline = (fixture.nativeElement as HTMLElement).querySelector('app-payment-timeline');
      expect(timeline?.querySelectorAll('li')).toHaveLength(3);

      toggleDaypart(2);
      await fixture.whenStable();
      expect(text('.summary__calc .price-total__amount')).toBe('€ 225,00');
      expect(text('.dayparts__summary')).toContain('3 dagdelen');
    });

    it('prices a single dagdeel in the singular', async () => {
      const { fixture, text, chooseBuilding, toggleDaypart } = await setup();
      chooseBuilding('terrein');
      toggleDaypart(2);
      await fixture.whenStable();

      expect(text('.summary__calc')).toContain('1 dagdeel × € 40,00');
      expect(text('.summary__calc .price-total__amount')).toBe('€ 40,00');
    });

    it('shows the same price in the total bar on phones', async () => {
      const { fixture, text, chooseBuilding, toggleDaypart } = await setup();
      expect(text('.total-bar__amount')).toBe('€ –');

      chooseBuilding('klein');
      toggleDaypart(0);
      toggleDaypart(1);
      await fixture.whenStable();

      expect(text('.total-bar__amount')).toBe('€ 90,00');
      expect(text('.total-bar__note')).toContain('2 dagdelen · alles inbegrepen');
    });

    it('offers the whole clubhouse when a single building is chosen', async () => {
      const { fixture, element, text, chooseBuilding, toggleDaypart } = await setup();
      chooseBuilding('groot');
      toggleDaypart(0);
      await fixture.whenStable();

      expect(text('.summary__calc .price-note--upsell')).toContain('Voor € 25,00 meer per dagdeel');

      (element.querySelector('.summary__calc .link-button') as HTMLButtonElement).click();
      await fixture.whenStable();

      expect(
        (element.querySelector('input[name="building"]:checked') as HTMLInputElement).value,
      ).toBe('beide');
      expect(text('.summary__calc .price-total__amount')).toBe('€ 100,00');
      expect(element.querySelector('.summary__calc .price-note--upsell')).toBeNull();
    });

    it('shows the last day for free cancellation once a date is chosen', async () => {
      const { fixture, text, setValue } = await setup();
      expect(text('.summary__calc .cancel')).toBe('');

      setValue('date', RENTAL_DATE);
      await fixture.whenStable();

      // Four weeks before 4 June 2099.
      expect(text('.summary__calc .cancel')).toContain('Kosteloos annuleren tot en met');
      expect(text('.summary__calc .cancel')).toContain('7 mei 2099');
    });

    it('opens and closes the breakdown sheet', async () => {
      const { fixture, element, chooseBuilding, toggleDaypart } = await setup();
      chooseBuilding('beide');
      toggleDaypart(1);
      await fixture.whenStable();

      const dialog = element.querySelector('dialog.sheet') as HTMLDialogElement;
      const open = element.querySelector('.total-bar__button') as HTMLButtonElement;
      expect(dialog.open).toBe(false);
      expect(open.getAttribute('aria-expanded')).toBe('false');

      open.click();
      await fixture.whenStable();
      expect(dialog.open).toBe(true);
      expect(open.getAttribute('aria-expanded')).toBe('true');
      expect(dialog.textContent).toContain('Dit is het volledige bedrag');

      (element.querySelector('.sheet__close') as HTMLButtonElement).click();
      await fixture.whenStable();
      expect(dialog.open).toBe(false);
      expect(open.getAttribute('aria-expanded')).toBe('false');
    });
  });

  it('submits a valid request and shows the success message', async () => {
    const { element, fillValidForm, submitForm } = await setup();
    fillValidForm();
    await submitForm();

    expect(submit).toHaveBeenCalledOnce();
    expect(submit.mock.calls[0][0]).toMatchObject({
      name: 'Jan Jansen',
      building: 'beide',
      groupType: 'business',
      date: RENTAL_DATE,
      dayparts: ['ochtend', 'middag'],
      guests: 20,
    });
    expect(submit.mock.calls[0][0]).not.toHaveProperty('startTime');
    expect(submit.mock.calls[0][0].submissionId).toMatch(UUID);
    expect(submit.mock.calls[0][1]).toBe('fresh-token');
    expect(api.reset).toHaveBeenCalledWith('booking-widget');
    expect((element.querySelector('button[type="submit"]') as HTMLButtonElement).disabled).toBe(true);
    expect(element.querySelector('.alert--success')).toBeTruthy();
    expect(element.querySelector('.alert--success a[href="/contact"]')).toBeTruthy();
    expect(element.querySelector('a[href^="mailto:"]')).toBeNull();
  });


  describe('availability', () => {
    const daypartInputs = (element: HTMLElement) =>
      Array.from(element.querySelectorAll<HTMLInputElement>('.daypart-card input'));

    it('does not ask for availability before a date is chosen', async () => {
      await setup();
      expect(takenDayparts).not.toHaveBeenCalled();
    });

    it('asks for the availability when the date changes', async () => {
      const { fixture, element, setValue } = await setup();
      setValue('date', RENTAL_DATE);
      await fixture.whenStable();

      expect(takenDayparts).toHaveBeenCalledExactlyOnceWith(RENTAL_DATE);
      expect(element.querySelector('.daypart-card--taken')).toBeNull();
      expect(daypartInputs(element).every((input) => !input.disabled)).toBe(true);
    });

    it('does not ask for a date in the past or a half-typed date', async () => {
      const { fixture, setValue } = await setup();
      setValue('date', '2001-01-01');
      setValue('date', '2099-06');
      await fixture.whenStable();

      expect(takenDayparts).not.toHaveBeenCalled();
    });

    it('shows a taken dagdeel as not available and cannot be ticked', async () => {
      takenDayparts.mockResolvedValue(['middag']);
      const { fixture, element, setValue } = await setup();
      setValue('date', RENTAL_DATE);
      await fixture.whenStable();

      const cards = element.querySelectorAll('.daypart-card');
      expect(cards[1].textContent).toContain('Niet beschikbaar');
      expect(cards[0].textContent).not.toContain('Niet beschikbaar');
      const inputs = daypartInputs(element);
      expect(inputs.map((input) => input.disabled)).toEqual([false, true, false]);
      inputs[1].click();
      await fixture.whenStable();
      expect(inputs[1].checked).toBe(false);
      expect(element.querySelector('.summary__calc .price-hint')).not.toBeNull();
    });

    it('unticks a chosen dagdeel that turns out to be taken and says so', async () => {
      const { fixture, element, setValue, toggleDaypart } = await setup();
      toggleDaypart(0);
      toggleDaypart(1);
      takenDayparts.mockResolvedValue(['middag']);
      setValue('date', RENTAL_DATE);
      await fixture.whenStable();

      expect(daypartInputs(element).map((input) => input.checked)).toEqual([true, false, false]);
      expect(element.textContent).toContain('al verhuurd op deze datum');
    });

    it('frees the dagdelen again when another date is chosen', async () => {
      takenDayparts.mockResolvedValueOnce(['middag']).mockResolvedValueOnce([]);
      const { fixture, element, setValue } = await setup();
      setValue('date', RENTAL_DATE);
      await fixture.whenStable();
      setValue('date', '2099-06-05');
      await fixture.whenStable();

      expect(daypartInputs(element).every((input) => !input.disabled)).toBe(true);
      expect(element.querySelector('.daypart-card--taken')).toBeNull();
      expect(element.textContent).not.toContain('al verhuurd op deze datum');
    });

    it('ignores a late answer for a date that was replaced', async () => {
      let late!: (value: string[]) => void;
      takenDayparts
        .mockReturnValueOnce(new Promise<string[]>((resolve) => { late = resolve; }))
        .mockResolvedValueOnce([]);
      const { fixture, element, setValue } = await setup();
      setValue('date', RENTAL_DATE);
      setValue('date', '2099-06-05');
      await fixture.whenStable();
      late(['avond']);
      await fixture.whenStable();

      expect(element.querySelector('.daypart-card--taken')).toBeNull();
    });

    it('keeps the form working when the availability cannot be fetched', async () => {
      takenDayparts.mockRejectedValue({ status: 503 });
      const { fixture, element, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await fixture.whenStable();
      await submitForm();

      expect(element.querySelector('.daypart-card--taken')).toBeNull();
      expect(submit).toHaveBeenCalledOnce();
      expect(element.querySelector('.alert--success')).toBeTruthy();
    });

    it('does not submit when every dagdeel of the date is taken', async () => {
      takenDayparts.mockResolvedValue(['ochtend', 'middag', 'avond']);
      const { fixture, element, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await fixture.whenStable();
      await submitForm();

      expect(submit).not.toHaveBeenCalled();
      expect(element.textContent).toContain('Kies minstens één dagdeel.');
    });
  });

  describe('submission id', () => {
    it('keeps the id when the same request is sent again after a failure', async () => {
      submit.mockRejectedValueOnce(new Error('offline'));
      const { fixture, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await submitForm();
      options.callback('second-token');
      await fixture.whenStable();
      await submitForm();

      expect(submit).toHaveBeenCalledTimes(2);
      const [first, second] = submit.mock.calls.map(([request]) => request.submissionId);
      expect(first).toMatch(UUID);
      expect(second).toBe(first);
    });

    it('takes a new id when the form changed after a failure', async () => {
      submit.mockRejectedValueOnce(new Error('offline'));
      const { fixture, fillValidForm, setValue, submitForm } = await setup();
      fillValidForm();
      await submitForm();
      setValue('guests', '21');
      options.callback('second-token');
      await fixture.whenStable();
      await submitForm();

      const [first, second] = submit.mock.calls.map(([request]) => request.submissionId);
      expect(second).toMatch(UUID);
      expect(second).not.toBe(first);
    });

    it('takes a new id for the next request after a success', async () => {
      const { fixture, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await submitForm();
      fillValidForm();
      options.callback('second-token');
      await fixture.whenStable();
      await submitForm();

      const [first, second] = submit.mock.calls.map(([request]) => request.submissionId);
      expect(second).not.toBe(first);
    });
  });

  describe('conflicts', () => {
    it('marks the taken dagdeel, asks again for the availability and keeps the form', async () => {
      submit.mockRejectedValueOnce(new BookingSlotUnavailableError(['middag']));
      takenDayparts.mockResolvedValue(['middag']);
      const { element, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await submitForm();

      expect(element.querySelector('.alert--error')?.textContent).toContain('net verhuurd');
      expect(element.querySelector('.alert--success')).toBeNull();
      const cards = element.querySelectorAll('.daypart-card');
      expect(cards[1].textContent).toContain('Niet beschikbaar');
      expect(
        (element.querySelectorAll('.daypart-card input')[1] as HTMLInputElement).checked,
      ).toBe(false);
      expect((element.querySelector('#name') as HTMLInputElement).value).toBe('Jan Jansen');
      expect(takenDayparts).toHaveBeenLastCalledWith(RENTAL_DATE);
      expect(api.reset).toHaveBeenCalledWith('booking-widget');
    });

    it('keeps a dagdeel the API refused when asking for the availability again fails', async () => {
      submit.mockRejectedValueOnce(new BookingSlotUnavailableError(['middag']));
      takenDayparts.mockResolvedValueOnce([]).mockRejectedValueOnce({ status: 503 });
      const { fixture, element, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await fixture.whenStable();
      await submitForm();
      await fixture.whenStable();

      const inputs = Array.from(element.querySelectorAll<HTMLInputElement>('.daypart-card input'));
      expect(inputs.map((input) => input.disabled)).toEqual([false, true, false]);
      expect(inputs[1].checked).toBe(false);
      expect(element.querySelectorAll('.daypart-card')[1].textContent).toContain('Niet beschikbaar');
    });

    it('frees a refused dagdeel when another date is chosen after the failed lookup', async () => {
      submit.mockRejectedValueOnce(new BookingSlotUnavailableError(['middag']));
      takenDayparts.mockResolvedValueOnce([]).mockRejectedValueOnce({ status: 503 }).mockResolvedValueOnce([]);
      const { fixture, element, fillValidForm, setValue, submitForm } = await setup();
      fillValidForm();
      await fixture.whenStable();
      await submitForm();
      setValue('date', '2099-06-05');
      await fixture.whenStable();

      const inputs = Array.from(element.querySelectorAll<HTMLInputElement>('.daypart-card input'));
      expect(inputs.every((input) => !input.disabled)).toBe(true);
    });

    it('lets the renter send the remaining dagdeel after a slot conflict', async () => {
      submit.mockRejectedValueOnce(new BookingSlotUnavailableError(['middag']));
      takenDayparts.mockResolvedValue(['middag']);
      const { fixture, element, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await submitForm();
      options.callback('second-token');
      await fixture.whenStable();
      await submitForm();

      expect(submit).toHaveBeenCalledTimes(2);
      expect(submit.mock.calls[1][0].dayparts).toEqual(['ochtend']);
      expect(submit.mock.calls[1][0].submissionId).not.toBe(submit.mock.calls[0][0].submissionId);
      expect(element.querySelector('.alert--success')).toBeTruthy();
    });

    it('shows the general message for a submission conflict and takes a new id', async () => {
      submit.mockRejectedValueOnce(new BookingSubmissionConflictError());
      const { fixture, element, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await submitForm();

      expect(element.querySelector('.alert--error a[href="/contact"]')).toBeTruthy();
      options.callback('second-token');
      await fixture.whenStable();
      await submitForm();

      const [first, second] = submit.mock.calls.map(([request]) => request.submissionId);
      expect(second).not.toBe(first);
    });
  });

  it('links to the contact page instead of showing an e-mail address', async () => {
    const { element } = await setup();

    expect(element.querySelector('.summary__notice a[href="/contact"]')).toBeTruthy();
    expect(element.querySelector('a[href^="mailto:"]')).toBeNull();
  });

  it('links to the contact page when sending fails', async () => {
    submit.mockRejectedValueOnce(new Error('offline'));
    const { element, fillValidForm, submitForm } = await setup();
    fillValidForm();
    await submitForm();

    expect(element.querySelector('.alert--error a[href="/contact"]')).toBeTruthy();
    expect((element.querySelector('#name') as HTMLInputElement).value).toBe('Jan Jansen');
    expect(api.reset).toHaveBeenCalledWith('booking-widget');
    expect(element.querySelector('a[href^="mailto:"]')).toBeNull();
  });

  it('requires a fresh token after expiration or a failed request', async () => {
    const { fixture, element, fillValidForm, submitForm } = await setup();
    fillValidForm();
    options['expired-callback']();
    await submitForm();
    expect(submit).not.toHaveBeenCalled();
    options.callback('first-token');
    submit.mockRejectedValueOnce(new Error('rejected'));
    await submitForm();
    await submitForm();
    expect(submit).toHaveBeenCalledTimes(1);
    options.callback('second-token');
    await fixture.whenStable();
    await submitForm();
    expect(submit).toHaveBeenLastCalledWith(expect.anything(), 'second-token');
    expect(element.querySelector('.alert--success')).toBeTruthy();
  });

  it('prevents duplicate submits while waiting for the API', async () => {
    let finish!: () => void;
    submit.mockReturnValueOnce(new Promise<void>(resolve => { finish = resolve; }));
    const { fixture, element, fillValidForm } = await setup();
    fillValidForm();
    const form = element.querySelector('form')!;
    form.dispatchEvent(new Event('submit'));
    form.dispatchEvent(new Event('submit'));
    expect(submit).toHaveBeenCalledOnce();
    finish();
    await fixture.whenStable();
  });

  it('keeps the calculator usable when submissions are unavailable', async () => {
    TestBed.overrideProvider(BookingRequestService, { useValue: { submit, available: false } });
    const fixture = TestBed.createComponent(Booking);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('tijdelijk niet beschikbaar');
    expect(element.querySelector('app-turnstile')).toBeNull();
    expect((element.querySelector('button[type="submit"]') as HTMLButtonElement).disabled).toBe(true);
    (element.querySelector('input[name="building"][value="groot"]') as HTMLInputElement).click();
    (element.querySelector('.daypart-card input') as HTMLInputElement).click();
    await fixture.whenStable();
    expect(element.querySelector('.summary__calc .price-total__amount')?.textContent).toContain('75,00');
    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    expect(submit).not.toHaveBeenCalled();
  });
});
