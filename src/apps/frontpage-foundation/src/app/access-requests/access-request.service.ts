import { AccessRequest, AccessRequestDecision } from './access-request';

/**
 * The access requests and the decisions on them. It is only a token: the route provides an
 * implementation. Every method rejects with `SessionExpiredError` (the session ended),
 * `ForbiddenError`, `NotFoundError`, `ConflictError` or `UnavailableError`; `decide` also with
 * `ValidationError`. A change names the `revision` of the request it was based on, and is refused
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
}
