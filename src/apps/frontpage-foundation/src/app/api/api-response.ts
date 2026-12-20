import { HttpErrorResponse } from '@angular/common/http';

export interface ApiResponse<T> {
  readonly data: T | null;
  readonly error: ApiError | null;
  readonly trace: { readonly traceId: string };
}

export interface ApiError {
  readonly status: number;
  readonly code: string;
  readonly message: string;
  readonly fields?: Readonly<Record<string, readonly string[]>>;
}

function isEnvelope(body: unknown): body is ApiResponse<unknown> {
  return typeof body === 'object' && body !== null && 'data' in body && 'trace' in body;
}

/** A body that is not an envelope is returned as it is, so a site that is released before an API moves to the envelope keeps working until the API follows. */
export function unwrapApiData<T>(body: ApiResponse<T> | T): T {
  return isEnvelope(body) ? (body.data as T) : (body as T);
}

/** Also reads the `errors` of the `application/problem+json` the APIs used to answer. */
export function apiFieldErrors(error: unknown): Readonly<Record<string, readonly string[]>> {
  if (!(error instanceof HttpErrorResponse) || error.status !== 400) return {};
  const body = error.error;
  return body?.error?.fields ?? body?.errors ?? {};
}

export function apiTraceId(error: unknown): string | null {
  if (!(error instanceof HttpErrorResponse)) return null;
  return error.error?.trace?.traceId ?? error.headers?.get('X-Trace-Id') ?? null;
}

export function apiErrorCode(error: unknown): string | null {
  if (!(error instanceof HttpErrorResponse)) return null;
  const code = error.error?.error?.code;
  return typeof code === 'string' ? code : null;
}
