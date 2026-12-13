/**
 * Why the access API did not do what was asked. A request that is refused because the session
 * ended is a `SessionExpiredError`, from `lock-access/lock-access-request.service.ts`.
 */

/** The signed-in user may not do this: not a manager, or the request is their own. */
export class ForbiddenError extends Error {
  constructor() {
    super('Not allowed');
    this.name = 'ForbiddenError';
  }
}

/** The API refused the input; `fields` holds the problems per field (camelCase), as the API words them. */
export class ValidationError extends Error {
  constructor(readonly fields: Readonly<Record<string, readonly string[]>>) {
    super('The access API refused the input');
    this.name = 'ValidationError';
  }
}

/** The request does not exist (any more). */
export class NotFoundError extends Error {
  constructor() {
    super('The access request was not found');
    this.name = 'NotFoundError';
  }
}

/** Somebody else changed the request after it was loaded (`412`), or kept changing it (`409`). */
export class ConflictError extends Error {
  constructor() {
    super('The access request was changed by someone else');
    this.name = 'ConflictError';
  }
}

/** The API did not answer, failed, or is not configured. Nothing was changed. */
export class UnavailableError extends Error {
  constructor(
    /** The API's trace id, to quote when reporting a problem. */
    readonly traceId: string | null,
  ) {
    super('The access API is not available');
    this.name = 'UnavailableError';
  }
}

/** The requester has no user in Bold with their e-mail address, so access cannot be set up. Nothing was saved. */
export class BoldUserNotFoundError extends Error {
  constructor(
    /** The address that was looked up, when the sender of the request knows it: the account the request was made with. */
    readonly email: string | null = null,
  ) {
    super('Bold has no user with the requester’s e-mail address');
    this.name = 'BoldUserNotFoundError';
  }
}

/** More than one user in Bold has the requester’s e-mail address. Nothing was saved. */
export class BoldUserAmbiguousError extends Error {
  constructor() {
    super('Bold has several users with the requester’s e-mail address');
    this.name = 'BoldUserAmbiguousError';
  }
}

/**
 * The requester's e-mail address now belongs to another Bold user than the one the request's earlier shares were made for.
 * Nothing was saved: the request has to be rejected or withdrawn first, so the old access is removed.
 */
export class BoldUserChangedError extends Error {
  constructor() {
    super(
      'The Bold user with the requester’s e-mail address is not the one the request was shared with',
    );
    this.name = 'BoldUserChangedError';
  }
}

/** The period starts or ends in the hour that occurs twice when summer time ends, which Bold cannot take. Nothing was saved. */
export class PeriodNotSupportedError extends Error {
  constructor() {
    super('Bold cannot take a period that starts or ends in the repeated hour');
    this.name = 'PeriodNotSupportedError';
  }
}

/** Bold could not be reached or refused the API's key, so the requester could not be looked up. Nothing was saved. */
export class BoldUnavailableError extends Error {
  constructor() {
    super('Bold is not available');
    this.name = 'BoldUnavailableError';
  }
}

/**
 * The decision was saved, but the access in Bold is not in line with it yet for at least one
 * lock. The request has to be read again to see which; trying again can fix it.
 */
export class LockAccessFailedError extends Error {
  constructor() {
    super('The access in Bold is not in line with the decision');
    this.name = 'LockAccessFailedError';
  }
}

/**
 * The clubhouse is rented in the period asked for (`409` `period-reserved`), so the access API refused it. Nothing was saved.
 * The blocked periods say which times are taken.
 */
export class PeriodReservedError extends Error {
  constructor() {
    super('The clubhouse is rented in that period');
    this.name = 'PeriodReservedError';
  }
}
