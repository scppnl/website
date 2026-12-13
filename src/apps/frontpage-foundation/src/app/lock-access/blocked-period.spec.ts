import {
  addDays,
  addMonths,
  BlockedPeriod,
  formatBlockedPeriod,
  overlappingBlockedPeriods,
  overlapsBlockedPeriod,
} from './blocked-period';

const period = (start: string, end: string): BlockedPeriod => ({
  start: new Date(start),
  end: new Date(end),
});

describe('formatBlockedPeriod', () => {
  it('shows the day and the times in clubhouse time', () => {
    // 07:00 – 18:00 in Amsterdam in winter (UTC+1).
    expect(formatBlockedPeriod(period('2027-03-13T06:00:00Z', '2027-03-13T17:00:00Z'))).toBe(
      'za 13 mrt 2027, 07:00 – 18:00',
    );
  });

  it('uses summer time in summer', () => {
    // 07:00 – 13:00 in Amsterdam (UTC+2).
    expect(formatBlockedPeriod(period('2027-06-12T05:00:00Z', '2027-06-12T11:00:00Z'))).toBe(
      'za 12 jun 2027, 07:00 – 13:00',
    );
  });

  it('puts a period that is shortly before midnight UTC on the next clubhouse day', () => {
    // 00:30 in Amsterdam on Sunday 14 March, which is still Saturday 23:30 in UTC.
    expect(formatBlockedPeriod(period('2027-03-13T23:30:00Z', '2027-03-14T05:00:00Z'))).toBe(
      'zo 14 mrt 2027, 00:30 – 06:00',
    );
  });

  it('names both days when the period spans midnight', () => {
    expect(formatBlockedPeriod(period('2027-03-13T22:00:00Z', '2027-03-14T00:00:00Z'))).toBe(
      'za 13 mrt 2027, 23:00 – zo 14 mrt 2027, 01:00',
    );
  });

  it('is the same wherever the browser is, because it does not use the browser time zone', () => {
    const shown = formatBlockedPeriod(period('2027-03-13T06:00:00Z', '2027-03-13T17:00:00Z'));

    expect(shown).not.toMatch(/\d{4}-\d{2}/);
    expect(shown).toContain('07:00 – 18:00');
  });
});

describe('overlapsBlockedPeriod', () => {
  const blocked = [period('2027-03-13T06:00:00Z', '2027-03-13T17:00:00Z')];
  const at = (value: string) => new Date(value);

  it('is true when a request shares time with a period', () => {
    expect(overlapsBlockedPeriod(blocked, at('2027-03-13T16:59:00Z'), at('2027-03-13T20:00:00Z'))).toBe(
      true,
    );
    expect(overlapsBlockedPeriod(blocked, at('2027-03-13T04:00:00Z'), at('2027-03-13T06:01:00Z'))).toBe(
      true,
    );
    expect(overlapsBlockedPeriod(blocked, at('2027-03-13T08:00:00Z'), at('2027-03-13T09:00:00Z'))).toBe(
      true,
    );
    expect(overlapsBlockedPeriod(blocked, at('2027-03-12T08:00:00Z'), at('2027-03-14T09:00:00Z'))).toBe(
      true,
    );
  });

  it('is false for a request that ends when a period starts or starts when it ends', () => {
    expect(overlapsBlockedPeriod(blocked, at('2027-03-13T17:00:00Z'), at('2027-03-13T19:00:00Z'))).toBe(
      false,
    );
    expect(overlapsBlockedPeriod(blocked, at('2027-03-13T04:00:00Z'), at('2027-03-13T06:00:00Z'))).toBe(
      false,
    );
  });

  it('is false without periods', () => {
    expect(overlapsBlockedPeriod([], at('2027-03-13T08:00:00Z'), at('2027-03-13T09:00:00Z'))).toBe(
      false,
    );
  });
});

describe('calendar dates', () => {
  it('adds days across months, years and the clock change', () => {
    expect(addDays('2027-03-30', 2)).toBe('2027-04-01');
    expect(addDays('2027-12-31', 1)).toBe('2028-01-01');
    expect(addDays('2027-03-27', 1)).toBe('2027-03-28');
    expect(addDays('2028-02-28', 1)).toBe('2028-02-29');
  });

  it('adds months, moving a day the month does not have into the next', () => {
    expect(addMonths('2026-12-11', 3)).toBe('2027-03-11');
    expect(addMonths('2026-11-30', 3)).toBe('2027-03-02');
    expect(addMonths('2026-10-15', 3)).toBe('2027-01-15');
  });
});

describe('overlappingBlockedPeriods', () => {
  const first = period('2027-03-13T06:00:00Z', '2027-03-13T17:00:00Z');
  const second = period('2027-03-20T06:00:00Z', '2027-03-20T17:00:00Z');
  const at = (value: string) => new Date(value);

  it('returns only the periods the request shares time with', () => {
    expect(
      overlappingBlockedPeriods([first, second], at('2027-03-13T16:00:00Z'), at('2027-03-13T20:00:00Z')),
    ).toEqual([first]);
    expect(
      overlappingBlockedPeriods([first, second], at('2027-03-12T00:00:00Z'), at('2027-03-21T00:00:00Z')),
    ).toEqual([first, second]);
  });

  it('returns nothing for a request that only touches a period', () => {
    expect(
      overlappingBlockedPeriods([first, second], at('2027-03-13T17:00:00Z'), at('2027-03-13T19:00:00Z')),
    ).toEqual([]);
  });
});
