import { HttpErrorResponse } from "@angular/common/http";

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

/** Also reads the `errors` of the `application/problem+json` the API used to answer. */
export function apiFieldErrors(
    error: unknown,
): Readonly<Record<string, readonly string[]>> {
    if (!(error instanceof HttpErrorResponse) || error.status !== 400) {
        return {};
    }
    const body = error.error;
    return body?.error?.fields ?? body?.errors ?? {};
}

export function apiTraceId(error: unknown): string | null {
    if (!(error instanceof HttpErrorResponse)) return null;
    return (
        error.error?.trace?.traceId ?? error.headers?.get("X-Trace-Id") ?? null
    );
}
