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

/** The rent is the full amount: there is no deposit. */
export interface Quote {
  readonly option: RentalOption;
  readonly commercial: boolean;
  readonly base: number;
  readonly surcharge: number;
  readonly rent: number;
}

export function isCommercial(groupType: GroupType | '' | null | undefined): boolean {
  return bookingPage.groupTypes.some((type) => type.value === groupType && type.commercial);
}

/** The dagdelen the renter picks do not change it. */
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

// A reservation stored before the no-gap rule can have a gap; its ranges then stay separate (ochtend + avond).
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

export function freeCancellationDeadline(iso: string | null | undefined): Date | null {
  const date = parseIsoDate(iso);
  if (!date) {
    return null;
  }
  date.setDate(date.getDate() - freeCancellationWeeks * 7);
  return date;
}

export function formatLongDate(date: Date): string {
  return date.toLocaleDateString('nl-NL', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    year: 'numeric',
  });
}

export function formatShortDate(date: Date): string {
  return date.toLocaleDateString('nl-NL', {
    weekday: 'short',
    day: 'numeric',
    month: 'short',
    year: 'numeric',
  });
}
