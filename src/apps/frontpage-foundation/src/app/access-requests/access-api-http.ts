import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { apiErrorCode, apiFieldErrors, apiTraceId } from '../api/api-response';
import { AccountChangedError } from '../auth/account-changed-error';
import { SessionExpiredError } from '../lock-access/lock-access-request.service';
import {
  BoldUnavailableError,
  BoldUserAmbiguousError,
  BoldUserChangedError,
  BoldUserNotFoundError,
  ConflictError,
  ForbiddenError,
  LockAccessFailedError,
  NotFoundError,
  PeriodNotSupportedError,
  UnavailableError,
  ValidationError,
} from './access-request-errors';

/** What the management calls of the access API have in common. */
export function toAccessError(error: unknown): Error {
  // Nothing was sent, so this is not an answer of the API.
  if (error instanceof AccountChangedError) return error;
  if (error instanceof HttpErrorResponse) {
    switch (error.status) {
      case 400:
        return new ValidationError(apiFieldErrors(error));
      case 401:
        // From the access API (the token was refused twice) or from the auth API (no session).
        return new SessionExpiredError();
      case 403:
        return new ForbiddenError();
      case 404:
        return new NotFoundError();
      // A 409 after email delivery also requires a fresh read of the decision.
      case 409:
        return conflictError(apiErrorCode(error));
      case 412:
        return new ConflictError();
      case 502:
        return badGatewayError(error);
    }
  }
  return new UnavailableError(apiTraceId(error));
}

export function ifMatch(revision: string): HttpHeaders {
  return new HttpHeaders({ 'If-Match': `"${revision}"` });
}

function conflictError(code: string | null): Error {
  switch (code) {
    case 'bold-user-not-found':
      return new BoldUserNotFoundError();
    case 'bold-user-ambiguous':
      return new BoldUserAmbiguousError();
    case 'bold-user-changed':
      return new BoldUserChangedError();
    case 'period-not-supported':
      return new PeriodNotSupportedError();
    default:
      return new ConflictError();
  }
}

function badGatewayError(error: HttpErrorResponse): Error {
  switch (apiErrorCode(error)) {
    case 'bold-unavailable':
      return new BoldUnavailableError();
    case 'lock-access-failed':
      return new LockAccessFailedError();
    default:
      return new UnavailableError(apiTraceId(error));
  }
}
