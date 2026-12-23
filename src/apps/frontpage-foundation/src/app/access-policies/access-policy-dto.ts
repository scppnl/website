import { AccessRequestPersonDto } from '../access-requests/access-request-dto';
import { AccessPolicy } from './access-policy';

/** It mirrors `AccessPolicyDto` in `Scpp.Foundation.Access.Contracts`. */
export type AccessPolicyDto = AccessPolicy & {
  readonly category: string;
  readonly revision: string;
  readonly updatedAt?: string;
  readonly updatedBy?: AccessRequestPersonDto;
};
