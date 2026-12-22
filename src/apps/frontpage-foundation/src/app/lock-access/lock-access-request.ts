import type { AccessRequestCategory } from './access-request-category';

export type LockId =
  | 'voordeur-grote-gebouw'
  | 'voordeur-kleine-gebouw'
  | 'magazijn-binnendeur'
  | 'magazijn-buitendeur';

/** `start` and `end` are UTC instants (`2026-12-28T16:00:00.000Z`): the form works in clubhouse time (Europe/Amsterdam), and the page converts before sending. Who asks is not part of it; the API takes that from the bearer token. */
export interface LockAccessRequest {
  readonly category: AccessRequestCategory;
  readonly locks: readonly LockId[];
  readonly start: string;
  readonly end: string;
  readonly reason: string;
}

/** What became of a request that was just sent. */
export interface LockAccessSubmission {
  /** `approved-without-locks`: approved by the access policy, but Bold does not have the access ready yet. */
  readonly outcome: 'pending' | 'approved' | 'approved-without-locks';
  /** Whether the requester was mailed about an approval. */
  readonly mailed: boolean;
}
