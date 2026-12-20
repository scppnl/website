import { AccessRequest, AccessRequestDecision } from './access-request';

export abstract class AccessRequestService {
  abstract list(): Promise<AccessRequest[]>;

  abstract decide(
    id: string,
    decision: AccessRequestDecision,
    revision: string,
  ): Promise<AccessRequest>;

  abstract syncLockAccess(id: string, revision: string): Promise<AccessRequest>;
}
