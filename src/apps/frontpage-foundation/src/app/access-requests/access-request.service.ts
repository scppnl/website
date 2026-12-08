import { AccessRequest, AccessRequestDecision } from './access-request';

/**
 * The access requests and the decisions on them. It is only a token: the route provides an
 * implementation. Every method rejects with `SessionExpiredError` (the session ended),
 * `ForbiddenError`, `NotFoundError`, `ConflictError` or `UnavailableError`; `decide` also with
 * `ValidationError`. An approval (`decide`) is refused, with nothing saved, with
 * `BoldUserNotFoundError`, `BoldUserAmbiguousError`, `BoldUserChangedError`, `PeriodNotSupportedError` or `BoldUnavailableError`. Every change of a
 * decision, and `syncLockAccess`, rejects with `LockAccessFailedError` when the change was saved but
 * the access in Bold is not in line with it yet. A change names the `revision` of the request it was based on, and is refused
 * with `ConflictError` when the request has moved on since.
 */
export abstract class AccessRequestService {
  /** Every request, whatever its status. */
  abstract list(): Promise<AccessRequest[]>;

  /** Approves or rejects one request, or changes the decision it has. Resolves to the request as it is now. */
  abstract decide(
    id: string,
    decision: AccessRequestDecision,
    revision: string,
  ): Promise<AccessRequest>;

  /** Takes the decision back, so the request is open again. Resolves to the request as it is now. */
  abstract withdraw(id: string, revision: string): Promise<AccessRequest>;

  /**
   * Asks for the access in Bold to be brought in line with the decision again, after an attempt
   * that could not finish. Changes nothing about the decision. Resolves to the request as it is now.
   */
  abstract syncLockAccess(id: string, revision: string): Promise<AccessRequest>;
}
