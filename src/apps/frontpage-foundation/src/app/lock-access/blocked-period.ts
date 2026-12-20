import { TIME_ZONE } from '../access-requests/amsterdam-time';

/** It says nothing about who rents it or what. */
export interface BlockedPeriod {
  readonly start: Date;
  readonly end: Date;
}

/** Two years and one day, the furthest end an access request may have. */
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

export function overlappingBlockedPeriods(
  periods: readonly BlockedPeriod[],
  start: Date,
  end: Date,
): readonly BlockedPeriod[] {
  return periods.filter((period) => start < period.end && period.start < end);
}

export function overlapsBlockedPeriod(
  periods: readonly BlockedPeriod[],
  start: Date,
  end: Date,
): boolean {
  return overlappingBlockedPeriods(periods, start, end).length > 0;
}

export function formatBlockedPeriod(period: BlockedPeriod): string {
  const [from, to] = [day.format(period.start), day.format(period.end)];
  const times = [clock.format(period.start), clock.format(period.end)];
  return from === to
    ? `${from}, ${times[0]} – ${times[1]}`
    : `${from}, ${times[0]} – ${to}, ${times[1]}`;
}

export function addDays(date: string, days: number): string {
  const [year, month, dom] = date.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1, dom + days)).toISOString().slice(0, 10);
}

export function addMonths(date: string, months: number): string {
  const [year, month, dom] = date.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1 + months, dom)).toISOString().slice(0, 10);
}
