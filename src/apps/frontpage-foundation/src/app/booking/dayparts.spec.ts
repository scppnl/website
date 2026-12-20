import { describe, expect, it } from 'vitest';
import { hasDaypartGap } from './dayparts';

describe('hasDaypartGap', () => {
  it.each([
    [{}, false],
    [{ ochtend: true }, false],
    [{ avond: true }, false],
    [{ ochtend: true, middag: true }, false],
    [{ middag: true, avond: true }, false],
    [{ ochtend: true, middag: true, avond: true }, false],
    [{ ochtend: true, middag: false, avond: false }, false],
    [{ ochtend: true, middag: false, avond: true }, true],
    [{ ochtend: true, avond: true }, true],
  ])('%j has a gap: %s', (chosen, gap) => {
    expect(hasDaypartGap(chosen)).toBe(gap);
  });
});
