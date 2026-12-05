import { afterNextRender, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AUTH_API_BASE_URL } from '../../auth/auth-api-config';
import { AuthSession } from '../../auth/auth-session';
import { AuthSessionService } from '../../auth/auth-session.service';
import { isReturnPath, ReturnPath } from '../../auth/return-paths';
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
  private readonly authSession = inject(AuthSessionService);
  private readonly authApiBaseUrl = inject(AUTH_API_BASE_URL);
  private readonly route = inject(ActivatedRoute);

  /**
   * The page that sent the visitor here, which they go back to after signing in. Only known in the
   * browser: the page itself is prerendered without a query string. Other values are ignored.
   */
  protected readonly returnTo = signal<ReturnPath | null>(null);
  protected readonly signInUrl = computed(() =>
    signInUrl(this.authApiBaseUrl, { returnTo: this.returnTo() ?? undefined }),
  );
  protected readonly switchAccountUrl = computed(() =>
    signInUrl(this.authApiBaseUrl, { selectAccount: true, returnTo: this.returnTo() ?? undefined }),
  );

  /** Who is signed in, or `null`. Only known in the browser: the page itself is prerendered. */
  protected readonly session = signal<AuthSession | null>(null);
  protected readonly signingOut = signal(false);
  protected readonly signOutFailed = signal(false);
  protected readonly signedOut = signal(false);

  constructor() {
    afterNextRender(async () => {
      const wanted = this.route.snapshot.queryParamMap.get('return');
      if (isReturnPath(wanted)) this.returnTo.set(wanted);
      this.session.set(await this.authSession.current());
    });
  }

  protected async signOut(): Promise<void> {
    this.signingOut.set(true);
    this.signOutFailed.set(false);
    try {
      await this.authSession.signOut();
      this.session.set(null);
      this.signedOut.set(true);
    } catch {
      this.signOutFailed.set(true);
    } finally {
      this.signingOut.set(false);
    }
  }
}
