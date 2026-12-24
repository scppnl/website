import { AccessRequest, AccessRequestDecision } from './access-request';

export abstract class AccessRequestService {
  private saves: Promise<unknown> = Promise.resolve();

  /** A save goes on after its page is left. The service stays, so the next page can wait for it here. */
  track(save: Promise<void>): Promise<void> {
    this.saves = Promise.allSettled([this.saves, save]);
    return save;
  }

  /** Resolves when the tracked saves are over, however they ended. */
  async settled(): Promise<void> {
    await this.saves;
  }

  abstract list(): Promise<AccessRequest[]>;

  abstract decide(
    id: string,
    decision: AccessRequestDecision,
    revision: string,
  ): Promise<AccessRequest>;

  abstract syncLockAccess(id: string, revision: string): Promise<AccessRequest>;
}
