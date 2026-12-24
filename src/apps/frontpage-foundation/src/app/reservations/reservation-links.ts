export const RESERVATIONS_PATH = '/beheer/reserveringen';

/** Where a reservation is added. */
export const RESERVATION_NEW_PATH = `${RESERVATIONS_PATH}/nieuw`;

/** The id is encoded, as it is part of a path. */
export function reservationPath(id: string): string {
  return `${RESERVATIONS_PATH}/${encodeURIComponent(id)}`;
}

export function reservationLink(id?: string | null): readonly string[] {
  return id ? [RESERVATIONS_PATH, id] : [RESERVATIONS_PATH];
}
