import { AccessRequestCategory } from '../lock-access/access-request-category';
import { AccessPolicy, SavedAccessPolicies, SavedAccessPolicy } from './access-policy';

/** It is only a token: the route provides an implementation. */
export abstract class AccessPolicyService {
  /** Every category has a rule, also one that nobody has saved yet. */
  abstract list(): Promise<SavedAccessPolicies>;

  /** Saved as `account` or not at all: an `AccountChangedError` says that somebody else is signed in now. */
  abstract save(
    category: AccessRequestCategory,
    rule: AccessPolicy,
    revision: string,
    account: string,
  ): Promise<SavedAccessPolicy>;
}
