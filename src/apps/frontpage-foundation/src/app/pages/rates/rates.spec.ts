import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { formatEuro, rentalOptions } from '../../content/site-content';
import { Rates } from './rates';

describe('Rates', () => {
  let element: HTMLElement;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Rates],
      providers: [provideRouter([])],
    }).compileComponents();
    const fixture = TestBed.createComponent(Rates);
    await fixture.whenStable();
    element = fixture.nativeElement as HTMLElement;
  });

  it('shows a price card for each building, per day', () => {
    const amounts = Array.from(element.querySelectorAll('.price-card__amount')).map((node) =>
      node.textContent?.trim(),
    );
    expect(amounts).toEqual(rentalOptions.map((option) => formatEuro(option.amount)));
    expect(amounts).toEqual(['€ 100', '€ 75', '€ 150']);
    const units = Array.from(element.querySelectorAll('.price-card__unit')).map((node) =>
      node.textContent?.trim(),
    );
    expect(units).toEqual(['per dag', 'per dag', 'per dag']);
  });

  it('offers the large, the small and both buildings, and no outdoor-only option', () => {
    const labels = Array.from(element.querySelectorAll('.price-card__label .long')).map((node) =>
      node.textContent?.trim(),
    );
    expect(labels).toEqual(['Groot gebouw', 'Klein gebouw', 'Beide gebouwen']);
    expect(element.textContent).not.toContain('Alleen het buitenterrein');
    expect(element.textContent).not.toContain('per dagdeel');
  });

  it('shows what a school or company pays for each building', () => {
    const commercial = Array.from(element.querySelectorAll('.price-card__commercial strong')).map(
      (node) => node.textContent?.trim(),
    );
    expect(commercial).toEqual(['€ 150', '€ 112,50', '€ 225']);
  });

  it('explains the commercial tariff', () => {
    const box = Array.from(element.querySelectorAll('.info-box')).find((item) =>
      item.textContent?.includes('Commercieel'),
    );
    expect(box?.textContent).toContain('50%');
    expect(box?.textContent).toContain('€ 150 per dag voor het grote gebouw');
    expect(box?.textContent).toContain('€ 112,50 voor het kleine gebouw');
    expect(box?.textContent).toContain('€ 225 voor beide gebouwen');
  });

  it('renders the FAQ as details elements with the first one open', () => {
    const items = element.querySelectorAll('details.faq:not(.rules__details)');
    expect(items.length).toBe(5);
    expect(items[0].hasAttribute('open')).toBe(true);
    expect(items[1].hasAttribute('open')).toBe(false);
  });
});
