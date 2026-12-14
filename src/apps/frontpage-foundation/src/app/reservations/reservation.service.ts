import {
  NewReservation,
  Reservation,
  ReservationDetails,
  ReservationStatus,
  StatusChange,
} from './reservation';

/**
 * The reservations and the changes managers make to them. It is only a token: the route provides an
 * implementation. Every method rejects with `SessionExpiredError` (the session ended),
 * `ReservationForbiddenError`, `ReservationUnavailableError` and, for what names one, `ReservationNotFoundError`. A change
 * names the `revision` of the reservation it was based on, and is refused with `ReservationStaleError` when the reservation has
 * moved on since. Whatever takes dayparts is refused with `ReservationSlotTakenError` when another reservation holds one, and
 * a status move that is not allowed with `ReservationTransitionError`. Nothing is saved when a method rejects, except that a mail
 * to the renter that could not be sent is not a failure: the answer says it was not accepted.
 */
export abstract class ReservationService {
  /** The reservations, of one status or all of them. */
  abstract list(status?: ReservationStatus): Promise<Reservation[]>;

  abstract get(id: string): Promise<Reservation>;
  abstract synchronizeWebKey(id: string, revision: string, emailOnly: boolean): Promise<Reservation>;

  /** Moves a reservation to a status; also how a change is taken back. Resolves to the reservation as it is now. */
  abstract setStatus(id: string, change: StatusChange, revision: string): Promise<Reservation>;

  /** Replaces all details of a reservation. Resolves to the reservation as it is now. */
  abstract edit(id: string, details: ReservationDetails, revision: string): Promise<Reservation>;

  /** Adds a reservation by hand, without mail. Resolves to the reservation as it is now. */
  abstract add(reservation: NewReservation): Promise<Reservation>;
}
