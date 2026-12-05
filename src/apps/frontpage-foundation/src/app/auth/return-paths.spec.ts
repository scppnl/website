import { isReturnPath } from './return-paths';

describe('isReturnPath', () => {
  it('accepts the fixed pages', () => {
    expect(isReturnPath('/toegang-aanvragen')).toBe(true);
  });

  it('rejects everything else', () => {
    for (const value of [
      '',
      '/',
      '/beheer',
      '/Toegang-Aanvragen',
      '/toegang-aanvragen/',
      '/toegang-aanvragen?x=1',
      '//evil.example',
      'https://evil.example/toegang-aanvragen',
      null,
      undefined,
      ['/toegang-aanvragen'],
    ]) {
      expect(isReturnPath(value)).toBe(false);
    }
  });
});
