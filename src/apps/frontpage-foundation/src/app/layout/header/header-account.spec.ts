import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { managerSession, provideSessionStatus } from '../../auth/auth-session-testing';
import { AuthSession } from '../../auth/auth-session';
import { AuthStatus } from '../../auth/auth-session.service';
import { Header } from './header';
import { HeaderAccount } from './header-account';

describe('HeaderAccount', () => {
  let fixture: ComponentFixture<HeaderAccount>;
  let root: HTMLElement;

  async function render(
    variant: 'chip' | 'card',
    status: AuthStatus = 'signed-in',
    signOut?: () => Promise<void>,
    session?: AuthSession,
  ) {
    await TestBed.configureTestingModule({
      imports: [HeaderAccount],
      providers: [
        provideRouter([{ path: 'beheer', component: HeaderAccount }]),
        provideSessionStatus(status, session, signOut),
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(HeaderAccount);
    fixture.componentRef.setInput('variant', variant);
    root = fixture.nativeElement as HTMLElement;
    document.body.append(root);
    await fixture.whenStable();
  }

  async function settle() {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  }

  afterEach(() => {
    fixture?.destroy();
    root?.remove();
  });

  describe('as a button with a dropdown', () => {
    const chip = () => root.querySelector('.chip') as HTMLButtonElement;

    it('shows the first name and initials, with the dropdown closed', async () => {
      await render('chip');

      expect(chip().textContent).toContain('Jan');
      expect(chip().querySelector('.chip__avatar')?.textContent).toBe('JJ');
      expect(chip().getAttribute('aria-label')).toBe('Account van Jan Jansen');
      expect(chip().getAttribute('aria-expanded')).toBe('false');
      expect(root.querySelector('.panel')).toBeNull();
    });

    it('opens to who is signed in, a link to beheer and a sign-out button', async () => {
      await render('chip', 'signed-in', undefined, managerSession);
      chip().click();
      await fixture.whenStable();

      expect(chip().getAttribute('aria-expanded')).toBe('true');
      const panel = root.querySelector('.panel') as HTMLElement;
      expect(panel.textContent).toContain('Jan Jansen');
      expect(panel.textContent).toContain('jan@scpp.nl');
      expect(panel.querySelector('a[href="/beheer"]')?.textContent).toContain('Naar beheer');
      expect(panel.querySelector('button')?.textContent).toContain('Uitloggen');
    });

    it('closes on Escape and returns focus to the button', async () => {
      await render('chip', 'signed-in', undefined, managerSession);
      chip().click();
      await fixture.whenStable();
      (root.querySelector('.panel a') as HTMLElement).focus();
      document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      await fixture.whenStable();

      expect(root.querySelector('.panel')).toBeNull();
      expect(document.activeElement).toBe(chip());
    });

    it('closes on an outside click, when focus leaves, and after navigating', async () => {
      await render('chip');
      const close = async (action: () => unknown) => {
        chip().click();
        await fixture.whenStable();
        expect(root.querySelector('.panel')).toBeTruthy();
        await action();
        await fixture.whenStable();
        expect(root.querySelector('.panel')).toBeNull();
      };

      await close(() => document.body.click());
      await close(() =>
        root.dispatchEvent(new FocusEvent('focusout', { relatedTarget: document.body })),
      );
      await close(() => TestBed.inject(Router).navigateByUrl('/beheer'));
    });

    it('signs out, hides itself and says so', async () => {
      await render('chip');
      chip().click();
      await fixture.whenStable();
      (root.querySelector('.panel button') as HTMLButtonElement).click();
      await settle();

      expect(root.querySelector('.chip')).toBeNull();
      expect(root.querySelector('[role="status"]')?.textContent).toContain('Je bent uitgelogd');
    });

    it('stays open with an error when signing out fails', async () => {
      await render('chip', 'signed-in', () => Promise.reject(new Error('403')));
      chip().click();
      await fixture.whenStable();
      (root.querySelector('.panel button') as HTMLButtonElement).click();
      await settle();

      expect(root.querySelector('.panel [role="alert"]')?.textContent).toContain(
        'Uitloggen is mislukt',
      );
      expect((root.querySelector('.panel button') as HTMLButtonElement).disabled).toBe(false);
    });
  });

  describe('without the permission to manage access requests', () => {
    it('offers no link to beheer in the menu', async () => {
      await render('chip');
      (root.querySelector('.chip') as HTMLButtonElement).click();
      await fixture.whenStable();

      const panel = root.querySelector('.panel') as HTMLElement;
      expect(panel.querySelector('a[href="/beheer"]')).toBeNull();
      expect(panel.querySelector('button')?.textContent).toContain('Uitloggen');
    });

    it('offers no link to beheer in the card either', async () => {
      await render('card');

      expect(root.querySelector('.card a[href="/beheer"]')).toBeNull();
      expect(root.querySelector('.card button')?.textContent).toContain('Uitloggen');
    });
  });

  describe('as a card in the menu', () => {
    it('shows who is signed in with both actions, always visible', async () => {
      await render('card', 'signed-in', undefined, managerSession);

      expect(root.querySelector('.panel')).toBeNull();
      expect(root.querySelector('.card')?.textContent).toContain('Jan Jansen');
      expect(root.querySelector('.card a[href="/beheer"]')?.textContent).toContain('Naar beheer');
      expect(root.querySelector('.card button')?.textContent).toContain('Uitloggen');
    });

    it('tells the header after signing out', async () => {
      await render('card');
      const signedOut = vi.fn();
      fixture.componentInstance.signedOut.subscribe(signedOut);
      (root.querySelector('.card button') as HTMLButtonElement).click();
      await settle();

      expect(signedOut).toHaveBeenCalledOnce();
      expect(root.querySelector('.card')).toBeNull();
    });
  });

  it.each(['signed-out', 'unknown', 'unavailable'] as const)(
    'renders nothing when %s',
    async (status) => {
      await render('chip', status);

      expect(root.querySelector('.chip, .card, .panel')).toBeNull();
    },
  );
});

describe('Header account placement', () => {
  it('has the card in the menu before the booking button, and the button after it', async () => {
    vi.stubGlobal(
      'matchMedia',
      vi.fn().mockReturnValue(Object.assign(new EventTarget(), { matches: false })),
    );
    vi.stubGlobal(
      'ResizeObserver',
      class {
        observe() {}
        disconnect() {}
      },
    );
    await TestBed.configureTestingModule({
      imports: [Header],
      providers: [provideRouter([]), provideSessionStatus('signed-in')],
    }).compileComponents();
    const fixture = TestBed.createComponent(Header);
    const root = fixture.nativeElement as HTMLElement;
    document.body.append(root);
    await fixture.whenStable();

    const children = Array.from(root.querySelectorAll('.nav__foot > *')).map(
      (element) => element.getAttribute('variant') ?? element.className,
    );
    expect(children.slice(0, 3)).toEqual(['card', expect.stringContaining('nav__cta'), 'chip']);

    (root.querySelector('.menu-toggle') as HTMLButtonElement).click();
    await fixture.whenStable();
    expect(root.querySelector('.nav--open')).toBeTruthy();
    (root.querySelector('.card button') as HTMLButtonElement).click();
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
    expect(root.querySelector('.nav--open')).toBeNull();

    fixture.destroy();
    root.remove();
    vi.unstubAllGlobals();
  });
});
