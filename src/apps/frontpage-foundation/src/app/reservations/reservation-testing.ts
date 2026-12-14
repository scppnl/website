import { Provider } from '@angular/core';
import {
  NewReservation,
  Reservation,
  ReservationDetails,
  ReservationHistoryEntry,
  ReservationStatus,
  StatusChange,
} from './reservation';
import {
  ReservationNotFoundError,
  ReservationStaleError,
  ReservationSubmissionConflictError,
} from './reservation-errors';
import { ReservationService } from './reservation.service';

/** A reservation of the sample renter, with the details of the test. */
export function sampleReservation(overrides: Partial<Reservation> = {}): Reservation {
  return {
    id: '3f2a6c0e-9f64-4d1e-8b0a-0d6f1f5b7a10',
    status: 'requested',
    source: 'form',
    renter: {
      name: 'Anna de Vries',
      organisation: 'Basisschool De Bosrand',
      email: 'anna@example.org',
      phone: '0612345678',
    },
    building: 'groot',
    groupType: 'school',
    date: '2027-03-13',
    dayparts: ['ochtend', 'middag'],
    guests: 30,
    remarks: 'Schoolreisje',
    submittedAt: '2026-11-19T15:40:00Z',
    history: [{ event: 'submitted', at: '2026-11-19T15:40:00Z' }],
    revision: 'r1',
    ...overrides,
  };
}

/** The details an edit sends for a reservation. */
export function detailsOf(reservation: Reservation): ReservationDetails {
  return {
    name: reservation.renter.name,
    organisation: reservation.renter.organisation,
    email: reservation.renter.email,
    phone: reservation.renter.phone,
    building: reservation.building,
    groupType: reservation.groupType,
    date: reservation.date,
    dayparts: reservation.dayparts,
    guests: reservation.guests,
    remarks: reservation.remarks,
  };
}

/**
 * A booking API in memory: it keeps the reservations, follows the revisions like the real one (a change that names an older
 * revision is stale) and records every call. A test makes the next call fail with `failNext`.
 */
export class FakeReservationService extends ReservationService {
  readonly statusCalls: { id: string; change: StatusChange; revision: string }[] = [];
  readonly editCalls: { id: string; details: ReservationDetails; revision: string }[] = [];
  readonly addCalls: NewReservation[] = [];
  listCalls = 0;
  /** What `list` answers with; `failList` makes it reject once instead. */
  items: Reservation[];
  private failures: Error[] = [];
  private failuresOfList: Error[] = [];
  private sequence = 1;
  /** Runs before a change is applied, to let someone else get in first. */
  beforeChange: (() => void) | null = null;

  constructor(items: Reservation[] = []) {
    super();
    this.items = items;
  }

  /** The next change (not the next list) rejects with this error. */
  failNext(error: Error): void {
    this.failures.push(error);
  }

  /** The next list rejects with this error. */
  failList(error: Error): void {
    this.failuresOfList.push(error);
  }

  async list(status?: ReservationStatus): Promise<Reservation[]> {
    this.listCalls++;
    const failure = this.failuresOfList.shift();
    if (failure) throw failure;
    return this.items.filter((item) => !status || item.status === status);
  }

  async get(id: string): Promise<Reservation> {
    const reservation = this.items.find((item) => item.id === id);
    if (!reservation) throw new ReservationNotFoundError();
    return reservation;
  }

  async synchronizeWebKey(id: string, revision: string, _emailOnly: boolean): Promise<Reservation> {
    return this.checked(id, revision);
  }

  async setStatus(id: string, change: StatusChange, revision: string): Promise<Reservation> {
    this.statusCalls.push({ id, change, revision });
    const current = this.checked(id, revision);
    const latest = current.history[current.history.length - 1];
    const undo = latest?.event === 'status-changed' && latest.from === change.status && latest.to === current.status;
    const entry: ReservationHistoryEntry = {
      event: undo ? 'undone' : 'status-changed',
      at: '2026-11-20T10:00:00Z',
      by: 'jan@scpp.nl',
      from: current.status,
      to: change.status,
      ...(change.comment.trim() && { comment: change.comment.trim() }),
      ...(change.notify && { notified: true }),
    };
    return this.replace({
      ...current,
      status: change.status,
      statusChange: {
        by: 'jan@scpp.nl',
        at: entry.at,
        comment: change.comment.trim(),
        notified: change.notify,
      },
      history: [...current.history, entry],
    });
  }

  async edit(id: string, details: ReservationDetails, revision: string): Promise<Reservation> {
    this.editCalls.push({ id, details, revision });
    const current = this.checked(id, revision);
    return this.replace({
      ...current,
      renter: {
        name: details.name,
        organisation: details.organisation,
        email: details.email,
        phone: details.phone,
      },
      building: details.building,
      groupType: details.groupType,
      date: details.date,
      dayparts: details.dayparts,
      guests: details.guests,
      remarks: details.remarks,
      history: [...current.history, { event: 'edited', at: '2026-11-20T10:05:00Z', by: 'jan@scpp.nl' }],
    });
  }

  async add(reservation: NewReservation): Promise<Reservation> {
    this.addCalls.push(reservation);
    const failure = this.failures.shift();
    if (failure) throw failure;
    const { status, submissionId, ...details } = reservation;
    // The same id again is the same addition, as the API treats it: one reservation, and another one's id is refused.
    const existing = this.items.find((item) => item.id === submissionId);
    if (existing) {
      if (existing.renter.name !== details.name || existing.date !== details.date) {
        throw new ReservationSubmissionConflictError();
      }
      return existing;
    }
    const added: Reservation = {
      ...sampleReservation(),
      id: submissionId,
      status,
      source: 'manager',
      renter: {
        name: details.name,
        organisation: details.organisation,
        email: details.email,
        phone: details.phone,
      },
      building: details.building,
      groupType: details.groupType,
      date: details.date,
      dayparts: details.dayparts,
      guests: details.guests,
      remarks: details.remarks,
      history: [{ event: 'added', at: '2026-11-20T10:10:00Z', by: 'jan@scpp.nl', to: status }],
      revision: `r${this.sequence}`,
    };
    this.items = [...this.items, added];
    return added;
  }

  private checked(id: string, revision: string): Reservation {
    this.beforeChange?.();
    const failure = this.failures.shift();
    if (failure) throw failure;
    const current = this.items.find((item) => item.id === id);
    if (!current) throw new ReservationNotFoundError();
    if (current.revision !== revision) throw new ReservationStaleError();
    return current;
  }

  private replace(next: Reservation): Reservation {
    const updated = { ...next, revision: `r${++this.sequence}` };
    this.items = this.items.map((item) => (item.id === updated.id ? updated : item));
    return updated;
  }
}

/** Provides the fake in place of the HTTP service. */
export function provideReservations(service: FakeReservationService): Provider {
  return { provide: ReservationService, useValue: service };
}
