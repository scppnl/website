import { Reservation, ReservationHistoryEntry, ReservationStatus } from './reservation';

/** Like the booking API allows it (`BookingTransitions`). */
const FORWARD: Readonly<Record<ReservationStatus, readonly ReservationStatus[]>> = {
  requested: ['approved', 'rejected', 'cancelled'],
  approved: ['completed', 'cancelled'],
  completed: ['cancelled'],
  rejected: [],
  cancelled: [],
};

export function forwardTargets(status: ReservationStatus): readonly ReservationStatus[] {
  return FORWARD[status];
}

/** Only approved and completed reservations hold their dayparts, so nobody else can take them. */
export function holdsDayparts(status: ReservationStatus): boolean {
  return status === 'approved' || status === 'completed';
}

export function latestEntry(reservation: Reservation): ReservationHistoryEntry | null {
  return reservation.history[reservation.history.length - 1] ?? null;
}

export function undoTarget(reservation: Reservation): ReservationStatus | null {
  const latest = latestEntry(reservation);
  if (latest?.event !== 'status-changed' || latest.to !== reservation.status) return null;
  return latest.from ?? null;
}

export function mailFailed(reservation: Reservation): boolean {
  const latest = latestEntry(reservation);
  return (
    (latest?.event === 'status-changed' || latest?.event === 'undone') && latest.notified === false
  );
}
