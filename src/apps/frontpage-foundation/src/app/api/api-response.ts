import { HttpErrorResponse } from '@angular/common/http';

/** What every API answers, whether it succeeded or not. */
export interface ApiResponse<T> {
  /** The payload, or `null` when there is none (and always `null` for an error). */
  readonly data: T | null;
  /** `null` when the request succeeded. */
  readonly error: ApiError | null;
  readonly trace: { readonly traceId: string };
}

export interface ApiError {
  readonly status: number;
  /** A stable, lowercase code such as `validation-failed`, `unauthorized` or `unavailable`. */
  readonly code: string;
  readonly message: string;
  /** The problems per field (camelCase), only for `validation-failed`. */
  readonly fields?: Readonly<Record<string, readonly string[]>>;
}

function isEnvelope(body: unknown): body is ApiResponse<unknown> {
  return typeof body === 'object' && body !== null && 'data' in body && 'trace' in body;
}

/**
 * The payload of a successful response. A body that is not an envelope is returned as it is, so
 * a site that is released before an API moves to the envelope keeps working until the API follows.
 */
export function unwrapApiData<T>(body: ApiResponse<T> | T): T {
  return isEnvelope(body) ? (body.data as T) : (body as T);
}

/**
 * The fields the API found a problem with, from a `400` response. Also reads the `errors` of the
 * `application/problem+json` the APIs used to answer.
 */
export function apiFieldErrors(error: unknown): Readonly<Record<string, readonly string[]>> {
  if (!(error instanceof HttpErrorResponse) || error.status !== 400) return {};
  const body = error.error;
  return body?.error?.fields ?? body?.errors ?? {};
}

/** The trace id of a failed response, to quote when reporting a problem. */
export function apiTraceId(error: unknown): string | null {
  if (!(error instanceof HttpErrorResponse)) return null;
  return error.error?.trace?.traceId ?? error.headers?.get('X-Trace-Id') ?? null;
}

/** The stable code of a failed response (`bold-user-not-found`, ...), when the API sent one. */
export function apiErrorCode(error: unknown): string | null {
  if (!(error instanceof HttpErrorResponse)) return null;
  const code = error.error?.error?.code;
  return typeof code === 'string' ? code : null;
}
