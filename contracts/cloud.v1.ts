export type CloudErrorCode =
  | "INVALID_ARGUMENT"
  | "MALFORMED_MESSAGE"
  | "RATE_LIMITED"
  | "EMAIL_TAKEN"
  | "INVALID_CREDENTIALS"
  | "ACCOUNT_LOCKED"
  | "EMAIL_NOT_VERIFIED"
  | "VERIFICATION_INVALID"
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
  | "CREDENTIAL_REPLAY_REJECTED"
  | "OFFLINE_DISABLED"
  | "CLOUD_UNAVAILABLE"
  | "INTERNAL_ERROR";

export type CloudErrorCategory = "protocol" | "cloud";

export interface CloudError {
  code: CloudErrorCode;
  category: CloudErrorCategory;
  message: string;
  retryable: boolean;
  details?: Record<string, unknown>;
  correlationId: string;
}

export interface ErrorResponse {
  error: CloudError;
}

export interface AuthTokens {
  accessToken: string;
  expiresIn: number;
  refreshToken: string;
  refreshExpiresIn: number;
  tokenType: "Bearer";
}

export interface UserProfile {
  userId: string;
  email: string;
  displayName: string;
  status: "active" | "disabled";
  emailVerified: boolean;
  emailVerifiedAt?: string;
}

export interface AuthResponse {
  tokens: AuthTokens;
  user: UserProfile;
  correlationId: string;
}

export interface RegisterRequest {
  email: string;
  password: string;
  displayName: string;
}

export interface VerifyEmailRequest {
  token: string;
}

export interface ResendVerificationRequest {
  email: string;
}

export interface PasswordResetRequest {
  email: string;
}

export interface PasswordResetConfirmRequest {
  token: string;
  newPassword: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface RefreshRequest {
  refreshToken: string;
}

export interface LogoutRequest {
  allSessions?: boolean;
}

export interface ProfilePatchRequest {
  displayName: string;
}

export interface ProfileResponse {
  user: UserProfile;
  correlationId: string;
}

export type DeviceHost = "cdr" | "photoshop" | "illustrator";
export type DevicePlatform = "windows";
export type DeviceStatus = "active" | "revoked";

export interface DeviceRegisterRequest {
  installId: string;
  deviceName: string;
  platform: DevicePlatform;
  host: DeviceHost;
  appVersion: string;
  keyAlgorithm: "RS256";
  publicKey: string;
}

export interface DeviceSummary {
  deviceId: string;
  deviceName: string;
  platform: DevicePlatform;
  host: DeviceHost;
  appVersion: string;
  status: DeviceStatus;
  createdAt: string;
  lastSeenAt?: string;
}

export interface DeviceRegisterResponse {
  device: DeviceSummary;
  correlationId: string;
}

export interface DeviceListResponse {
  items: DeviceSummary[];
  nextCursor: string | null;
  correlationId: string;
}

export type ChallengeOperation = "license.activate" | "license.refresh";

export interface Challenge {
  challengeId: string;
  nonce: string;
  operation: ChallengeOperation;
  expiresAt: string;
}

export interface ChallengeResponse {
  challenge: Challenge;
  correlationId: string;
}

export type LicenseAuthorizationSource = "activationCode" | "existingLicense";

export interface LicenseActivateRequest {
  productId: string;
  authorizationSource: LicenseAuthorizationSource;
  activationCode?: string;
  deviceId: string;
  challengeId: string;
  signature: string;
}

export interface LicenseRefreshRequest {
  productId: string;
  deviceId: string;
  challengeId: string;
  signature: string;
  licenseToken: string;
}

export interface Entitlement {
  key: string;
  value: boolean | string | number;
  validFrom?: string;
  validTo?: string;
}

export type LicenseStatusValue = "active" | "suspended" | "expired" | "revoked";

export interface LicenseTokenResult {
  licenseId: string;
  activationId: string;
  status: "active" | "suspended";
  licenseToken: string;
  tokenExpiresAt: string;
  revocationEpoch: number;
  entitlements: Entitlement[];
}

export interface LicenseResultResponse {
  license: LicenseTokenResult;
  correlationId: string;
}

export interface LicenseStatus {
  licenseId: string;
  productId: string;
  deviceId: string;
  status: LicenseStatusValue;
  tokenExpiresAt?: string;
  lastRefreshAt?: string;
  revocationEpoch: number;
  entitlements: Entitlement[];
}

export interface LicenseStatusResponse {
  license: LicenseStatus;
  correlationId: string;
}

export interface OfflineGrantRequest {
  productId: string;
  deviceId: string;
}


export interface EntitlementsResponse {
  items: Entitlement[];
  correlationId: string;
}

export interface ClientConfig {
  productId: string;
  flags: {
    maintenance: boolean;
    cloudAi: boolean;
    autoUpdate: boolean;
  };
  minVersions: Record<string, string>;
  maxActiveDevicesPerProduct: number;
  licenseKeyIds: string[];
}

export interface ClientConfigResponse {
  config: ClientConfig;
  correlationId: string;
}

export type ReleaseChannel = "stable" | "beta";

export interface Release {
  releaseId: string;
  productId: string;
  channel: ReleaseChannel;
  version: string;
  minHostVersion: string;
  minBridgeVersion: string;
  sha256: string;
  sizeBytes: number;
  downloadUrl: string;
  notes?: string;
  withdrawn: boolean;
  publishedAt: string;
}

export interface ReleaseListResponse {
  releases: Release[];
  correlationId: string;
}

export type AnnouncementLevel = "info" | "warning" | "critical";

export interface Announcement {
  announcementId: string;
  title: string;
  body: string;
  level: AnnouncementLevel;
  dismissible: boolean;
  startsAt: string;
  endsAt?: string | null;
}

export interface AnnouncementListResponse {
  announcements: Announcement[];
  correlationId: string;
}

export type FeedbackCategory = "bug" | "suggestion" | "other";

export interface FeedbackRequest {
  category: FeedbackCategory;
  message: string;
  contactEmail?: string;
  appVersion?: string;
  host?: "cdr" | "ps" | "ai";
  hostVersion?: string;
}

export interface FeedbackResponse {
  feedbackId: string;
  receivedAt: string;
  correlationId: string;
}

export interface LicenseTokenHeader {
  alg: "RS256";
  typ: "JWT";
  kid: string;
}

export interface TokenEntitlement {
  key: string;
  value: boolean | string | number;
}

export interface LicenseTokenClaims {
  iss: "designstudio-cloud";
  aud: "designstudio-plugin";
  sub: string;
  jti: string;
  productId: string;
  deviceId: string;
  licenseId: string;
  entitlements: TokenEntitlement[];
  iat: number;
  nbf: number;
  exp: number;
  revocationEpoch: number;
}

export interface DecodedLicenseToken {
  header: LicenseTokenHeader;
  claims: LicenseTokenClaims;
}

export const CLOUD_ERROR_CODES: readonly CloudErrorCode[] = [
  "INVALID_ARGUMENT",
  "MALFORMED_MESSAGE",
  "RATE_LIMITED",
  "EMAIL_TAKEN",
  "INVALID_CREDENTIALS",
  "ACCOUNT_LOCKED",
  "UNAUTHORIZED",
  "FORBIDDEN",
  "TOKEN_EXPIRED",
  "TOKEN_REVOKED",
  "SESSION_REUSE_DETECTED",
  "DEVICE_NOT_REGISTERED",
  "DEVICE_REVOKED",
  "DEVICE_LIMIT_REACHED",
  "DEVICE_KEY_CONFLICT",
  "CHALLENGE_EXPIRED",
  "SIGNATURE_INVALID",
  "LICENSE_NOT_FOUND",
  "LICENSE_INACTIVE",
  "LICENSE_EXPIRED",
  "LICENSE_REVOKED",
  "ENTITLEMENT_REQUIRED",
  "IDEMPOTENCY_CONFLICT",
  "CLOUD_UNAVAILABLE",
  "INTERNAL_ERROR",
  "EMAIL_NOT_VERIFIED",
  "VERIFICATION_INVALID",
  "CREDENTIAL_REPLAY_REJECTED",
  "OFFLINE_DISABLED"
] as const;
