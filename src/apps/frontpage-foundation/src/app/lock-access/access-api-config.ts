import { InjectionToken } from '@angular/core';
import { environment } from '../../environments/environment';

/** The origin the access API is reached at (the API gateway), without a trailing slash; empty when it is not configured. */
export const ACCESS_API_BASE_URL = new InjectionToken<string>('ACCESS_API_BASE_URL', {
  providedIn: 'root',
  factory: () => environment.accessApiBaseUrl,
});
