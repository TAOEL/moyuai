export const ENTITLEMENT_KEYS = [
  "core.app",
  "host.bridge",
  "host.cdr",
  "host.photoshop",
  "host.illustrator",
  "max.objects",
  "module.layout.basic",
  "module.text.convert",
  "module.export.batch",
  "module.layout.batch",
  "module.banner.batch",
  "module.font.assistant",
  "module.ai.translate",
  "admin",
  "ai.generate",
  "ai.publish",
  "cloud.ai",
  "cloud.collaboration",
  "cloud.sync",
] as const;

export const PRODUCT_LICENSE_ENTITLEMENTS = [
  "core.app",
  "host.bridge",
  "host.cdr",
  "host.photoshop",
  "host.illustrator",
  "max.objects",
  "module.layout.basic",
  "module.text.convert",
  "module.export.batch",
  "module.layout.batch",
  "module.banner.batch",
  "module.font.assistant",
  "module.ai.translate",
] as const;

export const HIGH_RISK_ONLINE_ENTITLEMENTS = [
  "admin",
  "ai.generate",
  "ai.publish",
  "cloud.ai",
  "cloud.collaboration",
  "cloud.sync",
] as const;

export const MAX_OBJECTS_HARD_CAP = 200;
export const MAX_OBJECTS_POLICY_CAP = 1000;

export type EntitlementKey = (typeof ENTITLEMENT_KEYS)[number];
export type EntitlementValue = boolean | string | number;

export interface EntitlementEntry {
  key: string;
  value: EntitlementValue;
}

export function isEntitlementKey(value: string): value is EntitlementKey {
  return (ENTITLEMENT_KEYS as readonly string[]).includes(value);
}

export function isProductLicenseEntitlement(value: string): boolean {
  return (PRODUCT_LICENSE_ENTITLEMENTS as readonly string[]).includes(value);
}

export function isHighRiskOnlineEntitlement(value: string): boolean {
  return (HIGH_RISK_ONLINE_ENTITLEMENTS as readonly string[]).includes(value);
}
