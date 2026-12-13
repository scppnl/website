import { AbstractControl, ValidatorFn } from "@angular/forms";
import { contactError, trimmedEmail } from "../contact/contact-validation";

export const registrationLimits = {
    name: 200,
    initials: 30,
    address: 500,
    postalCode: 7,
    city: 200,
    phone: 50,
    email: 254,
    iban: 42, // Allows a 34-character IBAN entered in groups of four.
    place: 200,
} as const;

export function normalizePostcode(value: string): string {
    return value.trim().toUpperCase().replace(/^([1-9]\d{3}) ?([A-Z]{2})$/, "$1 $2");
}

export const postcode: ValidatorFn = ({ value }: AbstractControl<string>) =>
    !value.trim() || /^[1-9]\d{3} [A-Z]{2}$/.test(normalizePostcode(value)) ? null : { postcode: true };

export function normalizeIban(value: string): string {
    return value.replace(/\s/g, "").toUpperCase();
}

export const iban: ValidatorFn = ({ value }: AbstractControl<string>) => {
    const normalized = normalizeIban(value);
    if (!normalized) return null;
    if (!/^[A-Z]{2}\d{2}[A-Z0-9]{11,30}$/.test(normalized) ||
        (normalized.startsWith("NL") && !/^NL\d{2}[A-Z]{4}\d{10}$/.test(normalized))) {
        return { iban: true };
    }

    let remainder = 0;
    for (const character of normalized.slice(4) + normalized.slice(0, 4)) {
        const digit = Number.parseInt(character, 36);
        remainder = (remainder * (digit < 10 ? 10 : 100) + digit) % 97;
    }
    return remainder === 1 ? null : { iban: true };
};

export const registrationEmail: ValidatorFn = (control) => {
    const value = control.value.trim();
    return trimmedEmail(control) || (value && !/@[^@]+\.[^@]+$/.test(value) ? { email: true } : null);
};

export function calendarDate(latest?: () => string): ValidatorFn {
    return ({ value }: AbstractControl<string>) => {
        if (!value) return null;
        if (!/^\d{4}-\d{2}-\d{2}$/.test(value) || value.startsWith("0000")) return { date: true };
        const date = new Date(value + "T00:00:00Z");
        if (!Number.isFinite(date.getTime()) || date.toISOString().slice(0, 10) !== value) return { date: true };
        return latest && value > latest() ? { futureDate: true } : null;
    };
}

export const optionalGuardian: ValidatorFn = (group) => {
    const name = group.get("name")?.value.trim();
    const phone = group.get("phone")?.value.trim();
    const email = group.get("email")?.value.trim();
    const relationship = group.get("relationship")?.value;
    if (!name && !phone && !email && !relationship) return null;

    const errors = {
        ...(!name && { guardianName: true }),
        ...(!phone && !email && { guardianContact: true }),
    };
    return Object.keys(errors).length ? errors : null;
};

export function registrationError(control: AbstractControl): string {
    if (control.hasError("postcode")) return "Vul een geldige postcode in, bijvoorbeeld 1234 AB.";
    if (control.hasError("iban")) return "Vul een geldig IBAN in.";
    if (control.hasError("date")) return "Vul een geldige datum in.";
    if (control.hasError("futureDate")) return "De geboortedatum mag niet in de toekomst liggen.";
    return contactError(control);
}
