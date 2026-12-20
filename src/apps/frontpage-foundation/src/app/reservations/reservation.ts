import type { DaypartId } from '../booking/booking-request';
import type { StoredBuilding } from '../content/site-content';
import type { ReservationWebKey } from './reservation-web-key';
import type { GroupType } from '../booking/booking-request';

export type { DaypartId, GroupType, StoredBuilding };

export type ReservationStatus = 'requested' | 'approved' | 'completed' | 'rejected' | 'cancelled';

export const RESERVATION_STATUSES: readonly ReservationStatus[] = [
  'requested',
  'approved',
  'completed',
  'rejected',
  'cancelled',
];

export type ReservationSource = 'form' | 'manager';

export interface ReservationRenter {
  readonly name: string;
  readonly organisation: string;
  readonly email: string;
  readonly phone: string;
}

export interface ReservationStatusChange {
  readonly by: string;
  readonly at: string;
  readonly comment: string;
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

export type AccessConflictStatus = 'pending' | 'approved';

/** Only when and what stands, never who asked or why. Opening the request is for the managers of access requests. */
export interface AccessConflict {
  readonly requestId: string;
  readonly status: AccessConflictStatus;
  readonly start: string;
  readonly end: string;
}

export interface Reservation {
  readonly id: string;
  readonly status: ReservationStatus;
  readonly source: ReservationSource;
  readonly renter: ReservationRenter;
  /** `beide` and `terrein` can only come from reservations made before the rates changed. */
  readonly building: StoredBuilding;
  readonly groupType: GroupType;
  readonly date: string;
  readonly dayparts: readonly DaypartId[];
  readonly guests: number;
  readonly remarks: string;
  readonly submittedAt: string;
  readonly statusChange?: ReservationStatusChange;
  readonly history: readonly ReservationHistoryEntry[];
  /** The version this answer shows. Every change names it, so the API can refuse a change made on an older view. */
  readonly revision: string;
  /** A warning only: nothing was changed. */
  readonly accessConflicts?: readonly AccessConflict[];
  /** The access requests could not be read, so the lack of a warning says nothing. */
  readonly accessConflictsUnavailable?: true;
  readonly webKey?: ReservationWebKey;
}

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

export interface NewReservation extends ReservationDetails {
  readonly status: 'requested' | 'approved';
  /** It becomes the reservation's id, so sending the same addition again after a lost answer never stores a second reservation. */
  readonly submissionId: string;
}

export interface StatusChange {
  readonly status: ReservationStatus;
  readonly comment: string;
  readonly notify: boolean;
}
