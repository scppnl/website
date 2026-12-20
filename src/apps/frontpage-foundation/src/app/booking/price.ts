import {
  bookingPage,
  commercialSurcharge,
  dayparts,
  freeCancellationWeeks,
  rentalOption,
  type BuildingChoice,
  type DaypartId,
  type RentalOption,
} from '../content/site-content';
import type { GroupType } from './booking-request';

/** What a rental costs. The rent is the full amount: there is no deposit. */
export interface Quote {
  readonly option: RentalOption;
  /** Whether the renter pays the commercial rate: schools and companies. */
  readonly commercial: boolean;
  /** The day rate of the building. */
  readonly base: number;
  /** The extra amount for a commercial renter; `0` otherwise. */
  readonly surcharge: number;
  readonly rent: number;
}

/** Schools and companies rent at the commercial rate. */
export function isCommercial(groupType: GroupType | '' | null | undefined): boolean {
  return bookingPage.groupTypes.some((type) => type.value === groupType && type.commercial);
}

/**
 * The price per day. The dagdelen the renter picks do not change it.
 * `null` until a building and a group type are chosen.
 */
export function quote(
  building: BuildingChoice | '' | null | undefined,
  groupType: GroupType | '' | null | undefined,
): Quote | null {
  if (!building || !groupType) {
    return null;
  }
  const option = rentalOption(building);
  const commercial = isCommercial(groupType);
  const base = option.amount;
  const surcharge = commercial ? base * commercialSurcharge : 0;
  return { option, commercial, base, surcharge, rent: base + surcharge };
}

/**
 * The chosen dagdelen as time ranges. Neighbouring dagdelen join up: ochtend + middag is `08:00 – 17:00`.
 * A rental cannot be made with a gap (see `hasDaypartGap`), but a reservation stored before that rule can have one:
 * ochtend + avond is then `08:00 – 12:00 en 17:00 – 22:00`.
 */
export function daypartRanges(selected: readonly DaypartId[]): string {
  const ranges: { from: string; to: string }[] = [];
  for (const daypart of dayparts.filter((item) => selected.includes(item.id))) {
    const last = ranges[ranges.length - 1];
    if (last && last.to === daypart.from) {
      last.to = daypart.to;
    } else {
      ranges.push({ from: daypart.from, to: daypart.to });
    }
  }
  return ranges.map((range) => `${range.from} – ${range.to}`).join(' en ');
}

/** `1 dagdeel`, `2 dagdelen` */
export function countLabel(count: number): string {
  return `${count} ${count === 1 ? 'dagdeel' : 'dagdelen'}`;
}

/** Parses `yyyy-MM-dd` at local noon, so daylight saving never moves the day. */
export function parseIsoDate(iso: string | null | undefined): Date | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso ?? '');
  if (!match) {
    return null;
  }
  const [year, month, day] = [Number(match[1]), Number(match[2]), Number(match[3])];
  const date = new Date(year, month - 1, day, 12);
  const valid =
    date.getFullYear() === year && date.getMonth() === month - 1 && date.getDate() === day;
  return valid ? date : null;
}

/** The last day the renter can still cancel for free. */
export function freeCancellationDeadline(iso: string | null | undefined): Date | null {
  const date = parseIsoDate(iso);
  if (!date) {
    return null;
  }
  date.setDate(date.getDate() - freeCancellationWeeks * 7);
  return date;
}

/** `zaterdag 13 maart 2027` */
export function formatLongDate(date: Date): string {
  return date.toLocaleDateString('nl-NL', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    year: 'numeric',
  });
}

/** `za 13 mrt 2027` */
export function formatShortDate(date: Date): string {
  return date.toLocaleDateString('nl-NL', {
    weekday: 'short',
    day: 'numeric',
    month: 'short',
    year: 'numeric',
  });
}
