export interface ReservationWebKey {
  readonly enabled?: boolean;
  readonly status: keyof typeof webKeyLabels;
  readonly emailStatus: 'none' | 'pending' | 'sending' | 'sent' | 'review';
  readonly doors?: readonly ('large-front-door' | 'small-front-door')[];
  readonly periods?: readonly { start: string; end: string }[];
  readonly url?: string;
}

export const webKeyLabels = {
  'not-needed': 'Geen digitale sleutel nodig',
  'not-issued': 'Nog niet aangemaakt',
  missing: 'Geen sleutel aangemaakt',
  pending: 'Sleutel wordt aangemaakt…',
  ready: 'Klaar om te delen',
  failed: 'Aanmaken mislukt',
  review: 'Controle nodig in Bold',
  revoking: 'Sleutel wordt ingetrokken…',
  'revocation-failed': 'Intrekken mislukt',
  revoked: 'Ingetrokken',
  expired: 'Verlopen',
  'url-unavailable': 'Link tijdelijk niet beschikbaar',
} as const;
