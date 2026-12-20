import {
  NewReservation,
  Reservation,
  ReservationDetails,
  ReservationStatus,
  StatusChange,
} from './reservation';

/** It is only a token: the route provides an implementation. Nothing is saved when a method rejects, except that a mail to the renter that could not be sent is not a failure: the answer says it was not accepted. */
export abstract class ReservationService {
  abstract list(status?: ReservationStatus): Promise<Reservation[]>;

  abstract get(id: string): Promise<Reservation>;
  abstract synchronizeWebKey(id: string, revision: string, emailOnly: boolean): Promise<Reservation>;

  abstract setStatus(id: string, change: StatusChange, revision: string): Promise<Reservation>;

  abstract edit(id: string, details: ReservationDetails, revision: string): Promise<Reservation>;

  abstract add(reservation: NewReservation): Promise<Reservation>;
}
