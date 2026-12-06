import { HttpErrorResponse } from "@angular/common/http";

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
    /** A stable, lowercase code such as `validation-failed` or `unavailable`. */
    readonly code: string;
    readonly message: string;
    /** The problems per field (camelCase), only for `validation-failed`. */
    readonly fields?: Readonly<Record<string, readonly string[]>>;
}

/**
 * The fields the API found a problem with, from a `400` response. Also reads the `errors` of the
 * `application/problem+json` the API used to answer.
 */
export function apiFieldErrors(
    error: unknown,
): Readonly<Record<string, readonly string[]>> {
    if (!(error instanceof HttpErrorResponse) || error.status !== 400) {
        return {};
    }
    const body = error.error;
    return body?.error?.fields ?? body?.errors ?? {};
}

/** The trace id of a failed response, to quote when reporting a problem. */
export function apiTraceId(error: unknown): string | null {
    if (!(error instanceof HttpErrorResponse)) return null;
    return (
        error.error?.trace?.traceId ?? error.headers?.get("X-Trace-Id") ?? null
    );
}
