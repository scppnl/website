import { BlockedPeriod } from './blocked-period';

/** Where the times in which the clubhouse is rented come from. It is only a token: the route provides an implementation. */
export abstract class BlockedPeriodsService {
  /**
   * The blocked periods that overlap the days from `from` to `to` (both `YYYY-MM-DD`, clubhouse
   * days, both included), the ones that start first first, as whole periods. Rejects when they
   * could not be loaded.
   */
  abstract list(from: string, to: string): Promise<readonly BlockedPeriod[]>;
}
