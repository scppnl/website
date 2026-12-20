export const RESERVATIONS_PATH = '/beheer/reserveringen';

/** The id is encoded, as it is part of a path. */
export function reservationPath(id: string): string {
  return `${RESERVATIONS_PATH}/${encodeURIComponent(id)}`;
}

export function reservationLink(id?: string | null): readonly string[] {
  return id ? [RESERVATIONS_PATH, id] : [RESERVATIONS_PATH];
}
