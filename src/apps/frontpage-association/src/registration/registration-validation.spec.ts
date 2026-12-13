import { FormControl, FormGroup } from "@angular/forms";
import { calendarDate, iban, normalizeIban, normalizePostcode, optionalGuardian, postcode } from "./registration-validation";

describe("registration validation", () => {
    it("validates and formats Dutch postcodes", () => {
        expect(normalizePostcode("1234ab")).toBe("1234 AB");
        const control = new FormControl("1234ab", postcode);
        expect(control.valid).toBe(true);
        for (const bad of ["0123 AB", "123 AB", "1234 A", "1234 A2", "1234 ABC"]) {
            control.setValue(bad);
            expect(control.errors).toEqual({ postcode: true });
        }
    });

    it("accepts normalized domestic and foreign IBANs with a valid checksum", () => {
        expect(normalizeIban("nl91 abna 0417 1643 00")).toBe("NL91ABNA0417164300");
        const control = new FormControl("nl91 abna 0417 1643 00", iban);
        expect(control.valid).toBe(true);
        control.setValue("DE89 3704 0044 0532 0130 00");
        expect(control.valid).toBe(true);
        for (const bad of ["NL01 ABNA 0417 1643 00", "NL91 ABNA 0417+1643 00", "NL91ABNA", "NL54ABNA04171643000000"]) {
            control.setValue(bad);
            expect(control.errors).toEqual({ iban: true });
        }
    });

    it("checks calendar dates and the birth date limit", () => {
        const control = new FormControl("", calendarDate(() => "2026-12-13"));
        expect(control.valid).toBe(true);
        control.setValue("2024-02-29");
        expect(control.valid).toBe(true);
        control.setValue("2025-02-29");
        expect(control.errors).toEqual({ date: true });
        control.setValue("2026-12-13");
        expect(control.valid).toBe(true);
        control.setValue("2026-12-14");
        expect(control.errors).toEqual({ futureDate: true });
    });

    it("requires a second guardian's name and at least one contact method when present", () => {
        const guardian = new FormGroup({
            name: new FormControl("", { nonNullable: true }),
            phone: new FormControl("", { nonNullable: true }),
            email: new FormControl("", { nonNullable: true }),
            relationship: new FormControl<string | null>(null),
        }, optionalGuardian);
        expect(guardian.valid).toBe(true);
        guardian.patchValue({ relationship: "ouder" });
        expect(guardian.errors).toEqual({ guardianName: true, guardianContact: true });
        guardian.patchValue({ name: "Rosa", phone: " " });
        expect(guardian.errors).toEqual({ guardianContact: true });
        guardian.patchValue({ phone: "0612345678" });
        expect(guardian.valid).toBe(true);
        guardian.patchValue({ phone: "", email: "r@example.nl" });
        expect(guardian.valid).toBe(true);
        guardian.patchValue({ name: " " });
        expect(guardian.errors).toEqual({ guardianName: true });
    });
});
