import { AccessRequest, AccessRequestDecision } from './access-request';

/**
 * The access requests and the decisions on them. It is only a token: the route provides an
 * implementation. Every method rejects with `SessionExpiredError` (the session ended),
 * `ForbiddenError`, `NotFoundError`, `ConflictError` or `UnavailableError`.
 */
export abstract class AccessRequestService {
  /** Every request, whatever its status. */
  abstract list(): Promise<AccessRequest[]>;

  /** Approves or rejects one request, or changes the decision it has. Resolves to the request as it is now. */
  abstract decide(id: string, decision: AccessRequestDecision): Promise<AccessRequest>;

  /** Takes the decision back, so the request is open again. Resolves to the request as it is now. */
  abstract withdraw(id: string): Promise<AccessRequest>;
}
