import type { DaypartId } from '../booking/booking-request';
import type { StoredBuilding } from '../content/site-content';
import type { ReservationWebKey } from './reservation-web-key';
import type { GroupType } from '../booking/booking-request';

export type { DaypartId, GroupType, StoredBuilding };

/** Where a reservation stands. Only `approved` and `completed` hold their dayparts. */
export type ReservationStatus = 'requested' | 'approved' | 'completed' | 'rejected' | 'cancelled';

export const RESERVATION_STATUSES: readonly ReservationStatus[] = [
  'requested',
  'approved',
  'completed',
  'rejected',
  'cancelled',
];

/** How a reservation came in: through the form, or added by a manager. */
export type ReservationSource = 'form' | 'manager';

export interface ReservationRenter {
  readonly name: string;
  readonly organisation: string;
  readonly email: string;
  readonly phone: string;
}

/** The latest status change or undo, by a manager. */
export interface ReservationStatusChange {
  readonly by: string;
  readonly at: string;
  readonly comment: string;
  /** The mail to the renter was accepted. */
  readonly notified: boolean;
}

export type ReservationEvent = 'submitted' | 'added' | 'status-changed' | 'undone' | 'edited';

export interface ReservationHistoryEntry {
  readonly event: ReservationEvent;
  readonly at: string;
  readonly by?: string;
  readonly from?: ReservationStatus;
  readonly to?: ReservationStatus;
  readonly comment?: string;
  readonly notified?: boolean;
}

/** Where an access request that overlaps a reservation stands. */
export type AccessConflictStatus = 'pending' | 'approved';

/**
 * An access request for a time in which a reservation keeps members out: only when and what stands, never who asked or why.
 * Opening the request is for the managers of access requests.
 */
export interface AccessConflict {
  readonly requestId: string;
  readonly status: AccessConflictStatus;
  /** ISO 8601 instants: the period of the access. */
  readonly start: string;
  readonly end: string;
}

/** A reservation as the booking API answers it (`BookingDto`). */
export interface Reservation {
  readonly id: string;
  readonly status: ReservationStatus;
  readonly source: ReservationSource;
  readonly renter: ReservationRenter;
  /** `beide` and `terrein` can only come from reservations made before the rates changed. */
  readonly building: StoredBuilding;
  readonly groupType: GroupType;
  /** `yyyy-MM-dd`, the rental day. */
  readonly date: string;
  /** In day order. */
  readonly dayparts: readonly DaypartId[];
  readonly guests: number;
  readonly remarks: string;
  readonly submittedAt: string;
  readonly statusChange?: ReservationStatusChange;
  readonly history: readonly ReservationHistoryEntry[];
  /** The version this answer shows. Every change names it, so the API can refuse a change made on an older view. */
  readonly revision: string;
  /**
   * The pending and approved access requests for a time this reservation keeps members out of; only for an approved or
   * completed reservation, and missing when there are none. A warning only: nothing was changed.
   */
  readonly accessConflicts?: readonly AccessConflict[];
  /** The access requests could not be read, so the lack of a warning says nothing. */
  readonly accessConflictsUnavailable?: true;
  readonly webKey?: ReservationWebKey;
}

/** All details of a reservation that an edit replaces: the renter and the rental, never the status. */
export interface ReservationDetails {
  readonly name: string;
  readonly organisation: string;
  readonly email: string;
  readonly phone: string;
  /** `beide` and `terrein` can only come from reservations made before the rates changed. */
  readonly building: StoredBuilding;
  readonly groupType: GroupType;
  readonly date: string;
  readonly dayparts: readonly DaypartId[];
  readonly guests: number;
  readonly remarks: string;
}

/** A reservation a manager adds by hand: it starts as requested, or approved. */
export interface NewReservation extends ReservationDetails {
  readonly status: 'requested' | 'approved';
  /**
   * One per filled-in form and kept across retries. It becomes the reservation's id, so sending the same addition again after a
   * lost answer never stores a second reservation.
   */
  readonly submissionId: string;
}

/** The move to a status, with what to record and whether to mail the renter. */
export interface StatusChange {
  readonly status: ReservationStatus;
  readonly comment: string;
  readonly notify: boolean;
}
