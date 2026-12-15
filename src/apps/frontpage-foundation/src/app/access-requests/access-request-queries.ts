import { categoryLabel } from '../lock-access/access-request-category';
import {
  AccessLock,
  accessLocks,
  AccessRequest,
  AccessRequestStatus,
  LockAccessState,
  StatusTab,
} from './access-request';

export interface AccessRequestFilter {
  readonly tab: StatusTab;
  readonly query: string;
  readonly lock: AccessLock | 'all';
}

const time = (instant: string) => new Date(instant).getTime();

export function displayName(request: AccessRequest): string {
  return request.name ?? request.email;
}

/** Used in sentences such as "Stuur Mila een e-mail". */
export function firstName(request: AccessRequest): string {
  return request.name ? request.name.split(' ')[0] : 'de aanvrager';
}

export function hasAllLocks(request: AccessRequest): boolean {
  return accessLocks.every((lock) => request.locks.includes(lock));
}

/**
 * Whether the access in Bold may differ from the decision, so the manager should be able to ask for it to be brought in line.
 * A lock that failed always is. For an approval that is still running, every requested lock must be set up: a lock without a row
 * (the record of it could not be written, or the request was approved before Bold) is not. A rejected or open request must have
 * nothing set up: a lock that still shows access means its removal was not recorded. Nothing is synchronized when a period
 * ends (Bold lets the shares expire by itself), so an ended approval keeps its rows and is in line unless one failed.
 */
export function lockAccessOutOfLine(request: AccessRequest, now: Date): boolean {
  const rows = request.lockAccess ?? [];
  if (rows.some((row) => row.state === 'failed')) {
    return true;
  }
  if (request.status !== 'approved') {
    return rows.some((row) => row.state === 'granted');
  }
  if (time(request.end) <= now.getTime()) {
    return false;
  }
  return request.locks.some(
    (lock) => !rows.some((row) => row.lock === lock && row.state === 'granted'),
  );
}

/** What a lock's access is shown as: the recorded state, a lock without a record, or access that has run out. */
export type LockAccessDisplayState = LockAccessState | 'missing' | 'expired';

/**
 * The state of one lock as the manager should read it. Bold lets a share expire when the period ends and nothing updates the stored
 * result then, so a recorded `granted` of an approval that has ended is shown as expired, not as access that stands ready.
 */
export function lockAccessDisplayState(
  request: AccessRequest,
  state: LockAccessState | 'missing',
  now: Date,
): LockAccessDisplayState {
  return state === 'granted' && request.status === 'approved' && time(request.end) <= now.getTime()
    ? 'expired'
    : state;
}

/** Status tab, search text (name, e-mail address, category and reason) and lock, sorted for the list. */
export function filterRequests(
  requests: readonly AccessRequest[],
  { tab, query, lock }: AccessRequestFilter,
): AccessRequest[] {
  const needle = query.trim().toLowerCase();
  const matches = (request: AccessRequest) =>
    (tab === 'all' || request.status === tab) &&
    (lock === 'all' || request.locks.includes(lock)) &&
    (!needle ||
      `${request.name ?? ''} ${request.email} ${request.category ? categoryLabel(request.category) : ''} ${request.reason}`
        .toLowerCase()
        .includes(needle));
  return sortRequests(requests.filter(matches), tab);
}

/** Open requests by the soonest start; decided requests, most recent start first. */
export function sortRequests(requests: readonly AccessRequest[], tab: StatusTab): AccessRequest[] {
  const direction = tab === 'pending' || tab === 'all' ? 1 : -1;
  return [...requests].sort((a, b) => direction * (time(a.start) - time(b.start)));
}

export function countByStatus(requests: readonly AccessRequest[]): Record<StatusTab, number> {
  const count = (status: AccessRequestStatus) => requests.filter((r) => r.status === status).length;
  return {
    pending: count('pending'),
    approved: count('approved'),
    rejected: count('rejected'),
    all: requests.length,
  };
}

/** The other open requests from the same e-mail address, soonest first. Empty once decided. */
export function seriesOf(
  request: AccessRequest,
  requests: readonly AccessRequest[],
): AccessRequest[] {
  if (request.status !== 'pending') return [];
  return sortRequests(
    requests.filter(
      (r) => r.id !== request.id && r.email === request.email && r.status === 'pending',
    ),
    'pending',
  );
}

export interface AccessOverlap {
  readonly request: AccessRequest;
  /** The locks both requests share. */
  readonly locks: readonly AccessLock[];
}

/** Approved requests from other people that overlap in time and share a lock with an open one. */
export function overlapsOf(
  request: AccessRequest,
  requests: readonly AccessRequest[],
): AccessOverlap[] {
  if (request.status !== 'pending') return [];
  const start = time(request.start);
  const end = time(request.end);
  return requests
    .filter(
      (other) =>
        other.id !== request.id &&
        other.email !== request.email &&
        other.status === 'approved' &&
        time(other.start) < end &&
        time(other.end) > start,
    )
    .map((other) => ({
      request: other,
      locks: other.locks.filter((lock) => request.locks.includes(lock)),
    }))
    .filter((overlap) => overlap.locks.length > 0)
    .sort((a, b) => time(a.request.start) - time(b.request.start));
}

/** A request a series decision would also apply to, with the access it overlaps. */
export interface SeriesMember {
  readonly request: AccessRequest;
  readonly overlaps: readonly AccessOverlap[];
}

/**
 * The other open requests of the same person, each with its own overlaps, so that deciding the
 * whole series never approves an overlap the admin has not seen.
 */
export function seriesMembers(
  request: AccessRequest,
  requests: readonly AccessRequest[],
): SeriesMember[] {
  return seriesOf(request, requests).map((member) => ({
    request: member,
    overlaps: overlapsOf(member, requests),
  }));
}

/** Whether this is the signed-in manager's own request: nobody decides on their own. */
export function isOwnRequest(request: AccessRequest, ownEmail: string | undefined): boolean {
  return !!ownEmail && request.email.toLowerCase() === ownEmail.toLowerCase();
}

/** The open request that starts first, leaving out the one being looked at and the manager's own. */
export function nextPending(
  requests: readonly AccessRequest[],
  exceptId?: string,
  ownEmail?: string,
): AccessRequest | undefined {
  return sortRequests(
    requests.filter(
      (r) => r.status === 'pending' && r.id !== exceptId && !isOwnRequest(r, ownEmail),
    ),
    'pending',
  )[0];
}
