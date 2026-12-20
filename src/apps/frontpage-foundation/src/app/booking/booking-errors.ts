import { DaypartId } from './booking-request';

export class BookingSlotUnavailableError extends Error {
  constructor(readonly dayparts: readonly DaypartId[]) {
    super('A chosen dagdeel is no longer available.');
  }
}

export class BookingSubmissionConflictError extends Error {
  constructor() {
    super('The submission id belongs to another request.');
  }
}
