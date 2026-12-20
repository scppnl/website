import { dayparts } from '../content/site-content';

/**
 * A rental is one unbroken stretch of time, because one digital key opens the doors for exactly that stretch. A taken dagdeel is
 * disabled and left out of a form group's value, so a missing id counts as not chosen.
 */
export function hasDaypartGap(
  chosen: Readonly<Record<string, boolean | null | undefined>>,
): boolean {
  const positions = dayparts.flatMap((part, index) => (chosen[part.id] ? [index] : []));
  return (
    positions.length > 0 && positions[positions.length - 1] - positions[0] + 1 !== positions.length
  );
}
