import {
  clubhouseInstant,
  clubhouseNow,
  formatDay,
  formatDuration,
  formatPeriod,
  isAmbiguousClubhouseTime,
  runsPastLateHour,
  toLocalIso,
} from './period';

describe('period helpers', () => {
  const at = (date: string, time: string) => clubhouseInstant(date, time)!;

  it('reads dates and times as clubhouse time, whatever the browser time zone', () => {
    // Winter is UTC+1, summer UTC+2. These hold in any process time zone.
    expect(at('2099-01-15', '10:00').toISOString()).toBe('2099-01-15T09:00:00.000Z');
    expect(at('2099-07-15', '10:00').toISOString()).toBe('2099-07-15T08:00:00.000Z');
  });

  it('handles the clock changes', () => {
    // 02:30 does not exist on the spring change and moves to 03:30 summer time.
    expect(at('2099-03-29', '02:30').toISOString()).toBe('2099-03-29T01:30:00.000Z');
    // 02:30 happens twice on the autumn change; the second, winter-time one counts.
    expect(at('2099-10-25', '02:30').toISOString()).toBe('2099-10-25T01:30:00.000Z');
    // The spring night is one hour shorter.
    expect(formatDuration(at('2099-03-28', '22:00'), at('2099-03-29', '06:00'))).toBe('7 uur');
  });

  it('knows which clubhouse times occur twice', () => {
    // The clocks go back on 2099-10-25: 02:00 to 03:00 happens twice. Spring (2099-03-29) skips 02:00 to 03:00 instead.
    expect(isAmbiguousClubhouseTime('2099-10-25', '01:59')).toBe(false);
    expect(isAmbiguousClubhouseTime('2099-10-25', '02:00')).toBe(true);
    expect(isAmbiguousClubhouseTime('2099-10-25', '02:59')).toBe(true);
    expect(isAmbiguousClubhouseTime('2099-10-25', '03:00')).toBe(false);
    expect(isAmbiguousClubhouseTime('2099-10-24', '02:30')).toBe(false);
    expect(isAmbiguousClubhouseTime('2099-03-29', '02:30')).toBe(false);
    expect(isAmbiguousClubhouseTime('2099-07-15', '02:30')).toBe(false);
    expect(isAmbiguousClubhouseTime('', '02:30')).toBe(false);
  });

  it('rejects missing or impossible values', () => {
    expect(clubhouseInstant('', '19:00')).toBeNull();
    expect(clubhouseInstant('2026-11-25', '')).toBeNull();
    expect(clubhouseInstant('2026-02-31', '10:00')).toBeNull();
    expect(clubhouseInstant('2026-11-25', '25:00')).toBeNull();
  });

  it('gives the clubhouse date and time of an instant', () => {
    // 23:30 UTC on 31 December is already New Year at the clubhouse.
    expect(clubhouseNow(Date.UTC(2098, 11, 31, 23, 30))).toEqual({
      date: '2099-01-01',
      time: '00:30',
    });
  });

  it('builds the wall-clock ISO string without seconds', () => {
    expect(toLocalIso('2026-11-25', '19:00')).toBe('2026-11-25T19:00');
    expect(toLocalIso('2026-11-25', '19:00:30')).toBe('2026-11-25T19:00');
  });

  it('formats days and periods', () => {
    expect(formatDay('2026-11-25')).toBe('woensdag 25 november');
    expect(formatDay('2026-11-25', true)).toBe('woensdag 25 november 2026');
    expect(formatPeriod('2026-11-25', '19:00', '2026-11-25', '21:30')).toBe(
      'woensdag 25 november, 19:00 – 21:30',
    );
    expect(formatPeriod('2026-11-25', '19:00', '2026-11-26', '10:00')).toBe(
      'woensdag 25 november 19:00 – donderdag 26 november 10:00',
    );
  });

  it('formats durations from whole minutes', () => {
    const duration = (from: string, to: string) =>
      formatDuration(at('2099-01-12', from), at(to.split(' ')[0], to.split(' ')[1]));
    expect(duration('09:00', '2099-01-12 09:45')).toBe('45 minuten');
    expect(duration('09:00', '2099-01-12 10:00')).toBe('1 uur');
    expect(duration('19:00', '2099-01-12 21:30')).toBe('2 uur en 30 minuten');
    expect(duration('09:00', '2099-01-13 09:00')).toBe('1 dag');
    expect(duration('09:00', '2099-01-13 09:15')).toBe('1 dag en 15 minuten');
    expect(duration('09:00', '2099-01-14 08:45')).toBe('1 dag, 23 uur en 45 minuten');
    expect(duration('09:00', '2099-01-15 12:00')).toBe('3 dagen en 3 uur');
  });

  it('knows which periods have access after 22:00', () => {
    const late = (start: string, end: string, endDate = '2099-06-04') =>
      runsPastLateHour('2099-06-04', start, endDate, end);
    expect(late('19:00', '21:30')).toBe(false);
    expect(late('19:00', '22:00')).toBe(false);
    expect(late('19:00', '22:15')).toBe(true);
    expect(late('22:00', '22:15')).toBe(true);
    expect(late('22:30', '23:30')).toBe(true);
    // The small hours belong to the night too: before 06:00.
    expect(late('00:30', '03:00')).toBe(true);
    expect(late('05:30', '07:00')).toBe(true);
    expect(late('06:00', '08:00')).toBe(false);
    expect(late('05:59', '06:00')).toBe(true);
    // Weekend camp: the nights in between count, whatever the clock times are.
    expect(late('18:00', '14:00', '2099-06-06')).toBe(true);
    expect(late('09:00', '09:00', '2099-06-05')).toBe(true);
    // Not a period yet: nothing to warn about.
    expect(late('23:00', '22:30')).toBe(false);
    expect(runsPastLateHour('', '23:00', '2099-06-04', '23:30')).toBe(false);
    expect(runsPastLateHour('2099-06-04', '23:00', '2099-06-04', '')).toBe(false);
  });
});
