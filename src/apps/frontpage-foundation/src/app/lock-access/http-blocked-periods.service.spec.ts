import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { apiBody, apiErrorBody } from '../api/api-response-testing';
import { ACCESS_API_BASE_URL } from './access-api-config';
import { HttpBlockedPeriodsService } from './http-blocked-periods.service';

describe('HttpBlockedPeriodsService', () => {
  const url = 'https://api.example.org/access/blocked-periods';

  function setup(baseUrl = 'https://api.example.org/') {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        HttpBlockedPeriodsService,
        { provide: ACCESS_API_BASE_URL, useValue: baseUrl },
      ],
    });
    return {
      service: TestBed.inject(HttpBlockedPeriodsService),
      http: TestBed.inject(HttpTestingController),
    };
  }

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('asks the access API for the days and returns the periods as dates', async () => {
    const { service, http } = setup();

    const result = service.list('2027-03-01', '2027-03-31');
    const call = http.expectOne((request) => request.url === url);
    expect(call.request.method).toBe('GET');
    expect(call.request.params.get('from')).toBe('2027-03-01');
    expect(call.request.params.get('to')).toBe('2027-03-31');
    expect(call.request.body).toBeNull();
    call.flush(
      apiBody({
        periods: [
          { start: '2027-03-13T06:00:00Z', end: '2027-03-13T17:00:00Z' },
          { start: '2027-03-20T06:00:00Z', end: '2027-03-20T12:00:00Z' },
        ],
      }),
    );

    expect(await result).toEqual([
      { start: new Date('2027-03-13T06:00:00Z'), end: new Date('2027-03-13T17:00:00Z') },
      { start: new Date('2027-03-20T06:00:00Z'), end: new Date('2027-03-20T12:00:00Z') },
    ]);
  });

  it('returns no periods when there are none', async () => {
    const { service, http } = setup();

    const result = service.list('2027-03-01', '2027-03-31');
    http.expectOne((request) => request.url === url).flush(apiBody({ periods: [] }));

    expect(await result).toEqual([]);
  });

  it('rejects when the API refuses or is down', async () => {
    const { service, http } = setup();

    const refused = service.list('2027-03-01', '2027-03-31');
    http
      .expectOne((request) => request.url === url)
      .flush(apiErrorBody(503, 'unavailable'), { status: 503, statusText: 'Service Unavailable' });
    await expect(refused).rejects.toMatchObject({ status: 503 });

    const down = service.list('2027-03-01', '2027-03-31');
    http.expectOne((request) => request.url === url).error(new ProgressEvent('error'));
    await expect(down).rejects.toBeTruthy();
  });

  it('rejects an answer it does not understand', async () => {
    const { service, http } = setup();

    const result = service.list('2027-03-01', '2027-03-31');
    http
      .expectOne((request) => request.url === url)
      .flush(apiBody({ periods: [{ start: 'not a time', end: '2027-03-13T17:00:00Z' }] }));

    await expect(result).rejects.toThrow('not understood');
  });

  it('rejects without a request when the access API is not configured', async () => {
    const { service, http } = setup('');

    await expect(service.list('2027-03-01', '2027-03-31')).rejects.toThrow(
      'Access API is not configured',
    );
    http.expectNone(() => true);
  });
});
