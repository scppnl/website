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

export type AccessPoliciesDraft = Record<AccessRequestCategory, AccessPolicy>;

export const exampleGroups = [
  'leiding@scpp.nl',
  'bestuur@scpp.nl',
  'stam@scpp.nl',
  'materiaal@scpp.nl',
] as const;

export function examplePolicies(): AccessPoliciesDraft {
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
