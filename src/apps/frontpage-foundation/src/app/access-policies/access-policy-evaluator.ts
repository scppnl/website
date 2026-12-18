import { AccessRequestCategory } from '../lock-access/access-request-category';
import { LockId } from '../lock-access/lock-access-request';
import {
  AccessPolicy,
  campMaximum,
  clockTime,
  durationLabel,
  firstDaytimeMinute,
  lastDaytimeMinute,
  minutesPerDay,
  ordinaryMaximum,
  saturday,
  weekdays,
} from './access-policy';

export interface PolicySimulationRequest {
  readonly group: string;
  readonly approvedThisMonth: number | null;
  readonly startDay: number;
  readonly start: number;
  readonly end: number;
  /** Days elapsed between the arrival and departure dates. */
  readonly departureOffset: number;
  readonly locks: readonly LockId[];
  readonly overlapsRental: boolean;
}

export type PolicyReasonCode =
  | 'rental'
  | 'locks-required'
  | 'period-invalid'
  | 'count-invalid'
  | 'blocked'
  | 'manual'
  | 'groups-required'
  | 'limit-invalid'
  | 'days-required'
  | 'window-invalid'
  | 'duration-invalid'
  | 'group-ineligible'
  | 'month-limit'
  | 'day'
  | 'overnight'
  | 'window'
  | 'night-time'
  | 'duration'
  | 'lock';

export interface PolicyReason {
  readonly code: PolicyReasonCode;
  readonly message: string;
}

export interface PolicySimulationResult {
  readonly outcome: 'unavailable' | 'invalid' | 'blocked' | 'review' | 'approved';
  readonly reasons: readonly PolicyReason[];
}

const reason = (code: PolicyReasonCode, message: string): PolicyReason => ({ code, message });

export function policyIssues(
  category: AccessRequestCategory,
  policy: AccessPolicy,
): PolicyReason[] {
  const problems: PolicyReason[] = [];
  if (!policy.groups.length) {
    problems.push(reason('groups-required', 'Selecteer minstens één e-mailgroep.'));
  }
  if (
    policy.monthlyLimit === null ||
    !Number.isSafeInteger(policy.monthlyLimit) ||
    policy.monthlyLimit < 1
  ) {
    problems.push(
      reason('limit-invalid', 'Vul een positief geheel aantal aanvragen per maand in.'),
    );
  }
  if (!policy.days.length) problems.push(reason('days-required', 'Selecteer minstens één dag.'));
  if (category !== 'kamp' && policy.end <= policy.start) {
    problems.push(reason('window-invalid', 'Kies een eindtijd na de begintijd.'));
  }
  const step = category === 'kamp' ? 60 : 30;
  const maximum = category === 'kamp' ? campMaximum : ordinaryMaximum;
  if (
    policy.maximumDuration < step ||
    policy.maximumDuration > maximum ||
    policy.maximumDuration % step
  ) {
    problems.push(reason('duration-invalid', 'Kies een geldige maximale duur.'));
  }
  if (!policy.locks.length) problems.push(reason('locks-required', 'Selecteer minstens één slot.'));
  return problems;
}

export function requestDuration(request: PolicySimulationRequest): number {
  return request.departureOffset * minutesPerDay + request.end - request.start;
}

/** Evaluates example inputs only. No live request or provider calls are made. */
export function evaluateAccessPolicy(
  category: AccessRequestCategory,
  policy: AccessPolicy,
  request: PolicySimulationRequest,
): PolicySimulationResult {
  if (request.overlapsRental)
    return {
      outcome: 'unavailable',
      reasons: [
        reason(
          'rental',
          'Het clubhuis is verhuurd. Kies een periode buiten de verhuur en het uur ervoor en erna.',
        ),
      ],
    };
  const camp = category === 'kamp';
  const elapsed = requestDuration(request);
  const approved = request.approvedThisMonth;
  const invalid: PolicyReason[] = [];
  if (!request.locks.length) invalid.push(reason('locks-required', 'Kies minstens één slot.'));
  if (
    elapsed <= 0 ||
    (!camp && request.departureOffset !== 0) ||
    (category === 'draaidag' && request.startDay !== saturday)
  ) {
    invalid.push(reason('period-invalid', 'Kies een geldige periode voor deze categorie.'));
  }
  if (approved === null || !Number.isSafeInteger(approved) || approved < 0) {
    invalid.push(
      reason('count-invalid', 'Vul een geheel aantal eerdere goedkeuringen in, vanaf 0.'),
    );
  }
  if (invalid.length) return { outcome: 'invalid', reasons: invalid };
  if (policy.mode === 'block')
    return {
      outcome: 'blocked',
      reasons: [reason('blocked', 'De stichting heeft deze categorie geblokkeerd.')],
    };
  if (policy.mode === 'review')
    return {
      outcome: 'review',
      reasons: [reason('manual', 'De stichting beoordeelt deze categorie zelf.')],
    };

  const reasons = policyIssues(category, policy);
  if (!policy.groups.includes(request.group)) {
    reasons.push(
      reason('group-ineligible', 'De aanvrager is geen lid van een geselecteerde e-mailgroep.'),
    );
  }
  if (approved !== null && policy.monthlyLimit !== null && approved >= policy.monthlyLimit) {
    reasons.push(reason('month-limit', `De maandlimiet van ${policy.monthlyLimit} is bereikt.`));
  }
  const coveredDays = new Set(
    Array.from(
      { length: request.departureOffset + 1 },
      (_, offset) => (request.startDay + offset) % 7,
    ),
  );
  for (const day of coveredDays) {
    if (!policy.days.includes(day))
      reasons.push(reason('day', `${weekdays[day]} valt buiten de regel.`));
  }
  if (camp && request.departureOffset > 0 && !policy.allowOvernight) {
    reasons.push(reason('overnight', 'Automatische goedkeuring voor overnachtingen staat uit.'));
  }
  if (request.start < policy.start || request.end > policy.end) {
    const window = camp
      ? `Aankomst kan vanaf ${clockTime(policy.start)} en vertrek tot ${clockTime(policy.end)}.`
      : `De aanvraag valt buiten ${clockTime(policy.start)}–${clockTime(policy.end)}.`;
    reasons.push(reason('window', window));
  }
  if (
    request.start < firstDaytimeMinute ||
    request.start >= lastDaytimeMinute ||
    request.end <= firstDaytimeMinute ||
    request.end > lastDaytimeMinute
  ) {
    reasons.push(
      reason('night-time', 'Aankomst of vertrek valt buiten de daguren van 08:00 tot 22:00.'),
    );
  }
  if (elapsed > policy.maximumDuration) {
    reasons.push(
      reason(
        'duration',
        `De aanvraag duurt ${durationLabel(elapsed - policy.maximumDuration)} langer dan toegestaan.`,
      ),
    );
  }
  for (const lock of request.locks) {
    if (!policy.locks.includes(lock)) reasons.push(reason('lock', lock));
  }
  return { outcome: reasons.length ? 'review' : 'approved', reasons };
}
