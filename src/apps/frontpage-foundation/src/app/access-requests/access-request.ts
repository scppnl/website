export const accessLocks = [
  'Voordeur grote gebouw',
  'Voordeur kleine gebouw',
  'Magazijn binnendeur',
  'Magazijn buitendeur',
] as const;

export type AccessLock = (typeof accessLocks)[number];

export type AccessRequestStatus = 'pending' | 'approved' | 'rejected';

export type AccessOutcome = Exclude<AccessRequestStatus, 'pending'>;

export type StatusTab = AccessRequestStatus | 'all';

export interface AccessRequestHistoryEntry {
  readonly event: 'submitted' | AccessOutcome | 'withdrawn';
  readonly at: string;
  readonly revised: boolean;
  readonly by?: string;
  readonly notified?: boolean;
  readonly automatic?: true;
}

export type LockAccessState = 'granted' | 'removed' | 'failed';

export interface LockAccess {
  readonly lock: AccessLock;
  readonly state: LockAccessState;
}

export const MAX_COMMENT_LENGTH = 1000;

export interface ReservedPeriod {
  readonly start: string;
  readonly end: string;
  readonly bookingIds: readonly string[];
}

export interface AccessRequest {
  readonly id: string;
  /** Saving a decision (or undoing one) names it, and the API refuses the change when somebody changed the request since: a stale screen never overwrites a colleague's decision. */
  readonly revision: string;
  readonly name: string | null;
  readonly email: string;
  readonly locks: readonly AccessLock[];
  readonly start: string;
  readonly end: string;
  readonly submittedAt: string;
  readonly reason: string;
  readonly category?: string | null;
  readonly status: AccessRequestStatus;
  readonly decidedBy?: string;
  readonly decidedAt?: string;
  readonly comment?: string;
  readonly notified?: boolean;
  /** Approved by the access policy instead of a manager. */
  readonly automatic?: true;
  readonly lockAccess?: readonly LockAccess[];
  readonly history: readonly AccessRequestHistoryEntry[];
  /** It is only a warning: nothing was changed. */
  readonly reservedPeriods?: readonly ReservedPeriod[];
  readonly reservedPeriodsUnavailable?: true;
}

export interface AccessRequestDecision {
  readonly outcome: AccessOutcome;
  readonly comment: string;
  readonly notify: boolean;
}

export interface AccessDecisionDraft extends AccessRequestDecision {
  readonly applyAll: boolean;
}
