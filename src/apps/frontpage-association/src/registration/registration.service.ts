import { HttpClient, HttpErrorResponse } from "@angular/common/http";
import { inject, Injectable, InjectionToken } from "@angular/core";
import { firstValueFrom } from "rxjs";
import { ApiResponse, apiFieldErrors } from "../api/api-response";
import { CONTACT_API_BASE_URL } from "../contact/contact-api-config";
import { TURNSTILE_SITE_KEY } from "../contact/turnstile-loader";
import { environment } from "../environments/environment";
import { RegistrationDetails, RegistrationRequest } from "./registration-request";

declare const __REGISTRATION_SUBMISSIONS_ENABLED__: boolean;

export const REGISTRATION_SUBMISSIONS_ENABLED = new InjectionToken<boolean>("REGISTRATION_SUBMISSIONS_ENABLED", {
    providedIn: "root",
    factory: () => typeof __REGISTRATION_SUBMISSIONS_ENABLED__ !== "undefined" &&
        __REGISTRATION_SUBMISSIONS_ENABLED__ === true,
});

// The development server previews validation without delivery; production builds do not.
export const REGISTRATION_PREVIEW = new InjectionToken<boolean>("REGISTRATION_PREVIEW", {
    providedIn: "root",
    factory: () => environment.registrationPreview,
});

@Injectable({ providedIn: "root" })
export class RegistrationService {
    private readonly http = inject(HttpClient);
    private readonly baseUrl = inject(CONTACT_API_BASE_URL).trim().replace(/\/+$/, "");
    private readonly siteKey = inject(TURNSTILE_SITE_KEY).trim();

    readonly available = inject(REGISTRATION_SUBMISSIONS_ENABLED) && !!this.baseUrl && !!this.siteKey;

    async submit(details: RegistrationDetails, turnstileToken: string): Promise<void> {
        if (!this.available || !turnstileToken) throw new Error("Registratie is niet beschikbaar.");
        const body: RegistrationRequest = { ...details, source: "association", turnstileToken };
        const response = await firstValueFrom(
            this.http.post<ApiResponse<null>>(`${this.baseUrl}/registrations`, body, { observe: "response" }),
        );

        if (response.status !== 200 || response.body?.data !== null ||
            response.body.error !== null || !response.body.trace?.traceId) {
            throw new Error("Onverwacht antwoord bij inschrijving.");
        }
    }

    fieldErrors(error: unknown): readonly string[] {
        return Object.keys(apiFieldErrors(error));
    }

    failureMessage(error: unknown): string {
        if (error instanceof HttpErrorResponse && error.status === 403) {
            return "De beveiligingscontrole is verlopen of geweigerd. Probeer het opnieuw.";
        }
        return "Het versturen is niet gelukt. Je gegevens staan nog in het formulier. Probeer het opnieuw.";
    }
}
