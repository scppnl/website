import { BlockedPeriod } from './blocked-period';

/** It is only a token: the route provides an implementation. */
export abstract class BlockedPeriodsService {
  abstract list(from: string, to: string): Promise<readonly BlockedPeriod[]>;
}
