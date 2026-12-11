import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiResponse, unwrapApiData } from '../api/api-response';
import { ACCESS_API_BASE_URL } from './access-api-config';
import { BlockedPeriod } from './blocked-period';
import { BlockedPeriodsService } from './blocked-periods.service';

interface BlockedPeriodsBody {
  readonly periods: readonly { readonly start: string; readonly end: string }[];
}

/**
 * Reads `GET /access/blocked-periods` of the access API. The bearer token is added by
 * `accessTokenInterceptor`. Any signed-in member may read it, and it holds start and end only.
 */
@Injectable()
export class HttpBlockedPeriodsService extends BlockedPeriodsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(ACCESS_API_BASE_URL).trim().replace(/\/+$/, '');

  async list(from: string, to: string): Promise<readonly BlockedPeriod[]> {
    if (this.baseUrl.length === 0) throw new Error('Access API is not configured');
    const body = unwrapApiData(
      await firstValueFrom(
        this.http.get<ApiResponse<BlockedPeriodsBody> | BlockedPeriodsBody>(
          `${this.baseUrl}/access/blocked-periods`,
          { params: { from, to } },
        ),
      ),
    );
    if (!Array.isArray(body?.periods)) throw new Error('The blocked periods were not understood');
    return body.periods.map(({ start, end }) => {
      const period = { start: new Date(start), end: new Date(end) };
      if (Number.isNaN(period.start.getTime()) || Number.isNaN(period.end.getTime())) {
        throw new Error('The blocked periods were not understood');
      }
      return period;
    });
  }
}
