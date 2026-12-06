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

export interface AccessRequest {
  readonly id: string;
  /** Null when the e-mail address has no known name. */
  readonly name: string | null;
  readonly email: string;
  readonly locks: readonly AccessLock[];
  /** ISO 8601 instants. */
  readonly start: string;
  readonly end: string;
  readonly submittedAt: string;
  readonly reason: string;
  readonly status: AccessRequestStatus;
  readonly decidedBy?: string;
  readonly decidedAt?: string;
  /** The explanation for the requester. Empty when none was given. */
  readonly comment?: string;
  /** Whether the requester was e-mailed the decision: true once the API's mail was accepted. */
  readonly notified?: boolean;
  readonly history: readonly AccessRequestHistoryEntry[];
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
