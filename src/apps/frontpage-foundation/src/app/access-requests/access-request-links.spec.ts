import { accessRequestLink, accessRequestPath } from './access-request-links';

describe('access request links', () => {
  it('names a request in the path, not in a query', () => {
    expect(accessRequestPath('AbCdEfGhIjKlMnOpQr09')).toBe(
      '/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09',
    );
    expect(accessRequestLink('AbCdEfGhIjKlMnOpQr09')).toEqual([
      '/beheer/toegangsaanvragen',
      'AbCdEfGhIjKlMnOpQr09',
    ]);
  });

  it('links to the list without an id', () => {
    expect(accessRequestLink()).toEqual(['/beheer/toegangsaanvragen']);
    expect(accessRequestLink(null)).toEqual(['/beheer/toegangsaanvragen']);
  });

  it('escapes what is not a plain id', () => {
    expect(accessRequestPath('a/b?c')).toBe('/beheer/toegangsaanvragen/a%2Fb%3Fc');
  });
});
