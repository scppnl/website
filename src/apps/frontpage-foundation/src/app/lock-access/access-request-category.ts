import type { IconName } from '../shared/icon/icon';

export const ACCESS_REQUEST_CATEGORIES = {
  draaidag: { label: 'Draaidag', icon: 'sun' },
  'afwijkende-draaidag': { label: 'Afwijkende draaidag', icon: 'calendar' },
  kamp: { label: 'Kamp', icon: 'tent' },
  'ophalen-uitleen-materiaal': { label: 'Ophalen/uitleen materiaal', icon: 'box' },
  'voorbereiden-opruimen-programma': {
    label: 'Voorbereiden/opruimen programma',
    icon: 'clipboard',
  },
  overig: { label: 'Overig', icon: 'more' },
} as const satisfies Record<string, { label: string; icon: IconName }>;

export type AccessRequestCategory = keyof typeof ACCESS_REQUEST_CATEGORIES;

export function categoryLabel(category?: string | null): string {
  if (!category) return 'Niet opgegeven';
  return Object.hasOwn(ACCESS_REQUEST_CATEGORIES, category)
    ? ACCESS_REQUEST_CATEGORIES[category as AccessRequestCategory].label
    : category;
}

export function isSaturday(date: string): boolean {
  return new Date(date + 'T00:00:00Z').getUTCDay() === 6;
}
