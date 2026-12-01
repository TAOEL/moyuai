export const ADMIN_ROLES = {
  owner: [
    "admin.principal.manage",
    "audit.read",
    "license.read",
    "commerce.manage",
    "credit.adjust",
    "device.read",
    "product.read",
    "product.write",
    "market.write",
    "release.write",
    "announcement.write",
    "feedback.read",
    "user.read",
    "user.manage",
    "system.read",
    "system.write",
    "key.online.rotate.approve",
  ],
  ops: [
    "license.read",
    "license.revoke",
    "license.extend",
    "commerce.manage",
    "credit.adjust",
    "device.read",
    "device.unbind",
    "product.read",
    "market.write",
    "feedback.read",
    "user.read",
    "user.manage",
    "audit.read",
  ],
  secops: [
    "key.online.rotate.request",
    "audit.read",
    "audit.export",
    "product.read",
  ],
  auditor: [
    "audit.read",
    "audit.export",
    "license.read",
    "device.read",
    "product.read",
    "feedback.read",
    "user.read",
  ],
} as const;

export type AdminRole = keyof typeof ADMIN_ROLES;

export const ADMIN_PERMISSIONS = [
  "admin.principal.manage",
  "audit.read",
  "audit.export",
  "license.read",
  "license.revoke",
  "license.extend",
  "commerce.manage",
  "credit.adjust",
  "device.read",
  "device.unbind",
  "product.read",
  "product.write",
  "market.write",
  "release.write",
  "announcement.write",
  "feedback.read",
  "user.read",
  "user.manage",
  "system.read",
  "system.write",
  "key.online.rotate.request",
  "key.online.rotate.approve",
] as const;

export type AdminPermission = (typeof ADMIN_PERMISSIONS)[number];

/*
 * 敏感“动作”名（不是权限键）。必须与 contracts/admin-policy.v1.json 的
 * sensitiveOperations[].operation 逐项一致：这些名字会写进 admin.sensitive_operation
 * 审计记录的 metadata，用权限键当动作名会让审计里出现“改了哪个权限”而不是“做了什么”。
 */
export const SENSITIVE_OPERATIONS = [
  "admin.principal.manage",
  "license.revoke",
  "license.extend",
  "order.confirm",
  "device.unbind",
  "product.write",
  "release.publish",
  "release.withdraw",
  "announcement.publish",
  "feedback.close",
  "audit.export",
  "user.disable",
  "user.enable",
  "key.online.rotate",
  "market.write",
  "credit.adjust",
  "subscription.grant",
  "module.grant",
  "subscription.renew",
  "system.setting.update",
  "system.setting.reset",
] as const;

/*
 * 需要 step-up 的“权限键”，守卫按权限判断，所以这里是 release.write / feedback.read 这类键。
 * 与上面的动作名分开维护，避免两个概念混用。
 */
export const ADMIN_STEP_UP_OPERATIONS = new Set<string>([
  "admin.principal.manage",
  "license.revoke",
  "license.extend",
  "commerce.manage",
  "device.unbind",
  "product.write",
  "market.write",
  "release.write",
  "announcement.write",
  "feedback.read",
  "audit.export",
  "user.manage",
  "credit.adjust",
  "system.write",
  "key.online.rotate.request",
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
