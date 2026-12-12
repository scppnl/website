/**
 * Why the booking API did not do what was asked. A request that is refused because the session
 * ended is a `SessionExpiredError`, from `lock-access/lock-access-request.service.ts`.
 */

/** The signed-in user may not manage reservations (`403`). */
export class ReservationForbiddenError extends Error {
  constructor() {
    super('Not allowed');
    this.name = 'ReservationForbiddenError';
  }
}

/** The API refused the input; `fields` holds the problems per field (camelCase), as the API words them. */
export class ReservationValidationError extends Error {
  constructor(readonly fields: Readonly<Record<string, readonly string[]>>) {
    super('The booking API refused the input');
    this.name = 'ReservationValidationError';
  }
}

/** The reservation does not exist (any more). */
export class ReservationNotFoundError extends Error {
  constructor() {
    super('The reservation was not found');
    this.name = 'ReservationNotFoundError';
  }
}

/** Somebody else changed the reservation after it was loaded (`412`), or the request had no revision (`428`). */
export class ReservationStaleError extends Error {
  constructor() {
    super('The reservation was changed by someone else');
    this.name = 'ReservationStaleError';
  }
}

/** A chosen daypart is held by another reservation (`409` `slot-taken`). Nothing was saved. */
export class ReservationSlotTakenError extends Error {
  constructor(readonly dayparts: readonly string[]) {
    super('A daypart is held by another reservation');
    this.name = 'ReservationSlotTakenError';
  }
}

/** The reservation cannot move to that status (`409` `transition-not-allowed`), for example because someone else moved it. */
export class ReservationTransitionError extends Error {
  constructor() {
    super('The reservation cannot move to that status');
    this.name = 'ReservationTransitionError';
  }
}

/** The API did not answer, failed, or is not configured. Nothing was changed. */
export class ReservationUnavailableError extends Error {
  constructor(
    /** The API's trace id, to quote when reporting a problem. */
    readonly traceId: string | null,
  ) {
    super('The booking API is not available');
    this.name = 'ReservationUnavailableError';
  }
}

/** The submission id of an addition belongs to a reservation with other details (`409` `submission-conflict`). */
export class ReservationSubmissionConflictError extends Error {
  constructor() {
    super('The submission id belongs to another reservation');
    this.name = 'ReservationSubmissionConflictError';
  }
}
