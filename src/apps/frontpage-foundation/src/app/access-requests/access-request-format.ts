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

export function formatPeriod(start: string, end: string): string {
  const from = `${shortDay.format(new Date(start))}`;
  if (sameDay(start, end)) {
    return `${from} · ${clock.format(new Date(start))} – ${clock.format(new Date(end))}`;
  }
  return `${from} ${clock.format(new Date(start))} – ${shortDay.format(new Date(end))} ${clock.format(new Date(end))}`;
}

export function formatDateTime(instant: string): string {
  const date = new Date(instant);
  return `${longDay.format(date)}, ${clock.format(date)}`;
}

/** A period in words: "zaterdag 9 januari, 11:00 – 15:00", with both days when it ends on another one. */
export function formatSpan(start: string, end: string): string {
  const to = sameDay(start, end) ? clock.format(new Date(end)) : formatDateTime(end);
  return `${formatDateTime(start)} – ${to}`;
}

export function formatMoment(instant: string): string {
  const date = new Date(instant);
  return `${dateWithYear.format(date)} om ${clock.format(date)}`;
}

export function formatDuration(start: string, end: string): string {
  return formatElapsed(new Date(start), new Date(end));
}

export function formatRelativeStart(start: string, now: Date): string {
  const days = daysBetween(amsterdamDay(now), amsterdamDay(start));
  if (days < 0) return 'al voorbij';
  if (days === 0) return 'vandaag';
  if (days === 1) return 'morgen';
  return `over ${days} dagen`;
}

export function formatLength(
  request: Pick<AccessRequest, 'start' | 'end' | 'status'>,
  now: Date,
): string {
  const duration = formatDuration(request.start, request.end);
  return request.status === 'pending'
    ? `${duration} · begint ${formatRelativeStart(request.start, now)}`
    : duration;
}

export const AUTOMATIC_APPROVAL_LABEL = 'Automatisch goedgekeurd volgens het toegangsbeleid';

/** "E-mail verstuurd" only when the API says its mail was accepted. */
export function historyLabel(entry: AccessRequestHistoryEntry): string {
  if (entry.event === 'submitted') return 'Ingediend via het formulier';
  if (entry.event === 'withdrawn') return `Besluit ingetrokken door ${entry.by}`;
  const mailed = entry.notified ? ' · e-mail verstuurd' : '';
  if (entry.automatic) return `${AUTOMATIC_APPROVAL_LABEL}${mailed}`;
  const verb = entry.event === 'approved' ? 'goedgekeurd' : 'afgewezen';
  const lead = entry.revised ? `Herzien naar ${verb}` : verb.replace(/^./, (c) => c.toUpperCase());
  return `${lead} door ${entry.by}${mailed}`;
}
