import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { rentalOptions } from '../../content/site-content';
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
    expect(texts('th[scope="row"]')).toEqual(['Groot', 'Klein', 'Beide']);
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

  it('starts on Standaard and updates every card when switching tariffs in either direction', async () => {
    const [standard, business] = element.querySelectorAll<HTMLInputElement>('input[type=radio]');
    const prices = () => texts('.price-card strong');
    expect(texts('fieldset label')).toEqual(['Standaard', 'Bedrijven']);
    expect(standard.checked).toBe(true);
    expect(prices()).toEqual(['€ 100', '€ 75', '€ 150']);

    business.click();
    await fixture.whenStable();
    expect(business.checked).toBe(true);
    expect(prices()).toEqual(['€ 150', '€ 112,50', '€ 225']);

    standard.click();
    await fixture.whenStable();
    expect(prices()).toEqual(['€ 100', '€ 75', '€ 150']);
  });

  it('explains the day rate and keeps only the cancellation notice below the prices', () => {
    const pricing = element.querySelector('.pricing')!.textContent;
    expect(pricing).toContain('U betaalt dezelfde prijs voor één dagdeel als voor een hele dag.');
    expect(pricing).not.toMatch(/commercieel|scholen|50%|buitenterrein|per dagdeel/i);
    expect(texts('.info-box')).toEqual([
      'Geen borg. U kunt tot 4 weken voor aanvang gratis annuleren.',
    ]);
  });

  it('renders the FAQ as details elements with the first one open', () => {
    const items = element.querySelectorAll('details.faq:not(.rules__details)');
    expect(items.length).toBe(5);
    expect(items[0].hasAttribute('open')).toBe(true);
    expect(items[1].hasAttribute('open')).toBe(false);
  });
});
