import {
  ACCESS_REQUEST_CATEGORIES,
  AccessRequestCategory,
} from '../lock-access/access-request-category';
import { LockId } from '../lock-access/lock-access-request';

export const policyCategories = Object.keys(ACCESS_REQUEST_CATEGORIES) as AccessRequestCategory[];
export const weekdays = [
  'Maandag',
  'Dinsdag',
  'Woensdag',
  'Donderdag',
  'Vrijdag',
  'Zaterdag',
  'Zondag',
];
export const saturday = 5;
export const minutesPerDay = 24 * 60;
export const campMaximum = 4 * minutesPerDay;
export const ordinaryMaximum = 14 * 60;
export const firstDaytimeMinute = 8 * 60;
export const lastDaytimeMinute = 22 * 60;
export const warehouseLocks: readonly LockId[] = ['magazijn-binnendeur', 'magazijn-buitendeur'];

export const policyModes = [
  { id: 'auto', label: 'Automatisch binnen de regels' },
  { id: 'review', label: 'Altijd een beheerder' },
  { id: 'block', label: 'Aanvragen blokkeren' },
] as const;

export interface AccessPolicy {
  readonly mode: (typeof policyModes)[number]['id'];
  readonly groups: readonly string[];
  readonly monthlyLimit: number | null;
  readonly days: readonly number[];
  readonly start: number;
  readonly end: number;
  readonly maximumDuration: number;
  readonly locks: readonly LockId[];
  readonly allowOvernight: boolean;
}

export interface SavedAccessPolicy {
  readonly rule: AccessPolicy;
  /** Named in `If-Match` on a save, so a colleague's change is never overwritten. */
  readonly revision: string;
  readonly updatedAt?: string;
  readonly updatedBy?: string;
}

export type SavedAccessPolicies = Record<AccessRequestCategory, SavedAccessPolicy>;

/** The revision of a category for which nobody has saved a rule yet. */
export const unsavedRevision = 'unsaved';

/** The access API refuses more groups, and a higher monthly maximum. */
export const maximumGroups = 10;
export const maximumMonthlyLimit = 999;

/** An empty maximum can be saved: the rule is then incomplete and a manager decides. */
export function savableLimit(limit: number | null): boolean {
  return limit === null || (Number.isInteger(limit) && limit >= 1 && limit <= maximumMonthlyLimit);
}

/** The fields of a rule and nothing else, whatever else the object carries. */
export function ruleFields(policy: AccessPolicy): AccessPolicy {
  const { mode, groups, monthlyLimit, days, start, end, maximumDuration, locks, allowOvernight } =
    policy;
  return {
    mode,
    groups,
    monthlyLimit,
    days,
    start,
    end,
    maximumDuration,
    locks,
    allowOvernight,
  };
}

export function sameValues<T>(first: readonly T[], second: readonly T[]): boolean {
  const values = new Set(first);
  return values.size === new Set(second).size && second.every((value) => values.has(value));
}

/** Groups, days and locks are sets: ticking one off and on again is not a change. */
export function samePolicy(first: AccessPolicy, second: AccessPolicy): boolean {
  return (
    first.mode === second.mode &&
    first.monthlyLimit === second.monthlyLimit &&
    first.start === second.start &&
    first.end === second.end &&
    first.maximumDuration === second.maximumDuration &&
    first.allowOvernight === second.allowOvernight &&
    sameValues(first.groups, second.groups) &&
    sameValues(first.days, second.days) &&
    sameValues(first.locks, second.locks)
  );
}

export function validGroup(address: string): boolean {
  return (
    address.length <= 254 && /^[a-z0-9][a-z0-9._+-]*@[a-z0-9-]+(?:\.[a-z0-9-]+)+$/i.test(address)
  );
}

export function clockTime(minutes: number): string {
  const twoDigits = (n: number) => String(n).padStart(2, '0');
  return `${twoDigits(Math.floor(minutes / 60))}:${twoDigits(minutes % 60)}`;
}

export function durationLabel(minutes: number): string {
  const hours = Math.floor(minutes / 60);
  const rest = minutes % 60;
  const parts = [];
  if (hours) parts.push(`${hours} uur`);
  if (rest || !hours) parts.push(`${rest} min`);
  return parts.join(' ');
}

export function minuteOptions(from: number, through: number, step: number): number[] {
  return Array.from({ length: Math.floor((through - from) / step) + 1 }, (_, i) => from + i * step);
}

export function toggleValue<T>(values: readonly T[], value: T): readonly T[] {
  return values.includes(value) ? values.filter((item) => item !== value) : [...values, value];
}
