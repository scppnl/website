import { afterNextRender, Component, DestroyRef, ElementRef, inject, signal } from "@angular/core";
import { ViewportScroller } from "@angular/common";
import { RegistrationForm } from "./registration-form";
import { RegistrationService } from "./registration.service";

@Component({
    imports: [RegistrationForm],
    templateUrl: "./registration-page.html",
    styleUrl: "./registration-page.css",
})
export class RegistrationPage {
    private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
    private readonly destroy = inject(DestroyRef);
    private readonly scroller = inject(ViewportScroller);
    protected readonly available = inject(RegistrationService).available;
    protected readonly googleForm = "https://docs.google.com/forms/d/e/1FAIpQLScV7EylRfBeqCBamDq-Ydwn9sUEsPExsJdEM1yokd6TAlmDSQ/viewform";

    protected readonly sections = [
        { id: "inschrijving", label: "Inschrijving" },
        { id: "lid", label: "Nieuw lid" },
        { id: "ouders", label: "Ouders / verzorgers" },
        { id: "beelden", label: "Foto's en video's" },
        { id: "contributie", label: "Contributie" },
        { id: "akkoord", label: "Akkoordverklaring" },
    ];
    protected readonly active = signal(this.sections[0].id);

    constructor() {
        afterNextRender(() => {
            const element = this.host.nativeElement;
            const window = element.ownerDocument.defaultView;
            if (!window) return;
            const sectionElements = Array.from(element.querySelectorAll<HTMLElement>(".registration-block")).reverse();
            const update = () => {
                const current = sectionElements.find(section => section.getBoundingClientRect().top <= 148);
                this.active.set(current?.id ?? this.sections[0].id);
            };
            // Angular scrolls to fragments programmatically, so apply the site's sticky-header offset.
            this.scroller.setOffset(() => [
                0, Number.parseFloat(window.getComputedStyle(element.ownerDocument.documentElement).scrollPaddingTop) || 0,
            ]);
            update();
            window.addEventListener("scroll", update, { passive: true });
            window.addEventListener("resize", update);
            this.destroy.onDestroy(() => {
                this.scroller.setOffset([0, 0]);
                window.removeEventListener("scroll", update);
                window.removeEventListener("resize", update);
            });
        });
    }
}
