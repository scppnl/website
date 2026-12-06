import { LockId } from '../lock-access/lock-access-request';

/**
 * What the access API sends and receives for `/access-requests`. It mirrors the contracts in
 * `Scpp.Foundation.Access.Contracts`. The page works with `AccessRequest`, which
 * `toAccessRequest` makes from these.
 */

export type AccessRequestPersonDto = {
  readonly email: string;
  /** Null when the e-mail address has no known name. */
  readonly name: string | null;
};

export type AccessDecisionRecordDto = {
  readonly outcome: 'approved' | 'rejected';
  readonly by: AccessRequestPersonDto;
  /** ISO 8601 instant. */
  readonly at: string;
  /** Empty when no explanation was given. */
  readonly comment: string;
  readonly notified: boolean;
};

export type AccessRequestHistoryEntryDto = {
  readonly event: 'submitted' | 'approved' | 'rejected' | 'withdrawn';
  readonly at: string;
  /** True when an earlier decision was changed. */
  readonly revised: boolean;
  readonly by?: AccessRequestPersonDto;
  readonly notified?: boolean;
};

export type AccessRequestDto = {
  readonly id: string;
  readonly requester: AccessRequestPersonDto;
  readonly locks: readonly LockId[];
  readonly start: string;
  readonly end: string;
  readonly reason: string;
  readonly status: 'pending' | 'approved' | 'rejected';
  readonly submittedAt: string;
  /** The latest decision; missing while the request is pending. */
  readonly decision?: AccessDecisionRecordDto;
  readonly history: readonly AccessRequestHistoryEntryDto[];
  /** The version of the request this answer shows; sent back in `If-Match` when changing the decision. */
  readonly revision: string;
};

/** The body of `PUT /access-requests/{id}/decision`. */
export type AccessDecisionBody = {
  readonly outcome: 'approved' | 'rejected';
  readonly comment: string;
  /** E-mail the requester the decision. The answer says whether the mail was sent (`notified`). */
  readonly notify: boolean;
};
