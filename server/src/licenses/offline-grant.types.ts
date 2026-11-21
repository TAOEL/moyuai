export interface OfflineGrantEntitlement {
  key: string;
  value: boolean | string | number;
}

export interface OfflineGrantClaims {
  iss: "designstudio-cloud";
  aud: "designstudio-offline-grant";
  sub: string;
  jti: string;
  tokenUse: "offline-grant";
  grantVersion: "1";
  productId: string;
  licenseId: string;
  deviceId: string;
  deviceKeyFingerprint: string;
  entitlements: OfflineGrantEntitlement[];
  serverVerifiedAt: number;
  iat: number;
  nbf: number;
  exp: number;
  offlineUntil: number;
  licenseExpiresAt: number | null;
  revocationEpoch: number;
  offlineGraceSeconds: number;
}

export interface SignedOfflineGrant {
  token: string;
  jti: string;
  keyId: string;
  expiresAt: Date;
  tokenHash: string;
}
