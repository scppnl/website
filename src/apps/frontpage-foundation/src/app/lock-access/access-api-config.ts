import { InjectionToken } from '@angular/core';
import { environment } from '../../environments/environment';

export const ACCESS_API_BASE_URL = new InjectionToken<string>('ACCESS_API_BASE_URL', {
  providedIn: 'root',
  factory: () => environment.accessApiBaseUrl,
});
