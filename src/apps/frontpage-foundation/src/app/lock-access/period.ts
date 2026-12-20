/** The request carries `YYYY-MM-DDTHH:mm` without an offset, so every check and every displayed value uses the clubhouse zone too. */
export const CLUBHOUSE_TIME_ZONE = 'Europe/Amsterdam';

const DATE = /^(\d{4})-(\d{2})-(\d{2})$/;
const TIME = /^(\d{2}):(\d{2})(?::\d{2})?$/;

const MONTHS = [
  'januari',
  'februari',
  'maart',
  'april',
  'mei',
  'juni',
  'juli',
  'augustus',
  'september',
  'oktober',
  'november',
  'december',
];
const WEEKDAYS = ['zondag', 'maandag', 'dinsdag', 'woensdag', 'donderdag', 'vrijdag', 'zaterdag'];

let clubhouseParts: Intl.DateTimeFormat | undefined;

function wallClockAt(instant: number): { date: string; time: string; utc: number } {
  clubhouseParts ??= new Intl.DateTimeFormat('en-US', {
    timeZone: CLUBHOUSE_TIME_ZONE,
    hourCycle: 'h23',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  });
  const part = Object.fromEntries(
    clubhouseParts.formatToParts(new Date(instant)).map(({ type, value }) => [type, value]),
  );
  return {
    date: `${part['year']}-${part['month']}-${part['day']}`,
    time: `${part['hour']}:${part['minute']}`,
    // The same wall-clock reading, as if it were UTC.
    utc: Date.UTC(
      Number(part['year']),
      Number(part['month']) - 1,
      Number(part['day']),
      Number(part['hour']),
      Number(part['minute']),
      Number(part['second']),
    ),
  };
}

function clubhouseOffset(instant: number): number {
  const whole = instant - (instant % 1000);
  return wallClockAt(whole).utc - whole;
}

export function clubhouseNow(now = Date.now()): { date: string; time: string } {
  const { date, time } = wallClockAt(now);
  return { date, time };
}

function wallClockAsUtc(date: string, time: string): number | null {
  const day = DATE.exec(date);
  const clock = TIME.exec(time);
  if (!day || !clock) {
    return null;
  }
  const [year, month, dom] = [Number(day[1]), Number(day[2]), Number(day[3])];
  const [hours, minutes] = [Number(clock[1]), Number(clock[2])];
  const value = new Date(Date.UTC(year, month - 1, dom, hours, minutes));
  const exact =
    value.getUTCFullYear() === year &&
    value.getUTCMonth() === month - 1 &&
    value.getUTCDate() === dom &&
    value.getUTCHours() === hours &&
    value.getUTCMinutes() === minutes;
  return exact ? value.getTime() : null;
}

/** A time skipped by the spring clock change moves forward by the hour it skips; a time that occurs twice in autumn means the second occurrence. */
export function clubhouseInstant(date: string, time: string): Date | null {
  const wall = wallClockAsUtc(date, time);
  if (wall === null) {
    return null;
  }
  const first = wall - clubhouseOffset(wall);
  const second = wall - clubhouseOffset(first);
  return new Date(second);
}

/** Bold takes local times without an offset, so such a time cannot be sent: it would name two moments. */
export function isAmbiguousClubhouseTime(date: string, time: string): boolean {
  const wall = wallClockAsUtc(date, time);
  if (wall === null) {
    return false;
  }
  const day = 24 * 60 * 60 * 1000;
  const [before, after] = [clubhouseOffset(wall - day), clubhouseOffset(wall + day)];
  if (before === after) {
    return false;
  }
  return [before, after].every((offset) => clubhouseOffset(wall - offset) === offset);
}

/** From this clubhouse hour on, access requests are denied by default unless the reason explains them. */
export const LATE_ACCESS_HOUR = '22:00';

export const LATE_ACCESS_END_HOUR = '08:00';

/** Wall-clock times compare as text. */
export function runsPastLateHour(
  startDate: string,
  startTime: string,
  endDate: string,
  endTime: string,
): boolean {
  const [start, end] = [clubhouseInstant(startDate, startTime), clubhouseInstant(endDate, endTime)];
  if (!start || !end || end <= start) {
    return false;
  }
  return (
    toLocalIso(startDate, startTime) < toLocalIso(startDate, LATE_ACCESS_END_HOUR) ||
    toLocalIso(endDate, endTime) > toLocalIso(startDate, LATE_ACCESS_HOUR)
  );
}

export function toLocalIso(date: string, time: string): string {
  return `${date}T${time.slice(0, 5)}`;
}

export function formatDay(date: string, withYear = false): string {
  const [year, month, day] = date.split('-').map(Number);
  const weekday = new Date(Date.UTC(year, month - 1, day)).getUTCDay();
  return `${WEEKDAYS[weekday]} ${day} ${MONTHS[month - 1]}${withYear ? ` ${year}` : ''}`;
}

export function formatPeriod(
  startDate: string,
  startTime: string,
  endDate: string,
  endTime: string,
): string {
  const [from, to] = [startTime.slice(0, 5), endTime.slice(0, 5)];
  return startDate === endDate
    ? `${formatDay(startDate)}, ${from} – ${to}`
    : `${formatDay(startDate)} ${from} – ${formatDay(endDate)} ${to}`;
}

export function formatDuration(start: Date, end: Date): string {
  const total = Math.round((end.getTime() - start.getTime()) / 60_000);
  const days = Math.floor(total / 1440);
  const hours = Math.floor((total % 1440) / 60);
  const minutes = total % 60;
  const parts = [
    days ? `${days} ${days === 1 ? 'dag' : 'dagen'}` : '',
    hours ? `${hours} uur` : '',
    minutes ? `${minutes} ${minutes === 1 ? 'minuut' : 'minuten'}` : '',
  ].filter(Boolean);
  if (parts.length === 0) {
    return '0 minuten';
  }
  return parts.length === 1
    ? parts[0]
    : `${parts.slice(0, -1).join(', ')} en ${parts[parts.length - 1]}`;
}
