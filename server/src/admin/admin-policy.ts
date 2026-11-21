export const ADMIN_ROLES = {
  owner: [
    "admin.principal.manage",
    "audit.read",
    "license.read",
    "device.read",
    "product.read",
    "product.write",
    "key.online.rotate.approve",
    "key.offline.rotate.approve",
  ],
  ops: [
    "license.read",
    "license.revoke",
    "license.extend",
    "device.read",
    "device.unbind",
    "product.read",
    "audit.read",
  ],
  secops: [
    "key.online.rotate.request",
    "key.offline.rotate.request",
    "audit.read",
    "audit.export",
    "product.read",
  ],
  auditor: ["audit.read", "audit.export", "license.read", "device.read", "product.read"],
} as const;

export type AdminRole = keyof typeof ADMIN_ROLES;

export const ADMIN_PERMISSIONS = [
  "admin.principal.manage",
  "audit.read",
  "audit.export",
  "license.read",
  "license.revoke",
  "license.extend",
  "device.read",
  "device.unbind",
  "product.read",
  "product.write",
  "key.online.rotate.request",
  "key.online.rotate.approve",
  "key.offline.rotate.request",
  "key.offline.rotate.approve",
] as const;

export type AdminPermission = (typeof ADMIN_PERMISSIONS)[number];

export const SENSITIVE_OPERATIONS = [
  "admin.principal.manage",
  "license.revoke",
  "license.extend",
  "device.unbind",
  "product.write",
  "audit.export",
  "key.online.rotate",
  "key.offline.rotate",
] as const;

export const ADMIN_STEP_UP_OPERATIONS = new Set<string>([
  ...SENSITIVE_OPERATIONS,
  "key.online.rotate.request",
  "key.offline.rotate.request",
]);

export function isAdminPermission(value: string): value is AdminPermission {
  return (ADMIN_PERMISSIONS as readonly string[]).includes(value);
}

export function isAdminRole(value: string): value is AdminRole {
  return Object.prototype.hasOwnProperty.call(ADMIN_ROLES, value);
}

export function permissionsForRole(role: AdminRole): readonly AdminPermission[] {
  return ADMIN_ROLES[role];
}

export const ADMIN_SCOPE_GLOBAL = { scopeType: "global", scopeId: "*" } as const;
