import { Location } from '@angular/common';
import { Router } from '@angular/router';

export const FROM_LIST_STATE = { fromList: true } as const;

export function openedFromList(location: Location): boolean {
  return (location.getState() as { fromList?: boolean } | null)?.fromList === true;
}

/** Puts the focus back on the row of the item that was open, or on the list caption when that left the list. */
export function focusListRow(host: HTMLElement, id: string): void {
  const row = Array.from(host.querySelectorAll<HTMLElement>('[data-id]')).find(
    (element) => element.dataset['id'] === id,
  );
  const target =
    row?.querySelector<HTMLElement>('a') ?? host.querySelector<HTMLElement>('.list__caption');
  if (!target) return;
  // The list gets its scroll position back from the router: the focus must not move it.
  target.focus({ preventScroll: true });
  showAfterScroll(target);
}

/**
 * The position the list gets back need not show what has the focus: the row can have left the list, or the rows can have
 * changed. The router scrolls in a timeout or a frame of its own, so this looks after both, and only then moves the page.
 */
function showAfterScroll(target: HTMLElement): void {
  requestAnimationFrame(() =>
    setTimeout(() => {
      if (target === document.activeElement) {
        target.scrollIntoView?.({ block: 'nearest', behavior: 'instant' });
      }
    }),
  );
}

/**
 * Returns to the list. Opened from the list, this goes back in history, so the browser's own Back button does not return to
 * the details afterwards and the list gets its scroll position back. A direct link replaces itself with the list.
 */
export function goBackToList(location: Location, router: Router, list: readonly string[]): void {
  if (openedFromList(location)) {
    location.back();
    return;
  }
  void router.navigate(list, { replaceUrl: true });
}

/** Follows a "back to the list" link. A click that would open a new tab is left to the browser. */
export function followBackToList(
  event: MouseEvent,
  location: Location,
  router: Router,
  list: readonly string[],
): void {
  if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) {
    return;
  }
  event.preventDefault();
  goBackToList(location, router, list);
}
