import {
  afterNextRender,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  NavigationEnd,
  NavigationStart,
  Router,
  RouterLink,
  RouterLinkActive,
  RouterOutlet,
} from '@angular/router';
import { filter, map } from 'rxjs';
import { isPolicyUrl, policyQueryParams } from '../../access-policies/access-policy-links';
import { AccessPolicyService } from '../../access-policies/access-policy.service';
import { AuthSessionService } from '../../auth/auth-session.service';
import { canManageAccessRequests, canManageBookings } from '../../auth/permissions';
import { returnQuery } from '../../auth/return-paths';
import { foundation } from '../../content/site-content';
import { Icon } from '../../shared/icon/icon';
import { Logo } from '../../shared/logo/logo';

/** The pages are prerendered, so the session is only known in the browser. Until it is known, and for anyone who is not signed in, the outlet is not rendered: no management page is created and none of them starts loading data. This only hides the pages: the APIs must enforce access. */
@Component({
  selector: 'app-admin-layout',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon, Logo],
  styleUrl: './admin-layout.scss',
  template: `
    <header class="header">
      <div class="header__inner">
        <a class="brand" routerLink="/beheer">
          <app-logo [size]="40" />
          <span class="brand__name">
            <span class="brand__prefix">Stichting · beheer</span>
            <span class="brand__title">{{ brandTitle }}</span>
          </span>
        </a>

        @if (authSession.status() === 'signed-in') {
          <button
            type="button"
            class="menu-toggle"
            aria-controls="admin-nav"
            [attr.aria-expanded]="menuOpen()"
            [attr.aria-label]="menuOpen() ? 'Menu sluiten' : 'Menu openen'"
            (click)="menuOpen.set(!menuOpen())"
          >
            <app-icon [name]="menuOpen() ? 'close' : 'menu'" [size]="26" [strokeWidth]="2" />
          </button>

          <nav id="admin-nav" class="nav" aria-label="Beheermenu" [class.nav--open]="menuOpen()">
            @if (canManageAccess()) {
              <a
                routerLink="/beheer/toegangsaanvragen"
                [class.active]="accessRequestsActive()"
                [attr.aria-current]="accessRequestsActive() ? 'page' : null"
                >Toegangsaanvragen</a
              >
              <a
                routerLink="/beheer/toegangsaanvragen"
                [queryParams]="policyQuery"
                [class.active]="policyActive()"
                [attr.aria-current]="policyActive() ? 'page' : null"
                >Toegangsbeleid</a
              >
            }
            @if (canManageReservations()) {
              <a
                routerLink="/beheer/reserveringen"
                routerLinkActive="active"
                ariaCurrentWhenActive="page"
                >Reserveringen</a
              >
            }
            <a routerLink="/">Naar de website</a>
            <div class="account">
              <span class="account__who" data-testid="account">{{ who() }}</span>
              <button
                type="button"
                class="account__signout"
                [disabled]="signingOut()"
                (click)="signOut()"
              >
                {{ signingOut() ? 'Uitloggen…' : 'Uitloggen' }}
              </button>
            </div>
          </nav>
          @if (signOutFailed()) {
            <p class="alert alert--error account__error" role="alert">
              Uitloggen is mislukt. Probeer het opnieuw.
            </p>
          }
        }
      </div>
    </header>
    <main id="main" tabindex="-1">
      @switch (authSession.status()) {
        @case ('signed-in') {
          <router-outlet />
        }
        @case ('unavailable') {
          <h1>Beheeromgeving</h1>
          <p class="alert alert--error" role="alert">
            We konden niet controleren of je bent ingelogd. Probeer het opnieuw.
          </p>
          <button type="button" class="btn btn--outline" (click)="retry()">Opnieuw proberen</button>
        }
        @default {
          <h1>Beheeromgeving</h1>
          <p role="status">Sessie controleren…</p>
        }
      }
    </main>
  `,
})
export class AdminLayout {
  protected readonly authSession = inject(AuthSessionService);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly brandTitle = foundation.name.replace(/^Stichting\s+/, '');
  protected readonly menuOpen = signal(false);
  protected readonly signingOut = signal(false);
  protected readonly signOutFailed = signal(false);
  protected readonly policyQuery = policyQueryParams;
  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map(() => this.router.url),
    ),
    { initialValue: this.router.url },
  );
  protected readonly policyActive = computed(() => isPolicyUrl(this.url()));
  protected readonly accessRequestsActive = computed(
    () => /^\/beheer\/toegangsaanvragen(?:[/?#]|$)/.test(this.url()) && !this.policyActive(),
  );
  /** This only hides links: the APIs enforce access. */
  protected readonly canManageAccess = computed(() =>
    canManageAccessRequests(this.authSession.session()),
  );
  protected readonly canManageReservations = computed(() =>
    canManageBookings(this.authSession.session()),
  );

  constructor() {
    // Keep the tab-scoped draft tied to the active account, including when leaving the policy page.
    inject(AccessPolicyService);
    this.router.events.pipe(takeUntilDestroyed()).subscribe((event) => {
      if (event instanceof NavigationStart) this.menuOpen.set(false);
    });

    // Only the browser ever leaves `unknown`: the prerendered page keeps the placeholder.
    afterNextRender(() => void this.authSession.ensureLoaded());
    // The header is sticky and wraps on narrow desktop windows. The pages with a sticky column sit below it by this height.
    const destroyRef = inject(DestroyRef);
    afterNextRender(() => {
      if (typeof ResizeObserver !== 'function') return;
      const host = this.host.nativeElement;
      const header = host.querySelector('header');
      if (!header) return;
      const observer = new ResizeObserver(() =>
        host.style.setProperty(
          '--admin-header-height',
          `${header.getBoundingClientRect().height}px`,
        ),
      );
      observer.observe(header);
      destroyRef.onDestroy(() => observer.disconnect());
    });
    // Covers a session that was never there, one that ended, and signing out from this header. Signing in again leads back to
    // the page that was open, except after signing out on purpose.
    effect(() => {
      if (this.authSession.status() === 'signed-out') {
        void this.router.navigate(['/inloggen'], {
          queryParams: this.authSession.signedOut() ? {} : returnQuery(this.router.url),
          replaceUrl: true,
        });
      }
    });
  }

  protected who(): string {
    const session = this.authSession.session();
    return session?.name || session?.email || '';
  }

  protected retry(): void {
    void this.authSession.load();
  }

  protected async signOut(): Promise<void> {
    this.signingOut.set(true);
    this.signOutFailed.set(false);
    try {
      await this.authSession.signOut();
    } catch {
      this.signOutFailed.set(true);
    } finally {
      this.signingOut.set(false);
    }
  }
}
