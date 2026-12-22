/** A request that is refused because the session ended is a `SessionExpiredError`, from `lock-access/lock-access-request.service.ts`. */

export class ForbiddenError extends Error {
  constructor() {
    super('Not allowed');
    this.name = 'ForbiddenError';
  }
}

export class ValidationError extends Error {
  constructor(readonly fields: Readonly<Record<string, readonly string[]>>) {
    super('The access API refused the input');
    this.name = 'ValidationError';
  }
}

export class NotFoundError extends Error {
  constructor() {
    super('The access request was not found');
    this.name = 'NotFoundError';
  }
}

export class ConflictError extends Error {
  constructor() {
    super('The access request was changed by someone else');
    this.name = 'ConflictError';
  }
}

export class UnavailableError extends Error {
  constructor(
    readonly traceId: string | null,
  ) {
    super('The access API is not available');
    this.name = 'UnavailableError';
  }
}

export class BoldUserNotFoundError extends Error {
  constructor(
    readonly email: string | null = null,
  ) {
    super('Bold has no user with the requester’s e-mail address');
    this.name = 'BoldUserNotFoundError';
  }
}

export class BoldUserAmbiguousError extends Error {
  constructor() {
    super('Bold has several users with the requester’s e-mail address');
    this.name = 'BoldUserAmbiguousError';
  }
}

/** The request has to be rejected or withdrawn first, so the old access is removed. */
export class BoldUserChangedError extends Error {
  constructor() {
    super(
      'The Bold user with the requester’s e-mail address is not the one the request was shared with',
    );
    this.name = 'BoldUserChangedError';
  }
}

export class PeriodNotSupportedError extends Error {
  constructor() {
    super('Bold cannot take a period that starts or ends in the repeated hour');
    this.name = 'PeriodNotSupportedError';
  }
}

export class BoldUnavailableError extends Error {
  constructor() {
    super('Bold is not available');
    this.name = 'BoldUnavailableError';
  }
}

export class LockAccessFailedError extends Error {
  constructor() {
    super('The access in Bold is not in line with the decision');
    this.name = 'LockAccessFailedError';
  }
}

export class CategoryBlockedError extends Error {
  constructor() {
    super('The access policy takes no requests in this category');
    this.name = 'CategoryBlockedError';
  }
}

export class PeriodReservedError extends Error {
  constructor() {
    super('The clubhouse is rented in that period');
    this.name = 'PeriodReservedError';
  }
}
