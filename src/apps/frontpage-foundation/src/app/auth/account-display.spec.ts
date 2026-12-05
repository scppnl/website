import { accountFullName, accountInitials, accountShortName } from './account-display';

const session = { email: 'jan.jansen@scpp.nl', name: 'Jan Jansen', expiresAt: '', permissions: [] };

describe('account display', () => {
  it('uses the name when Google sent one', () => {
    expect(accountFullName(session)).toBe('Jan Jansen');
    expect(accountShortName(session)).toBe('Jan');
    expect(accountInitials(session)).toBe('JJ');
  });

  it('uses the first and last word of a longer name', () => {
    const long = { ...session, name: '  anne  van der   Berg ' };
    expect(accountFullName(long)).toBe('anne van der Berg');
    expect(accountShortName(long)).toBe('anne');
    expect(accountInitials(long)).toBe('AB');
  });

  it('uses one letter for a single name', () => {
    expect(accountInitials({ ...session, name: 'Madonna' })).toBe('M');
  });

  it('falls back to the e-mail address without a name', () => {
    const anonymous = { ...session, name: null };
    expect(accountFullName(anonymous)).toBe('jan.jansen@scpp.nl');
    expect(accountShortName(anonymous)).toBe('jan.jansen');
    expect(accountInitials(anonymous)).toBe('J');
    expect(accountInitials({ ...session, name: '   ' })).toBe('J');
  });
});
