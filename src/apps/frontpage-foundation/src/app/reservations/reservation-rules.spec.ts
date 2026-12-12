import { ReservationHistoryEntry, ReservationStatus } from './reservation';
import { forwardTargets, holdsDayparts, latestEntry, mailFailed, undoTarget } from './reservation-rules';
import { sampleReservation } from './reservation-testing';

const at = '2026-11-20T10:00:00Z';

describe('forwardTargets', () => {
  it.each<[ReservationStatus, ReservationStatus[]]>([
    ['requested', ['approved', 'rejected', 'cancelled']],
    ['approved', ['completed', 'cancelled']],
    ['completed', ['cancelled']],
    ['rejected', []],
    ['cancelled', []],
  ])('moves %s on to %j', (status, targets) => {
    expect(forwardTargets(status)).toEqual(targets);
  });
});

describe('holdsDayparts', () => {
  it.each<[ReservationStatus, boolean]>([
    ['requested', false],
    ['approved', true],
    ['completed', true],
    ['rejected', false],
    ['cancelled', false],
  ])('%s: %s', (status, holds) => {
    expect(holdsDayparts(status)).toBe(holds);
  });
});

describe('undoTarget', () => {
  const history = (...entries: ReservationHistoryEntry[]) => [
    { event: 'submitted', at } as ReservationHistoryEntry,
    ...entries,
  ];

  it('is the status the latest change came from', () => {
    const reservation = sampleReservation({
      status: 'approved',
      history: history({ event: 'status-changed', at, from: 'requested', to: 'approved' }),
    });

    expect(undoTarget(reservation)).toBe('requested');
  });

  it('is nothing for a reservation that was never changed', () => {
    expect(undoTarget(sampleReservation())).toBeNull();
  });

  it('is nothing after an edit or after an undo, which the API refuses too', () => {
    const changed: ReservationHistoryEntry = { event: 'status-changed', at, from: 'requested', to: 'approved' };

    expect(
      undoTarget(
        sampleReservation({ status: 'approved', history: history(changed, { event: 'edited', at }) }),
      ),
    ).toBeNull();
    expect(
      undoTarget(
        sampleReservation({
          status: 'requested',
          history: history(changed, { event: 'undone', at, from: 'approved', to: 'requested' }),
        }),
      ),
    ).toBeNull();
  });
});

describe('mailFailed', () => {
  it('is true when the latest change asked for a mail that was not accepted', () => {
    const reservation = sampleReservation({
      status: 'approved',
      history: [{ event: 'status-changed', at, from: 'requested', to: 'approved', notified: false }],
    });

    expect(mailFailed(reservation)).toBe(true);
  });

  it('is false when the mail was accepted or none was asked for', () => {
    const sent = sampleReservation({
      history: [{ event: 'status-changed', at, from: 'requested', to: 'approved', notified: true }],
    });
    const none = sampleReservation({
      history: [{ event: 'status-changed', at, from: 'requested', to: 'approved' }],
    });

    expect(mailFailed(sent)).toBe(false);
    expect(mailFailed(none)).toBe(false);
    expect(mailFailed(sampleReservation())).toBe(false);
  });
});

describe('latestEntry', () => {
  it('is the last entry', () => {
    expect(latestEntry(sampleReservation())?.event).toBe('submitted');
    expect(latestEntry(sampleReservation({ history: [] }))).toBeNull();
  });
});
