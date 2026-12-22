import { AccessRequestCategory } from '../lock-access/access-request-category';
import {
  AccessPolicy,
  campMaximum,
  policyCategories,
  saturday,
  unsavedRevision,
  weekdays,
} from './access-policy';
import { AccessPolicyDto } from './access-policy-dto';

/** Example rules for tests: groups that do not exist, and one category of every kind. */
export const exampleGroups = [
  'leiding@scpp.nl',
  'bestuur@scpp.nl',
  'stam@scpp.nl',
  'materiaal@scpp.nl',
] as const;

export function examplePolicies(): Record<AccessRequestCategory, AccessPolicy> {
  const ordinary: AccessPolicy = {
    mode: 'review',
    groups: exampleGroups.slice(0, 2),
    monthlyLimit: 2,
    days: weekdays.map((_, day) => day),
    start: 9 * 60,
    end: 17 * 60,
    maximumDuration: 4 * 60,
    locks: ['voordeur-grote-gebouw', 'voordeur-kleine-gebouw'],
    allowOvernight: false,
  };
  return {
    draaidag: { ...ordinary, mode: 'auto', days: [saturday], monthlyLimit: 4 },
    'afwijkende-draaidag': { ...ordinary },
    kamp: {
      ...ordinary,
      mode: 'auto',
      days: [4, 5, 6],
      end: 18 * 60,
      maximumDuration: campMaximum,
    },
    'ophalen-uitleen-materiaal': { ...ordinary, groups: [exampleGroups[3]] },
    'voorbereiden-opruimen-programma': {
      ...ordinary,
      mode: 'auto',
      groups: [exampleGroups[0]],
      days: [4, 5],
      start: 16 * 60,
      end: 21 * 60,
      maximumDuration: 2 * 60,
    },
    overig: { ...ordinary },
  };
}

export function policyDto(
  category: AccessRequestCategory,
  change: Partial<AccessPolicyDto> = {},
): AccessPolicyDto {
  return {
    category,
    ...examplePolicies()[category],
    revision: `${category}-r1`,
    updatedAt: '2026-12-21T09:30:00Z',
    updatedBy: { email: 'karin@scpp.nl', name: 'Karin Willems' },
    ...change,
  };
}

/** The answer of `GET /access/policies`: every category, in the order of the form. */
export function policyDtos(
  changes: Partial<Record<AccessRequestCategory, Partial<AccessPolicyDto>>> = {},
): AccessPolicyDto[] {
  return policyCategories.map((category) => policyDto(category, changes[category]));
}

/** A category nobody has saved a rule for. */
export const unsaved: Partial<AccessPolicyDto> = {
  revision: unsavedRevision,
  updatedAt: undefined,
  updatedBy: undefined,
};
