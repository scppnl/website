import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  ConflictError,
  ForbiddenError,
  UnavailableError,
  ValidationError,
} from '../access-requests/access-request-errors';
import { AccountChangedError } from '../auth/account-changed-error';
import { AuthSession } from '../auth/auth-session';
import { AuthSessionService, AuthStatus } from '../auth/auth-session.service';
import { managerSession, testSession } from '../auth/auth-session-testing';
import { AccessRequestCategory } from '../lock-access/access-request-category';
import { SessionExpiredError } from '../lock-access/lock-access-request.service';
import { AccessPolicy, SavedAccessPolicies, SavedAccessPolicy } from './access-policy';
import { AccessPolicyStore } from './access-policy-store';
import { examplePolicies } from './access-policy-testing';
import { AccessPolicyService } from './access-policy.service';

function savedPolicies(revision = 'r1'): SavedAccessPolicies {
  return Object.fromEntries(
    Object.entries(examplePolicies()).map(([category, rule]) => [category, { rule, revision }]),
  ) as SavedAccessPolicies;
}

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (error: unknown) => void;
  const promise = new Promise<T>((done, failed) => {
    resolve = done;
    reject = failed;
  });
  return { promise, resolve, reject };
}

describe('AccessPolicyStore', () => {
  const current = signal<AuthSession | null>(null);
  const status = signal<AuthStatus>('unknown');
  const load = vi.fn();
  const list = vi.fn<() => Promise<SavedAccessPolicies>>();
  const save =
    vi.fn<
      (
        category: AccessRequestCategory,
        rule: AccessPolicy,
        revision: string,
        account: string,
      ) => Promise<SavedAccessPolicy>
    >();

  beforeEach(() => {
    vi.resetAllMocks();
    current.set(managerSession);
    status.set('signed-in');
    list.mockImplementation(async () => savedPolicies());
    save.mockImplementation(async (_, rule) => ({ rule, revision: 'r2' }));
    TestBed.configureTestingModule({
      providers: [
        AccessPolicyStore,
        { provide: AccessPolicyService, useValue: { list, save } },
        { provide: AuthSessionService, useValue: { status, session: current, load } },
      ],
    });
  });

  async function setup() {
    const store = TestBed.inject(AccessPolicyStore);
    await store.load();
    const change = (category: AccessRequestCategory, value: Partial<AccessPolicy>) =>
      store.edit(category, { ...store.policies()![category], ...value });
    return { store, change };
  }

  it('loads once, and not for an account without the permission', async () => {
    current.set(testSession);
    const store = TestBed.inject(AccessPolicyStore);
    await store.load();
    expect(list).not.toHaveBeenCalled();
    expect(store.loadState()).toBe('idle');

    current.set(managerSession);
    await store.load();
    await store.load();
    expect(list).toHaveBeenCalledOnce();
    expect(store.loadState()).toBe('ready');
  });

  it.each([
    [new UnavailableError('abc'), 'failed', 'abc'],
    [new ForbiddenError(), 'forbidden', null],
  ])('reports a failed load (%s)', async (error, state, traceId) => {
    list.mockRejectedValueOnce(error);
    const { store } = await setup();

    expect(store.loadState()).toBe(state);
    expect(store.traceId()).toBe(traceId);
    expect(store.policies()).toBeNull();
  });

  it('checks the session again when it ended during a load', async () => {
    list.mockRejectedValueOnce(new SessionExpiredError());
    await setup();

    expect(load).toHaveBeenCalledOnce();
  });

  it('counts a category as changed only while it differs, comparing sets', async () => {
    const { store, change } = await setup();
    const { groups, days, locks } = store.policies()!.kamp;

    change('kamp', { groups: [...groups].reverse(), days: [...days].reverse(), locks });
    expect([...store.changed()]).toEqual([]);
    change('kamp', { monthlyLimit: 5 });
    expect([...store.changed()]).toEqual(['kamp']);
    expect(store.canSave('kamp')).toBe(true);
    change('kamp', { monthlyLimit: 2 });
    expect([...store.changed()]).toEqual([]);
    expect(store.canSave('kamp')).toBe(false);
    await expect(store.save('kamp')).resolves.toBe(false);
    expect(save).not.toHaveBeenCalled();
  });

  it.each([
    [null, true],
    [1, true],
    [999, true],
    [0, false],
    [1000, false],
    [1.5, false],
  ])('with a monthly maximum of %s can save: %s', async (monthlyLimit, allowed) => {
    const { store, change } = await setup();
    change('kamp', { monthlyLimit });

    expect(store.canSave('kamp')).toBe(allowed);
  });

  it('saves on the revision it loaded, once for a double click, and takes the answer as saved', async () => {
    const answer = deferred<SavedAccessPolicy>();
    save.mockReturnValueOnce(answer.promise);
    const { store, change } = await setup();
    change('kamp', { monthlyLimit: 5 });

    const first = store.save('kamp');
    const second = store.save('kamp');
    expect(store.category('kamp').pending).toBe('save');
    answer.resolve({ rule: store.policies()!.kamp, revision: 'r2' });

    await expect(first).resolves.toBe(true);
    await expect(second).resolves.toBe(false);
    expect(save).toHaveBeenCalledExactlyOnceWith(
      'kamp',
      { ...examplePolicies().kamp, monthlyLimit: 5 },
      'r1',
      'jan@scpp.nl',
    );
    expect(store.saved()!.kamp.revision).toBe('r2');
    expect([...store.changed()]).toEqual([]);
    expect(store.category('kamp').notice).toBe('saved');
  });

  it('drops the change when the API stores the rule in another form', async () => {
    save.mockImplementationOnce(async (_, rule) => ({
      rule: { ...rule, groups: ['leiding@scpp.nl'] },
      revision: 'r2',
    }));
    const { store, change } = await setup();
    change('kamp', { groups: ['leiding@scpp.nl', 'leiding@scpp.nl'], monthlyLimit: 5 });

    await store.save('kamp');

    expect(store.policies()!.kamp.groups).toEqual(['leiding@scpp.nl']);
    expect([...store.changed()]).toEqual([]);
  });

  it('keeps what was changed during a save on top of the new saved rule', async () => {
    const answer = deferred<SavedAccessPolicy>();
    save.mockReturnValueOnce(answer.promise);
    const { store, change } = await setup();
    change('kamp', { monthlyLimit: 5 });
    const sent = store.policies()!.kamp;
    const saving = store.save('kamp');

    change('kamp', { monthlyLimit: 2 });
    answer.resolve({ rule: sent, revision: 'r2' });
    await saving;

    expect(store.saved()!.kamp.rule.monthlyLimit).toBe(5);
    expect(store.policies()!.kamp.monthlyLimit).toBe(2);
    expect([...store.changed()]).toEqual(['kamp']);
    expect(store.category('kamp').notice).toBe('saved-with-edits');
    await store.save('kamp');
    expect(save).toHaveBeenLastCalledWith('kamp', expect.anything(), 'r2', 'jan@scpp.nl');
  });

  it('refuses to save after a conflict until the stored rule was loaded, which drops only that change', async () => {
    save.mockRejectedValueOnce(new ConflictError());
    const { store, change } = await setup();
    change('kamp', { monthlyLimit: 5 });
    change('overig', { monthlyLimit: 7 });
    await store.save('kamp');

    expect(store.category('kamp').conflict).toBe(true);
    expect(store.canSave('kamp')).toBe(false);
    change('kamp', { monthlyLimit: 6 });
    expect(store.canSave('kamp')).toBe(false);
    expect(store.canSave('overig')).toBe(true);

    const fresh = savedPolicies('r9');
    fresh.kamp = { rule: { ...fresh.kamp.rule, monthlyLimit: 3 }, revision: 'r9' };
    list.mockResolvedValueOnce(fresh);
    await store.reload('kamp');

    expect(store.category('kamp').conflict).toBe(false);
    expect(store.category('kamp').notice).toBe('reloaded');
    expect(store.policies()!.kamp.monthlyLimit).toBe(3);
    expect(store.saved()!.draaidag.revision).toBe('r9');
    // A colleague may have saved the other category too: its change keeps the revision it was made on.
    expect(store.policies()!.overig.monthlyLimit).toBe(7);
    expect(store.saved()!.overig.revision).toBe('r1');
  });

  it('keeps the conflict when the stored rule cannot be loaded', async () => {
    save.mockRejectedValueOnce(new ConflictError());
    const { store, change } = await setup();
    change('kamp', { monthlyLimit: 5 });
    await store.save('kamp');
    list.mockRejectedValueOnce(new UnavailableError('abc'));

    await store.reload('kamp');

    expect(store.category('kamp')).toMatchObject({
      conflict: true,
      pending: null,
      failure: { kind: 'load', traceId: 'abc' },
    });
    expect(store.policies()!.kamp.monthlyLimit).toBe(5);
  });

  it.each([
    [new SessionExpiredError(), { kind: 'session-expired' }],
    [new ForbiddenError(), { kind: 'forbidden' }],
    [new UnavailableError('abc'), { kind: 'unavailable', traceId: 'abc' }],
    [new ValidationError({ days: ['Wrong.'] }), { kind: 'validation', fields: ['days'] }],
    [
      new ValidationError({
        'groups-unknown': ['weg@scpp.nl'],
        'groups-unreadable': ['dicht@scpp.nl'],
      }),
      {
        kind: 'groups',
        refused: [
          { reason: 'groups-unknown', addresses: ['weg@scpp.nl'] },
          { reason: 'groups-unreadable', addresses: ['dicht@scpp.nl'] },
        ],
      },
    ],
  ])('maps a failed save (%s) and keeps the change', async (error, failure) => {
    save.mockRejectedValueOnce(error);
    const { store, change } = await setup();
    change('kamp', { monthlyLimit: 5 });

    await store.save('kamp');

    expect(store.category('kamp').failure).toEqual(failure);
    expect(store.policies()!.kamp.monthlyLimit).toBe(5);
    expect(store.canSave('kamp')).toBe(true);
    // A save keeps the work: nothing reloads the session, which would leave the page.
    expect(load).not.toHaveBeenCalled();
  });

  it('keeps a refusal of groups until the groups are edited', async () => {
    save.mockRejectedValueOnce(new ValidationError({ 'groups-unknown': ['weg@scpp.nl'] }));
    const { store, change } = await setup();
    change('kamp', { groups: ['weg@scpp.nl'] });
    await store.save('kamp');

    change('kamp', { monthlyLimit: 5 });
    expect(store.category('kamp').failure?.kind).toBe('groups');
    change('kamp', { groups: ['leiding@scpp.nl'] });
    expect(store.category('kamp').failure).toBeNull();
  });

  it('lists every group of a saved or changed rule', async () => {
    const { store, change } = await setup();
    expect(store.groups()).toEqual(['bestuur@scpp.nl', 'leiding@scpp.nl', 'materiaal@scpp.nl']);

    change('kamp', { groups: ['nieuw@scpp.nl'] });
    expect(store.groups()).toContain('nieuw@scpp.nl');
    store.undo('kamp');
    expect(store.groups()).not.toContain('nieuw@scpp.nl');
  });

  it.each([
    ['signs out', () => (status.set('signed-out'), current.set(null))],
    ['changes account', () => current.set({ ...managerSession, email: 'ander@scpp.nl' })],
    ['loses the permission', () => current.set(testSession)],
  ])('forgets everything when the session %s', async (_, leave) => {
    const { store, change } = await setup();
    change('kamp', { monthlyLimit: 5 });

    leave();
    TestBed.tick();

    expect(store.policies()).toBeNull();
    expect(store.loadState()).toBe('idle');
    expect([...store.changed()]).toEqual([]);
  });

  it('keeps the changes while the session cannot be checked', async () => {
    const { store, change } = await setup();
    change('kamp', { monthlyLimit: 5 });

    status.set('unavailable');
    current.set(null);
    TestBed.tick();
    status.set('signed-in');
    current.set(managerSession);
    TestBed.tick();

    expect(store.policies()!.kamp.monthlyLimit).toBe(5);
  });

  it('ignores a load that answers after the account changed', async () => {
    const answer = deferred<SavedAccessPolicies>();
    list.mockReturnValueOnce(answer.promise);
    const store = TestBed.inject(AccessPolicyStore);
    const loading = store.load();

    current.set({ ...managerSession, email: 'ander@scpp.nl' });
    TestBed.tick();
    answer.resolve(savedPolicies());
    await loading;

    expect(store.policies()).toBeNull();
    expect(store.loadState()).toBe('idle');
  });

  it.each(['succeeds', 'fails'])(
    'ignores a save that %s after the account changed, also back again',
    async (ending) => {
      const answer = deferred<SavedAccessPolicy>();
      save.mockReturnValueOnce(answer.promise);
      const { store, change } = await setup();
      change('kamp', { monthlyLimit: 5 });
      const saving = store.save('kamp');

      current.set(null);
      status.set('signed-out');
      TestBed.tick();
      current.set(managerSession);
      status.set('signed-in');
      await store.load();
      if (ending === 'succeeds') {
        answer.resolve({ rule: { ...examplePolicies().kamp, monthlyLimit: 5 }, revision: 'r2' });
      } else {
        answer.reject(new ConflictError());
      }

      await expect(saving).resolves.toBe(false);
      expect(store.saved()!.kamp.revision).toBe('r1');
      expect(store.category('kamp')).toMatchObject({
        pending: null,
        conflict: false,
        notice: null,
      });
    },
  );

  const colleague = (revision: string, monthlyLimit: number): SavedAccessPolicies => {
    const fresh = savedPolicies(revision);
    for (const id of ['kamp', 'overig'] as const) {
      fresh[id] = { rule: { ...fresh[id].rule, monthlyLimit }, revision };
    }
    return fresh;
  };

  it('replaces what has no change when the rules are read again', async () => {
    const { store, change } = await setup();
    change('overig', { monthlyLimit: 7 });
    list.mockResolvedValueOnce(colleague('r9', 3));

    const refreshing = store.refresh();
    expect(store.loadState()).toBe('ready');
    await refreshing;

    expect(store.policies()!.kamp.monthlyLimit).toBe(3);
    expect(store.saved()!.kamp.revision).toBe('r9');
    expect(store.policies()!.overig.monthlyLimit).toBe(7);
    expect(store.saved()!.overig.revision).toBe('r1');
    expect([...store.changed()]).toEqual(['overig']);
  });

  it('keeps a save that is under way or finished after reading the rules started', async () => {
    const answer = deferred<SavedAccessPolicies>();
    const running = deferred<SavedAccessPolicy>();
    const { store, change } = await setup();
    list.mockReturnValueOnce(answer.promise);
    const refreshing = store.refresh();
    change('kamp', { monthlyLimit: 5 });
    await store.save('kamp');
    change('overig', { monthlyLimit: 7 });
    save.mockReturnValueOnce(running.promise);
    const saving = store.save('overig');

    answer.resolve(colleague('r9', 3));
    await refreshing;

    expect(store.saved()!.kamp.revision).toBe('r2');
    expect(store.policies()!.kamp.monthlyLimit).toBe(5);
    expect(store.category('kamp').notice).toBe('saved');
    expect(store.saved()!.overig.revision).toBe('r1');
    expect(store.category('overig').pending).toBe('save');
    expect(store.saved()!.draaidag.revision).toBe('r9');
    running.resolve({ rule: store.policies()!.overig, revision: 'r3' });
    await saving;
  });

  it('ends a conflict without a change with the rule that was read', async () => {
    save.mockRejectedValueOnce(new ConflictError());
    const { store, change } = await setup();
    change('kamp', { monthlyLimit: 5 });
    await store.save('kamp');
    store.undo('kamp');
    list.mockResolvedValueOnce(colleague('r9', 3));

    await store.refresh();

    expect(store.category('kamp')).toMatchObject({ conflict: false, failure: null, notice: null });
    expect(store.policies()!.kamp.monthlyLimit).toBe(3);
    change('kamp', { monthlyLimit: 4 });
    expect(store.canSave('kamp')).toBe(true);
  });

  it.each([new UnavailableError('abc'), new ForbiddenError(), new SessionExpiredError()])(
    'keeps the page when reading again fails (%s)',
    async (error) => {
      const { store, change } = await setup();
      change('kamp', { monthlyLimit: 5 });
      list.mockRejectedValueOnce(error);

      await store.refresh();

      expect(store.loadState()).toBe('ready');
      expect(store.saved()!.kamp.revision).toBe('r1');
      expect(store.policies()!.kamp.monthlyLimit).toBe(5);
      expect(load).not.toHaveBeenCalled();
      await store.refresh();
      expect(list).toHaveBeenCalledTimes(3);
    },
  );

  it('reads once at a time, and not before the first load', async () => {
    const answer = deferred<SavedAccessPolicies>();
    await TestBed.inject(AccessPolicyStore).refresh();
    expect(list).not.toHaveBeenCalled();
    const { store } = await setup();
    list.mockReturnValueOnce(answer.promise);

    const first = store.refresh();
    await store.refresh();
    expect(list).toHaveBeenCalledTimes(2);
    answer.resolve(savedPolicies('r9'));
    await first;
  });

  it('ignores rules that were read for another account', async () => {
    const answer = deferred<SavedAccessPolicies>();
    const { store } = await setup();
    list.mockReturnValueOnce(answer.promise);
    const refreshing = store.refresh();

    current.set({ ...managerSession, email: 'ander@scpp.nl' });
    TestBed.tick();
    await store.load();
    // The read of the former account does not stand in the way of one for this account.
    list.mockResolvedValueOnce(savedPolicies('r5'));
    await store.refresh();
    answer.resolve(savedPolicies('r9'));
    await refreshing;

    expect(store.saved()!.kamp.revision).toBe('r5');
  });

  const piet = { ...managerSession, email: 'piet@scpp.nl' };

  async function savedForAnotherAccount(sessionCheck: () => void) {
    save.mockRejectedValueOnce(new AccountChangedError());
    load.mockImplementationOnce(async () => sessionCheck());
    const { store, change } = await setup();
    change('kamp', { monthlyLimit: 5 });
    const shown = await store.save('kamp');
    TestBed.tick();
    return { store, change, shown };
  }

  it.each([
    ['another manager', () => current.set(piet)],
    [
      'somebody without the permission',
      () => current.set({ ...testSession, email: 'piet@scpp.nl' }),
    ],
  ])('drops the change and says so when %s is signed in', async (_, check) => {
    const { store, shown } = await savedForAnotherAccount(check);

    expect(load).toHaveBeenCalledOnce();
    expect(shown).toBe(false);
    expect(store.accountChanged()).toBe(true);
    expect(store.saved()).toBeNull();
    expect([...store.changed()]).toEqual([]);

    // It outlives loading the rules for the new account.
    current.set(piet);
    TestBed.tick();
    await store.load();
    expect(store.accountChanged()).toBe(true);
    expect(store.policies()!.kamp.monthlyLimit).toBe(2);
  });

  it.each([
    ['the session cannot be read', () => (status.set('unavailable'), current.set(null))],
    ['it is the same account again', () => current.set({ ...managerSession })],
  ])('keeps the change when %s', async (_, check) => {
    const { store, shown } = await savedForAnotherAccount(check);

    expect(shown).toBe(true);
    expect(store.accountChanged()).toBe(false);
    expect(store.category('kamp')).toMatchObject({
      pending: null,
      failure: { kind: 'unavailable', traceId: null },
    });
    expect(store.policies()!.kamp.monthlyLimit).toBe(5);
    expect(store.canSave('kamp')).toBe(true);
  });

  it('says nothing about another account after signing out', async () => {
    const { store } = await savedForAnotherAccount(() => {
      status.set('signed-out');
      current.set(null);
    });

    expect(store.saved()).toBeNull();
    expect(store.accountChanged()).toBe(false);
  });

  it.each([
    ['the next change', (store: AccessPolicyStore) => store.edit('kamp', examplePolicies().kamp)],
    [
      'the next save',
      async (store: AccessPolicyStore) => {
        store.edit('kamp', { ...examplePolicies().kamp, monthlyLimit: 4 });
        await store.save('kamp');
      },
    ],
  ])('takes the message about another account away on %s', async (_, next) => {
    const { store } = await savedForAnotherAccount(() => current.set(piet));
    await store.load();

    await next(store);

    expect(store.accountChanged()).toBe(false);
  });

  it.each(['succeeds', 'fails'])(
    'takes no change of a category while its stored rule is read, and does again when that %s',
    async (ending) => {
      save.mockRejectedValueOnce(new ConflictError());
      const { store, change } = await setup();
      change('kamp', { monthlyLimit: 5 });
      await store.save('kamp');
      const answer = deferred<SavedAccessPolicies>();
      list.mockReturnValueOnce(answer.promise);
      const reading = store.reload('kamp');

      change('kamp', { monthlyLimit: 9 });
      change('overig', { monthlyLimit: 7 });
      expect(store.policies()!.kamp.monthlyLimit).toBe(5);
      expect(store.policies()!.overig.monthlyLimit).toBe(7);

      if (ending === 'succeeds') {
        answer.resolve(savedPolicies('r9'));
      } else {
        answer.reject(new UnavailableError('abc'));
      }
      await reading;
      expect(store.policies()!.kamp.monthlyLimit).toBe(ending === 'succeeds' ? 2 : 5);
      change('kamp', { monthlyLimit: 8 });
      expect(store.policies()!.kamp.monthlyLimit).toBe(8);
    },
  );
});
