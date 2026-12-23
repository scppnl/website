import { Component, computed, effect, inject, input, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, ReactiveFormsModule } from '@angular/forms';
import { map } from 'rxjs';
import {
  AccessPolicy,
  clockTime,
  durationLabel,
  minuteOptions,
  minutesPerDay,
  saturday,
  toggleValue,
  weekdays,
} from '../../access-policies/access-policy';
import {
  evaluateAccessPolicy,
  PolicySimulationRequest,
  requestDuration,
} from '../../access-policies/access-policy-evaluator';
import { lockAccessPage } from '../../content/site-content';
import {
  ACCESS_REQUEST_CATEGORIES,
  AccessRequestCategory,
} from '../../lock-access/access-request-category';
import { LockId } from '../../lock-access/lock-access-request';
import { Icon } from '../../shared/icon/icon';

const verdicts = {
  unavailable: 'Indienen is niet mogelijk',
  invalid: 'Controleer de proefaanvraag',
  blocked: 'Geblokkeerd',
  review: 'Beheerder beslist over de hele aanvraag',
  approved: 'Automatisch goedgekeurd',
} as const;

@Component({
  selector: 'app-access-policy-simulator',
  imports: [ReactiveFormsModule, Icon],
  templateUrl: './access-policy-simulator.html',
  styleUrls: ['./policy-controls.scss', './access-policy-simulator.scss'],
})
export class AccessPolicySimulator {
  readonly category = input.required<AccessRequestCategory>();
  readonly policy = input.required<AccessPolicy>();
  readonly groups = input.required<readonly string[]>();

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    group: this.fb.control(''),
    approvedThisMonth: new FormControl<number | null>(0),
    day: this.fb.group({ startDay: saturday, start: 9 * 60, end: 10 * 60 }),
    camp: this.fb.group({ startDay: 4, start: 18 * 60, end: 12 * 60, departureOffset: 2 }),
    locks: this.fb.control<readonly LockId[]>(['voordeur-grote-gebouw']),
    overlapsRental: false,
  });
  private readonly inputValues = toSignal(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() },
  );
  protected readonly isCamp = computed(() => this.category() === 'kamp');
  protected readonly request = computed<PolicySimulationRequest>(() => {
    const { day, camp, ...common } = this.inputValues();
    const period = this.isCamp() ? camp : { ...day, departureOffset: 0 };
    return {
      ...common,
      ...period,
      startDay: this.category() === 'draaidag' ? saturday : period.startDay,
    };
  });
  protected readonly weekdays = weekdays;
  protected readonly locks = lockAccessPage.locks;
  protected readonly startTimes = minuteOptions(0, minutesPerDay - 15, 15);
  protected readonly endTimes = minuteOptions(15, minutesPerDay, 15);
  protected readonly clock = clockTime;
  protected readonly duration = durationLabel;
  protected readonly verdicts = verdicts;
  protected readonly elapsed = computed(() => requestDuration(this.request()));
  protected readonly departureDays = computed(() =>
    Array.from({ length: 8 }, (_, offset) => ({
      offset,
      label:
        weekdays[(this.request().startDay + offset) % 7] +
        (offset === 0 ? ' · dezelfde dag' : offset === 1 ? ' · 1 nacht' : ` · ${offset} nachten`),
    })),
  );
  protected readonly result = computed(() =>
    evaluateAccessPolicy(this.category(), this.policy(), this.request()),
  );
  protected readonly period = computed(() => {
    const preview = this.request();
    const day = weekdays[preview.startDay];
    const endDay = weekdays[(preview.startDay + preview.departureOffset) % 7].toLowerCase();
    return this.isCamp()
      ? `${day} ${clockTime(preview.start)} – ${endDay} ${clockTime(preview.end)}`
      : `${day} ${clockTime(preview.start)}–${clockTime(preview.end)}`;
  });
  protected readonly approval = computed(
    () =>
      `${ACCESS_REQUEST_CATEGORIES[this.category()].label} · ${this.period()} · ${this.request()
        .locks.map((id) => this.lockLabel(id))
        .join(', ')}`,
  );
  protected readonly quota = computed(() => {
    const limit = this.policy().monthlyLimit;
    const used = this.request().approvedThisMonth;
    if (
      this.policy().mode !== 'auto' ||
      limit === null ||
      limit < 1 ||
      !Number.isSafeInteger(limit) ||
      used === null ||
      used < 0 ||
      !Number.isSafeInteger(used) ||
      this.request().overlapsRental
    )
      return null;
    return {
      limit,
      used,
      filled: Math.min(100, (100 * used) / limit),
      remaining: Math.max(0, limit - used),
    };
  });
  protected readonly campDays = computed(() => {
    const { startDay, start, end, departureOffset } = this.request();
    if (this.elapsed() <= 0) return [];
    return Array.from({ length: departureOffset + 1 }, (_, offset) => {
      const from = offset === 0 ? start : 0;
      const to = offset === departureOffset ? end : minutesPerDay;
      return { label: weekdays[(startDay + offset) % 7].slice(0, 2), from, to };
    });
  });
  protected readonly timeline = computed(() => {
    const rule = this.policy();
    const { start, end, startDay, overlapsRental } = this.request();
    return (
      !this.isCamp() &&
      rule.mode === 'auto' &&
      end > start &&
      rule.end > rule.start &&
      rule.days.includes(startDay) &&
      !overlapsRental
    );
  });

  constructor() {
    effect(() => {
      if (this.category() === 'kamp' || this.form.controls.day.dirty) return;
      // Category rules seed the example until the manager enters a period to compare.
      const rule = untracked(this.policy);
      const start = rule.end > rule.start ? rule.start : 9 * 60;
      const end =
        rule.end > rule.start
          ? Math.min(rule.end, start + rule.maximumDuration, start + 60)
          : 10 * 60;
      this.form.controls.day.setValue({ startDay: rule.days[0] ?? saturday, start, end });
    });
    // The shown rule seeds the group until the manager picks one, which then stays for as long as it is listed.
    effect(() => {
      const groups = this.groups();
      const first = this.policy().groups[0] ?? '';
      const input = this.form.controls.group;
      untracked(() => {
        if (input.dirty && (!input.value || groups.includes(input.value))) return;
        input.markAsPristine();
        if (input.value !== first) input.setValue(first);
      });
    });
  }

  protected toggleLock(lock: LockId): void {
    this.form.controls.locks.setValue(toggleValue(this.form.controls.locks.value, lock));
  }

  protected lockLabel(id: string): string {
    return this.locks.find((lock) => lock.id === id)?.name ?? id;
  }

  protected position(minutes: number): number {
    return (minutes * 100) / minutesPerDay;
  }
}
