import { HttpStatus } from "@nestjs/common";

export type CloudErrorCode =
  | "INVALID_ARGUMENT"
  | "MALFORMED_MESSAGE"
  | "RATE_LIMITED"
  | "EMAIL_TAKEN"
  | "INVALID_CREDENTIALS"
  | "ACCOUNT_LOCKED"
  | "UNAUTHORIZED"
  | "FORBIDDEN"
  | "TOKEN_EXPIRED"
  | "TOKEN_REVOKED"
  | "SESSION_REUSE_DETECTED"
  | "DEVICE_NOT_REGISTERED"
  | "DEVICE_REVOKED"
  | "DEVICE_LIMIT_REACHED"
  | "DEVICE_KEY_CONFLICT"
  | "CHALLENGE_EXPIRED"
  | "SIGNATURE_INVALID"
  | "LICENSE_NOT_FOUND"
  | "LICENSE_INACTIVE"
  | "LICENSE_EXPIRED"
  | "LICENSE_REVOKED"
  | "ENTITLEMENT_REQUIRED"
  | "IDEMPOTENCY_CONFLICT"
  | "CLOUD_UNAVAILABLE"
  | "INTERNAL_ERROR"
  | "EMAIL_NOT_VERIFIED"
  | "MFA_REQUIRED"
  | "VERIFICATION_INVALID"
  | "CREDENTIAL_REPLAY_REJECTED"
  | "RELEASE_NOT_FOUND"
  | "RELEASE_CONFLICT"
  | "RELEASE_INVALID"
  | "OFFLINE_DISABLED"
  | "SETUP_ALREADY_COMPLETED"
  | "SETUP_TICKET_INVALID";

export type CloudErrorCategory = "protocol" | "cloud";

const statusByCode: Partial<Record<CloudErrorCode, number>> = {
  INVALID_ARGUMENT: 400,
  MALFORMED_MESSAGE: 400,
  RATE_LIMITED: 429,
  EMAIL_TAKEN: 409,
  INVALID_CREDENTIALS: 401,
  ACCOUNT_LOCKED: 429,
  UNAUTHORIZED: 401,
  FORBIDDEN: 403,
  TOKEN_EXPIRED: 401,
  TOKEN_REVOKED: 401,
  SESSION_REUSE_DETECTED: 401,
  DEVICE_NOT_REGISTERED: 404,
  DEVICE_REVOKED: 403,
  DEVICE_LIMIT_REACHED: 409,
  DEVICE_KEY_CONFLICT: 409,
  CHALLENGE_EXPIRED: 400,
  SIGNATURE_INVALID: 400,
  LICENSE_NOT_FOUND: 404,
  LICENSE_INACTIVE: 403,
  LICENSE_EXPIRED: 410,
  LICENSE_REVOKED: 410,
  ENTITLEMENT_REQUIRED: 403,
  IDEMPOTENCY_CONFLICT: 409,
  CLOUD_UNAVAILABLE: 503,
  INTERNAL_ERROR: 500,
  EMAIL_NOT_VERIFIED: 403,
  // 「还需要一次性口令才能继续」不是凭证错误：调用方据此展示口令输入，而不是当作登录失败。
  MFA_REQUIRED: 401,
  VERIFICATION_INVALID: 400,
  CREDENTIAL_REPLAY_REJECTED: 409,
  RELEASE_NOT_FOUND: 404,
  RELEASE_CONFLICT: 409,
  RELEASE_INVALID: 400,
  OFFLINE_DISABLED: 410,
  SETUP_ALREADY_COMPLETED: 409,
  SETUP_TICKET_INVALID: 400,
};

const retryableByCode: Partial<Record<CloudErrorCode, boolean>> = {
  RATE_LIMITED: true,
  CLOUD_UNAVAILABLE: true,
  INTERNAL_ERROR: true,
};

export class AppError extends Error {
  readonly code: CloudErrorCode;
  readonly statusCode: number;
  readonly retryable: boolean;
  readonly details?: Record<string, unknown>;

  constructor(
    code: CloudErrorCode,
    message: string,
    details?: Record<string, unknown>,
    statusCode?: number,
  ) {
    super(message);
    this.name = "AppError";
    this.code = code;
    this.statusCode = statusCode ?? statusByCode[code] ?? HttpStatus.INTERNAL_SERVER_ERROR;
    this.retryable = retryableByCode[code] ?? false;
    this.details = details;
  }
}
