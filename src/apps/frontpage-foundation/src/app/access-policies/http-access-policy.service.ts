import { HttpClient, HttpContext } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import { ApiResponse, unwrapApiData } from '../api/api-response';
import { ifMatch, toAccessError } from '../access-requests/access-api-http';
import { personName } from '../access-requests/access-request-mapping';
import { UnavailableError } from '../access-requests/access-request-errors';
import { EXPECTED_ACCOUNT } from '../auth/access-token.interceptor';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import { AccessRequestCategory } from '../lock-access/access-request-category';
import {
  AccessPolicy,
  policyCategories,
  ruleFields,
  SavedAccessPolicies,
  SavedAccessPolicy,
} from './access-policy';
import { AccessPolicyDto } from './access-policy-dto';
import { AccessPolicyService } from './access-policy.service';

/** An answer without a rule or a revision cannot be saved on, so it counts as no answer. */
function toSavedPolicy(
  dto: AccessPolicyDto | null | undefined,
  category: AccessRequestCategory,
): SavedAccessPolicy {
  if (
    dto?.category !== category ||
    !dto.revision ||
    ![dto.groups, dto.days, dto.locks].every(Array.isArray)
  ) {
    throw new UnavailableError(null);
  }
  return {
    rule: { ...ruleFields(dto), monthlyLimit: dto.monthlyLimit ?? null },
    revision: dto.revision,
    ...(dto.updatedAt ? { updatedAt: dto.updatedAt } : {}),
    ...(dto.updatedBy ? { updatedBy: personName(dto.updatedBy) } : {}),
  };
}

@Injectable()
export class HttpAccessPolicyService extends AccessPolicyService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(ACCESS_API_BASE_URL).trim().replace(/\/+$/, '');

  async list(): Promise<SavedAccessPolicies> {
    const policies = await this.send(
      this.http.get<ApiResponse<AccessPolicyDto[]> | AccessPolicyDto[]>(this.url()),
    );
    if (!Array.isArray(policies)) throw new UnavailableError(null);
    return Object.fromEntries(
      policyCategories.map((category) => [
        category,
        toSavedPolicy(
          policies.find((policy) => policy?.category === category),
          category,
        ),
      ]),
    ) as SavedAccessPolicies;
  }

  async save(
    category: AccessRequestCategory,
    rule: AccessPolicy,
    revision: string,
    account: string,
  ): Promise<SavedAccessPolicy> {
    const policy = await this.send(
      this.http.put<ApiResponse<AccessPolicyDto> | AccessPolicyDto>(
        this.url(category),
        ruleFields(rule),
        { headers: ifMatch(revision), context: new HttpContext().set(EXPECTED_ACCOUNT, account) },
      ),
    );
    return toSavedPolicy(policy, category);
  }

  private async send<T>(call: Observable<ApiResponse<T> | T>): Promise<T | null> {
    if (this.baseUrl.length === 0) throw new UnavailableError(null);
    try {
      return unwrapApiData(await firstValueFrom(call)) ?? null;
    } catch (error) {
      throw toAccessError(error);
    }
  }

  private url(category?: AccessRequestCategory): string {
    return `${this.baseUrl}/access/policies${category ? `/${category}` : ''}`;
  }
}
