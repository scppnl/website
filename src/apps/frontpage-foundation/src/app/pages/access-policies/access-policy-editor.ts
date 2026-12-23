import {
  Component,
  computed,
  effect,
  inject,
  input,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, ReactiveFormsModule } from '@angular/forms';
import {
  AccessPolicy,
  campMaximum,
  clockTime,
  durationLabel,
  firstDaytimeMinute,
  lastDaytimeMinute,
  maximumGroups,
  maximumMonthlyLimit,
  minuteOptions,
  ordinaryMaximum,
  policyModes,
  toggleValue,
  validGroup,
  warehouseLocks,
  weekdays,
} from '../../access-policies/access-policy';
import { policyIssues } from '../../access-policies/access-policy-evaluator';
import { lockAccessPage } from '../../content/site-content';
import { AccessRequestCategory } from '../../lock-access/access-request-category';

const tooManyGroups = `Je kunt hoogstens ${maximumGroups} groepen per categorie kiezen.`;

@Component({
  selector: 'app-access-policy-editor',
  imports: [ReactiveFormsModule],
  templateUrl: './access-policy-editor.html',
  styleUrls: ['./policy-controls.scss', './access-policy-editor.scss'],
})
export class AccessPolicyEditor {
  readonly category = input.required<AccessRequestCategory>();
  readonly policy = input.required<AccessPolicy>();
  readonly groups = input.required<readonly string[]>();
  readonly policyChange = output<AccessPolicy>();

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    mode: this.fb.control<AccessPolicy['mode']>('review'),
    groups: this.fb.control<AccessPolicy['groups']>([]),
    monthlyLimit: new FormControl<number | null>(null),
    days: this.fb.control<AccessPolicy['days']>([]),
    start: firstDaytimeMinute,
    end: lastDaytimeMinute,
    maximumDuration: 60,
    locks: this.fb.control<AccessPolicy['locks']>([]),
    allowOvernight: false,
  });
  protected readonly groupAddress = this.fb.control('');
  protected readonly groupError = signal('');
  protected readonly groupLimit = signal('');
  /** Open while there is no group to tick, and it stays open while groups are added. */
  protected readonly adding = linkedSignal<number, boolean>({
    source: () => this.groups().length,
    computation: (count, previous) => previous?.value === true || count === 0,
  });
  protected readonly modes = policyModes;
  protected readonly weekdays = weekdays;
  protected readonly locks = lockAccessPage.locks;
  protected readonly startOptions = minuteOptions(firstDaytimeMinute, lastDaytimeMinute - 15, 15);
  protected readonly endOptions = minuteOptions(firstDaytimeMinute + 15, lastDaytimeMinute, 15);
  protected readonly clock = clockTime;
  protected readonly duration = durationLabel;
  protected readonly isCamp = computed(() => this.category() === 'kamp');
  protected readonly durationOptions = computed(() => {
    const step = this.isCamp() ? 60 : 30;
    return minuteOptions(step, this.isCamp() ? campMaximum : ordinaryMaximum, step);
  });
  protected readonly issues = computed(() => policyIssues(this.category(), this.policy()));
  protected readonly limitError = computed(() => {
    const message = this.issues().find(({ code }) => code === 'limit-invalid')?.message;
    if (message) return message;
    return (this.policy().monthlyLimit ?? 0) > maximumMonthlyLimit
      ? `Vul een positief geheel aantal aanvragen per maand in, van 1 tot en met ${maximumMonthlyLimit}.`
      : '';
  });
  protected readonly otherIssues = computed(() =>
    this.issues().filter(({ code }) => code !== 'limit-invalid'),
  );
  protected readonly warehouseSelected = computed(() =>
    this.policy().locks.some((lock) => warehouseLocks.includes(lock)),
  );
  protected readonly summary = computed(() => {
    const rule = this.policy();
    if (rule.mode === 'block') return 'Aanvragen in deze categorie worden niet aangenomen.';
    if (rule.mode === 'review') return 'Elke aanvraag in deze categorie gaat naar een beheerder.';
    if (this.issues().length) return 'Zolang de regel onvolledig is, beslist een beheerder.';
    if (this.isCamp()) {
      const nights = rule.allowOvernight
        ? 'Ook de tussenliggende nachten tellen mee.'
        : 'Bij overnachting beslist een beheerder.';
      return `Alle kampdagen moeten geselecteerd zijn. Maximaal ${durationLabel(rule.maximumDuration)}. ${nights}`;
    }
    const days =
      rule.days.length === 7
        ? 'Elke dag'
        : [...rule.days]
            .sort()
            .map((day) => weekdays[day])
            .join(', ');
    return `${days} · ${clockTime(rule.start)}–${clockTime(rule.end)} · maximaal ${durationLabel(rule.maximumDuration)} per keer. Buiten de regel beslist een beheerder.`;
  });

  constructor() {
    effect(() => this.form.setValue(this.policy(), { emitEvent: false }));
    this.form.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.policyChange.emit(this.form.getRawValue()));
    this.groupAddress.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.groupError.set(''));
  }

  protected toggle<T>(control: FormControl<readonly T[]>, value: T): void {
    control.setValue(toggleValue(control.value, value));
  }

  protected toggleGroup(group: string, event: Event): void {
    const selected = this.form.controls.groups.value;
    if (!selected.includes(group) && selected.length >= maximumGroups) {
      (event.target as HTMLInputElement).checked = false;
      this.groupLimit.set(tooManyGroups);
      return;
    }
    this.groupLimit.set('');
    this.toggle(this.form.controls.groups, group);
  }

  protected addGroup(): void {
    const address = this.groupAddress.value.trim().toLowerCase();
    if (!validGroup(address)) {
      this.groupError.set('Vul een geldig groepsadres in.');
      return;
    }
    if (this.form.controls.groups.value.includes(address)) {
      this.groupError.set('Deze groep is al geselecteerd.');
      return;
    }
    if (this.form.controls.groups.value.length >= maximumGroups) {
      this.groupError.set(tooManyGroups);
      return;
    }
    this.form.controls.groups.setValue([...this.form.controls.groups.value, address]);
    this.groupAddress.reset();
  }
}
