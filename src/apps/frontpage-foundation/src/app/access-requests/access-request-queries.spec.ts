import { AccessRequest } from './access-request';
import {
  countByStatus,
  displayName,
  filterRequests,
  firstName,
  hasAllLocks,
  isOwnRequest,
  lockAccessDisplayState,
  lockAccessOutOfLine,
  nextPending,
  openRequestsBeside,
  overlapsOf,
  seriesOf,
} from './access-request-queries';
import { sampleAccessRequests } from './access-request-testing';

describe('access request queries', () => {
  const requests = sampleAccessRequests(new Date('2026-11-20T12:00:00Z'));
  const byId = (id: string) => requests.find((request) => request.id === id) as AccessRequest;
  const ids = (list: readonly AccessRequest[]) => list.map((request) => request.id);
  const all = { tab: 'all', query: '', lock: 'all' } as const;

  it('counts each status and the total', () => {
    expect(countByStatus(requests)).toEqual({ pending: 6, approved: 3, rejected: 1, all: 10 });
  });

  it('lists open requests by the soonest start', () => {
    expect(ids(filterRequests(requests, { ...all, tab: 'pending' }))).toEqual([
      'd1',
      'd2',
      'd3',
      'm1',
      'm2',
      'm3',
    ]);
  });

  it('lists decided requests with the latest start first', () => {
    expect(ids(filterRequests(requests, { ...all, tab: 'approved' }))).toEqual(['a2', 'a1', 'a3']);
  });

  it('searches name, e-mail address and reason, ignoring case', () => {
    expect(ids(filterRequests(requests, { ...all, query: ' MILA ' }))).toEqual(['m1', 'm2', 'm3']);
    expect(ids(filterRequests(requests, { ...all, query: 'materiaalmeester' }))).toEqual(['d3']);
    expect(ids(filterRequests(requests, { ...all, query: 'kerstviering' }))).toEqual(['x1']);
    expect(filterRequests(requests, { ...all, query: 'bestaat niet' })).toEqual([]);
  });

  it('matches recorded categories and omits the missing-category label from search', () => {
    const fixtures = [
      { ...byId('m1'), reason: 'Controle van de sleutels.' },
      { ...byId('m2'), category: 'ophalen-uitleen-materiaal' },
      { ...byId('m3'), category: 'nieuw-programma', reason: 'Controle van de sleutels.' },
    ];
    expect(ids(filterRequests(fixtures, { ...all, query: 'op' }))).toEqual(['m2']);
    expect(ids(filterRequests(fixtures, { ...all, query: 'nieuw-programma' }))).toEqual(['m3']);
    expect(filterRequests(fixtures, { ...all, query: 'Niet opgegeven' })).toEqual([]);
  });

  it('filters on a lock and combines it with the status', () => {
    expect(
      ids(filterRequests(requests, { tab: 'pending', query: '', lock: 'Voordeur grote gebouw' })),
    ).toEqual(['d2', 'm1', 'm2', 'm3']);
  });

  it('finds the other open requests of the same person', () => {
    expect(ids(seriesOf(byId('m2'), requests))).toEqual(['m1', 'm3']);
    expect(seriesOf(byId('d1'), requests)).toEqual([]);
    expect(seriesOf(byId('a1'), requests)).toEqual([]);
  });

  it('shows what is still open beside a decided request, which has no series to decide', () => {
    const decided: AccessRequest = { ...byId('m1'), status: 'approved' };
    const list = requests.map((request) => (request.id === 'm1' ? decided : request));

    expect(seriesOf(decided, list)).toEqual([]);
    const beside = openRequestsBeside(decided, list);
    expect(beside.map((member) => member.request.id)).toEqual(['m2', 'm3']);
    expect(beside[0].overlaps.map((overlap) => overlap.request.id)).toEqual(['a2']);
    expect(openRequestsBeside(byId('a1'), requests)).toEqual([]);
  });

  it('finds approved access from others in the same period on a shared lock', () => {
    const overlaps = overlapsOf(byId('m2'), requests);
    expect(overlaps.map((overlap) => overlap.request.id)).toEqual(['a2']);
    expect(overlaps[0].locks).toEqual(['Voordeur kleine gebouw', 'Magazijn buitendeur']);
    expect(overlapsOf(byId('m1'), requests)).toEqual([]);
    expect(overlapsOf(byId('a2'), requests)).toEqual([]);
  });

  it('picks the next open request, not the current one', () => {
    expect(nextPending(requests)?.id).toBe('d1');
    expect(nextPending(requests, 'd1')?.id).toBe('d2');
  });

  it('knows your own request by e-mail address, ignoring case', () => {
    expect(isOwnRequest(byId('d1'), 'DAAN@scpp.nl')).toBe(true);
    expect(isOwnRequest(byId('d1'), 'fenna@scpp.nl')).toBe(false);
    expect(isOwnRequest(byId('d1'), undefined)).toBe(false);
  });

  it('does not pick your own request as the next one to decide', () => {
    expect(nextPending(requests, undefined, 'daan@scpp.nl')?.id).toBe('d2');
    expect(nextPending(requests, 'd2', 'daan@scpp.nl')?.id).toBe('d3');
    const mila = requests.filter((request) => request.email === 'mila@scpp.nl');
    expect(nextPending(mila, undefined, 'mila@scpp.nl')).toBeUndefined();
  });

  it('names the requester by name, or by e-mail address when the name is unknown', () => {
    expect(displayName(byId('d1'))).toBe('Daan Smit');
    expect(firstName(byId('d1'))).toBe('Daan');
    expect(displayName(byId('d3'))).toBe('materiaalmeester@scpp.nl');
    expect(firstName(byId('d3'))).toBe('de aanvrager');
  });

  it('recognises a request for every lock', () => {
    expect(hasAllLocks(byId('m1'))).toBe(true);
    expect(hasAllLocks(byId('d1'))).toBe(false);
  });

  describe('whether the access in Bold may differ from the decision', () => {
    const now = new Date('2026-11-20T12:00:00Z');
    const base = {
      ...byId('a1'),
      locks: ['Voordeur grote gebouw', 'Magazijn buitendeur'],
      start: '2026-11-25T10:00:00.000Z',
      end: '2026-11-25T12:00:00.000Z',
    } as AccessRequest;
    const granted = base.locks.map((lock) => ({ lock, state: 'granted' as const }));
    const removed = base.locks.map((lock) => ({ lock, state: 'removed' as const }));

    it('is not the case for an approval with every lock granted', () => {
      expect(lockAccessOutOfLine({ ...base, lockAccess: granted }, now)).toBe(false);
    });

    it('is the case for a failed lock, whatever the status', () => {
      const failed = [{ lock: base.locks[0], state: 'failed' as const }, granted[1]];
      expect(lockAccessOutOfLine({ ...base, lockAccess: failed }, now)).toBe(true);
      expect(lockAccessOutOfLine({ ...base, status: 'rejected', lockAccess: failed }, now)).toBe(
        true,
      );
      const ended = { ...base, end: '2026-11-19T12:00:00.000Z', lockAccess: failed };
      expect(lockAccessOutOfLine(ended, now)).toBe(true);
    });

    it('is the case for a running approval with a lock that has no row, or no rows at all', () => {
      expect(lockAccessOutOfLine({ ...base, lockAccess: [granted[0]] }, now)).toBe(true);
      expect(lockAccessOutOfLine({ ...base, lockAccess: [] }, now)).toBe(true);
      expect(lockAccessOutOfLine({ ...base, lockAccess: undefined }, now)).toBe(true);
      expect(lockAccessOutOfLine({ ...base, lockAccess: removed }, now)).toBe(true);
    });

    it('is not the case for an approval that ended: nothing is synchronized then and its rows stay', () => {
      const ended = { ...base, end: '2026-11-19T12:00:00.000Z' };
      expect(lockAccessOutOfLine({ ...ended, lockAccess: granted }, now)).toBe(false);
      expect(lockAccessOutOfLine({ ...ended, lockAccess: undefined }, now)).toBe(false);
    });

    it('is the case for a rejected or open request that still shows granted access', () => {
      for (const status of ['rejected', 'pending'] as const) {
        expect(lockAccessOutOfLine({ ...base, status, lockAccess: granted }, now)).toBe(true);
        expect(lockAccessOutOfLine({ ...base, status, lockAccess: removed }, now)).toBe(false);
        expect(lockAccessOutOfLine({ ...base, status, lockAccess: undefined }, now)).toBe(false);
      }
    });
  });

  describe('how the access of one lock is shown', () => {
    const now = new Date('2026-11-20T12:00:00Z');
    const running = {
      ...byId('a1'),
      start: '2026-11-20T10:00:00.000Z',
      end: '2026-11-20T14:00:00.000Z',
    } as AccessRequest;
    const ended = { ...running, end: '2026-11-20T11:00:00.000Z' } as AccessRequest;

    it('keeps granted for an approval that is still running', () => {
      expect(lockAccessDisplayState(running, 'granted', now)).toBe('granted');
    });

    it('shows granted as expired once the approval has ended, at the end itself too', () => {
      expect(lockAccessDisplayState(ended, 'granted', now)).toBe('expired');
      expect(lockAccessDisplayState({ ...running, end: now.toISOString() }, 'granted', now)).toBe(
        'expired',
      );
    });

    it('leaves every other state alone, ended or not', () => {
      for (const state of ['removed', 'failed', 'missing'] as const) {
        expect(lockAccessDisplayState(ended, state, now)).toBe(state);
        expect(lockAccessDisplayState(running, state, now)).toBe(state);
      }
    });

    it('does not call the access of a request that is not approved expired', () => {
      expect(lockAccessDisplayState({ ...ended, status: 'rejected' }, 'granted', now)).toBe(
        'granted',
      );
    });
  });
});
