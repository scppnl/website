import { currentDate } from '../../../current-date';
import { afterNextRender, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthSessionService } from '../../auth/auth-session.service';
import { canManageAccessRequests } from '../../auth/permissions';
import { foundation, navItems } from '../../content/site-content';

@Component({
  selector: 'app-footer',
  imports: [RouterLink],
  styleUrl: './footer.scss',
  templateUrl: './footer.html',
})
export class Footer {
  protected readonly foundation = foundation;
  protected readonly navItems = navItems;
  protected readonly authSession = inject(AuthSessionService);
  /** Only people who may manage access requests have anything to do in beheer. */
  protected readonly canManage = computed(() =>
    canManageAccessRequests(this.authSession.session()),
  );
  private readonly date = currentDate();
  protected readonly year = computed(() => this.date().year);

  constructor() {
    // Only the browser knows who is signed in: the page itself is prerendered.
    afterNextRender(() => void this.authSession.ensureLoaded());
  }
}
