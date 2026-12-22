import { LockAccessRequest, LockAccessSubmission } from './lock-access-request';

export class SessionExpiredError extends Error {
  constructor() {
    super('The session has ended');
    this.name = 'SessionExpiredError';
  }
}

/** It is only a token: the route provides an implementation. */
export abstract class LockAccessRequestService {
  abstract submit(request: LockAccessRequest): Promise<LockAccessSubmission>;
}
