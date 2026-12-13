import { Title } from "@angular/platform-browser";
import { TestBed } from "@angular/core/testing";
import { RouterTestingHarness } from "@angular/router/testing";
import { appConfig } from "../app";

describe("association registration page", () => {
    it("renders /inschrijven with the Google Form while delivery is disabled", async () => {
        TestBed.configureTestingModule({ providers: appConfig.providers });
        const harness = await RouterTestingHarness.create("/inschrijven");
        const page = harness.routeNativeElement!;
        expect(page.querySelector("h1")!.textContent).toContain("Inschrijfformulier");
        expect(page.querySelector<HTMLAnchorElement>(".registration-fallback a")!.href).toBe(
            "https://docs.google.com/forms/d/e/1FAIpQLScV7EylRfBeqCBamDq-Ydwn9sUEsPExsJdEM1yokd6TAlmDSQ/viewform",
        );
        expect(page.querySelector("app-turnstile")).toBeNull();
        expect(page.querySelector<HTMLFieldSetElement>("fieldset.registration-controls")!.disabled).toBe(false);
        expect(page.querySelector('.registration-index a[href="/inschrijven#contributie"]')).toBeTruthy();
    });

    it("restores the site title when leaving the registration page", async () => {
        TestBed.configureTestingModule({ providers: appConfig.providers });
        const title = TestBed.inject(Title);
        const harness = await RouterTestingHarness.create("/speltakken");
        const siteTitle = "Scouting Petrus & Paulus · Het avontuur begint buiten";
        expect(title.getTitle()).toBe(siteTitle);
        await harness.navigateByUrl("/inschrijven");
        expect(title.getTitle()).toBe("Inschrijfformulier · Scouting Petrus & Paulus");
        await harness.navigateByUrl("/contact");
        expect(title.getTitle()).toBe(siteTitle);
    });

    it.each(["/speltakken", "/contact"])("links to /inschrijven from %s", async (route) => {
        TestBed.configureTestingModule({ providers: appConfig.providers });
        const harness = await RouterTestingHarness.create(route);
        expect(harness.routeNativeElement!.querySelector('a[href="/inschrijven"]')).toBeTruthy();
    });
});
