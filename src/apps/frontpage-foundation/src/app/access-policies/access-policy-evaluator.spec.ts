import { AccessRequestCategory } from '../lock-access/access-request-category';
import { campMaximum } from './access-policy';
import { evaluateAccessPolicy, PolicySimulationRequest } from './access-policy-evaluator';
import { examplePolicies } from './access-policy-testing';

describe('the access policy simulator', () => {
  const ordinary: PolicySimulationRequest = {
    group: 'leiding@scpp.nl',
    approvedThisMonth: 3,
    startDay: 5,
    start: 540,
    end: 780,
    departureOffset: 0,
    locks: ['voordeur-grote-gebouw'],
    overlapsRental: false,
  };
  const camp: PolicySimulationRequest = {
    ...ordinary,
    approvedThisMonth: 0,
    startDay: 4,
    start: 1080,
    end: 720,
    departureOffset: 2,
  };

  it('accepts a camp departure at 08:00 and flags 07:45 as night-time', () => {
    const policy = { ...examplePolicies().kamp, allowOvernight: true };
    expect(evaluateAccessPolicy('kamp', policy, { ...camp, end: 8 * 60 }).outcome).toBe('approved');
    expect(
      evaluateAccessPolicy('kamp', policy, { ...camp, end: 7 * 60 + 45 }).reasons.map(
        ({ code }) => code,
      ),
    ).toEqual(['night-time']);
  });

  it.each(['auto', 'review', 'block'] as const)(
    'shows that rental overlap prevents submission in %s mode',
    (mode) => {
      const policy = { ...examplePolicies().draaidag, mode };
      const result = evaluateAccessPolicy('draaidag', policy, {
        ...ordinary,
        overlapsRental: true,
        locks: [],
      });
      expect(result.outcome).toBe('unavailable');
      expect(result.reasons.map((item) => item.code)).toEqual(['rental']);
    },
  );

  it('distinguishes invalid input, a block and manual review', () => {
    const category: AccessRequestCategory = 'draaidag';
    const policy = examplePolicies()[category];
    expect(
      evaluateAccessPolicy(category, policy, { ...ordinary, end: ordinary.start }).outcome,
    ).toBe('invalid');
    expect(evaluateAccessPolicy(category, { ...policy, mode: 'block' }, ordinary).outcome).toBe(
      'blocked',
    );
    expect(evaluateAccessPolicy(category, { ...policy, mode: 'review' }, ordinary).outcome).toBe(
      'review',
    );
    expect(evaluateAccessPolicy(category, policy, { ...ordinary, startDay: 4 }).outcome).toBe(
      'invalid',
    );
  });

  it('includes exact time and duration limits and explains eligibility failures together', () => {
    const policy = examplePolicies().draaidag;
    expect(evaluateAccessPolicy('draaidag', policy, ordinary).outcome).toBe('approved');
    const result = evaluateAccessPolicy('draaidag', policy, {
      ...ordinary,
      start: 525,
      group: '',
      approvedThisMonth: 4,
      locks: ['voordeur-grote-gebouw', 'magazijn-binnendeur'],
    });
    expect(result.outcome).toBe('review');
    expect(result.reasons.map((item) => item.code)).toEqual([
      'group-ineligible',
      'month-limit',
      'window',
      'duration',
      'lock',
    ]);
    expect(
      evaluateAccessPolicy('draaidag', policy, { ...ordinary, approvedThisMonth: 5 }).reasons.some(
        (item) => item.code === 'month-limit',
      ),
    ).toBe(true);
  });

  it('checks overnight permission, intermediate days, and the 96-hour duration boundary', () => {
    const policy = examplePolicies().kamp;
    expect(evaluateAccessPolicy('kamp', policy, camp).reasons.map((item) => item.code)).toEqual([
      'overnight',
    ]);
    const overnight = { ...policy, allowOvernight: true };
    expect(evaluateAccessPolicy('kamp', overnight, camp).outcome).toBe('approved');
    const longer = { ...camp, departureOffset: 4, end: 1080 };
    const fourDays = { ...overnight, days: [4, 5, 6, 0, 1], maximumDuration: campMaximum };
    expect(evaluateAccessPolicy('kamp', fourDays, longer).outcome).toBe('approved');
    expect(
      evaluateAccessPolicy('kamp', fourDays, { ...longer, start: 1065 }).reasons.map(
        (item) => item.code,
      ),
    ).toEqual(['duration']);
    expect(
      evaluateAccessPolicy('kamp', { ...overnight, days: [4, 6] }, camp).reasons.map(
        (item) => item.code,
      ),
    ).toEqual(['day']);
  });
});
