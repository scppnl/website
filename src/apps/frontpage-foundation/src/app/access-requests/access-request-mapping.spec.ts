import { AccessRequestDto } from './access-request-dto';
import { lockName, personName, toAccessRequest } from './access-request-mapping';

describe('access request mapping', () => {
  const pending: AccessRequestDto = {
    id: 'abc123',
    requester: { email: 'mila@scpp.nl', name: 'Mila Koster' },
    locks: ['voordeur-grote-gebouw', 'magazijn-buitendeur'],
    start: '2026-12-28T16:00:00.000Z',
    end: '2026-12-28T22:00:00.000Z',
    reason: 'Winterkamp welpen: opbouw.',
    status: 'pending',
    submittedAt: '2026-12-20T18:10:00.000Z',
    history: [{ event: 'submitted', at: '2026-12-20T18:10:00.000Z', revised: false }],
    revision: '2026-12-20T18:10:00.123456Z',
  };

  it('turns lock ids into the names the page shows', () => {
    expect(lockName('voordeur-kleine-gebouw')).toBe('Voordeur kleine gebouw');
    expect(toAccessRequest(pending).locks).toEqual([
      'Voordeur grote gebouw',
      'Magazijn buitendeur',
    ]);
  });

  it('keeps a lock id it does not know, instead of hiding the lock', () => {
    expect(lockName('schuur-deur' as never)).toBe('schuur-deur');
  });

  it('maps an open request, without any decision', () => {
    expect(toAccessRequest(pending)).toEqual({
      id: 'abc123',
      revision: '2026-12-20T18:10:00.123456Z',
      name: 'Mila Koster',
      email: 'mila@scpp.nl',
      locks: ['Voordeur grote gebouw', 'Magazijn buitendeur'],
      start: '2026-12-28T16:00:00.000Z',
      end: '2026-12-28T22:00:00.000Z',
      submittedAt: '2026-12-20T18:10:00.000Z',
      reason: 'Winterkamp welpen: opbouw.',
      status: 'pending',
      history: [{ event: 'submitted', at: '2026-12-20T18:10:00.000Z', revised: false }],
    });
  });

  it('keeps only the start, end and reservation ids of the reserved periods, and leaves them out when there are none', () => {
    const period = {
      start: '2026-12-28T06:00:00.000Z',
      end: '2026-12-28T17:00:00.000Z',
      bookingIds: ['b-1', 'b-2'],
    };
    expect(
      toAccessRequest({ ...pending, reservedPeriods: [{ ...period, renter: 'x' } as never] })
        .reservedPeriods,
    ).toEqual([period]);
    expect('reservedPeriods' in toAccessRequest({ ...pending, reservedPeriods: [] })).toBe(false);
    expect('reservedPeriods' in toAccessRequest(pending)).toBe(false);
  });

  it('keeps the flag that the reserved periods could not be checked', () => {
    expect(toAccessRequest({ ...pending, reservedPeriodsUnavailable: true })).toMatchObject({
      reservedPeriodsUnavailable: true,
    });
    expect('reservedPeriodsUnavailable' in toAccessRequest(pending)).toBe(false);
  });

  it('flattens the decision, and names who decided', () => {
    const request = toAccessRequest({
      ...pending,
      status: 'rejected',
      decision: {
        outcome: 'rejected',
        by: { email: 'karin@scpp.nl', name: 'Karin Willems' },
        at: '2026-12-21T09:00:00.000Z',
        comment: 'Het gebouw is verhuurd.',
        notified: false,
      },
      history: [
        ...pending.history,
        {
          event: 'rejected',
          at: '2026-12-21T09:00:00.000Z',
          revised: false,
          by: { email: 'karin@scpp.nl', name: 'Karin Willems' },
          notified: false,
        },
        {
          event: 'withdrawn',
          at: '2026-12-21T09:05:00.000Z',
          revised: false,
          by: { email: 'ruud@scpp.nl', name: null },
        },
      ],
    });

    expect(request).toMatchObject({
      status: 'rejected',
      decidedBy: 'Karin Willems',
      decidedAt: '2026-12-21T09:00:00.000Z',
      comment: 'Het gebouw is verhuurd.',
      notified: false,
    });
    expect(request.history.map((entry) => [entry.event, entry.by])).toEqual([
      ['submitted', undefined],
      ['rejected', 'Karin Willems'],
      ['withdrawn', 'ruud@scpp.nl'],
    ]);
  });

  it('keeps that the access policy approved a request, in the decision and in the history', () => {
    const policy = { email: 'noreply@scpp.nl', name: 'Toegangsbeleid' };
    const at = '2026-12-21T09:00:00.000Z';
    const approved: AccessRequestDto = {
      ...pending,
      status: 'approved',
      decision: {
        outcome: 'approved',
        by: policy,
        at,
        comment: '',
        notified: true,
        automatic: true,
      },
      history: [
        ...pending.history,
        { event: 'approved', at, revised: false, by: policy, notified: true, automatic: true },
      ],
    };

    const request = toAccessRequest(approved);

    expect(request.automatic).toBe(true);
    expect(request.history.map((entry) => entry.automatic)).toEqual([undefined, true]);
    expect(toAccessRequest(pending)).not.toHaveProperty('automatic');
  });

  it('maps what Bold was told, per lock, and leaves it out for a request that never reached Bold', () => {
    expect(toAccessRequest(pending)).not.toHaveProperty('lockAccess');

    const request = toAccessRequest({
      ...pending,
      status: 'approved',
      lockAccess: {
        locks: [
          { lock: 'voordeur-grote-gebouw', state: 'granted' },
          { lock: 'magazijn-buitendeur', state: 'failed' },
        ],
      },
    });

    expect(request.lockAccess).toEqual([
      { lock: 'Voordeur grote gebouw', state: 'granted' },
      { lock: 'Magazijn buitendeur', state: 'failed' },
    ]);
  });

  it('uses the e-mail address where there is no name', () => {
    expect(personName({ email: 'daan@scpp.nl', name: null })).toBe('daan@scpp.nl');
    expect(personName({ email: 'daan@scpp.nl', name: '  ' })).toBe('daan@scpp.nl');
    const request = toAccessRequest({
      ...pending,
      requester: { email: 'daan@scpp.nl', name: null },
    });
    expect(request.name).toBeNull();
    expect(request.email).toBe('daan@scpp.nl');
  });
});
