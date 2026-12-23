import cases from '../../../../../foundation/access-api/tests/policy-cases.json';
import { AccessRequestCategory } from '../lock-access/access-request-category';
import { AccessPolicy } from './access-policy';
import { evaluateAccessPolicy, PolicySimulationRequest } from './access-policy-evaluator';

interface PolicyCase {
  readonly name: string;
  readonly category: AccessRequestCategory;
  readonly policy: AccessPolicy;
  readonly request: Omit<PolicySimulationRequest, 'overlapsRental'>;
  readonly expected: { readonly outcome: string; readonly reasons: readonly string[] };
}

/** The access API runs the same file through its own evaluator, so the simulator and the API cannot drift apart. */
describe('the cases shared with the access API', () => {
  it.each(cases as unknown as PolicyCase[])('$name', ({ category, policy, request, expected }) => {
    const result = evaluateAccessPolicy(category, policy, { ...request, overlapsRental: false });

    expect({ outcome: result.outcome, reasons: result.reasons.map(({ code }) => code) }).toEqual(
      expected,
    );
  });
});
