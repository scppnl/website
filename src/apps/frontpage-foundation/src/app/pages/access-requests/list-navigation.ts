import { Location } from '@angular/common';

export const FROM_LIST_STATE = { fromList: true } as const;

export function openedFromList(location: Location): boolean {
  return (location.getState() as { fromList?: boolean } | null)?.fromList === true;
}
