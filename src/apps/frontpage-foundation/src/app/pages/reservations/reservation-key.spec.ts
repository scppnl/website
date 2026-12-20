import { TestBed } from '@angular/core/testing';
import { describe, expect, it, vi } from 'vitest';
import { ReservationKey } from './reservation-key';

describe('ReservationKey', () => {
  const periods = [{ start: '2099-06-04T06:00:00Z', end: '2099-06-04T15:00:00Z' }];

  it('offers to mail a link that was not mailed yet', () => {
    const fixture = TestBed.createComponent(ReservationKey);
    fixture.componentRef.setInput('key', {
      status: 'ready',
      emailStatus: 'pending',
      doors: ['large-front-door'],
      periods,
      url: 'https://keys.example.org/reservation',
    });
    fixture.componentRef.setInput('renterEmail', 'renter@example.org');
    const requested = vi.fn();
    fixture.componentInstance.requested.subscribe(requested);
    fixture.detectChanges();

    const section = fixture.nativeElement as HTMLElement;
    expect(section.textContent).toContain('De link is nog niet gemaild naar renter@example.org.');
    const button = Array.from(section.querySelectorAll('button')).find((item) =>
      item.textContent?.includes('Link mailen'),
    );
    button?.click();
    expect(requested).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('leaves a failed key to the manager, who can try again', () => {
    const fixture = TestBed.createComponent(ReservationKey);
    fixture.componentRef.setInput('key', { status: 'failed', emailStatus: 'pending' });
    fixture.componentRef.setInput('renterEmail', 'renter@example.org');
    const requested = vi.fn();
    fixture.componentInstance.requested.subscribe(requested);
    fixture.detectChanges();

    const section = fixture.nativeElement as HTMLElement;
    expect(section.querySelector('.key-status')?.textContent).toContain('Aanmaken mislukt');
    expect(section.textContent).toContain('regel de toegang voor deze huur zelf in Bold');
    section.querySelector<HTMLButtonElement>('button')?.click();
    expect(requested).toHaveBeenCalledExactlyOnceWith(false);
  });

  it('lists both doors with one copyable URL', async () => {
    const fixture = TestBed.createComponent(ReservationKey);
    const url = 'https://keys.example.org/reservation';
    fixture.componentRef.setInput('key', {
      status: 'ready',
      emailStatus: 'sent',
      doors: ['large-front-door', 'small-front-door'],
      periods: [{ start: '2099-06-04T06:00:00Z', end: '2099-06-04T15:00:00Z' }],
      url,
    });
    fixture.componentRef.setInput('renterEmail', 'renter@example.org');
    fixture.detectChanges();
    const section = fixture.nativeElement as HTMLElement;
    expect(section.querySelectorAll('a')).toHaveLength(1);
    expect(section.querySelector('a')?.href).toBe(url);
    expect(section.textContent).toContain('Voordeur groot gebouw');
    expect(section.textContent).toContain('Voordeur klein gebouw');

    const writeText = vi.fn().mockResolvedValue(undefined);
    vi.stubGlobal('navigator', { clipboard: { writeText } });
    try {
      section.querySelector<HTMLButtonElement>('.key-link button')?.click();
      await fixture.whenStable();
      fixture.detectChanges();
      expect(writeText).toHaveBeenCalledExactlyOnceWith(url);
      expect(section.textContent).toContain('Link gekopieerd.');
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it('says digital keys are off and offers no action', () => {
    const fixture = TestBed.createComponent(ReservationKey);
    fixture.componentRef.setInput('key', { enabled: false, status: 'disabled', emailStatus: 'none' });
    fixture.componentRef.setInput('renterEmail', 'renter@example.org');
    fixture.detectChanges();

    const section = fixture.nativeElement as HTMLElement;
    expect(section.querySelector('.key-status')?.textContent).toContain('Digitale sleutels staan uit');
    expect(section.textContent).toContain('Regel de toegang voor deze huur zelf in Bold.');
    expect(section.querySelectorAll('button')).toHaveLength(0);
  });

  it('tells the manager to revoke an old key in Bold when keys are off', () => {
    const fixture = TestBed.createComponent(ReservationKey);
    fixture.componentRef.setInput('key', { enabled: false, status: 'revocation-failed', emailStatus: 'none' });
    fixture.componentRef.setInput('renterEmail', 'renter@example.org');
    fixture.detectChanges();

    const section = fixture.nativeElement as HTMLElement;
    expect(section.textContent).toContain('De oude sleutel is nog niet ingetrokken: trek de share voor deze huur zelf in via Bold.');
    expect(section.textContent).not.toContain('Regel de toegang');
    expect(section.querySelectorAll('button')).toHaveLength(0);
  });

  it('only says keys are off for any other status when keys are off', () => {
    const fixture = TestBed.createComponent(ReservationKey);
    fixture.componentRef.setInput('key', { enabled: false, status: 'failed', emailStatus: 'pending' });
    fixture.componentRef.setInput('renterEmail', 'renter@example.org');
    fixture.detectChanges();

    const section = fixture.nativeElement as HTMLElement;
    const hints = Array.from(section.querySelectorAll('.hint')).map((item) => item.textContent?.trim());
    expect(hints).toEqual(['Digitale sleutels staan uit.']);
    expect(section.querySelectorAll('button')).toHaveLength(0);
  });
});
