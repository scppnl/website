import { TURNSTILE_SITE_KEY } from "./turnstile-loader";
import { TestBed } from "@angular/core/testing";
import { provideHttpClient } from "@angular/common/http";
import {
    provideHttpClientTesting,
    HttpTestingController,
} from "@angular/common/http/testing";
import { ContactMessageService } from "./contact-message.service";
import { CONTACT_API_BASE_URL } from "./contact-api-config";
import { apiBody, apiErrorBody } from "../api/api-response-testing";

const message = {
    name: "Jan",
    email: "jan@example.nl",
    message: "Hallo",
    childName: "Piet",
};

describe("ContactMessageService", () => {
    beforeEach(() =>
        TestBed.configureTestingModule({
            providers: [
                { provide: TURNSTILE_SITE_KEY, useValue: "test-site-key" },
                provideHttpClient(),
                provideHttpClientTesting(),
                {
                    provide: CONTACT_API_BASE_URL,
                    useValue: "http://localhost:5081/",
                },
            ],
        }),
    );
    afterEach(() => TestBed.inject(HttpTestingController).verify());

    it("posts the complete payload and fixed source, awaiting the response", async () => {
        let done = false;
        const pending = TestBed.inject(ContactMessageService)
            .submit(message, "test-token")
            .then(() => {
                done = true;
            });
        const request = TestBed.inject(HttpTestingController).expectOne(
            "http://localhost:5081/contact",
        );
        expect(request.request.method).toBe("POST");
        expect(request.request.body).toEqual({
            ...message,
            turnstileToken: "test-token",
            source: "association",
        });
        expect(done).toBe(false);
        request.flush(apiBody(), { status: 200, statusText: "OK" });
        await pending;
        expect(done).toBe(true);
    });

    it("rejects HTTP and network failures", async () => {
        for (const network of [false, true]) {
            const pending = TestBed.inject(ContactMessageService).submit(
                message,
                "test-token",
            );
            const assertion = expect(pending).rejects.toBeTruthy();
            const request = TestBed.inject(HttpTestingController).expectOne(
                "http://localhost:5081/contact",
            );
            if (network) request.error(new ProgressEvent("error"));
            else
                request.flush(
                    apiErrorBody(400, "validation-failed", { name: ["invalid"] }),
                    { status: 400, statusText: "Bad Request" },
                );
            await assertion;
        }
    });

    it("does not post when the API URL is unconfigured", async () => {
        TestBed.overrideProvider(CONTACT_API_BASE_URL, { useValue: "" });
        const service = TestBed.inject(ContactMessageService);
        expect(service.available).toBe(false);
        await expect(service.submit(message, "test-token")).rejects.toThrow(
            "not configured",
        );
        TestBed.inject(HttpTestingController).expectNone(() => true);
    });
    it("does not post when the site key is unconfigured", async () => {
        TestBed.overrideProvider(TURNSTILE_SITE_KEY, { useValue: "" });
        const service = TestBed.inject(ContactMessageService);
        expect(service.available).toBe(false);
        await expect(service.submit(message, "test-token")).rejects.toThrow(
            "not configured",
        );
        TestBed.inject(HttpTestingController).expectNone(() => true);
    });
});
