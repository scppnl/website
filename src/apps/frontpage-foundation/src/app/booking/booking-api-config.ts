import { InjectionToken } from '@angular/core';
import { environment } from '../../environments/environment';

/** The origin the booking API is reached at (the API gateway), without a trailing slash; empty when it is not configured. */
export const BOOKING_API_BASE_URL = new InjectionToken<string>('Booking API base URL', {
  providedIn: 'root',
  factory: () => environment.bookingApiBaseUrl,
});
