import { TestBed } from '@angular/core/testing';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ReservationStatus } from '../../reservations/reservation';
import { ReservationWebKey } from '../../reservations/reservation-web-key';
import { ReservationKey } from './reservation-key';

describe('ReservationKey', () => {
  const periods = [{ start: '2099-06-04T06:00:00Z', end: '2099-06-04T15:00:00Z' }];
  const url = 'https://keys.example.org/reservation';

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  function render(key: ReservationWebKey, status: ReservationStatus = 'completed') {
    const fixture = TestBed.createComponent(ReservationKey);
    fixture.componentRef.setInput('key', key);
    fixture.componentRef.setInput('renterEmail', 'renter@example.org');
    fixture.componentRef.setInput('reservationStatus', 'completed');
    fixture.componentRef.setInput('reservationStatus', status);
    const requested = vi.fn();
    fixture.componentInstance.requested.subscribe(requested);
    fixture.detectChanges();
    const section = fixture.nativeElement as HTMLElement;
    const buttonWith = (label: string) =>
      Array.from(section.querySelectorAll('button')).find((item) => item.textContent?.includes(label));
    return { fixture, section, requested, buttonWith };
  }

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
    fixture.componentRef.setInput('reservationStatus', 'completed');
    const requested = vi.fn();
    fixture.componentInstance.requested.subscribe(requested);
    fixture.detectChanges();

    const section = fixture.nativeElement as HTMLElement;
    expect(section.textContent).toContain('Nog niet gemaild naar renter@example.org');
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
    fixture.componentRef.setInput('reservationStatus', 'completed');
    const requested = vi.fn();
    fixture.componentInstance.requested.subscribe(requested);
    fixture.detectChanges();

    const section = fixture.nativeElement as HTMLElement;
    expect(section.querySelector('.key-status')?.textContent).toContain('Mislukt');
    expect(section.textContent).toContain('regel de toegang voor deze huur zelf in Bold');
    section.querySelector<HTMLButtonElement>('.key-retry')?.click();
    expect(requested).toHaveBeenCalledExactlyOnceWith(false);
  });

  it('lists both doors as chips, the period, and the link in one line that opens in a new tab', () => {
    const { section } = render({
      status: 'ready',
      emailStatus: 'sent',
      doors: ['large-front-door', 'small-front-door'],
      periods,
      url,
    });

    expect(Array.from(section.querySelectorAll('.key-chip')).map((chip) => chip.textContent)).toEqual([
      'Groot gebouw',
      'Klein gebouw',
    ]);
    expect(section.querySelectorAll('.key-period')).toHaveLength(1);
    expect(section.querySelector('ul')).toBeNull();
    expect(section.querySelector('.key-url')?.getAttribute('title')).toBe(url);
    expect(section.querySelector('.key-url__text')?.textContent).toBe('keys.example.org/reservation');
    const open = section.querySelector<HTMLAnchorElement>('a');
    expect(section.querySelectorAll('a')).toHaveLength(1);
    expect(open?.href).toBe(url);
    expect(open?.target).toBe('_blank');
    expect(open?.rel).toBe('noopener noreferrer');
    expect(section.querySelector('.key-status')?.textContent).toContain('Gedeeld');
  });

  it('shows the copy feedback in the button, announces it, and takes it back', async () => {
    vi.useFakeTimers();
    const writeText = vi.fn().mockResolvedValue(undefined);
    vi.stubGlobal('navigator', { clipboard: { writeText } });
    const { fixture, section } = render({ status: 'ready', emailStatus: 'sent', doors: ['large-front-door'], periods, url });
    const copy = section.querySelector<HTMLButtonElement>('.key-copy')!;
    const live = () => section.querySelector('.key-link [role="status"]')?.textContent?.trim();
    expect(copy.textContent).toContain('Kopieer link');
    expect(live()).toBe('');

    copy.click();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
    expect(writeText).toHaveBeenCalledExactlyOnceWith(url);
    expect(copy.textContent).toContain('Gekopieerd');
    expect(live()).toBe('Link gekopieerd');
    expect(section.textContent).not.toContain('Link gekopieerd.');
    expect(section.querySelector('.key-error')).toBeNull();

    await vi.advanceTimersByTimeAsync(2600);
    fixture.detectChanges();
    expect(copy.textContent).toContain('Kopieer link');
    expect(live()).toBe('');
  });

  it('says under the link when it could not be copied', async () => {
    vi.stubGlobal('navigator', { clipboard: { writeText: vi.fn().mockRejectedValue(new Error('no')) } });
    const { fixture, section } = render({ status: 'ready', emailStatus: 'sent', periods, url });

    section.querySelector<HTMLButtonElement>('.key-copy')?.click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(section.querySelector('.key-error')?.textContent).toContain(
      'Kopiëren is mislukt. Selecteer de link om deze te kopiëren.',
    );
    expect(section.querySelector('.key-copy')?.textContent).toContain('Kopieer link');
  });

  it('says an approved key is not mailed yet, and offers no mail button', () => {
    const { section, buttonWith } = render({ status: 'ready', emailStatus: 'none', doors: ['small-front-door'], periods, url }, 'approved');

    expect(section.querySelector('.key-status')?.textContent).toContain('Klaar');
    expect(section.querySelector('.notice--amber')?.textContent).toContain(
      'Nog niet gemaild. De link gaat automatisch naar renter@example.org zodra je de reservering afrondt.',
    );
    expect(buttonWith('mailen')).toBeUndefined();
    expect(section.querySelector('.key-open')).not.toBeNull();
  });

  it('says a link that was mailed before the completion was undone is already with the renter', () => {
    const { section, buttonWith } = render({ status: 'ready', emailStatus: 'sent', doors: ['small-front-door'], periods, url }, 'approved');

    const note = section.querySelector('.notice')!;
    expect(note.textContent).toContain('Al gemaild.');
    expect(note.textContent).toContain('De link is al gemaild naar renter@example.org.');
    expect(note.textContent).toContain('opnieuw afrondt, wordt dezelfde link nog een keer gemaild');
    expect(section.textContent).not.toContain('Nog niet gemaild');
    expect(buttonWith('mailen')).toBeUndefined();
    expect(section.querySelector('.key-status')?.textContent).toContain('Klaar');
  });

  it('says it is not confirmed whether a link was mailed when the completion was undone', () => {
    const { section, buttonWith } = render({ status: 'ready', emailStatus: 'review', periods, url }, 'approved');

    const note = section.querySelector('.notice--amber')!;
    expect(note.textContent).toContain('Niet bevestigd of de link is gemaild.');
    expect(note.textContent).toContain('Controleer of renter@example.org de link heeft gekregen.');
    expect(note.textContent).toContain('wordt dezelfde link nog een keer gemaild');
    expect(section.textContent).not.toContain('Nog niet gemaild');
    expect(buttonWith('mailen')).toBeUndefined();
  });

  it('still says an approved link that was never mailed is not mailed yet, also when the mail is pending', () => {
    const { section, buttonWith } = render({ status: 'ready', emailStatus: 'pending', periods, url }, 'approved');

    expect(section.querySelector('.notice--amber')?.textContent).toContain('Nog niet gemaild.');
    expect(buttonWith('mailen')).toBeUndefined();
  });

  it('offers to mail a mailed link again from a completed reservation', () => {
    const { section, requested, buttonWith } = render({ status: 'ready', emailStatus: 'sent', periods, url });

    expect(section.textContent).toContain('Gemaild naar renter@example.org');
    buttonWith('Opnieuw mailen')?.click();
    expect(requested).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('asks for a check when the mail was not confirmed', () => {
    const { section, requested, buttonWith } = render({ status: 'ready', emailStatus: 'review', periods, url });

    expect(section.querySelector('.notice--amber')?.getAttribute('role')).toBe('status');
    expect(section.textContent).toContain('Niet bevestigd of de e-mail is verstuurd.');
    buttonWith('Opnieuw mailen')?.click();
    expect(requested).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('tells an approved reservation with a failed key that completing tries again', () => {
    const { section, requested } = render({ status: 'failed', emailStatus: 'none', doors: ['large-front-door'], periods }, 'approved');

    expect(section.textContent).toContain('bij afronden wordt de sleutel nog een keer aangemaakt en daarna gemaild');
    section.querySelector<HTMLButtonElement>('.key-retry')?.click();
    expect(requested).toHaveBeenCalledExactlyOnceWith(false);
  });

  it('offers to create a missing key, and says when it will be mailed', () => {
    const approved = render({ status: 'missing', emailStatus: 'none' }, 'approved');
    expect(approved.section.textContent).toContain('zodra je de reservering afrondt');
    expect(approved.buttonWith('Sleutel aanmaken')).toBeDefined();

    const completed = render({ status: 'missing', emailStatus: 'none' });
    expect(completed.section.textContent).toContain('Na het aanmaken wordt de link gemaild naar renter@example.org.');
  });

  it('says digital keys are off and offers no action', () => {
    const fixture = TestBed.createComponent(ReservationKey);
    fixture.componentRef.setInput('key', { enabled: false, status: 'disabled', emailStatus: 'none' });
    fixture.componentRef.setInput('renterEmail', 'renter@example.org');
    fixture.componentRef.setInput('reservationStatus', 'completed');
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
    fixture.componentRef.setInput('reservationStatus', 'completed');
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
    fixture.componentRef.setInput('reservationStatus', 'completed');
    fixture.detectChanges();

    const section = fixture.nativeElement as HTMLElement;
    const hints = Array.from(section.querySelectorAll('.notice__text')).map((item) => item.textContent?.trim());
    expect(hints).toEqual(['Digitale sleutels staan uit.']);
    expect(section.querySelectorAll('button')).toHaveLength(0);
  });
});
