import { dayparts } from '../content/site-content';
import { Reservation, ReservationStatus } from './reservation';

/** A tab of the list: one status, or all. */
export type ReservationTab = ReservationStatus | 'all';

export function countByStatus(reservations: readonly Reservation[]): Record<ReservationTab, number> {
  const counts: Record<ReservationTab, number> = {
    requested: 0,
    approved: 0,
    completed: 0,
    rejected: 0,
    cancelled: 0,
    all: reservations.length,
  };
  for (const reservation of reservations) counts[reservation.status]++;
  return counts;
}

export function filterReservations(
  reservations: readonly Reservation[],
  tab: ReservationTab,
): Reservation[] {
  return tab === 'all' ? [...reservations] : reservations.filter((item) => item.status === tab);
}

function firstDaypart(reservation: Reservation): number {
  const order = reservation.dayparts.map((part) => dayparts.findIndex((item) => item.id === part));
  return order.length > 0 ? Math.min(...order) : dayparts.length;
}

function compareText(a: string, b: string): number {
  return a < b ? -1 : a > b ? 1 : 0;
}

/** The order the API lists in: the date, the first daypart, the moment it was submitted, and the id. */
export function compareReservations(a: Reservation, b: Reservation): number {
  return (
    compareText(a.date, b.date) ||
    firstDaypart(a) - firstDaypart(b) ||
    new Date(a.submittedAt).getTime() - new Date(b.submittedAt).getTime() ||
    compareText(a.id, b.id)
  );
}

export function sortReservations(reservations: readonly Reservation[]): Reservation[] {
  return [...reservations].sort(compareReservations);
}
