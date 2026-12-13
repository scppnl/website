import { provideHttpClient, HttpErrorResponse } from "@angular/common/http";
import { HttpTestingController, provideHttpClientTesting } from "@angular/common/http/testing";
import { TestBed } from "@angular/core/testing";
import { apiBody, apiErrorBody } from "../api/api-response-testing";
import { CONTACT_API_BASE_URL } from "../contact/contact-api-config";
import { TURNSTILE_SITE_KEY } from "../contact/turnstile-loader";
import { RegistrationDetails } from "./registration-request";
import { REGISTRATION_SUBMISSIONS_ENABLED, RegistrationService } from "./registration.service";

const origin = "https://api.blokhutdewildert.nl";
const details: RegistrationDetails = {
    registrationDate: "2026-12-13", section: "welpen", firstName: "Sam", initials: "S.",
    lastName: "Voorbeeld", address: "Voorbeeldstraat 1", postalCode: "1234 AB", city: "Bergen op Zoom",
    guardian1: { name: "Rosa", relationship: "ouder", phone: "0612345678", email: "r@example.nl" },
    photoConsent: false, directDebit: false,
    declaration: { name: "Rosa", date: "2026-12-13", place: "Bergen op Zoom", agreed: true },
};

describe("registration API service", () => {
    beforeEach(() => {
        TestBed.configureTestingModule({
            providers: [
                provideHttpClient(), provideHttpClientTesting(),
                { provide: CONTACT_API_BASE_URL, useValue: ` ${origin}/ ` },
                { provide: TURNSTILE_SITE_KEY, useValue: "test-key" },
                { provide: REGISTRATION_SUBMISSIONS_ENABLED, useValue: true },
            ],
        });
    });
    afterEach(() => TestBed.inject(HttpTestingController).verify());

    it("posts the typed request to /registrations and accepts the success envelope", async () => {
        const result = TestBed.inject(RegistrationService).submit(details, "token");
        const request = TestBed.inject(HttpTestingController).expectOne(`${origin}/registrations`);
        expect(request.request.method).toBe("POST");
        expect(request.request.body).toEqual({ ...details, source: "association", turnstileToken: "token" });
        request.flush(apiBody());
        await expect(result).resolves.toBeUndefined();
    });

    it("does not report success for a response without a success envelope", async () => {
        const result = TestBed.inject(RegistrationService).submit(details, "token");
        TestBed.inject(HttpTestingController).expectOne(`${origin}/registrations`).flush(null, {
            status: 204, statusText: "No Content",
        });
        await expect(result).rejects.toThrow("Onverwacht antwoord bij inschrijving.");
    });

    it("reads dotted field keys from the shared error envelope", () => {
        const error = new HttpErrorResponse({
            status: 400,
            error: apiErrorBody(400, "validation-failed", { "guardian1.email": ["Invalid"], "declaration.date": ["Invalid"] }),
        });
        expect(TestBed.inject(RegistrationService).fieldErrors(error)).toEqual(["guardian1.email", "declaration.date"]);
    });

    it.each([
        { provide: REGISTRATION_SUBMISSIONS_ENABLED, useValue: false },
        { provide: CONTACT_API_BASE_URL, useValue: "" },
        { provide: TURNSTILE_SITE_KEY, useValue: "" },
    ])("blocks requests with disabled or incomplete configuration ($provide)", async (provider) => {
        TestBed.overrideProvider(provider.provide, { useValue: provider.useValue });
        const service = TestBed.inject(RegistrationService);
        expect(service.available).toBe(false);
        await expect(service.submit(details, "token")).rejects.toThrow("Registratie is niet beschikbaar.");
        TestBed.inject(HttpTestingController).expectNone(`${origin}/registrations`);
    });
});
