import { NgTemplateOutlet } from '@angular/common';
import {
  afterNextRender,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router, RouterLink } from '@angular/router';
import { accountFullName, accountInitials, accountShortName } from '../../auth/account-display';
import { AuthSession } from '../../auth/auth-session';
import { AuthSessionService } from '../../auth/auth-session.service';
import { canManageAccessRequests } from '../../auth/permissions';
import { Icon } from '../../shared/icon/icon';

/**
 * Who is signed in, with a way to the management pages and a way out. Renders nothing for visitors
 * who are not signed in, and nothing while the session is unknown: the pages are prerendered, so
 * only the browser knows. `chip` is a button with a dropdown for the desktop bar. `card` sits in the
 * open menu on phones and tablets. The header shows one of them, through CSS.
 */
@Component({
  selector: 'app-header-account',
  imports: [NgTemplateOutlet, RouterLink, Icon],
  styleUrl: './header-account.scss',
  host: {
    '(document:click)': 'onDocumentClick($event)',
    '(document:keydown.escape)': 'onEscape()',
    '(focusout)': 'onFocusOut($event)',
  },
  template: `
    @if (authSession.status() === 'signed-in' && authSession.session(); as current) {
      @if (variant() === 'chip') {
        <div class="chip-wrap">
          <button
            #trigger
            type="button"
            class="chip"
            aria-controls="account-menu"
            [attr.aria-expanded]="open()"
            [attr.aria-label]="'Account van ' + fullName()"
            (click)="open.set(!open())"
          >
            <span class="chip__avatar" aria-hidden="true">{{ initials() }}</span>
            <span class="chip__name">{{ shortName() }}</span>
            <app-icon name="chevron-down" [size]="18" [strokeWidth]="2.2" />
          </button>
          @if (open()) {
            <div id="account-menu" class="panel">
              <ng-container *ngTemplateOutlet="details" />
              @if (canManage()) {
                <a class="item" routerLink="/beheer">
                  <app-icon name="dashboard" [size]="20" [strokeWidth]="2" />
                  Naar beheer
                </a>
              }
              <button type="button" class="item" [disabled]="signingOut()" (click)="signOut()">
                <app-icon name="log-out" [size]="20" [strokeWidth]="2" />
                {{ signingOut() ? 'Uitloggen…' : 'Uitloggen' }}
              </button>
              <ng-container *ngTemplateOutlet="failure" />
            </div>
          }
        </div>
      } @else {
        <div class="card">
          <ng-container *ngTemplateOutlet="details" />
          <div class="card__actions">
            @if (canManage()) {
              <a class="btn btn--outline" routerLink="/beheer">
                <app-icon name="dashboard" [size]="18" [strokeWidth]="2" />
                Naar beheer
              </a>
            }
            <button
              type="button"
              class="btn btn--outline"
              [disabled]="signingOut()"
              (click)="signOut()"
            >
              <app-icon name="log-out" [size]="18" [strokeWidth]="2" />
              {{ signingOut() ? 'Uitloggen…' : 'Uitloggen' }}
            </button>
          </div>
          <ng-container *ngTemplateOutlet="failure" />
        </div>
      }

      <ng-template #details>
        <p class="who">
          <span class="who__label">Ingelogd als</span>
          <strong class="who__name">{{ fullName() }}</strong>
          @if (current.name) {
            <span class="who__email">{{ current.email }}</span>
          }
        </p>
      </ng-template>
      <ng-template #failure>
        @if (signOutFailed()) {
          <p class="alert alert--error failure" role="alert">
            Uitloggen is mislukt. Probeer het opnieuw.
          </p>
        }
      </ng-template>
    }
    <p class="visually-hidden" role="status">{{ announcement() }}</p>
  `,
})
export class HeaderAccount {
  readonly variant = input<'chip' | 'card'>('chip');
  /** Emitted after signing out, so the open menu can close. */
  readonly signedOut = output<void>();

  protected readonly authSession = inject(AuthSessionService);
  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly trigger = viewChild<ElementRef<HTMLButtonElement>>('trigger');

  /** Only managers have anything to see at `/beheer`. */
  protected readonly canManage = computed(() =>
    canManageAccessRequests(this.authSession.session()),
  );
  protected readonly open = signal(false);
  protected readonly signingOut = signal(false);
  protected readonly signOutFailed = signal(false);
  protected readonly announcement = signal('');

  protected readonly fullName = computed(() => this.read(accountFullName));
  protected readonly shortName = computed(() => this.read(accountShortName));
  protected readonly initials = computed(() => this.read(accountInitials));

  constructor() {
    // Only the browser can ask: the prerendered page never knows who is signed in.
    afterNextRender(() => void this.authSession.ensureLoaded());
    inject(Router)
      .events.pipe(takeUntilDestroyed())
      .subscribe((event) => {
        if (event instanceof NavigationStart) this.open.set(false);
      });
  }

  protected async signOut(): Promise<void> {
    this.signingOut.set(true);
    this.signOutFailed.set(false);
    try {
      await this.authSession.signOut();
      this.open.set(false);
      this.announcement.set('Je bent uitgelogd.');
      this.signedOut.emit();
    } catch {
      this.signOutFailed.set(true);
    } finally {
      this.signingOut.set(false);
    }
  }

  protected onDocumentClick(event: MouseEvent): void {
    if (this.open() && !this.element.nativeElement.contains(event.target as Node))
      this.open.set(false);
  }

  protected onEscape(): void {
    if (!this.open()) return;
    this.open.set(false);
    this.trigger()?.nativeElement.focus();
  }

  protected onFocusOut(event: FocusEvent): void {
    if (event.relatedTarget && !this.element.nativeElement.contains(event.relatedTarget as Node)) {
      this.open.set(false);
    }
  }

  private read(format: (session: AuthSession) => string): string {
    const session = this.authSession.session();
    return session ? format(session) : '';
  }
}
