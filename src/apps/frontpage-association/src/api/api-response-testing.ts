import { ApiError, ApiResponse } from "./api-response";

const TRACE_ID = "4bf92f3577b34da6a3ce929d0e0e4736";

/** A successful response of the API, to flush in a test. */
export function apiBody<T>(data: T | null = null): ApiResponse<T> {
    return { data, error: null, trace: { traceId: TRACE_ID } };
}

/** The body of a failed response of the API, to flush in a test. */
export function apiErrorBody(
    status: number,
    code: string,
    fields?: Record<string, string[]>,
): ApiResponse<null> {
    const error: ApiError = {
        status,
        code,
        message: "Something went wrong.",
        ...(fields && { fields }),
    };
    return { data: null, error, trace: { traceId: TRACE_ID } };
}
