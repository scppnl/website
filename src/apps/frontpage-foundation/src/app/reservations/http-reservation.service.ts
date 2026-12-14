import {
  HttpClient,
  HttpContext,
  HttpErrorResponse,
  HttpHeaders,
} from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import {
  apiErrorCode,
  apiFieldErrors,
  ApiResponse,
  apiTraceId,
  unwrapApiData,
} from '../api/api-response';
import { MANAGEMENT_REQUEST } from '../auth/access-token.interceptor';
import { BOOKING_API_BASE_URL } from '../booking/booking-api-config';
import { SessionExpiredError } from '../lock-access/lock-access-request.service';
import {
  NewReservation,
  Reservation,
  ReservationDetails,
  ReservationStatus,
  StatusChange,
} from './reservation';
import {
  ReservationForbiddenError,
  ReservationNotFoundError,
  ReservationSlotTakenError,
  ReservationStaleError,
  ReservationSubmissionConflictError,
  ReservationTransitionError,
  ReservationUnavailableError,
  ReservationValidationError,
} from './reservation-errors';
import { ReservationService } from './reservation.service';

/** What an HTTP failure means for the page. */
function toReservationError(error: unknown): Error {
  if (error instanceof HttpErrorResponse) {
    switch (error.status) {
      case 400:
        return new ReservationValidationError(apiFieldErrors(error));
      case 401:
        // From the booking API (the token was refused twice) or from the auth API (no session).
        return new SessionExpiredError();
      case 403:
        return new ReservationForbiddenError();
      case 404:
        return new ReservationNotFoundError();
      case 409:
        return conflictError(error);
      case 412:
      // No usable revision was sent: the page sends one on every change, so this is a page that is out of date.
      case 428:
        return new ReservationStaleError();
    }
  }
  return new ReservationUnavailableError(apiTraceId(error));
}

/** A `409`: a daypart is held, the status cannot move, or the id of an addition is another reservation's. */
function conflictError(error: HttpErrorResponse): Error {
  switch (apiErrorCode(error)) {
    case 'slot-taken':
      return new ReservationSlotTakenError(apiDayparts(error));
    case 'web-key-busy':
      return new ReservationStaleError();
    case 'transition-not-allowed':
      return new ReservationTransitionError();
    case 'submission-conflict':
      return new ReservationSubmissionConflictError();
    default:
      return new ReservationUnavailableError(apiTraceId(error));
  }
}

function apiDayparts(error: HttpErrorResponse): readonly string[] {
  const fields = error.error?.error?.fields as Record<string, unknown> | undefined;
  const dayparts = fields?.['dayparts'];
  return Array.isArray(dayparts) ? dayparts.filter((part) => typeof part === 'string') : [];
}

/** The revision as the API wants it in `If-Match`: one quoted strong entity tag. */
function ifMatch(revision: string): HttpHeaders {
  return new HttpHeaders({ 'If-Match': `"${revision}"` });
}

/** The calls opt in to the bearer token: the booking API's other routes are public and never get one. */
const management = new HttpContext().set(MANAGEMENT_REQUEST, true);

/**
 * Lists, changes and adds reservations at the booking API's `/bookings`. Every call asks `accessTokenInterceptor` for the
 * bearer token (`MANAGEMENT_REQUEST`), and the API takes who changes a reservation from it, so no body holds a name. A
 * change names the revision it was based on in `If-Match`, so the API can refuse it when the reservation changed since.
 */
@Injectable()
export class HttpReservationService extends ReservationService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(BOOKING_API_BASE_URL).trim().replace(/\/+$/, '');

  async list(status?: ReservationStatus): Promise<Reservation[]> {
    const reservations = await this.send(
      this.http.get<ApiResponse<Reservation[]>>(this.url(), {
        context: management,
        params: status ? { status } : {},
      }),
    );
    return reservations ?? [];
  }

  get(id: string): Promise<Reservation> {
    return this.reservation(
      this.http.get<ApiResponse<Reservation>>(this.url(id), {
        context: management,
        transferCache: false,
      }),
    );
  }

  synchronizeWebKey(id: string, revision: string, emailOnly: boolean): Promise<Reservation> {
    return this.reservation(
      this.http.put<ApiResponse<Reservation>>(this.url(id, emailOnly ? 'web-key/email' : 'web-key'), null, {
        context: management,
        headers: ifMatch(revision),
      }),
    );
  }

  setStatus(id: string, change: StatusChange, revision: string): Promise<Reservation> {
    const body = { status: change.status, comment: change.comment.trim(), notify: change.notify };
    return this.reservation(
      this.http.put<ApiResponse<Reservation>>(this.url(id, 'status'), body, {
        context: management,
        headers: ifMatch(revision),
      }),
    );
  }

  edit(id: string, details: ReservationDetails, revision: string): Promise<Reservation> {
    return this.reservation(
      this.http.put<ApiResponse<Reservation>>(this.url(id), details, {
        context: management,
        headers: ifMatch(revision),
      }),
    );
  }

  add(reservation: NewReservation): Promise<Reservation> {
    return this.reservation(
      this.http.post<ApiResponse<Reservation>>(this.url(), reservation, { context: management }),
    );
  }

  private async reservation(call: Observable<ApiResponse<Reservation>>): Promise<Reservation> {
    const reservation = await this.send(call);
    // An answer without a revision cannot be changed safely later.
    if (!reservation?.revision) throw new ReservationUnavailableError(null);
    return reservation;
  }

  private async send<T>(call: Observable<ApiResponse<T>>): Promise<T | null> {
    if (this.baseUrl.length === 0) throw new ReservationUnavailableError(null);
    try {
      return unwrapApiData(await firstValueFrom(call)) ?? null;
    } catch (error) {
      throw toReservationError(error);
    }
  }

  private url(id?: string, suffix?: string): string {
    const path = id ? `/${encodeURIComponent(id)}${suffix ? `/${suffix}` : ''}` : '';
    return `${this.baseUrl}/bookings${path}`;
  }
}
