import { HttpErrorResponse, HttpHeaders } from "@angular/common/http";
import { apiFieldErrors, apiTraceId } from "./api-response";
import { apiErrorBody } from "./api-response-testing";

describe("api response", () => {
    const failure = (status: number, error: unknown) =>
        new HttpErrorResponse({ status, error, statusText: "x" });

    it("reads the fields of a validation error", () => {
        const error = failure(
            400,
            apiErrorBody(400, "validation-failed", { name: ["invalid"] }),
        );
        expect(apiFieldErrors(error)).toEqual({ name: ["invalid"] });
    });

    it("reads the errors of the problem details the API used to answer", () => {
        expect(
            apiFieldErrors(failure(400, { errors: { name: ["invalid"] } })),
        ).toEqual({ name: ["invalid"] });
    });

    it("finds no fields in other failures", () => {
        expect(
            apiFieldErrors(
                failure(403, apiErrorBody(403, "verification-failed")),
            ),
        ).toEqual({});
        expect(apiFieldErrors(failure(400, null))).toEqual({});
        expect(apiFieldErrors(new Error("offline"))).toEqual({});
    });

    it("reads the trace id of the body, then of the header", () => {
        expect(
            apiTraceId(failure(500, apiErrorBody(500, "internal-error"))),
        ).toBe("4bf92f3577b34da6a3ce929d0e0e4736");
        expect(
            apiTraceId(
                new HttpErrorResponse({
                    status: 502,
                    error: "bad gateway",
                    headers: new HttpHeaders({ "X-Trace-Id": "abc" }),
                }),
            ),
        ).toBe("abc");
        expect(apiTraceId(new Error("offline"))).toBeNull();
    });
});
