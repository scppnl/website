import { amsterdamDay, amsterdamInstant } from './amsterdam-time';
import {
  AccessLock,
  accessLocks,
  AccessRequest,
  AccessRequestDecision,
  MAX_COMMENT_LENGTH,
} from './access-request';
import {
  ConflictError,
  ForbiddenError,
  NotFoundError,
  ValidationError,
} from './access-request-errors';
import { AccessRequestService } from './access-request.service';

const SPEC = /^(-?\d+) (\d{2}):(\d{2})$/;

/**
 * Example requests for tests. Every moment is a day offset from today plus an Amsterdam
 * clock time ("5 19:00"), so the examples never end up in the past.
 */
export function sampleAccessRequests(now: Date = new Date()): AccessRequest[] {
  const today = amsterdamDay(now);

  const at = (spec: string): string => {
    const [, offset, hour, minute] = SPEC.exec(spec)!;
    return amsterdamInstant(
      today.year,
      today.month,
      today.day + Number(offset),
      Number(hour),
      Number(minute),
    ).toISOString();
  };

  const pending = (
    id: string,
    name: string | null,
    email: string,
    locks: readonly AccessLock[],
    start: string,
    end: string,
    reason: string,
    submitted: string,
  ): AccessRequest => ({
    id,
    revision: `${id}-r1`,
    name,
    email,
    locks,
    start: at(start),
    end: at(end),
    reason,
    submittedAt: at(submitted),
    status: 'pending',
    history: [{ event: 'submitted', at: at(submitted), revised: false }],
  });

  const decided = (
    base: AccessRequest,
    status: 'approved' | 'rejected',
    by: string,
    decidedAt: string,
    comment: string,
    notified: boolean,
  ): AccessRequest => ({
    ...base,
    status,
    decidedBy: by,
    decidedAt: at(decidedAt),
    comment,
    notified,
    history: [...base.history, { event: status, at: at(decidedAt), revised: false, by, notified }],
  });

  return [
    pending(
      'd1',
      'Daan Smit',
      'daan@scpp.nl',
      ['Magazijn binnendeur', 'Magazijn buitendeur'],
      '5 19:00',
      '5 21:30',
      'Tenten drogen en opbergen na het najaarskamp.',
      '-1 16:40',
    ),
    pending(
      'd2',
      'Fenna de Wit',
      'fenna@scpp.nl',
      ['Voordeur grote gebouw', 'Magazijn binnendeur'],
      '8 08:30',
      '8 13:00',
      'Sinterklaasopkomst welpen, verkleedkist uit het magazijn halen.',
      '-1 21:28',
    ),
    pending(
      'd3',
      null,
      'materiaalmeester@scpp.nl',
      ['Magazijn buitendeur'],
      '12 19:00',
      '12 20:30',
      'Inventarisatie kampmateriaal.',
      '0 08:12',
    ),
    pending(
      'm1',
      'Mila Koster',
      'mila@scpp.nl',
      accessLocks,
      '28 17:00',
      '28 23:00',
      'Winterkamp welpen: opbouw.',
      '-2 19:10',
    ),
    pending(
      'm2',
      'Mila Koster',
      'mila@scpp.nl',
      accessLocks,
      '29 08:00',
      '29 23:00',
      'Winterkamp welpen.',
      '-2 19:10',
    ),
    pending(
      'm3',
      'Mila Koster',
      'mila@scpp.nl',
      accessLocks,
      '30 08:00',
      '30 16:00',
      'Winterkamp welpen: opruimen.',
      '-2 19:11',
    ),
    decided(
      pending(
        'a1',
        'Lotte Jansen',
        'lotte@scpp.nl',
        ['Voordeur kleine gebouw'],
        '4 19:30',
        '4 22:30',
        'Bestuursvergadering van de vereniging.',
        '-8 20:05',
      ),
      'approved',
      'Karin Willems',
      '-7 10:22',
      'Akkoord. Wil je na afloop de verwarming terugzetten op 15 graden?',
      true,
    ),
    decided(
      pending(
        'a2',
        'Wouter Bos',
        'wouter@scpp.nl',
        ['Voordeur kleine gebouw', 'Magazijn buitendeur'],
        '29 09:00',
        '29 17:00',
        'Klusdag: washok schilderen, verf en ladders uit het magazijn.',
        '-10 19:48',
      ),
      'approved',
      'Ruud Hermans',
      '-9 08:40',
      'Top, dank jullie wel! Ruud is er om 09:00.',
      true,
    ),
    decided(
      pending(
        'a3',
        'Emma Visser',
        'emma@scpp.nl',
        ['Magazijn buitendeur'],
        '-4 18:30',
        '-4 20:00',
        'Kampmateriaal terugbrengen.',
        '-11 12:10',
      ),
      'approved',
      'Ruud Hermans',
      '-11 13:02',
      '',
      false,
    ),
    decided(
      pending(
        'x1',
        'Noah Peeters',
        'noah@scpp.nl',
        ['Voordeur grote gebouw'],
        '22 10:00',
        '22 18:00',
        'Oefenen voor de kerstviering met de gidsen.',
        '-6 17:31',
      ),
      'rejected',
      'Karin Willems',
      '-5 09:15',
      'Het grote gebouw is die dag de hele dag verhuurd. Het kleine gebouw is vrij: dien gerust een nieuwe aanvraag in voor de voordeur van het kleine gebouw.',
      true,
    ),
  ];
}

/**
 * An in-memory `AccessRequestService` for tests, which answers like the API: a decision is
 * recorded with who made it, a different decision on a decided request is a revision, taking it
 * back adds a `withdrawn` entry, and nobody decides their own request. Every change gives the
 * request a new `revision`, and a change that names another one than the stored one is refused
 * with a `ConflictError`, as the API's `412` is. `fail()` makes a call fail once, to test what the
 * page does with an error.
 */
export class FakeAccessRequestService extends AccessRequestService {
  /** Every call, as `list`, `decide:<id>`, `withdraw:<id>` or `sync:<id>`. */
  readonly calls: string[] = [];
  private readonly failures = new Map<string, { error: Error; before?: () => void }[]>();
  private revisions = 0;

  private readonly mailFailures = new Set<string>();

  constructor(
    private requests: readonly AccessRequest[] = sampleAccessRequests(),
    /** The manager who decides. */
    private readonly manager = { name: 'Jan Jansen', email: 'jan@scpp.nl' },
  ) {
    super();
  }

  /** The next call with this key (`list`, `decide:<id>`, `withdraw:<id>` or `sync:<id>`) rejects with `error`. */
  fail(key: string, error: Error, before?: () => void): void {
    this.failures.set(key, [...(this.failures.get(key) ?? []), { error, before }]);
  }

  /** The mail of the next decision on this request fails, as when Gmail is down: the decision stands. */
  failMail(id: string): void {
    this.mailFailures.add(id);
  }

  /** The `notify` of every decision that was sent, in order. */
  readonly notifies: boolean[] = [];

  /**
   * Changes the stored requests, as somebody else would: a request that is not the object it was
   * (and has not been given a revision of its own) gets a new revision, so a screen that still has
   * the old one is stale.
   */
  replace(requests: readonly AccessRequest[]): void {
    const before = new Map(this.requests.map((request) => [request.id, request]));
    this.requests = requests.map((request) => {
      const earlier = before.get(request.id);
      return earlier && earlier !== request && earlier.revision === request.revision
        ? { ...request, revision: this.nextRevision(request.id) }
        : request;
    });
  }

  get stored(): readonly AccessRequest[] {
    return this.requests;
  }

  async list(): Promise<AccessRequest[]> {
    this.begin('list');
    return [...this.requests];
  }

  async decide(
    id: string,
    decision: AccessRequestDecision,
    revision: string,
  ): Promise<AccessRequest> {
    this.begin(`decide:${id}`);
    this.notifies.push(decision.notify);
    const comment = decision.comment.trim();
    if (comment.length > MAX_COMMENT_LENGTH) {
      throw new ValidationError({
        comment: [`Keep the comment to ${MAX_COMMENT_LENGTH} characters.`],
      });
    }
    const request = this.find(id, revision);
    if (request.status === decision.outcome && (request.comment ?? '') === comment) return request;

    const at = new Date().toISOString();
    // Like the API: a mail that was asked for and could not be sent leaves `notified` false.
    const notified = decision.notify && !this.mailFailures.delete(id);
    return this.save({
      ...request,
      status: decision.outcome,
      decidedBy: this.manager.name,
      decidedAt: at,
      comment,
      notified,
      history: [
        ...request.history,
        {
          event: decision.outcome,
          at,
          revised: request.status !== 'pending',
          by: this.manager.name,
          notified,
        },
      ],
    });
  }

  async withdraw(id: string, revision: string): Promise<AccessRequest> {
    this.begin(`withdraw:${id}`);
    const request = this.find(id, revision);
    if (request.status === 'pending') throw new NotFoundError();
    const { decidedBy, decidedAt, comment, notified, ...open } = request;
    (void decidedBy, decidedAt, comment, notified);
    return this.save({
      ...open,
      status: 'pending',
      history: [
        ...request.history,
        { event: 'withdrawn', at: new Date().toISOString(), revised: false, by: this.manager.name },
      ],
    });
  }

  /** Brings the access in Bold in line with the decision: every lock granted for an approval, removed otherwise. */
  async syncLockAccess(id: string, revision: string): Promise<AccessRequest> {
    this.begin(`sync:${id}`);
    const request = this.find(id, revision);
    const state = request.status === 'approved' ? 'granted' : 'removed';
    return this.save({
      ...request,
      lockAccess: request.locks.map((lock) => ({ lock, state })),
    });
  }

  private begin(key: string): void {
    this.calls.push(key);
    const next = this.failures.get(key)?.shift();
    if (next) {
      next.before?.();
      throw next.error;
    }
  }

  private find(id: string, revision: string): AccessRequest {
    const request = this.requests.find((candidate) => candidate.id === id);
    if (!request) throw new NotFoundError();
    if (request.email === this.manager.email) throw new ForbiddenError();
    if (request.revision !== revision) throw new ConflictError();
    return request;
  }

  private save(request: AccessRequest): AccessRequest {
    const saved = { ...request, revision: this.nextRevision(request.id) };
    this.requests = this.requests.map((candidate) =>
      candidate.id === saved.id ? saved : candidate,
    );
    return saved;
  }

  private nextRevision(id: string): string {
    this.revisions += 1;
    return `${id}-r${this.revisions + 1}`;
  }
}
