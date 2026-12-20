import type { BuildingChoice, DaypartId } from '../content/site-content';

export type { BuildingChoice, DaypartId };
export type GroupType = 'family' | 'school' | 'business' | 'other';

export interface BookingRequest {
  /** One per filled-in form: a retry of the same request sends the same id. */
  readonly submissionId: string;
  readonly name: string;
  readonly organisation: string;
  readonly email: string;
  readonly phone: string;
  readonly building: BuildingChoice;
  readonly groupType: GroupType;
  readonly date: string;
  /** They decide availability; the price is per day. */
  readonly dayparts: readonly DaypartId[];
  readonly guests: number;
  readonly remarks: string;
}
