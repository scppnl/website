import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { freeCancellationWeeks, rentalOptions } from '../../content/site-content';
import { Rates } from './rates';

describe('Rates', () => {
  let fixture: ComponentFixture<Rates>;
  let element: HTMLElement;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Rates],
      providers: [provideRouter([])],
    }).compileComponents();
    fixture = TestBed.createComponent(Rates);
    await fixture.whenStable();
    element = fixture.nativeElement as HTMLElement;
  });

  function texts(selector: string): string[] {
    return Array.from(element.querySelectorAll(selector), (node) => node.textContent!.trim());
  }

  it('compares both day rates for all three buildings in the table', () => {
    expect(texts('caption')).toEqual(['Huurprijzen per dag']);
    expect(texts('th[scope="col"]')).toEqual(['Gebouw', 'Standaard', 'Bedrijven']);
    expect(texts('th[scope="row"] span')).toEqual(['Groot', 'Klein', 'Beide']);
    expect(texts('th[scope="row"] small')).toEqual(
      rentalOptions.map((option) => option.description),
    );
    expect(texts('td')).toEqual(['€ 100', '€ 150', '€ 75', '€ 112,50', '€ 150', '€ 225']);
  });

  it('pairs each building with its photo and its description', () => {
    expect(texts('.price-card h3')).toEqual(rentalOptions.map((option) => option.label));
    expect(texts('.price-card p')).toEqual(rentalOptions.map((option) => option.description));
    const photos = element.querySelectorAll<HTMLImageElement>('.price-card img');
    expect(Array.from(photos, (image) => image.alt)).toEqual(
      rentalOptions.map((option) => option.photo.alt),
    );
  });

  it('provides both prices before hydration and defaults to Standaard', () => {
    expect(texts('fieldset legend')).toEqual(['Kies uw tarief']);
    expect(texts('fieldset label')).toEqual(['Standaard', 'Bedrijven']);
    expect(element.querySelector<HTMLInputElement>('input[name=tariff]:checked')?.value).toBe(
      'standard',
    );
    expect(texts('.price-card .standard')).toEqual(['€ 100', '€ 75', '€ 150']);
    expect(texts('.price-card .business')).toEqual(['€ 150', '€ 112,50', '€ 225']);
  });

  it('announces all three day rates together only after a tariff change', async () => {
    const [standard, business] = element.querySelectorAll<HTMLInputElement>('input[name=tariff]');
    const status = () => texts('.pricing [role=status][aria-atomic=true]');
    expect(status()).toEqual(['']);
    expect(element.querySelector('.prices[aria-live]')).toBeNull();

    business.click();
    await fixture.whenStable();
    expect(business.checked).toBe(true);
    expect(status()).toEqual([
      'Bedrijven geselecteerd. Groot gebouw € 150. Klein gebouw € 112,50. Beide gebouwen € 225.',
    ]);

    standard.click();
    await fixture.whenStable();
    expect(standard.checked).toBe(true);
    expect(status()).toEqual([
      'Standaard geselecteerd. Groot gebouw € 100. Klein gebouw € 75. Beide gebouwen € 150.',
    ]);
  });

  it('explains the day rate and presents two separate rental terms', () => {
    expect(texts('.pricing h2')).toEqual(['Huurprijzen per dag']);
    expect(texts('.pricing h2 + p')).toEqual([
      'U betaalt dezelfde prijs voor één dagdeel als voor een hele dag.',
    ]);
    expect(texts('.info-box li')).toEqual([
      'Geen borg.',
      `U kunt tot ${freeCancellationWeeks} weken voor aanvang gratis annuleren.`,
    ]);
  });

  it('renders the FAQ as details elements with the first one open', () => {
    const items = element.querySelectorAll('details.faq:not(.rules__details)');
    expect(items.length).toBe(5);
    expect(items[0].hasAttribute('open')).toBe(true);
    expect(items[1].hasAttribute('open')).toBe(false);
  });
});
