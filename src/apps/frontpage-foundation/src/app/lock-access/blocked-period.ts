import { TIME_ZONE } from '../access-requests/amsterdam-time';

/**
 * A time in which the clubhouse is rented, so no access can be requested for it: the rented hours
 * plus an hour on each side. It starts at `start` and ends at `end`; a request may start at `end`.
 * It says nothing about who rents it or what.
 */
export interface BlockedPeriod {
  readonly start: Date;
  readonly end: Date;
}

/**
 * The furthest the access API lets a range of blocked periods reach, in days after its first day:
 * two years and one day, the furthest end an access request may have.
 */
export const MAX_BLOCKED_RANGE_DAYS = 731;

const day = new Intl.DateTimeFormat('nl-NL', {
  timeZone: TIME_ZONE,
  weekday: 'short',
  day: 'numeric',
  month: 'short',
  year: 'numeric',
});
const clock = new Intl.DateTimeFormat('nl-NL', {
  timeZone: TIME_ZONE,
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
});

/** The periods a request from `start` to `end` shares time with. Touching is not sharing. */
export function overlappingBlockedPeriods(
  periods: readonly BlockedPeriod[],
  start: Date,
  end: Date,
): readonly BlockedPeriod[] {
  return periods.filter((period) => start < period.end && period.start < end);
}

/** Whether a request from `start` to `end` shares time with one of the periods. Touching is not sharing. */
export function overlapsBlockedPeriod(
  periods: readonly BlockedPeriod[],
  start: Date,
  end: Date,
): boolean {
  return overlappingBlockedPeriods(periods, start, end).length > 0;
}

/**
 * `za 13 mrt 2027, 07:00 – 18:00` in clubhouse time, whatever time zone the browser is in; both
 * days in full when the period spans midnight.
 */
export function formatBlockedPeriod(period: BlockedPeriod): string {
  const [from, to] = [day.format(period.start), day.format(period.end)];
  const times = [clock.format(period.start), clock.format(period.end)];
  return from === to
    ? `${from}, ${times[0]} – ${times[1]}`
    : `${from}, ${times[0]} – ${to}, ${times[1]}`;
}

/** The calendar date `days` after a `YYYY-MM-DD` date, as `YYYY-MM-DD`. */
export function addDays(date: string, days: number): string {
  const [year, month, dom] = date.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1, dom + days)).toISOString().slice(0, 10);
}

/** The calendar date `months` after a `YYYY-MM-DD` date; a day that the month does not have moves into the next one. */
export function addMonths(date: string, months: number): string {
  const [year, month, dom] = date.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1 + months, dom)).toISOString().slice(0, 10);
}
