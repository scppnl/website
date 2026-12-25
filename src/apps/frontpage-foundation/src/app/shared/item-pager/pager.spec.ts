import { pagerOf } from './pager';

const link = (id: string) => ['/list', id];
const source = {
  ids: ['a', 'b', 'c'],
  link,
  position: '{index} van {count}',
  status: 'openstaand',
};

describe('pagerOf', () => {
  it('counts the listed items and links the ones around the open one', () => {
    expect(pagerOf({ ...source, openId: 'b' })).toEqual({
      position: '2 van 3 openstaand',
      previous: ['/list', 'a'],
      next: ['/list', 'c'],
    });
  });

  it('has no previous one at the start and no next one at the end', () => {
    expect(pagerOf({ ...source, openId: 'a' })!.previous).toBeNull();
    expect(pagerOf({ ...source, openId: 'c' })!.next).toBeNull();
  });

  it('leaves out the status when the tab holds all of them', () => {
    expect(pagerOf({ ...source, openId: 'a', status: '' })!.position).toBe('1 van 3');
  });

  it('is nothing for an item that is not listed, or for none', () => {
    expect(pagerOf({ ...source, openId: 'x' })).toBeNull();
    expect(pagerOf({ ...source, openId: undefined })).toBeNull();
  });
});
