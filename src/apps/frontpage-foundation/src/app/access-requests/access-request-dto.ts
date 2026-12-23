import { LockId } from '../lock-access/lock-access-request';

/** It mirrors the contracts in `Scpp.Foundation.Access.Contracts`. */

export type AccessRequestPersonDto = {
  readonly email: string;
  readonly name: string | null;
};

export type AccessDecisionRecordDto = {
  readonly outcome: 'approved' | 'rejected';
  readonly by: AccessRequestPersonDto;
  readonly at: string;
  readonly comment: string;
  readonly notified: boolean;
  /** Approved by the access policy instead of a manager. Left out when not. */
  readonly automatic?: boolean;
};

export type AccessRequestHistoryEntryDto = {
  readonly event: 'submitted' | 'approved' | 'rejected' | 'withdrawn';
  readonly at: string;
  readonly revised: boolean;
  readonly by?: AccessRequestPersonDto;
  readonly notified?: boolean;
  readonly automatic?: boolean;
};

export type AccessLockShareState = 'granted' | 'removed' | 'failed';

export type AccessLockShareDto = {
  readonly lock: LockId;
  readonly state: AccessLockShareState;
};

export type AccessLockAccessDto = {
  readonly locks: readonly AccessLockShareDto[];
};

export type ReservedPeriodDto = {
  readonly start: string;
  readonly end: string;
  readonly bookingIds: readonly string[];
};

export type AccessRequestDto = {
  readonly id: string;
  readonly requester: AccessRequestPersonDto;
  readonly locks: readonly LockId[];
  readonly start: string;
  readonly end: string;
  readonly reason: string;
  readonly category?: string | null;
  readonly status: 'pending' | 'approved' | 'rejected';
  readonly submittedAt: string;
  readonly decision?: AccessDecisionRecordDto;
  readonly lockAccess?: AccessLockAccessDto;
  readonly history: readonly AccessRequestHistoryEntryDto[];
  readonly reservedPeriods?: readonly ReservedPeriodDto[];
  readonly reservedPeriodsUnavailable?: true;
  readonly revision: string;
};

export type AccessDecisionBody = {
  readonly outcome: 'approved' | 'rejected';
  readonly comment: string;
  readonly notify: boolean;
};
