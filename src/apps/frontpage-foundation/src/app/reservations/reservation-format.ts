import { daypartRanges, formatShortDate, parseIsoDate } from '../booking/price';
import { dayparts, rentalOption, reservationsPage } from '../content/site-content';
import { formatMoment } from '../access-requests/access-request-format';
import {
  BuildingChoice,
  DaypartId,
  GroupType,
  Reservation,
  ReservationHistoryEntry,
  ReservationStatus,
} from './reservation';

const content = reservationsPage;

export function statusLabel(status: ReservationStatus): string {
  return content.statusLabels[status];
}

export function buildingLabel(building: BuildingChoice): string {
  return rentalOption(building).label;
}

export function groupLabel(group: GroupType): string {
  return content.groupTypes[group];
}

/** "Ochtend en middag". */
export function daypartNames(selected: readonly string[]): string {
  const names = dayparts.filter((part) => selected.includes(part.id)).map((part) => part.label.toLowerCase());
  if (names.length === 0) return '';
  const text = names.length === 1 ? names[0] : `${names.slice(0, -1).join(', ')} en ${names[names.length - 1]}`;
  return text.charAt(0).toUpperCase() + text.slice(1);
}

/** "za 13 mrt 2027", or the text as it came when it is not a date. */
export function dateLabel(iso: string): string {
  const date = parseIsoDate(iso);
  return date ? formatShortDate(date) : iso;
}

/** "08:00 – 17:00". */
export function timeLabel(selected: readonly DaypartId[]): string {
  return daypartRanges(selected);
}

/** "za 13 mrt 2027 · 08:00 – 17:00". */
export function whenLabel(reservation: Pick<Reservation, 'date' | 'dayparts'>): string {
  return `${dateLabel(reservation.date)} · ${timeLabel(reservation.dayparts)}`;
}

/** The renter's name, or their address when there is no name. */
export function renterName(reservation: Reservation): string {
  return reservation.renter.name || reservation.renter.email;
}

/** One line of the history: what happened, who did it and when. */
export function historyLine(entry: ReservationHistoryEntry): string {
  const text = content.history[entry.event]
    .replace('{by}', entry.by ?? content.history.unknownBy)
    .replace('{from}', entry.from ? statusLabel(entry.from).toLowerCase() : '')
    .replace('{to}', entry.to ? statusLabel(entry.to).toLowerCase() : '');
  return text;
}

/** "19 nov 2026 om 16:40". */
export function momentLabel(instant: string): string {
  return formatMoment(instant);
}

/** What the mail to the renter came to for a history entry; empty when none was asked for. */
export function mailLabel(entry: ReservationHistoryEntry): string {
  if (entry.notified === undefined) return '';
  return entry.notified ? content.history.mailSent : content.history.mailFailed;
}
