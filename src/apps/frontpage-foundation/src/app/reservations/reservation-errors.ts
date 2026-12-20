/** A request that is refused because the session ended is a `SessionExpiredError`, from `lock-access/lock-access-request.service.ts`. */

export class ReservationForbiddenError extends Error {
  constructor() {
    super('Not allowed');
    this.name = 'ReservationForbiddenError';
  }
}

export class ReservationValidationError extends Error {
  constructor(readonly fields: Readonly<Record<string, readonly string[]>>) {
    super('The booking API refused the input');
    this.name = 'ReservationValidationError';
  }
}

export class ReservationNotFoundError extends Error {
  constructor() {
    super('The reservation was not found');
    this.name = 'ReservationNotFoundError';
  }
}

export class ReservationStaleError extends Error {
  constructor() {
    super('The reservation was changed by someone else');
    this.name = 'ReservationStaleError';
  }
}

export class ReservationSlotTakenError extends Error {
  constructor(readonly dayparts: readonly string[]) {
    super('A daypart is held by another reservation');
    this.name = 'ReservationSlotTakenError';
  }
}

export class ReservationTransitionError extends Error {
  constructor() {
    super('The reservation cannot move to that status');
    this.name = 'ReservationTransitionError';
  }
}

export class ReservationUnavailableError extends Error {
  constructor(
    readonly traceId: string | null,
  ) {
    super('The booking API is not available');
    this.name = 'ReservationUnavailableError';
  }
}

export class ReservationSubmissionConflictError extends Error {
  constructor() {
    super('The submission id belongs to another reservation');
    this.name = 'ReservationSubmissionConflictError';
  }
}
