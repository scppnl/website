import {
  buildingLabel,
  daypartNames,
  dateLabel,
  historyLine,
  mailLabel,
  renterName,
  whenLabel,
} from './reservation-format';
import { countByStatus, filterReservations, sortReservations } from './reservation-queries';
import { sampleReservation } from './reservation-testing';

describe('reservation format', () => {
  it('names the buildings, including the outdoor area only old reservations hold', () => {
    expect(buildingLabel('groot')).toBe('Groot gebouw');
    expect(buildingLabel('klein')).toBe('Klein gebouw');
    expect(buildingLabel('beide')).toBe('Beide gebouwen');
    expect(buildingLabel('terrein')).toBe('Alleen het buitenterrein');
  });

  it('names the dayparts in a sentence', () => {
    expect(daypartNames(['ochtend'])).toBe('Ochtend');
    expect(daypartNames(['ochtend', 'middag'])).toBe('Ochtend en middag');
    expect(daypartNames(['ochtend', 'middag', 'avond'])).toBe('Ochtend, middag en avond');
    expect(daypartNames([])).toBe('');
  });

  it('writes the date and the time of the rental', () => {
    expect(dateLabel('2027-03-13')).toContain('13');
    expect(dateLabel('not-a-date')).toBe('not-a-date');
    expect(whenLabel(sampleReservation())).toContain('08:00 – 17:00');
  });

  it('shows the renter by name, or by address without one', () => {
    expect(renterName(sampleReservation())).toBe('Anna de Vries');
    const nameless = sampleReservation();
    expect(renterName({ ...nameless, renter: { ...nameless.renter, name: '' } })).toBe('anna@example.org');
  });

  it('words the history', () => {
    expect(historyLine({ event: 'submitted', at: '2026-11-19T15:40:00Z' })).toBe(
      'Aangevraagd via het formulier',
    );
    expect(
      historyLine({ event: 'status-changed', at: '', by: 'jan@scpp.nl', from: 'requested', to: 'approved' }),
    ).toBe('jan@scpp.nl: aangevraagd → goedgekeurd');
    expect(historyLine({ event: 'undone', at: '', by: 'jan@scpp.nl', from: 'approved', to: 'requested' })).toBe(
      'jan@scpp.nl maakte ongedaan: goedgekeurd → aangevraagd',
    );
    expect(historyLine({ event: 'edited', at: '', by: 'jan@scpp.nl' })).toBe('jan@scpp.nl wijzigde de gegevens');
    expect(historyLine({ event: 'added', at: '', by: 'jan@scpp.nl', to: 'approved' })).toBe(
      'Toegevoegd door jan@scpp.nl als goedgekeurd',
    );
  });

  it('says what became of the mail to the renter', () => {
    expect(mailLabel({ event: 'status-changed', at: '' })).toBe('');
    expect(mailLabel({ event: 'status-changed', at: '', notified: true })).toBe('Huurder gemaild');
    expect(mailLabel({ event: 'status-changed', at: '', notified: false })).toBe(
      'Mail aan huurder niet verstuurd',
    );
  });
});

describe('reservation queries', () => {
  const list = [
    sampleReservation({ id: 'a', status: 'requested' }),
    sampleReservation({ id: 'b', status: 'requested' }),
    sampleReservation({ id: 'c', status: 'approved' }),
    sampleReservation({ id: 'd', status: 'cancelled' }),
  ];

  it('counts per status and in total', () => {
    expect(countByStatus(list)).toEqual({
      requested: 2,
      approved: 1,
      completed: 0,
      rejected: 0,
      cancelled: 1,
      all: 4,
    });
  });

  it('filters by status, or keeps everything for all, in the order the API gave', () => {
    expect(filterReservations(list, 'requested').map((item) => item.id)).toEqual(['a', 'b']);
    expect(filterReservations(list, 'completed')).toEqual([]);
    expect(filterReservations(list, 'all').map((item) => item.id)).toEqual(['a', 'b', 'c', 'd']);
  });

  it('orders by date, first daypart, submission and id', () => {
    const at = (id: string, date: string, dayparts: ('ochtend' | 'middag' | 'avond')[], submittedAt = '2026-11-01T10:00:00Z') =>
      sampleReservation({ id, date, dayparts, submittedAt });
    const list = [
      at('e', '2027-05-01', ['ochtend']),
      at('d', '2027-04-01', ['avond']),
      at('c', '2027-04-01', ['middag', 'avond']),
      at('b', '2027-04-01', ['ochtend'], '2026-11-02T10:00:00Z'),
      at('a', '2027-04-01', ['ochtend']),
    ];

    expect(sortReservations(list).map((item) => item.id)).toEqual(['a', 'b', 'c', 'd', 'e']);
    // The list that came in is left as it was.
    expect(list[0].id).toBe('e');
  });
});
