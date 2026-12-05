import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideSessionStatus } from '../../auth/auth-session-testing';
import { foundation, navItems } from '../../content/site-content';
import { Footer } from './footer';

describe('Footer', () => {
  async function render(status: 'signed-in' | 'signed-out' = 'signed-out') {
    await TestBed.configureTestingModule({
      imports: [Footer],
      providers: [provideRouter([]), provideSessionStatus(status)],
    }).compileComponents();
    const fixture = TestBed.createComponent(Footer);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  it('shows the name and address but no e-mail address', async () => {
    const element = await render();

    expect(element.textContent).toContain(foundation.name);
    expect(element.textContent).toContain(foundation.address.street);
    expect(element.querySelector('a[href^="mailto:"]')).toBeNull();
  });

  it('lists the menu pages and the booking page', async () => {
    const element = await render();
    const links = Array.from(element.querySelectorAll('nav a')).map((a) => a.getAttribute('href'));

    expect(links).toEqual([...navItems.map((item) => item.path), '/reserveren']);
  });

  it('links to the sign-in page outside the menu', async () => {
    const element = await render();
    const link = element.querySelector('a[href="/inloggen"]');

    expect(link?.textContent?.trim()).toBe('Inloggen');
    expect(link?.closest('nav')).toBeNull();
  });

  it('links to beheer instead of sign-in while signed in', async () => {
    const element = await render('signed-in');
    const link = element.querySelector('.footer__login');

    expect(link?.textContent?.trim()).toBe('Naar beheer');
    expect(link?.getAttribute('href')).toBe('/beheer');
    expect(element.querySelector('a[href="/inloggen"]')).toBeNull();
  });
});
