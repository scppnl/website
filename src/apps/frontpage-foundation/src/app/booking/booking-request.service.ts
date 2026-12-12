import { HttpClient, HttpContext, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { inject, Injectable, InjectionToken } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse, apiErrorCode, unwrapApiData } from '../api/api-response';
import { ANONYMOUS_REQUEST } from '../auth/access-token.interceptor';
import { dayparts, DaypartId } from '../content/site-content';
import { BookingSlotUnavailableError, BookingSubmissionConflictError } from './booking-errors';
import { BookingRequest } from './booking-request';
import { BOOKING_TURNSTILE_SITE_KEY } from './booking-turnstile';

export const BOOKING_API_BASE_URL = new InjectionToken<string>('Booking API base URL', {
  providedIn: 'root',
  factory: () => environment.bookingApiBaseUrl,
});

/** `GET /bookings/availability`: the taken dayparts between two dates, inclusive. */
interface AvailabilityDto {
  readonly taken: readonly { readonly date: string; readonly daypart: string }[];
}

const KNOWN_DAYPARTS: readonly string[] = dayparts.map((part) => part.id);

/** Booking requests and availability are for anonymous visitors: no session, so no bearer token. */
const anonymous = () => new HttpContext().set(ANONYMOUS_REQUEST, true);

@Injectable({ providedIn: 'root' })
export class BookingRequestService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(BOOKING_API_BASE_URL);

  readonly available = this.baseUrl.trim().length > 0 && inject(BOOKING_TURNSTILE_SITE_KEY).length > 0;

  /**
   * Sends the request. Resolves for `200` and `201`. A `409` becomes a
   * {@link BookingSlotUnavailableError} or a {@link BookingSubmissionConflictError}; every other
   * failure is the `HttpErrorResponse` itself.
   */
  async submit(request: BookingRequest, turnstileToken: string): Promise<void> {
    const baseUrl = this.root();
    try {
      await firstValueFrom(
        this.http.post<unknown>(
          `${baseUrl}/bookings`,
          { ...request, turnstileToken },
          { context: anonymous() },
        ),
      );
    } catch (error) {
      throw this.conflict(error) ?? error;
    }
  }

  /** The dayparts on `date` (`yyyy-MM-dd`) that are held by another booking. */
  async takenDayparts(date: string): Promise<readonly DaypartId[]> {
    const baseUrl = this.root();
    const params = new HttpParams().set('from', date).set('to', date);
    const body = await firstValueFrom(
      this.http.get<ApiResponse<AvailabilityDto> | AvailabilityDto>(`${baseUrl}/bookings/availability`, {
        params,
        context: anonymous(),
      }),
    );
    const taken = unwrapApiData(body)?.taken;
    return (taken ?? [])
      .filter((slot) => slot.date === date && KNOWN_DAYPARTS.includes(slot.daypart))
      .map((slot) => slot.daypart as DaypartId);
  }

  private root(): string {
    if (!this.available) {
      throw new Error('The booking API base URL is not configured.');
    }
    return this.baseUrl.trim().replace(/\/+$/, '');
  }

  private conflict(error: unknown): Error | null {
    if (!(error instanceof HttpErrorResponse) || error.status !== 409) return null;
    switch (apiErrorCode(error)) {
      case 'slot-unavailable': {
        const fields: unknown = error.error?.error?.fields?.dayparts;
        const named = Array.isArray(fields) ? fields : [];
        return new BookingSlotUnavailableError(
          named.filter((name): name is DaypartId => KNOWN_DAYPARTS.includes(name)),
        );
      }
      case 'submission-conflict':
        return new BookingSubmissionConflictError();
      default:
        return null;
    }
  }
}
