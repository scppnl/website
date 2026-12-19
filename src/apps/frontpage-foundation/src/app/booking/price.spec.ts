import { formatEuro } from '../content/site-content';
import {
  daypartRanges,
  formatLongDate,
  freeCancellationDeadline,
  isCommercial,
  parseIsoDate,
  quote,
} from './price';

describe('price', () => {
  describe('quote', () => {
    const matrix = [
      // building, non-commercial, surcharge, commercial
      ['groot', 100, 50, 150],
      ['klein', 75, 37.5, 112.5],
      ['beide', 150, 75, 225],
    ] as const;

    it.each(matrix)('charges a non-commercial renter the day rate of %s: %d', (building, base) => {
      for (const groupType of ['family', 'other'] as const) {
        expect(quote(building, groupType)).toMatchObject({
          commercial: false,
          base,
          surcharge: 0,
          rent: base,
        });
      }
    });

    it.each(matrix)(
      'adds 50% for a school or company renting %s: %d + %d = %d',
      (building, base, surcharge, rent) => {
        for (const groupType of ['school', 'business'] as const) {
          expect(quote(building, groupType)).toMatchObject({
            commercial: true,
            base,
            surcharge,
            rent,
          });
        }
      },
    );

    it('prices the small building for a company at 112,50', () => {
      expect(quote('klein', 'business')?.rent).toBe(112.5);
      expect(formatEuro(quote('klein', 'business')!.rent, true)).toBe('€ 112,50');
    });

    it('does not depend on the dagdelen', () => {
      expect(Object.keys(quote('groot', 'family')!).sort()).toEqual([
        'base',
        'commercial',
        'option',
        'rent',
        'surcharge',
      ]);
    });

    it('charges no deposit on top of the rent', () => {
      const result = quote('klein', 'business')!;
      expect(result.rent).toBe(result.base + result.surcharge);
    });

    it('is not available until a building and a group type are chosen', () => {
      expect(quote('', 'family')).toBeNull();
      expect(quote(null, 'family')).toBeNull();
      expect(quote('groot', '')).toBeNull();
      expect(quote('groot', null)).toBeNull();
      expect(quote('', '')).toBeNull();
    });
  });

  describe('isCommercial', () => {
    it('treats schools and companies as commercial', () => {
      expect(isCommercial('school')).toBe(true);
      expect(isCommercial('business')).toBe(true);
    });

    it('treats families, other groups and no choice as non-commercial', () => {
      expect(isCommercial('family')).toBe(false);
      expect(isCommercial('other')).toBe(false);
      expect(isCommercial('')).toBe(false);
      expect(isCommercial(null)).toBe(false);
    });
  });

  describe('daypartRanges', () => {
    it('joins neighbouring dagdelen', () => {
      expect(daypartRanges(['ochtend'])).toBe('08:00 – 12:00');
      expect(daypartRanges(['ochtend', 'middag'])).toBe('08:00 – 17:00');
      expect(daypartRanges(['middag', 'avond'])).toBe('12:00 – 22:00');
      expect(daypartRanges(['ochtend', 'middag', 'avond'])).toBe('08:00 – 22:00');
    });

    it('keeps a gap between dagdelen that do not touch', () => {
      expect(daypartRanges(['avond', 'ochtend'])).toBe('08:00 – 12:00 en 17:00 – 22:00');
    });

    it('is empty without dagdelen', () => {
      expect(daypartRanges([])).toBe('');
    });
  });

  describe('dates', () => {
    it('parses an ISO date and rejects anything else', () => {
      const date = parseIsoDate('2027-03-13');
      expect([date?.getFullYear(), date?.getMonth(), date?.getDate()]).toEqual([2027, 2, 13]);
      expect(parseIsoDate('')).toBeNull();
      expect(parseIsoDate(null)).toBeNull();
      expect(parseIsoDate('13-03-2027')).toBeNull();
      expect(parseIsoDate('2027-02-31')).toBeNull();
    });

    it('allows free cancellation until four weeks before the rental day', () => {
      const deadline = freeCancellationDeadline('2027-03-13');
      expect([deadline?.getFullYear(), deadline?.getMonth(), deadline?.getDate()]).toEqual([
        2027, 1, 13,
      ]);
    });

    it('does not drift over the daylight saving change', () => {
      // 28 days before 5 April 2027 is 8 March, with the clocks changing on 28 March in between.
      const deadline = freeCancellationDeadline('2027-04-05');
      expect([deadline?.getMonth(), deadline?.getDate()]).toEqual([2, 8]);
    });

    it('has no deadline without a date', () => {
      expect(freeCancellationDeadline('')).toBeNull();
    });

    it('writes a date out in Dutch', () => {
      const text = formatLongDate(parseIsoDate('2027-03-13') as Date);
      expect(text).toContain('zaterdag');
      expect(text).toContain('13 maart 2027');
    });
  });
});
