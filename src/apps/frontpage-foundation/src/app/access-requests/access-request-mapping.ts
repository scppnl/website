import { lockAccessPage } from '../content/site-content';
import { LockId } from '../lock-access/lock-access-request';
import { AccessLock, AccessRequest, AccessRequestHistoryEntry } from './access-request';
import {
  AccessRequestDto,
  AccessRequestHistoryEntryDto,
  AccessRequestPersonDto,
} from './access-request-dto';

const lockNames = new Map<string, string>(lockAccessPage.locks.map((lock) => [lock.id, lock.name]));

/** The lock as the page shows it. An id this page does not know is shown as it came. */
export function lockName(id: LockId): AccessLock {
  return (lockNames.get(id) ?? id) as AccessLock;
}

/** The name, or the e-mail address when there is no name. */
export function personName(person: AccessRequestPersonDto): string {
  return person.name?.trim() || person.email;
}

function toHistoryEntry(entry: AccessRequestHistoryEntryDto): AccessRequestHistoryEntry {
  return {
    event: entry.event,
    at: entry.at,
    revised: entry.revised,
    ...(entry.by ? { by: personName(entry.by) } : {}),
    ...(entry.notified === undefined ? {} : { notified: entry.notified }),
  };
}

export function toAccessRequest(dto: AccessRequestDto): AccessRequest {
  const { decision } = dto;
  return {
    id: dto.id,
    revision: dto.revision,
    name: dto.requester.name?.trim() || null,
    email: dto.requester.email,
    locks: dto.locks.map(lockName),
    start: dto.start,
    end: dto.end,
    submittedAt: dto.submittedAt,
    reason: dto.reason,
    ...(dto.category == null ? {} : { category: dto.category }),
    status: dto.status,
    ...(decision
      ? {
          decidedBy: personName(decision.by),
          decidedAt: decision.at,
          comment: decision.comment,
          notified: decision.notified,
        }
      : {}),
    ...(dto.lockAccess
      ? {
          lockAccess: dto.lockAccess.locks.map((share) => ({
            lock: lockName(share.lock),
            state: share.state,
          })),
        }
      : {}),
    history: dto.history.map(toHistoryEntry),
    ...(dto.reservedPeriods?.length
      ? {
          reservedPeriods: dto.reservedPeriods.map(({ start, end, bookingIds }) => ({
            start,
            end,
            bookingIds: [...(bookingIds ?? [])],
          })),
        }
      : {}),
    ...(dto.reservedPeriodsUnavailable ? { reservedPeriodsUnavailable: true as const } : {}),
  };
}
