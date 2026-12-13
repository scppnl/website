/** The manager page for reservations. Also where the list is, with none of them open. */
export const RESERVATIONS_PATH = '/beheer/reserveringen';

/** Router commands for the list (without an id) or for one reservation of it: `/beheer/reserveringen/{id}`. */
export function reservationLink(id?: string | null): readonly string[] {
  return id ? [RESERVATIONS_PATH, id] : [RESERVATIONS_PATH];
}
