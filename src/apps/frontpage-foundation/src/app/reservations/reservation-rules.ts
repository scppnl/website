import { Reservation, ReservationHistoryEntry, ReservationStatus } from './reservation';

/**
 * Where a reservation can go from each status, like the booking API allows it (`BookingTransitions`). A reservation that was
 * rejected or cancelled has no way forward: only the latest change can be taken back.
 */
const FORWARD: Readonly<Record<ReservationStatus, readonly ReservationStatus[]>> = {
  requested: ['approved', 'rejected', 'cancelled'],
  approved: ['completed', 'cancelled'],
  completed: ['cancelled'],
  rejected: [],
  cancelled: [],
};

/** The statuses a reservation can move to. */
export function forwardTargets(status: ReservationStatus): readonly ReservationStatus[] {
  return FORWARD[status];
}

/** Only approved and completed reservations hold their dayparts, so nobody else can take them. */
export function holdsDayparts(status: ReservationStatus): boolean {
  return status === 'approved' || status === 'completed';
}

/** The latest entry of the history, which is the only one that can be taken back. */
export function latestEntry(reservation: Reservation): ReservationHistoryEntry | null {
  return reservation.history[reservation.history.length - 1] ?? null;
}

/**
 * The status the latest change can be taken back to: the reservation's latest history entry is a status change, and it is what
 * the reservation is now. Not after an edit, or after another undo.
 */
export function undoTarget(reservation: Reservation): ReservationStatus | null {
  const latest = latestEntry(reservation);
  if (latest?.event !== 'status-changed' || latest.to !== reservation.status) return null;
  return latest.from ?? null;
}

/** The mail to the renter about the latest change was asked for and not accepted. Trying the same change again sends it. */
export function mailFailed(reservation: Reservation): boolean {
  const latest = latestEntry(reservation);
  return (
    (latest?.event === 'status-changed' || latest?.event === 'undone') && latest.notified === false
  );
}
