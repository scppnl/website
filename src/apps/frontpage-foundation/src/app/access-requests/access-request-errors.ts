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
