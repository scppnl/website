import { InjectionToken } from '@angular/core';
import { environment } from '../../environments/environment';

export const BOOKING_API_BASE_URL = new InjectionToken<string>('Booking API base URL', {
  providedIn: 'root',
  factory: () => environment.bookingApiBaseUrl,
});
