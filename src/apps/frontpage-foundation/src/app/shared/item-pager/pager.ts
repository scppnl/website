/** Where the open item stands among the listed ones. */
export interface Pager {
  readonly position: string;
  readonly previous: readonly string[] | null;
  readonly next: readonly string[] | null;
}

export interface PagerSource {
  /** The listed items, in the order of the list: the current tab, search and filters. */
  readonly ids: readonly string[];
  readonly openId: string | undefined;
  readonly link: (id: string) => readonly string[];
  /** Holds `{index}` and `{count}`. */
  readonly position: string;
  /** The status of the tab, such as "openstaand"; empty for all of them. */
  readonly status: string;
}

/** Nothing when the open item is not among the listed ones, such as right after a decision moved it to another tab. */
export function pagerOf({ ids, openId, link, position, status }: PagerSource): Pager | null {
  const index = openId ? ids.indexOf(openId) : -1;
  if (index < 0) return null;
  const at = position.replace('{index}', String(index + 1)).replace('{count}', String(ids.length));
  return {
    position: status ? `${at} ${status}` : at,
    previous: index > 0 ? link(ids[index - 1]) : null,
    next: index < ids.length - 1 ? link(ids[index + 1]) : null,
  };
}
