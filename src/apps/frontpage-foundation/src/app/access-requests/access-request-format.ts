import { AccessRequest, AccessRequestHistoryEntry } from './access-request';
import { formatDuration as formatElapsed } from '../lock-access/period';
import { amsterdamDay, daysBetween, TIME_ZONE } from './amsterdam-time';

const shortDay = new Intl.DateTimeFormat('nl-NL', {
  timeZone: TIME_ZONE,
  weekday: 'short',
  day: 'numeric',
  month: 'short',
});
const longDay = new Intl.DateTimeFormat('nl-NL', {
  timeZone: TIME_ZONE,
  weekday: 'long',
  day: 'numeric',
  month: 'long',
});
const dateWithYear = new Intl.DateTimeFormat('nl-NL', {
  timeZone: TIME_ZONE,
  day: 'numeric',
  month: 'short',
  year: 'numeric',
});
const clock = new Intl.DateTimeFormat('nl-NL', {
  timeZone: TIME_ZONE,
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
});

function sameDay(a: string, b: string): boolean {
  const first = amsterdamDay(a);
  const second = amsterdamDay(b);
  return daysBetween(first, second) === 0;
}

/** "wo 25 nov · 19:00 – 21:30", or "wo 25 nov 19:00 – do 26 nov 08:00" across days. */
export function formatPeriod(start: string, end: string): string {
  const from = `${shortDay.format(new Date(start))}`;
  if (sameDay(start, end)) {
    return `${from} · ${clock.format(new Date(start))} – ${clock.format(new Date(end))}`;
  }
  return `${from} ${clock.format(new Date(start))} – ${shortDay.format(new Date(end))} ${clock.format(new Date(end))}`;
}

/** "zaterdag 19 december, 08:00". */
export function formatDateTime(instant: string): string {
  const date = new Date(instant);
  return `${longDay.format(date)}, ${clock.format(date)}`;
}

/** "19 nov 2026 om 16:40". */
export function formatMoment(instant: string): string {
  const date = new Date(instant);
  return `${dateWithYear.format(date)} om ${clock.format(date)}`;
}

/** "1 uur en 50 minuten", "45 minuten", "1 dag, 3 uur en 15 minuten": the wording of the request form. */
export function formatDuration(start: string, end: string): string {
  return formatElapsed(new Date(start), new Date(end));
}

/** "vandaag", "morgen", "over 5 dagen" or "al voorbij", by Amsterdam calendar day. */
export function formatRelativeStart(start: string, now: Date): string {
  const days = daysBetween(amsterdamDay(now), amsterdamDay(start));
  if (days < 0) return 'al voorbij';
  if (days === 0) return 'vandaag';
  if (days === 1) return 'morgen';
  return `over ${days} dagen`;
}

/** The duration, plus when an open request begins: "2 uur en 30 minuten · begint over 5 dagen". */
export function formatLength(
  request: Pick<AccessRequest, 'start' | 'end' | 'status'>,
  now: Date,
): string {
  const duration = formatDuration(request.start, request.end);
  return request.status === 'pending'
    ? `${duration} · begint ${formatRelativeStart(request.start, now)}`
    : duration;
}

/**
 * "Goedgekeurd door Karin Willems · e-mail verstuurd", or the matching line for the other events.
 * "E-mail verstuurd" only when the API says its mail was accepted.
 */
export function historyLabel(entry: AccessRequestHistoryEntry): string {
  if (entry.event === 'submitted') return 'Ingediend via het formulier';
  if (entry.event === 'withdrawn') return `Besluit ingetrokken door ${entry.by}`;
  const verb = entry.event === 'approved' ? 'goedgekeurd' : 'afgewezen';
  const lead = entry.revised ? `Herzien naar ${verb}` : verb.replace(/^./, (c) => c.toUpperCase());
  return `${lead} door ${entry.by}${entry.notified ? ' · e-mail verstuurd' : ''}`;
}
