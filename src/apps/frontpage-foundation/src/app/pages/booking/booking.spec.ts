import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Mock, vi } from 'vitest';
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
    const chooseGroupType = (id: string) =>
      (element.querySelector(`input[name="groupType"][value="${id}"]`) as HTMLInputElement).click();
    const toggleDaypart = (index: number) =>
      (element.querySelectorAll('.daypart-card input')[index] as HTMLInputElement).click();
    const fillValidForm = () => {
      setValue('name', 'Jan Jansen');
      setValue('email', 'jan@example.nl');
      chooseBuilding('groot');
      chooseGroupType('business');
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
      chooseGroupType,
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

  it('requires a group type', async () => {
    const { element, setValue, submitForm } = await setup();
    setValue('name', 'Jan Jansen');
    await submitForm();

    expect(element.textContent).toContain('Kies het type groep.');
    expect(element.querySelector('input[name="groupType"]:checked')).toBeNull();
    expect(submit).not.toHaveBeenCalled();
  });

  it('offers the large, the small and both buildings, and no outdoor-only option', async () => {
    const { element } = await setup();
    const values = Array.from(
      element.querySelectorAll<HTMLInputElement>('input[name="building"]'),
    ).map((input) => input.value);

    expect(values).toEqual(['groot', 'klein', 'beide']);
    expect(element.querySelectorAll('.building-card')).toHaveLength(3);
    expect(element.querySelectorAll('.building-card app-photo')).toHaveLength(3);
    expect(element.textContent).toContain('Beide gebouwen');
    expect(element.textContent).not.toContain('buitenterrein');
    expect(element.textContent).not.toContain('per dagdeel');
  });

  describe('the rate on the building cards', () => {
    const cardPrices = (element: HTMLElement) =>
      Array.from(element.querySelectorAll('.building-card__price')).map((node) =>
        (node.textContent ?? '').replace(/\s+/g, ' ').trim(),
      );

    it('shows the normal rate, labelled as such, until a group type is chosen', async () => {
      const { element } = await setup();

      expect(cardPrices(element)).toEqual([
        '€ 100 per dag normaal tarief',
        '€ 75 per dag normaal tarief',
        '€ 150 per dag normaal tarief',
      ]);
      expect(element.querySelector('.building-card__rate--commercial')).toBeNull();
    });

    it('keeps the normal rate for a family or another non-commercial group', async () => {
      const { fixture, element, chooseGroupType } = await setup();
      for (const groupType of ['family', 'other']) {
        chooseGroupType(groupType);
        await fixture.whenStable();
        expect(cardPrices(element)).toEqual([
          '€ 100 per dag normaal tarief',
          '€ 75 per dag normaal tarief',
          '€ 150 per dag normaal tarief',
        ]);
      }
    });

    it('shows the commercial rate, labelled as such, for a school or a company', async () => {
      const { fixture, element, text, chooseBuilding, chooseGroupType } = await setup();
      chooseBuilding('klein');
      chooseGroupType('school');
      await fixture.whenStable();

      expect(cardPrices(element)).toEqual([
        '€ 150 per dag commercieel tarief',
        '€ 112,50 per dag commercieel tarief',
        '€ 225 per dag commercieel tarief',
      ]);
      expect(element.querySelectorAll('.building-card__rate--commercial')).toHaveLength(3);
      expect(text('.building-card:has(input:checked) .building-card__amount')).toBe('€ 112,50');
      expect(text('.summary__calc .price-total__amount')).toBe('€ 112,50');

      chooseGroupType('business');
      await fixture.whenStable();
      expect(cardPrices(element)[1]).toBe('€ 112,50 per dag commercieel tarief');
    });

    it('goes back to the normal rate when the group type changes to a non-commercial one', async () => {
      const { fixture, element, chooseGroupType } = await setup();
      chooseGroupType('business');
      await fixture.whenStable();
      chooseGroupType('family');
      await fixture.whenStable();

      expect(cardPrices(element)[1]).toBe('€ 75 per dag normaal tarief');
    });
  });

  it('asks for photos that fit the size they are shown at', async () => {
    const { element } = await setup();
    const sizes = Array.from(element.querySelectorAll('.building-card img')).map((img) =>
      img.getAttribute('sizes'),
    );
    expect(sizes).toHaveLength(3);
    for (const value of sizes) {
      // The phone photo is 7.5rem wide, which is the .building-card__photo width in booking.scss.
      expect(value).toMatch(/, 7\.5rem$/);
      expect(value).toContain('(min-width: 64rem) 200px');
    }
  });

  describe('required choices', () => {
    const group = (element: HTMLElement, name: string) =>
      element.querySelector(`input[name="${name}"]`)!.closest('fieldset') as HTMLElement;

    it('marks the building and the group type as required', async () => {
      const { element } = await setup();

      for (const name of ['building', 'groupType']) {
        const fieldset = group(element, name);
        expect(fieldset.getAttribute('role')).toBe('radiogroup');
        expect(fieldset.getAttribute('aria-required')).toBe('true');
        expect(fieldset.querySelector('legend')?.textContent?.trim()).toMatch(/\*$/);
      }
      expect(
        group(element, 'groupType').querySelector('legend')?.textContent?.replace(/\u00a0/g, ' '),
      ).toContain('Wat voor groep bent u? *');
    });

    it('does not flag the group type as invalid before the renter tried to submit', async () => {
      const { element } = await setup();
      const fieldset = group(element, 'groupType');

      expect(fieldset.hasAttribute('aria-invalid')).toBe(false);
      expect(fieldset.hasAttribute('aria-describedby')).toBe(false);
      expect(element.querySelector('#group-error')).toBeNull();
    });

    it('links the group type error to the group and marks it invalid', async () => {
      const { element, submitForm } = await setup();
      await submitForm();

      const fieldset = group(element, 'groupType');
      const error = element.querySelector('#group-error') as HTMLElement;
      expect(error.textContent).toContain('Kies het type groep.');
      expect(fieldset.getAttribute('aria-invalid')).toBe('true');
      expect(fieldset.getAttribute('aria-describedby')).toBe('group-error');
    });

    it('links the building error to the building group the same way', async () => {
      const { element, submitForm } = await setup();
      await submitForm();

      const fieldset = group(element, 'building');
      expect(element.querySelector('#building-error')?.textContent).toContain(
        'Kies het gebouw dat u wilt huren.',
      );
      expect(fieldset.getAttribute('aria-invalid')).toBe('true');
      expect(fieldset.getAttribute('aria-describedby')).toBe('building-error');
    });

    it('clears the error and the invalid state once a group type is chosen', async () => {
      const { fixture, element, submitForm, chooseGroupType } = await setup();
      await submitForm();
      chooseGroupType('family');
      await fixture.whenStable();

      const fieldset = group(element, 'groupType');
      expect(element.querySelector('#group-error')).toBeNull();
      expect(fieldset.hasAttribute('aria-invalid')).toBe(false);
      expect(fieldset.hasAttribute('aria-describedby')).toBe(false);
    });
  });

  it('shows only the four group names without tariff information', async () => {
    const { element } = await setup();
    const tiles = Array.from(element.querySelectorAll('.group-tile')).map((tile) => ({
      value: tile.querySelector<HTMLInputElement>('input')?.value,
      label: tile.textContent.trim(),
    }));
    expect(tiles).toEqual([
      { value: 'family', label: 'Gezin of familie' },
      { value: 'school', label: 'School' },
      { value: 'business', label: 'Bedrijf' },
      { value: 'other', label: 'Anders' },
    ]);
    expect(element.textContent).not.toContain(
      'Scholen en bedrijven betalen het commerciële tarief.',
    );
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

  it('refuses dagdelen with a gap between them, and accepts them once they join up', async () => {
    const { element, fixture, fillValidForm, toggleDaypart, submitForm } = await setup();
    fillValidForm();
    toggleDaypart(1);
    toggleDaypart(2);
    await fixture.whenStable();
    fixture.detectChanges();

    expect(element.querySelector('.dayparts .error')?.textContent).toContain(
      'Kies dagdelen die op elkaar aansluiten',
    );
    await submitForm();
    expect(submit).not.toHaveBeenCalled();

    toggleDaypart(1);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(element.querySelector('.dayparts .error')).toBeNull();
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
    setValue('guests', '66');
    await submitForm();

    expect(element.textContent).toContain(
      'Er kunnen maximaal 65 personen tegelijk op het terrein.',
    );
    expect(submit).not.toHaveBeenCalled();
  });

  describe('price calculator', () => {
    it('asks for a building and a group type before it shows a price', async () => {
      const { fixture, text, chooseBuilding, chooseGroupType } = await setup();
      expect(text('.summary__calc .price-total__amount')).toBe('€ –');
      expect(text('.summary__calc .price-hint')).toContain('Kies een gebouw en het type groep');

      chooseBuilding('groot');
      await fixture.whenStable();
      expect(text('.summary__calc .price-hint')).toContain('Kies nog het type groep');

      chooseGroupType('family');
      await fixture.whenStable();
      expect(text('.summary__calc .price-total__amount')).toBe('€ 100,00');
    });

    it('asks for a building when only the group type is chosen', async () => {
      const { fixture, text, chooseGroupType } = await setup();
      chooseGroupType('school');
      await fixture.whenStable();

      expect(text('.summary__calc .price-hint')).toContain('Kies nog wat u wilt huren');
      expect(text('.summary__calc .price-total__amount')).toBe('€ –');
    });

    it('charges the day rate to a non-commercial renter, without a surcharge', async () => {
      const { fixture, element, text, chooseBuilding, chooseGroupType } = await setup();
      chooseBuilding('groot');
      chooseGroupType('family');
      await fixture.whenStable();

      const summary = text('.summary__calc');
      expect(text('.summary__calc .price-total__amount')).toBe('€ 100,00');
      expect(text('.summary__calc .tariff-badge')).toBe('Niet-commercieel tarief');
      expect(summary).toContain('Groot gebouw');
      expect(summary).toContain('1 dag');
      expect(summary).not.toContain('dagdelen ×');
      expect(element.querySelector('.summary__calc .price-row--surcharge')).toBeNull();
      expect(text('.summary__calc .price-row--muted')).toContain('Gas, water en elektra');
      expect(text('.summary__calc .price-row--muted')).toContain('inbegrepen');
      expect(summary).toContain('Dit is het volledige bedrag');
      expect(summary.replace(/geen borg/gi, '')).not.toMatch(/borg|€ 250/i);
    });

    it('charges 50% more to a school or a company and shows the surcharge', async () => {
      const { fixture, element, text, chooseBuilding, chooseGroupType } = await setup();
      chooseBuilding('klein');
      chooseGroupType('business');
      await fixture.whenStable();

      expect(text('.summary__calc .price-total__amount')).toBe('€ 112,50');
      expect(text('.summary__calc .tariff-badge')).toBe('Commercieel tarief');
      expect(element.querySelector('.summary__calc .tariff-badge--commercial')).not.toBeNull();
      expect(text('.summary__calc')).toContain('Klein gebouw');
      expect(text('.summary__calc .price-row:not(.price-row--surcharge) .price-row__amount')).toBe(
        '€ 75,00',
      );
      expect(text('.summary__calc .price-row--surcharge')).toContain('Commerciële toeslag (50%)');
      expect(text('.summary__calc .price-row--surcharge')).toContain('+ € 37,50');

      chooseGroupType('school');
      await fixture.whenStable();
      expect(text('.summary__calc .price-total__amount')).toBe('€ 112,50');
    });

    it('prices each building and group type', async () => {
      const { fixture, text, chooseBuilding, chooseGroupType } = await setup();
      const cases = [
        ['groot', 'family', '€ 100,00'],
        ['groot', 'other', '€ 100,00'],
        ['groot', 'school', '€ 150,00'],
        ['groot', 'business', '€ 150,00'],
        ['klein', 'family', '€ 75,00'],
        ['klein', 'other', '€ 75,00'],
        ['klein', 'school', '€ 112,50'],
        ['klein', 'business', '€ 112,50'],
        ['beide', 'family', '€ 150,00'],
        ['beide', 'other', '€ 150,00'],
        ['beide', 'school', '€ 225,00'],
        ['beide', 'business', '€ 225,00'],
      ] as const;
      for (const [building, groupType, total] of cases) {
        chooseBuilding(building);
        chooseGroupType(groupType);
        await fixture.whenStable();
        expect(text('.summary__calc .price-total__amount'), `${building} ${groupType}`).toBe(total);
        expect(text('.total-bar__amount'), `${building} ${groupType}`).toBe(total);
      }
    });

    it('prices both buildings for a company at 225 with a surcharge of 75', async () => {
      const { fixture, text, chooseBuilding, chooseGroupType } = await setup();
      chooseBuilding('beide');
      chooseGroupType('business');
      await fixture.whenStable();

      expect(text('.summary__calc .price-total__amount')).toBe('€ 225,00');
      expect(text('.summary__calc')).toContain('Beide gebouwen');
      expect(text('.summary__calc .price-row--surcharge')).toContain('+ € 75,00');
    });

    it('updates the total when the group type changes from non-commercial to commercial and back', async () => {
      const { fixture, element, text, chooseBuilding, chooseGroupType } = await setup();
      chooseBuilding('groot');
      chooseGroupType('family');
      await fixture.whenStable();
      expect(text('.summary__calc .price-total__amount')).toBe('€ 100,00');

      chooseGroupType('business');
      await fixture.whenStable();
      expect(text('.summary__calc .price-total__amount')).toBe('€ 150,00');
      expect(text('.summary__calc .price-row--surcharge')).toContain('+ € 50,00');

      chooseGroupType('other');
      await fixture.whenStable();
      expect(text('.summary__calc .price-total__amount')).toBe('€ 100,00');
      expect(element.querySelector('.summary__calc .price-row--surcharge')).toBeNull();
    });

    it('updates the total when the building changes', async () => {
      const { fixture, text, chooseBuilding, chooseGroupType } = await setup();
      chooseGroupType('family');
      chooseBuilding('klein');
      await fixture.whenStable();
      expect(text('.summary__calc .price-total__amount')).toBe('€ 75,00');
      chooseBuilding('groot');
      await fixture.whenStable();
      expect(text('.summary__calc .price-total__amount')).toBe('€ 100,00');
    });

    it('does not change the price with the dagdelen, but keeps them for availability', async () => {
      const { fixture, text, chooseBuilding, chooseGroupType, toggleDaypart, setValue } =
        await setup();
      chooseBuilding('groot');
      chooseGroupType('family');
      setValue('date', RENTAL_DATE);
      toggleDaypart(0);
      await fixture.whenStable();
      expect(text('.summary__calc .price-total__amount')).toBe('€ 100,00');

      toggleDaypart(1);
      toggleDaypart(2);
      await fixture.whenStable();

      const summary = text('.summary__calc');
      expect(text('.summary__calc .price-total__amount')).toBe('€ 100,00');
      expect(summary).toContain('08:00 – 22:00');
      expect(summary).toContain('Huur € 100,00');
      expect(summary).not.toContain('Na oplevering');
      expect(text('.dayparts__summary')).toContain('3 dagdelen');
      expect(text('.dayparts .hint')).toBe('De prijs is per dag. Kies de dagdelen waarin u er bent.');
      const timeline = (fixture.nativeElement as HTMLElement).querySelector('app-payment-timeline');
      expect(timeline?.querySelectorAll('li')).toHaveLength(3);
    });

    it('shows the same price and tariff in the total bar on phones', async () => {
      const { fixture, text, chooseBuilding, chooseGroupType } = await setup();
      expect(text('.total-bar__amount')).toBe('€ –');

      chooseBuilding('klein');
      chooseGroupType('family');
      await fixture.whenStable();
      expect(text('.total-bar__amount')).toBe('€ 75,00');
      expect(text('.total-bar__note')).toContain('Niet-commercieel tarief · alles inbegrepen');

      chooseGroupType('school');
      await fixture.whenStable();
      expect(text('.total-bar__amount')).toBe('€ 112,50');
      expect(text('.total-bar__note')).toContain('Commercieel tarief · alles inbegrepen');
    });

    it('does not offer an upgrade to both buildings', async () => {
      const { fixture, element, chooseBuilding, chooseGroupType } = await setup();
      chooseBuilding('groot');
      chooseGroupType('family');
      await fixture.whenStable();

      expect(element.querySelector('.price-note--upsell')).toBeNull();
      expect(element.querySelector('.summary__calc .link-button')).toBeNull();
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
      const { fixture, element, chooseBuilding, chooseGroupType } = await setup();
      chooseBuilding('groot');
      chooseGroupType('business');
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
      expect(dialog.textContent).toContain('€ 150,00');
      expect(dialog.textContent).toContain('Commerciële toeslag');

      (element.querySelector('.sheet__close') as HTMLButtonElement).click();
      await fixture.whenStable();
      expect(dialog.open).toBe(false);
      expect(open.getAttribute('aria-expanded')).toBe('false');
    });
  });

  it('submits a valid request and shows the success message', async () => {
    const { element, fillValidForm, setValue, submitForm } = await setup();
    fillValidForm();
    setValue('guests', '65');
    await submitForm();

    expect(submit).toHaveBeenCalledOnce();
    expect(submit.mock.calls[0][0]).toMatchObject({
      name: 'Jan Jansen',
      building: 'groot',
      groupType: 'business',
      date: RENTAL_DATE,
      dayparts: ['ochtend', 'middag'],
      guests: 65,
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


  describe('the result', () => {
    let scrollIntoView: Mock<(arg?: boolean | ScrollIntoViewOptions) => void>;

    beforeEach(() => {
      // The test DOM has no scrollIntoView, so the spy stands in for it.
      scrollIntoView = vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>();
      Element.prototype.scrollIntoView = scrollIntoView;
    });

    afterEach(() => {
      delete (Element.prototype as Partial<Element>).scrollIntoView;
    });

    it('does not scroll while the form is only shown', async () => {
      const { fixture, element } = await setup();
      await fixture.whenStable();

      expect(element.querySelector('[role="status"].alert, [role="alert"].alert')).toBeNull();
      expect(scrollIntoView).not.toHaveBeenCalled();
    });

    it('scrolls to the success message and focuses it', async () => {
      const { element, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await submitForm();

      const alert = element.querySelector('.alert--success') as HTMLElement;
      expect(document.activeElement).toBe(alert);
      expect(scrollIntoView).toHaveBeenCalledOnce();
      expect(scrollIntoView.mock.contexts[0]).toBe(alert);
      expect(scrollIntoView).toHaveBeenCalledWith({ block: 'start', behavior: 'smooth' });
    });

    it('scrolls to the error message and focuses it', async () => {
      submit.mockRejectedValueOnce(new Error('offline'));
      const { element, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await submitForm();

      const alert = element.querySelector('.alert--error') as HTMLElement;
      expect(document.activeElement).toBe(alert);
      expect(scrollIntoView).toHaveBeenCalledOnce();
      expect(scrollIntoView.mock.contexts[0]).toBe(alert);
    });

    it('scrolls to the message that a dagdeel was taken', async () => {
      submit.mockRejectedValueOnce(new BookingSlotUnavailableError(['middag']));
      const { element, fillValidForm, submitForm } = await setup();
      fillValidForm();
      await submitForm();

      const alert = element.querySelector('.alert--error') as HTMLElement;
      expect(document.activeElement).toBe(alert);
      expect(scrollIntoView).toHaveBeenCalledOnce();
    });

    it('does not scroll again when the page renders for another reason', async () => {
      const { fixture, element, fillValidForm, submitForm, setValue } = await setup();
      fillValidForm();
      await submitForm();
      scrollIntoView.mockClear();

      setValue('remarks', 'Nog een opmerking');
      await fixture.whenStable();
      expect(element.querySelector('.alert--success')).toBeTruthy();
      expect(scrollIntoView).not.toHaveBeenCalled();
    });

    it('does not animate for a renter who prefers reduced motion', async () => {
      vi.stubGlobal(
        'matchMedia',
        vi.fn((query: string) => ({
          matches: query.includes('prefers-reduced-motion'),
          addEventListener: vi.fn(),
          removeEventListener: vi.fn(),
        })),
      );
      try {
        const { fillValidForm, submitForm } = await setup();
        fillValidForm();
        await submitForm();

        // Not 'auto': that follows the page's `scroll-behavior: smooth` and would still animate.
        expect(scrollIntoView).toHaveBeenCalledWith({ block: 'start', behavior: 'instant' });
      } finally {
        vi.unstubAllGlobals();
      }
    });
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

  describe('the length limits', () => {
    const limits: [string, number][] = [
      ['name', 200],
      ['organisation', 200],
      ['phone', 50],
      ['remarks', 2000],
    ];

    it.each(limits)('says %s is too long, and sends nothing', async (id, max) => {
      const { element, setValue, fillValidForm, submitForm, text } = await setup();
      fillValidForm();
      setValue(id, 'a'.repeat(max + 1));
      await submitForm();

      const input = element.querySelector(`#${id}`)!;
      expect(text(`#${id} ~ .error`)).toBe(`Gebruik maximaal ${max} tekens.`);
      expect(input.getAttribute('aria-invalid')).toBe('true');
      expect(input.hasAttribute('maxlength')).toBe(false);
      expect(submit).not.toHaveBeenCalled();
    });

    it('links the error of an optional field to it, next to its hint', async () => {
      const { element, setValue, fillValidForm, submitForm } = await setup();
      fillValidForm();
      setValue('organisation', 'a'.repeat(201));
      setValue('phone', '1'.repeat(51));
      setValue('remarks', 'a'.repeat(2001));
      await submitForm();

      const describedBy = (id: string) => element.querySelector(`#${id}`)!.getAttribute('aria-describedby');
      expect(describedBy('organisation')).toBe('organisation-error');
      expect(describedBy('phone')).toBe('phone-error');
      expect(describedBy('remarks')).toBe('remarks-hint remarks-error');
    });

    it('sends text that is exactly at each limit', async () => {
      const { setValue, fillValidForm, submitForm } = await setup();
      fillValidForm();
      for (const [id, max] of limits) {
        setValue(id, 'a'.repeat(max));
      }
      await submitForm();

      expect(submit).toHaveBeenCalledOnce();
      for (const [id, max] of limits) {
        expect(submit.mock.calls[0][0][id]).toHaveLength(max);
      }
    });

    it('counts surrounding spaces, because the text is sent as typed', async () => {
      const { setValue, fillValidForm, submitForm, text } = await setup();
      fillValidForm();
      setValue('name', `${'a'.repeat(200)} `);
      await submitForm();

      expect(text('#name ~ .error')).toBe('Gebruik maximaal 200 tekens.');
      expect(submit).not.toHaveBeenCalled();
    });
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
    (element.querySelector('input[name="groupType"][value="school"]') as HTMLInputElement).click();
    await fixture.whenStable();
    expect(element.querySelector('.summary__calc .price-total__amount')?.textContent).toContain('150,00');
    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    expect(submit).not.toHaveBeenCalled();
  });
});
