import { DaypartId } from './booking-request';

/** The API refused the request because a chosen dagdeel is held by another booking (`409 slot-unavailable`). */
export class BookingSlotUnavailableError extends Error {
  constructor(readonly dayparts: readonly DaypartId[]) {
    super('A chosen dagdeel is no longer available.');
  }
}

/** The submission id was used for a different request (`409 submission-conflict`). */
export class BookingSubmissionConflictError extends Error {
  constructor() {
    super('The submission id belongs to another request.');
  }
}
