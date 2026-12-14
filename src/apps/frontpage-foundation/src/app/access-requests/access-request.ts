import type { AccessRequestCategory } from '../lock-access/access-request-category';
/** The locks a member can ask access to. */
export const accessLocks = [
  'Voordeur grote gebouw',
  'Voordeur kleine gebouw',
  'Magazijn binnendeur',
  'Magazijn buitendeur',
] as const;

export type AccessLock = (typeof accessLocks)[number];

export type AccessRequestStatus = 'pending' | 'approved' | 'rejected';

/** What an admin can decide. */
export type AccessOutcome = Exclude<AccessRequestStatus, 'pending'>;

/** The status filter on the page: one status, or every request. */
export type StatusTab = AccessRequestStatus | 'all';

export interface AccessRequestHistoryEntry {
  readonly event: 'submitted' | AccessOutcome | 'withdrawn';
  /** ISO 8601 instant. */
  readonly at: string;
  /** True when an earlier decision was changed. */
  readonly revised: boolean;
  readonly by?: string;
  readonly notified?: boolean;
}

/** Whether the access in Bold is in place, not set up, or could not be brought in line with the decision. */
export type LockAccessState = 'granted' | 'removed' | 'failed';

/** The access in Bold of one lock of a request. */
export interface LockAccess {
  readonly lock: AccessLock;
  readonly state: LockAccessState;
}

/** The longest explanation the access API accepts, after trimming. */
export const MAX_COMMENT_LENGTH = 1000;

/** A time the clubhouse is rented, with the hour before and after. ISO 8601 instants. */
export interface ReservedPeriod {
  readonly start: string;
  readonly end: string;
  /** The ids of the reservations that make up the period, to open them at `/beheer/reserveringen/{id}`. */
  readonly bookingIds: readonly string[];
}

export interface AccessRequest {
  readonly id: string;
  /**
   * The version of the request this was read at. Saving a decision (or undoing one) names it, and the API refuses
   * the change when somebody changed the request since: a stale screen never overwrites a colleague's decision.
   */
  readonly revision: string;
  /** Null when the e-mail address has no known name. */
  readonly name: string | null;
  readonly email: string;
  readonly locks: readonly AccessLock[];
  /** ISO 8601 instants. */
  readonly start: string;
  readonly end: string;
  readonly submittedAt: string;
  readonly reason: string;
  readonly category?: AccessRequestCategory | null;
  readonly status: AccessRequestStatus;
  readonly decidedBy?: string;
  readonly decidedAt?: string;
  /** The explanation for the requester. Empty when none was given. */
  readonly comment?: string;
  /** Whether the requester was e-mailed the decision: true once the API's mail was accepted. */
  readonly notified?: boolean;
  /** What is set up in Bold, per lock; missing until the request was approved at least once. */
  readonly lockAccess?: readonly LockAccess[];
  readonly history: readonly AccessRequestHistoryEntry[];
  /**
   * The periods the clubhouse is rented that overlap this request, which was made or approved before the reservation.
   * Missing when there are none. It is only a warning: nothing was changed.
   */
  readonly reservedPeriods?: readonly ReservedPeriod[];
  /** The reservations could not be read, so the lack of a warning says nothing: shown as a quiet notice. */
  readonly reservedPeriodsUnavailable?: true;
}

/** One decision on one request, with whether the requester is e-mailed it. */
export interface AccessRequestDecision {
  readonly outcome: AccessOutcome;
  readonly comment: string;
  /** Ask the API to e-mail the requester the decision. Whether it did is `notified` on the answer. */
  readonly notify: boolean;
}

/** What the decision form hands to the page: a decision, applied to the rest of the series or not. */
export interface AccessDecisionDraft extends AccessRequestDecision {
  readonly applyAll: boolean;
}
