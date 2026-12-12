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
