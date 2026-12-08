import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { apiFieldErrors, apiTraceId, unwrapApiData } from './api-response';
import { apiBody, apiErrorBody } from './api-response-testing';

describe('api response', () => {
  describe('unwrapApiData', () => {
    it('returns the data of an envelope', () => {
      expect(unwrapApiData(apiBody({ id: 'x' }))).toEqual({ id: 'x' });
    });

    it('returns the data of an envelope without a payload as null', () => {
      expect(unwrapApiData(apiBody())).toBeNull();
    });

    it('returns a body that is not an envelope as it is', () => {
      expect(unwrapApiData({ accessToken: 'a', expiresAt: 'b' })).toEqual({
        accessToken: 'a',
        expiresAt: 'b',
      });
    });

    it('does not mistake a payload that has a data property for an envelope', () => {
      expect(unwrapApiData<{ data: number }>({ data: 1 })).toEqual({ data: 1 });
    });
  });

  describe('apiFieldErrors', () => {
    const failure = (status: number, error: unknown) =>
      new HttpErrorResponse({ status, error, statusText: 'x' });

    it('reads the fields of a validation error', () => {
      const error = failure(400, apiErrorBody(400, 'validation-failed', { name: ['invalid'] }));
      expect(apiFieldErrors(error)).toEqual({ name: ['invalid'] });
    });

    it('reads the errors of the problem details the APIs used to answer', () => {
      expect(apiFieldErrors(failure(400, { errors: { name: ['invalid'] } }))).toEqual({
        name: ['invalid'],
      });
    });

    it('finds no fields in other failures', () => {
      expect(apiFieldErrors(failure(403, apiErrorBody(403, 'verification-failed')))).toEqual({});
      expect(apiFieldErrors(failure(400, null))).toEqual({});
      expect(apiFieldErrors(new Error('offline'))).toEqual({});
    });
  });

  describe('apiTraceId', () => {
    it('reads the trace id of the body, then of the header', () => {
      expect(
        apiTraceId(
          new HttpErrorResponse({ status: 500, error: apiErrorBody(500, 'internal-error') }),
        ),
      ).toBe('4bf92f3577b34da6a3ce929d0e0e4736');
      expect(
        apiTraceId(
          new HttpErrorResponse({
            status: 502,
            error: 'bad gateway',
            headers: new HttpHeaders({ 'X-Trace-Id': 'abc' }),
          }),
        ),
      ).toBe('abc');
    });

    it('has no trace id for a failure that never reached an API', () => {
      expect(apiTraceId(new Error('offline'))).toBeNull();
    });
  });
});
