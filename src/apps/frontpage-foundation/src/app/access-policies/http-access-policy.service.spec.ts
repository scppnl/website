import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { throwError } from 'rxjs';
import {
  ConflictError,
  ForbiddenError,
  NotFoundError,
  UnavailableError,
  ValidationError,
} from '../access-requests/access-request-errors';
import { apiBody, apiErrorBody } from '../api/api-response-testing';
import { EXPECTED_ACCOUNT } from '../auth/access-token.interceptor';
import { AccountChangedError } from '../auth/account-changed-error';
import { ACCESS_API_BASE_URL } from '../lock-access/access-api-config';
import { SessionExpiredError } from '../lock-access/lock-access-request.service';
import { examplePolicies, policyDto, policyDtos, unsaved } from './access-policy-testing';
import { HttpAccessPolicyService } from './http-access-policy.service';

const base = 'https://api.example.org/access/policies';

describe('HttpAccessPolicyService', () => {
  function setup(baseUrl = 'https://api.example.org/') {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        HttpAccessPolicyService,
        { provide: ACCESS_API_BASE_URL, useValue: baseUrl },
      ],
    });
    return {
      service: TestBed.inject(HttpAccessPolicyService),
      http: TestBed.inject(HttpTestingController),
    };
  }

  afterEach(() => TestBed.inject(HttpTestingController, null, { optional: true })?.verify());

  it('reads the rule, revision and last change of every category', async () => {
    const { service, http } = setup();

    const result = service.list();
    const call = http.expectOne(base);
    expect(call.request.method).toBe('GET');
    call.flush(apiBody(policyDtos({ overig: { ...unsaved, monthlyLimit: null } })));

    const policies = await result;
    expect(policies.kamp).toEqual({
      rule: examplePolicies().kamp,
      revision: 'kamp-r1',
      updatedAt: '2026-12-21T09:30:00Z',
      updatedBy: 'Karin Willems',
    });
    expect(policies.overig).toEqual({
      rule: { ...examplePolicies().overig, monthlyLimit: null },
      revision: 'unsaved',
    });
  });

  it.each([
    ['no data', null],
    ['no list', {}],
    ['a missing category', policyDtos().slice(1)],
    ['a category without a revision', policyDtos({ kamp: { revision: '' } })],
    ['a category without its groups', policyDtos({ kamp: { groups: undefined } })],
  ])('counts an answer with %s as a failed load', async (_, data) => {
    const { service, http } = setup();

    const result = service.list();
    http.expectOne(base).flush(apiBody(data));

    await expect(result).rejects.toBeInstanceOf(UnavailableError);
  });

  it('puts the nine fields of a rule and nothing else, naming the revision', async () => {
    const { service, http } = setup();

    const rule = { ...examplePolicies().kamp, category: 'kamp', revision: 'kamp-r1' };
    const result = service.save('kamp', rule, 'kamp-r1', 'jan@scpp.nl');
    const call = http.expectOne(`${base}/kamp`);
    expect(call.request.method).toBe('PUT');
    expect(call.request.headers.get('If-Match')).toBe('"kamp-r1"');
    expect(call.request.context.get(EXPECTED_ACCOUNT)).toBe('jan@scpp.nl');
    expect(call.request.body).toEqual(examplePolicies().kamp);
    call.flush(apiBody(policyDto('kamp', { revision: 'kamp-r2' })));

    await expect(result).resolves.toMatchObject({ revision: 'kamp-r2' });
  });

  it('does not take an answer for another category as the saved rule', async () => {
    const { service, http } = setup();

    const result = service.save('kamp', examplePolicies().kamp, 'kamp-r1', 'jan@scpp.nl');
    http.expectOne(`${base}/kamp`).flush(apiBody(policyDto('overig')));

    await expect(result).rejects.toBeInstanceOf(UnavailableError);
  });

  it.each([
    [400, 'bad-request', ValidationError],
    [401, 'unauthorized', SessionExpiredError],
    [403, 'forbidden', ForbiddenError],
    [404, 'not-found', NotFoundError],
    [412, 'precondition-failed', ConflictError],
    [428, 'precondition-required', UnavailableError],
    [503, 'unavailable', UnavailableError],
  ])('turns a %i into the matching error', async (status, code, type) => {
    const { service, http } = setup();

    const result = service.save('kamp', examplePolicies().kamp, 'kamp-r1', 'jan@scpp.nl');
    http
      .expectOne(`${base}/kamp`)
      .flush(apiErrorBody(status, code), { status, statusText: 'Error' });

    await expect(result).rejects.toBeInstanceOf(type);
  });

  it('keeps the refused groups by the reason for refusing them', async () => {
    const { service, http } = setup();

    const result = service.save('kamp', examplePolicies().kamp, 'kamp-r1', 'jan@scpp.nl');
    http
      .expectOne(`${base}/kamp`)
      .flush(apiErrorBody(400, 'validation-failed', { 'groups-unknown': ['weg@scpp.nl'] }), {
        status: 400,
        statusText: 'Bad Request',
      });

    await expect(result).rejects.toMatchObject({ fields: { 'groups-unknown': ['weg@scpp.nl'] } });
  });

  it('passes on that the request was not sent for another account', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([() => throwError(() => new AccountChangedError())])),
        HttpAccessPolicyService,
        { provide: ACCESS_API_BASE_URL, useValue: 'https://api.example.org' },
      ],
    });
    const service = TestBed.inject(HttpAccessPolicyService);

    await expect(
      service.save('kamp', examplePolicies().kamp, 'kamp-r1', 'jan@scpp.nl'),
    ).rejects.toBeInstanceOf(AccountChangedError);
  });

  it('keeps the trace id of an unavailable API to quote', async () => {
    const { service, http } = setup();

    const result = service.list();
    http
      .expectOne(base)
      .flush(apiErrorBody(503, 'unavailable'), { status: 503, statusText: 'Unavailable' });

    await expect(result).rejects.toMatchObject({ traceId: '4bf92f3577b34da6a3ce929d0e0e4736' });
  });

  it('does not send anything when no API is configured', async () => {
    const { service, http } = setup('');

    await expect(service.list()).rejects.toBeInstanceOf(UnavailableError);
    http.expectNone(() => true);
  });
});
