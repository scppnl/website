import { TestBed } from '@angular/core/testing';
import { describe, expect, it, vi } from 'vitest';
import { ReservationKey } from './reservation-key';

describe('ReservationKey', () => {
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
});
