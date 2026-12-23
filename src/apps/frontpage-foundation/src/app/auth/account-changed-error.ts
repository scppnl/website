/** A request that was prepared for one account was not sent, because somebody else is signed in now. */
export class AccountChangedError extends Error {
  constructor() {
    super('Another account is signed in');
    this.name = 'AccountChangedError';
  }
}
