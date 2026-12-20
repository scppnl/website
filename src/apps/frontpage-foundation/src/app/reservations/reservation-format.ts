import { daypartRanges, formatShortDate, parseIsoDate } from '../booking/price';
import { buildingLabels, dayparts, reservationsPage } from '../content/site-content';
import { formatMoment } from '../access-requests/access-request-format';
import {
  DaypartId,
  GroupType,
  Reservation,
  ReservationHistoryEntry,
  ReservationStatus,
  StoredBuilding,
} from './reservation';

const content = reservationsPage;

export function statusLabel(status: ReservationStatus): string {
  return content.statusLabels[status];
}

export function buildingLabel(building: StoredBuilding): string {
  return buildingLabels[building];
}

export function groupLabel(group: GroupType): string {
  return content.groupTypes[group];
}

export function daypartNames(selected: readonly string[]): string {
  const names = dayparts.filter((part) => selected.includes(part.id)).map((part) => part.label.toLowerCase());
  if (names.length === 0) return '';
  const text = names.length === 1 ? names[0] : `${names.slice(0, -1).join(', ')} en ${names[names.length - 1]}`;
  return text.charAt(0).toUpperCase() + text.slice(1);
}

export function dateLabel(iso: string): string {
  const date = parseIsoDate(iso);
  return date ? formatShortDate(date) : iso;
}

export function timeLabel(selected: readonly DaypartId[]): string {
  return daypartRanges(selected);
}

export function whenLabel(reservation: Pick<Reservation, 'date' | 'dayparts'>): string {
  return `${dateLabel(reservation.date)} · ${timeLabel(reservation.dayparts)}`;
}

export function renterName(reservation: Reservation): string {
  return reservation.renter.name || reservation.renter.email;
}

export function historyLine(entry: ReservationHistoryEntry): string {
  const text = content.history[entry.event]
    .replace('{by}', entry.by ?? content.history.unknownBy)
    .replace('{from}', entry.from ? statusLabel(entry.from).toLowerCase() : '')
    .replace('{to}', entry.to ? statusLabel(entry.to).toLowerCase() : '');
  return text;
}

export function momentLabel(instant: string): string {
  return formatMoment(instant);
}

export function mailLabel(entry: ReservationHistoryEntry): string {
  if (entry.notified === undefined) return '';
  return entry.notified ? content.history.mailSent : content.history.mailFailed;
}
