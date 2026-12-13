import { provideHttpClient } from "@angular/common/http";
import { HttpTestingController, provideHttpClientTesting } from "@angular/common/http/testing";
import { TestBed } from "@angular/core/testing";
import { apiBody, apiErrorBody } from "../api/api-response-testing";
import { CONTACT_API_BASE_URL } from "../contact/contact-api-config";
import { TURNSTILE_SITE_KEY, TurnstileLoader, WidgetOptions } from "../contact/turnstile-loader";
import { RegistrationForm } from "./registration-form";
import { REGISTRATION_PREVIEW, REGISTRATION_SUBMISSIONS_ENABLED } from "./registration.service";

const url = "https://api.blokhutdewildert.nl/registrations";

describe("registration form", () => {
    let widgetOptions: WidgetOptions;
    const resetWidget = vi.fn();

    beforeEach(() => {
        resetWidget.mockClear();
        TestBed.configureTestingModule({
            imports: [RegistrationForm],
            providers: [
                provideHttpClient(), provideHttpClientTesting(),
                { provide: CONTACT_API_BASE_URL, useValue: "https://api.blokhutdewildert.nl" },
                { provide: REGISTRATION_SUBMISSIONS_ENABLED, useValue: true },
                { provide: TURNSTILE_SITE_KEY, useValue: "test-key" },
                { provide: TurnstileLoader, useValue: {
                    load: async () => ({
                        render(_container: HTMLElement, options: WidgetOptions) {
                            widgetOptions = options;
                            return "widget";
                        },
                        reset: resetWidget,
                        remove: vi.fn(),
                    }),
                } },
            ],
        });
    });
    afterEach(() => TestBed.inject(HttpTestingController).verify());

    async function setup() {
        const fixture = TestBed.createComponent(RegistrationForm);
        await fixture.whenStable();
        const host = fixture.nativeElement as HTMLElement;
        const input = (id: string) => host.querySelector<HTMLInputElement | HTMLTextAreaElement>(`[id="${id}"]`)!;
        const button = () => host.querySelector<HTMLButtonElement>("button[type=submit]")!;
        const set = (id: string, value: string) => {
            const element = input(id);
            element.value = value;
            element.dispatchEvent(new Event("input", { bubbles: true }));
        };
        const choose = (id: string) => input(id).click();
        const submit = () => host.querySelector("form")!.dispatchEvent(new Event("submit", { bubbles: true, cancelable: true }));
        const fill = () => {
            for (const [id, value] of Object.entries({
                firstName: " Sam ", initials: "S.", lastName: "Voorbeeld", address: "Voorbeeldstraat 1",
                postalCode: "1234ab", city: "Bergen op Zoom", "guardian1.name": "Rosa",
                "guardian1.phone": "0612345678", "guardian1.email": "r@example.nl",
                "declaration.name": "Rosa", "declaration.place": "Bergen op Zoom",
            })) set(id, value);
            choose("section-welpen");
            choose("guardian1.relationship-ouder");
            choose("photoConsent-false");
            choose("directDebit-false");
            choose("declaration.agreed");
        };
        return { fixture, host, input, button, set, choose, submit, fill, http: TestBed.inject(HttpTestingController) };
    }

    it("waits for verification and focuses the first invalid control", async () => {
        const { fixture, input, button, submit, http } = await setup();
        expect(button().disabled).toBe(true);
        widgetOptions.callback("token-1");
        await fixture.whenStable();
        expect(button().disabled).toBe(false);
        submit();
        await fixture.whenStable();
        expect(document.activeElement).toBe(input("section-bevers"));
        expect(input("section-bevers").getAttribute("aria-describedby")).toBe("section-error");
        http.expectNone(url);
    });

    it("keeps local validation available with registration delivery disabled and avoids loading the widget", async () => {
        TestBed.overrideProvider(REGISTRATION_SUBMISSIONS_ENABLED, { useValue: false });
        const { fixture, host, submit, http } = await setup();
        submit();
        await fixture.whenStable();
        expect(host.querySelector("app-turnstile")).toBeNull();
        http.expectNone(url);
    });

    it("lets visitors fill in the form while submission is disabled", async () => {
        TestBed.overrideProvider(REGISTRATION_SUBMISSIONS_ENABLED, { useValue: false });
        TestBed.overrideProvider(REGISTRATION_PREVIEW, { useValue: false });
        const { fixture, host, input, button, set, choose, submit, http } = await setup();
        expect(host.querySelector<HTMLFieldSetElement>("fieldset.registration-controls")!.disabled).toBe(false);

        set("firstName", "Sam");
        expect(input("firstName").value).toBe("Sam");
        input("lastName").dispatchEvent(new Event("blur"));
        input("lastName").focus();
        input("lastName").blur();
        await fixture.whenStable();
        expect(input("lastName").getAttribute("aria-invalid")).toBe("true");

        choose("directDebit-true");
        await fixture.whenStable();
        set("iban", "nl91 abna 0417 1643 00");
        input("iban").dispatchEvent(new Event("blur"));
        await fixture.whenStable();
        expect(input("iban").value).toBe("NL91ABNA0417164300");

        expect(button().disabled).toBe(true);
        expect(button().getAttribute("aria-describedby")).toBe("registration-unavailable");
        expect(host.querySelector<HTMLAnchorElement>("#registration-unavailable a")!.href).toContain("docs.google.com/forms");
        expect(host.querySelector("app-turnstile")).toBeNull();
        const notice = host.querySelector(".registration-notice")!;
        expect(notice.querySelector("a")!.href).toContain("docs.google.com/forms");
        expect(notice.compareDocumentPosition(input("registrationDate")) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
        submit();
        await fixture.whenStable();
        http.expectNone(url);
        // A refused submission must not mark the untouched fields as invalid.
        expect(input("section-bevers").hasAttribute("aria-invalid")).toBe(false);
        expect(input("city").hasAttribute("aria-invalid")).toBe(false);
        expect([...host.querySelectorAll(".registration-error")].map(error => error.id)).toEqual(["lastName-error"]);
    });

    it("requires bank details for direct debit and clears them for invoices", async () => {
        const { fixture, input, button, choose, set, fill, submit, http } = await setup();
        widgetOptions.callback("token-1");
        fill();
        choose("directDebit-true");
        await fixture.whenStable();
        submit();
        await fixture.whenStable();
        expect(document.activeElement).toBe(input("iban"));
        expect(input("iban").getAttribute("aria-invalid")).toBe("true");
        http.expectNone(url);
        set("iban", "nl91 abna 0417 1643 00");
        set("accountHolder", "Rosa");
        choose("directDebit-false");
        await fixture.whenStable();
        expect(input("iban")).toBeNull();
        choose("directDebit-true");
        await fixture.whenStable();
        expect(input("iban").value).toBe("");
        choose("directDebit-false");
        submit();
        submit();
        await fixture.whenStable();
        expect(button().disabled).toBe(true);
        const request = http.expectOne(url);
        expect(request.request.body).toEqual(expect.objectContaining({
            firstName: "Sam", postalCode: "1234 AB", photoConsent: false, directDebit: false, turnstileToken: "token-1",
        }));
        expect(request.request.body).not.toHaveProperty("iban");
        expect(request.request.body).not.toHaveProperty("accountHolder");
        request.flush(apiBody());
        await vi.waitFor(() => expect(input("firstName").value).toBe(""));
        expect(input("registrationDate").value).toMatch(/^\d{4}-\d{2}-\d{2}$/);
        expect(resetWidget).toHaveBeenCalledOnce();
    });

    it("lets a parent undo the optional second guardian relationship and submit without guardian 2", async () => {
        const { fixture, host, input, choose, fill, submit, http } = await setup();
        widgetOptions.callback("token-1");
        fill();
        choose("guardian2.relationship-ouder");
        submit();
        await fixture.whenStable();
        expect(input("guardian2.name").getAttribute("aria-invalid")).toBe("true");
        http.expectNone(url);

        host.querySelector<HTMLButtonElement>(".relationship-clear")!.click();
        await fixture.whenStable();
        expect((input("guardian2.relationship-ouder") as HTMLInputElement).checked).toBe(false);
        expect(input("guardian2.name").hasAttribute("aria-invalid")).toBe(false);
        expect(input("firstName").value).toBe(" Sam ");

        submit();
        const request = http.expectOne(url);
        expect(request.request.body).not.toHaveProperty("guardian2");
        request.flush(apiBody());
        await fixture.whenStable();
    });

    it("requires the declaration and sends normalized bank details and guardian 2 data", async () => {
        const { fixture, input, choose, set, fill, submit, http } = await setup();
        widgetOptions.callback("token-1");
        fill();
        choose("declaration.agreed");
        set("guardian2.name", " Robin ");
        choose("guardian2.relationship-voogd");
        submit();
        await fixture.whenStable();
        expect(document.activeElement).toBe(input("guardian2.phone"));
        set("guardian2.email", "robin@example.nl");
        submit();
        await fixture.whenStable();
        expect(document.activeElement).toBe(input("declaration.agreed"));
        choose("declaration.agreed");
        choose("directDebit-true");
        await fixture.whenStable();
        set("iban", "nl91 abna 0417 1643 00");
        set("accountHolder", " Rosa ");
        submit();
        const request = http.expectOne(url);
        expect(request.request.body).toEqual(expect.objectContaining({
            guardian1: expect.objectContaining({ relationship: "ouder" }),
            guardian2: { name: "Robin", relationship: "voogd", email: "robin@example.nl" },
            directDebit: true, iban: "NL91ABNA0417164300", accountHolder: "Rosa",
        }));
        request.flush(apiBody());
        await fixture.whenStable();
        expect(input("iban")).toBeNull();
    });

    it("focuses dotted server errors and preserves values until a fresh-token retry succeeds", async () => {
        const { fixture, host, input, button, set, fill, submit, http } = await setup();
        fill();
        widgetOptions.callback("token-1");
        submit();
        http.expectOne(url).flush(apiErrorBody(400, "validation-failed", { "guardian1.email": ["invalid"] }), {
            status: 400, statusText: "Bad Request",
        });
        await fixture.whenStable();
        expect(input("guardian1.email").getAttribute("aria-invalid")).toBe("true");
        expect(document.activeElement).toBe(input("guardian1.email"));
        expect(input("firstName").value).toBe(" Sam ");
        expect(button().disabled).toBe(true);
        set("guardian1.email", "rosa@example.nl");
        submit();
        http.expectNone(url);
        widgetOptions.callback("token-2");
        submit();
        const retry = http.expectOne(url);
        expect(retry.request.body.turnstileToken).toBe("token-2");
        retry.flush(apiBody());
        await fixture.whenStable();
        expect(host.textContent).toContain("Bedankt voor je inschrijving!");
        expect(input("firstName").value).toBe("");
    });
});
