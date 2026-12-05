import { isReturnPath } from './return-paths';

describe('isReturnPath', () => {
  it.each([
    '/',
    '/toegang-aanvragen',
    '/tarieven',
    '/beheer/toegangsaanvragen',
    '/Toegang-Aanvragen',
    '/toegang-aanvragen/',
    '/pagina_1.v2~x',
    `/${'a'.repeat(199)}`,
  ])('accepts the page %s', (value) => {
    expect(isReturnPath(value)).toBe(true);
  });

  it.each([
    '',
    'tarieven',
    'https://evil.example/',
    'https://evil.example/tarieven',
    '//evil.example',
    '///evil.example',
    '/\\evil.example',
    '/%2Fevil.example',
    'javascript:alert(1)',
    '/tarieven?x=1',
    '/tarieven#top',
    '/tarieven/../contact',
    '/./tarieven',
    '/tarieven//contact',
    '/tarieven ',
    '/tarieven\n',
    '/tarieven@evil.example',
    '/inloggen',
    '/inloggen/geen-toegang',
    '/Inloggen',
    `/${'a'.repeat(200)}`,
    null,
    undefined,
    42,
    ['/tarieven'],
  ])('rejects %j', (value) => {
    expect(isReturnPath(value)).toBe(false);
  });

  it('is not confused by pages that only start like the sign-in page', () => {
    expect(isReturnPath('/inloggen-hulp')).toBe(true);
  });
});
