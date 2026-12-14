import type { AccessRequestCategory } from '../lock-access/access-request-category';
import { LockId } from '../lock-access/lock-access-request';

/**
 * What the access API sends and receives for `/access/requests`. It mirrors the contracts in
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

/** Whether a lock's access in Bold is in place (`granted`), not set up (`removed`) or could not be brought in line (`failed`). */
export type AccessLockShareState = 'granted' | 'removed' | 'failed';

export type AccessLockShareDto = {
  readonly lock: LockId;
  readonly state: AccessLockShareState;
};

/** What the API has set up in the smart-lock system for a request, one entry per lock. */
export type AccessLockAccessDto = {
  readonly locks: readonly AccessLockShareDto[];
};

/** A time the clubhouse is rented, with the hour before and after: times only, nothing about who rents it. */
export type ReservedPeriodDto = {
  /** ISO 8601 instant. */
  readonly start: string;
  readonly end: string;
  /** The booking API's ids of the reservations that make up the period: opaque, to link to them. */
  readonly bookingIds: readonly string[];
};

export type AccessRequestDto = {
  readonly id: string;
  readonly requester: AccessRequestPersonDto;
  readonly locks: readonly LockId[];
  readonly start: string;
  readonly end: string;
  readonly reason: string;
  readonly category?: AccessRequestCategory | null;
  readonly status: 'pending' | 'approved' | 'rejected';
  readonly submittedAt: string;
  /** The latest decision; missing while the request is pending. */
  readonly decision?: AccessDecisionRecordDto;
  /** The access in Bold; missing until the request was approved at least once. */
  readonly lockAccess?: AccessLockAccessDto;
  readonly history: readonly AccessRequestHistoryEntryDto[];
  /**
   * The merged blocked periods that overlap this request. Sent for `pending` and `approved` requests only,
   * and only when there are some.
   */
  readonly reservedPeriods?: readonly ReservedPeriodDto[];
  /** True when the reservations could not be read, so the request may overlap a rented period without showing it. */
  readonly reservedPeriodsUnavailable?: true;
  /** The version of the request this answer shows; sent back in `If-Match` when changing the decision. */
  readonly revision: string;
};

/** The body of `PUT /access/requests/{id}/decision`. */
export type AccessDecisionBody = {
  readonly outcome: 'approved' | 'rejected';
  readonly comment: string;
  /** E-mail the requester the decision. The answer says whether the mail was sent (`notified`). */
  readonly notify: boolean;
};
