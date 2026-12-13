/** The manager page for reservations. Also where the list is, with none of them open. */
export const RESERVATIONS_PATH = '/beheer/reserveringen';

/** The address of one reservation: `/beheer/reserveringen/{id}`. The id is encoded, as it is part of a path. */
export function reservationPath(id: string): string {
  return `${RESERVATIONS_PATH}/${encodeURIComponent(id)}`;
}

/** Router commands for the list (without an id) or for one reservation of it: `/beheer/reserveringen/{id}`. */
export function reservationLink(id?: string | null): readonly string[] {
  return id ? [RESERVATIONS_PATH, id] : [RESERVATIONS_PATH];
}
