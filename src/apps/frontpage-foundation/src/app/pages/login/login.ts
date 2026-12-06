import { afterNextRender, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { AuthSessionService } from '../../auth/auth-session.service';
import { canManageAccessRequests } from '../../auth/permissions';
import { isReturnPath, LOCK_ACCESS_PATH, ReturnPath } from '../../auth/return-paths';
import { signInUrl } from '../../auth/sign-in-url';
import { foundation, home, workspaceDomainsText } from '../../content/site-content';
import { GoogleSignInButton } from '../../shared/google-sign-in-button/google-sign-in-button';
import { Icon } from '../../shared/icon/icon';
import { Logo } from '../../shared/logo/logo';
import { Photo } from '../../shared/photo/photo';

@Component({
  selector: 'app-login',
  imports: [RouterLink, GoogleSignInButton, Icon, Logo, Photo],
  styleUrl: './login.scss',
  templateUrl: './login.html',
})
export class Login {
  protected readonly foundation = foundation;
  protected readonly photo = home.heroPhoto;
  protected readonly domains = workspaceDomainsText;
  protected readonly authSession = inject(AuthSessionService);
  private readonly authApiBaseUrl = inject(AUTH_API_BASE_URL);
  private readonly route = inject(ActivatedRoute);

  /**
   * The page that sent the visitor here, which they go back to after signing in. Only known in the
   * browser: the page itself is prerendered without a query string. Other values are ignored.
   */
  protected readonly returnTo = signal<ReturnPath | null>(null);
  /** The sign-in prompt is worded for the lock access form when that is where the visitor is headed. */
  /** Only managers have anything to see at `/beheer`. */
  protected readonly canManage = computed(() =>
    canManageAccessRequests(this.authSession.session()),
  );
  protected readonly forLockAccess = computed(() => this.returnTo() === LOCK_ACCESS_PATH);
  protected readonly signInUrl = computed(() =>
    signInUrl(this.authApiBaseUrl, { returnTo: this.returnTo() ?? undefined }),
  );
  protected readonly switchAccountUrl = computed(() =>
    signInUrl(this.authApiBaseUrl, { selectAccount: true, returnTo: this.returnTo() ?? undefined }),
  );

  protected readonly signingOut = signal(false);
  protected readonly signOutFailed = signal(false);

  constructor() {
    // Who is signed in, and where to go back to, is only known in the browser: the page itself is
    // prerendered, without a query string.
    afterNextRender(() => {
      const wanted = this.route.snapshot.queryParamMap.get('return');
      if (isReturnPath(wanted)) this.returnTo.set(wanted);
      void this.authSession.ensureLoaded();
    });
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
