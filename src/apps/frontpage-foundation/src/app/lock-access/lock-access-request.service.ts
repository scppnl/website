import { LockAccessRequest } from './lock-access-request';

/**
 * The session ended, or never existed, so the access API refused the request. The visitor has to
 * sign in again; nothing was sent.
 */
export class SessionExpiredError extends Error {
  constructor() {
    super('The session has ended');
    this.name = 'SessionExpiredError';
  }
}

/**
 * Sends a lock access request to the board. It is only a token: the route provides an
 * implementation.
 */
export abstract class LockAccessRequestService {
  /**
   * Resolves when the request is accepted and rejects when it is not, with a
   * `SessionExpiredError` when the visitor is no longer signed in, or a `BoldUserNotFoundError`
   * (`access-requests/access-request-errors.ts`) when Bold has no user with their e-mail address, or a
   * `PeriodReservedError` when the clubhouse is rented in the period. Nothing is saved then.
   */
  abstract submit(request: LockAccessRequest): Promise<void>;
}
