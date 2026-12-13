import {
    afterNextRender, Component, effect, ElementRef, inject, Injector, signal, viewChild,
} from "@angular/core";
import { NgTemplateOutlet } from "@angular/common";
import { takeUntilDestroyed } from "@angular/core/rxjs-interop";
import {
    FormControl, NonNullableFormBuilder, ReactiveFormsModule, ValidatorFn, Validators,
} from "@angular/forms";
import { requiredText, trimmedMaxLength } from "../contact/contact-validation";
import { TurnstileWidget } from "../contact/turnstile-widget";
import { currentDate } from "../current-date";
import { RegistrationDetails, Relationship, Speltak } from "./registration-request";
import { googleFormUrl } from "./google-form";
import { REGISTRATION_PREVIEW, RegistrationService } from "./registration.service";
import {
    calendarDate, iban, normalizeIban, normalizePostcode, optionalGuardian, postcode,
    registrationEmail, registrationError, registrationLimits as limits,
} from "./registration-validation";

type TextField = {
    key: string;
    label: string;
    control: FormControl<string>;
    type?: "text" | "textarea" | "date" | "email" | "tel";
    autocomplete?: string;
    max?: number;
    required?: boolean;
    hint?: string;
    wide?: boolean;
};

@Component({
    selector: "registration-form",
    imports: [NgTemplateOutlet, ReactiveFormsModule, TurnstileWidget],
    templateUrl: "./registration-form.html",
    styleUrl: "./registration-form.css",
})
export class RegistrationForm {
    private readonly service = inject(RegistrationService);
    private readonly fb = inject(NonNullableFormBuilder);
    private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
    private readonly injector = inject(Injector);
    private readonly date = currentDate();
    private readonly widget = viewChild(TurnstileWidget);

    protected readonly available = this.service.available;
    protected readonly preview = inject(REGISTRATION_PREVIEW);
    protected readonly googleForm = googleFormUrl;
    protected readonly ready = signal(false);
    protected readonly token = signal<string | null>(null);
    protected readonly status = signal<"idle" | "pending" | "valid" | "success" | "error">("idle");
    protected readonly feedback = signal("");
    protected readonly sections = [
        { value: "bevers", name: "Bevers", age: "(4,5 - 7 jaar)" },
        { value: "welpen", name: "Welpen", age: "(7 - 11 jaar)" },
        { value: "scouts", name: "Scouts", age: "(11 - 15 jaar)" },
        { value: "explorers", name: "Explorers", age: "(15 - 18 jaar)" },
        { value: "roverscouts", name: "Roverscouts", age: "(18 - 21 jaar)" },
        { value: "plusscouts", name: "Plusscouts", age: "(> 18 jaar)" },
    ] as const;
    protected readonly relationships = [
        { value: "ouder", label: "Ouder" },
        { value: "voogd", label: "Voogd / verzorger" },
        { value: "anders", label: "Anders" },
    ] as const;
    protected readonly directDebitOptions = [
        { value: true, label: "Ja, ik geef toestemming om de contributie via automatische incasso af te schrijven" },
        { value: false, label: "Nee, ik ontvang graag een digitale factuur per kwartaal om de contributie te voldoen" },
    ] as const;

    protected readonly form = this.fb.group({
        registrationDate: this.fb.control(this.date().today, [requiredText, calendarDate()]),
        section: new FormControl<Speltak | null>(null, Validators.required),
        firstName: this.text(limits.name, true),
        initials: this.text(limits.initials, true),
        lastName: this.text(limits.name, true),
        dateOfBirth: this.fb.control("", calendarDate(() => this.date().today)),
        address: this.text(limits.address, true),
        postalCode: this.text(limits.postalCode, true, postcode),
        city: this.text(limits.city, true),
        guardian1: this.guardian(true),
        guardian2: this.guardian(false),
        photoConsent: new FormControl<boolean | null>(null, Validators.required),
        directDebit: new FormControl<boolean | null>(null, Validators.required),
        bank: this.fb.group({
            iban: this.text(limits.iban, true, iban),
            accountHolder: this.text(limits.name, true),
        }),
        declaration: this.fb.group({
            name: this.text(limits.name, true),
            date: this.fb.control(this.date().today, [requiredText, calendarDate()]),
            place: this.text(limits.place, true),
            agreed: this.fb.control(false, Validators.requiredTrue),
        }),
    });

    protected readonly fields = this.form.controls;
    protected readonly registrationDate: TextField = {
        key: "registrationDate", label: "Inschrijfdatum", control: this.fields.registrationDate,
        type: "date", required: true,
    };
    protected readonly memberFields: TextField[] = [
        { key: "firstName", label: "Voornaam", control: this.fields.firstName, max: limits.name,
          autocomplete: "section-lid given-name", required: true },
        { key: "initials", label: "Voorletters", control: this.fields.initials, max: limits.initials, required: true },
        { key: "lastName", label: "Achternaam", control: this.fields.lastName, max: limits.name,
          autocomplete: "section-lid family-name", hint: "Inclusief tussenvoegsels", required: true },
        { key: "dateOfBirth", label: "Geboortedatum", control: this.fields.dateOfBirth,
          type: "date", autocomplete: "section-lid bday" },
        { key: "address", label: "Adres", control: this.fields.address, max: limits.address,
          type: "textarea", autocomplete: "section-lid street-address", hint: "Straat en huisnummer",
          required: true, wide: true },
        { key: "postalCode", label: "Postcode", control: this.fields.postalCode, max: limits.postalCode,
          autocomplete: "section-lid postal-code", required: true },
        { key: "city", label: "Woonplaats", control: this.fields.city, max: limits.city,
          autocomplete: "section-lid address-level2", required: true },
    ];
    protected readonly guardians = [
        this.guardianFields(1, this.fields.guardian1.controls),
        this.guardianFields(2, this.fields.guardian2.controls),
    ];
    protected readonly bankFields: TextField[] = [
        { key: "iban", label: "Bankrekeningnummer voor incasso", control: this.fields.bank.controls.iban,
          max: limits.iban, hint: "Vul je IBAN in, met of zonder spaties.", required: true, wide: true },
        { key: "accountHolder", label: "Tenaamstelling bankrekening", control: this.fields.bank.controls.accountHolder,
          max: limits.name, required: true, wide: true },
    ];
    protected readonly declarationFields: TextField[] = [
        { key: "declaration.name", label: "Naam", control: this.fields.declaration.controls.name,
          max: limits.name, autocomplete: "section-akkoord name", required: true, wide: true },
        { key: "declaration.date", label: "Datum", control: this.fields.declaration.controls.date,
          type: "date", required: true },
        { key: "declaration.place", label: "Plaats", control: this.fields.declaration.controls.place,
          max: limits.place, autocomplete: "section-akkoord address-level2", required: true },
    ];

    constructor() {
        afterNextRender(() => this.ready.set(true));
        this.fields.bank.disable();
        this.fields.directDebit.valueChanges.pipe(takeUntilDestroyed()).subscribe((choice) => {
            if (choice === true) {
                this.fields.bank.enable();
            } else {
                this.fields.bank.reset();
                this.fields.bank.disable();
            }
        });
        this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
            if (this.status() === "valid" || this.status() === "success") this.status.set("idle");
        });

        effect(() => {
            const today = this.date().today;
            for (const control of [this.fields.registrationDate, this.fields.declaration.controls.date]) {
                if (control.pristine && control.value !== today) control.setValue(today);
            }
            this.fields.dateOfBirth.updateValueAndValidity({ emitEvent: false });
        });
    }

    private text(max: number, required = false, ...validators: ValidatorFn[]): FormControl<string> {
        return this.fb.control("", [...(required ? [requiredText] : []), trimmedMaxLength(max), ...validators]);
    }

    private guardian(required: boolean) {
        return this.fb.group({
            name: this.text(limits.name, required),
            relationship: new FormControl<Relationship | null>(null, required ? Validators.required : null),
            phone: this.text(limits.phone, required),
            email: this.text(limits.email, required, registrationEmail),
        }, { validators: required ? null : optionalGuardian });
    }

    private guardianFields(number: 1 | 2, controls: ReturnType<RegistrationForm["guardian"]>["controls"]) {
        const key = `guardian${number}`;
        const autocomplete = `section-ouder${number}`;
        const required = number === 1;
        const name: TextField = {
            key: `${key}.name`, label: `Naam ouder / verzorger ${number}`, control: controls.name,
            max: limits.name, autocomplete: `${autocomplete} name`, required, wide: true,
        };
        const contact: TextField[] = [
            { key: `${key}.phone`, label: required ? "Telefoonnummer ouder / verzorger 1" : "Telefoonnummer ouder/verzorger 2",
              control: controls.phone, type: "tel", max: limits.phone, autocomplete: `${autocomplete} tel`, required },
            { key: `${key}.email`, label: `Emailadres ouder / verzorger ${number}`, control: controls.email,
              type: "email", max: limits.email, autocomplete: `${autocomplete} email`, required },
        ];
        return { number, required, name, contact, relationship: controls.relationship };
    }

    protected textError(field: TextField): string {
        if (field.control.touched && field.control.invalid) return registrationError(field.control);
        if (!this.fields.guardian2.touched) return "";
        if (field.key === "guardian2.name" && this.fields.guardian2.hasError("guardianName")) {
            return "Vul de naam van de tweede ouder of verzorger in.";
        }
        if (field.key === "guardian2.phone" && this.fields.guardian2.hasError("guardianContact")) {
            return "Vul een telefoonnummer of e-mailadres in.";
        }
        return "";
    }

    protected choiceError(control: FormControl, message = "Maak een keuze."): string {
        if (!control.touched || control.valid) return "";
        return control.hasError("server") ? "Controleer dit veld." : message;
    }

    protected maxDate(field: TextField): string | null {
        return field.key === "dateOfBirth" ? this.date().today : null;
    }

    protected normalize(field: TextField): void {
        const value = field.control.value;
        const normalize = field.key === "postalCode" ? normalizePostcode : field.key === "iban" ? normalizeIban : null;
        const normalized = normalize?.(value) ?? value;
        if (normalized !== value) field.control.setValue(normalized);
    }

    protected async submit(): Promise<void> {
        if (!this.ready() || (!this.preview && !this.available) || this.status() === "pending") return;
        this.form.markAllAsTouched();
        if (this.form.invalid) {
            this.status.set("idle");
            this.focusAfterRender("input[aria-invalid=true], textarea[aria-invalid=true]");
            return;
        }

        if (!this.available) {
            this.status.set("valid");
            this.feedback.set("De ingevulde gegevens zijn geldig. Voor een inschrijving gebruik je het huidige inschrijfformulier.");
            return;
        }

        const token = this.token();
        const details = this.details();
        if (!token || !details) return;
        this.status.set("pending");
        try {
            await this.service.submit(details, token);
            const today = this.date().today;
            this.form.reset({ registrationDate: today, declaration: { date: today } });
            this.status.set("success");
            this.feedback.set("Bedankt voor je inschrijving! We hebben de aanmelding ontvangen.");
            this.focusAfterRender(".registration-feedback");
        } catch (error) {
            let hasFieldErrors = false;
            for (const key of this.service.fieldErrors(error)) {
                const control = this.form.get(key === "iban" || key === "accountHolder" ? `bank.${key}` : key);
                if (control instanceof FormControl && control.enabled) {
                    hasFieldErrors = true;
                    control.setErrors({ ...control.errors, server: true });
                    control.markAsTouched();
                }
            }
            this.status.set("error");
            this.feedback.set(hasFieldErrors ? "Controleer de gemarkeerde velden en probeer het opnieuw." :
                this.service.failureMessage(error));
            this.focusAfterRender(hasFieldErrors ? "input[aria-invalid=true], textarea[aria-invalid=true]" :
                ".registration-feedback");
        } finally {
            this.token.set(null);
            this.widget()?.reset();
        }
    }

    private details(): RegistrationDetails | undefined {
        const value = this.form.getRawValue();
        const { section, guardian1, guardian2, photoConsent, directDebit, declaration } = value;
        if (!section || !guardian1.relationship || photoConsent === null || directDebit === null || !declaration.agreed) return;

        return {
            registrationDate: value.registrationDate,
            section,
            firstName: value.firstName.trim(),
            initials: value.initials.trim(),
            lastName: value.lastName.trim(),
            ...(value.dateOfBirth && { dateOfBirth: value.dateOfBirth }),
            address: value.address.trim(),
            postalCode: normalizePostcode(value.postalCode),
            city: value.city.trim(),
            guardian1: {
                name: guardian1.name.trim(),
                relationship: guardian1.relationship,
                phone: guardian1.phone.trim(),
                email: guardian1.email.trim(),
            },
            ...(guardian2.name.trim() && {
                guardian2: {
                    name: guardian2.name.trim(),
                    ...(guardian2.relationship && { relationship: guardian2.relationship }),
                    ...(guardian2.phone.trim() && { phone: guardian2.phone.trim() }),
                    ...(guardian2.email.trim() && { email: guardian2.email.trim() }),
                },
            }),
            photoConsent,
            declaration: { name: declaration.name.trim(), date: declaration.date, place: declaration.place.trim(), agreed: true },
            ...(directDebit ? {
                directDebit: true,
                iban: normalizeIban(value.bank.iban),
                accountHolder: value.bank.accountHolder.trim(),
            } : { directDebit: false }),
        };
    }

    private focusAfterRender(selector: string): void {
        afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus(), {
            injector: this.injector,
        });
    }
}
