// 用途：D8 策略 v3 上线后的授权回填（幂等）。
// 背景：AdminGrant 在创建管理员时按角色快照写入；策略新增 user.read / user.manage 后，
// 已存在的管理员没有这两条授权，需要一次性补齐，否则页面与接口都会被 403 拦住。
// 角色无法从数据库直接读出（AdminPrincipal 只存授权），这里按“现有授权集合 ⊆ 角色授权集合”推断：
// 取最小的超集角色，补该角色缺失的授权；推断不出角色的 principal 跳过并告警。
// 用法：npx ts-node scripts/backfill-admin-grants.ts [--dry-run]
import { PrismaClient } from "@prisma/client";
import { randomUUID } from "node:crypto";
import { ADMIN_ROLES, isAdminRole, permissionsForRole, type AdminRole } from "../src/admin/admin-policy";

const prisma = new PrismaClient();
const dryRun = process.argv.includes("--dry-run");

/*
 * 角色来源优先级：
 * 1) 管理员创建时的审计事件（metadata.operation=admin.principal.create，metadata.role）——最可靠；
 * 2) 现有授权集合 ⊆ 某角色授权集合 → 取最小超集角色（兼容没有创建审计的老数据）。
 * 两条都失败则跳过并告警，交给人工确认，避免把审计员误补成运营的权限。
 */
async function roleFromAudit(principalId: string): Promise<AdminRole | null> {
  const events = await prisma.auditEvent.findMany({
    where: { action: "admin.sensitive_operation", targetId: principalId },
    orderBy: { createdAt: "asc" },
    select: { metadataRedacted: true },
  });
  for (const event of events) {
    const metadata = event.metadataRedacted as { operation?: string; role?: string } | null;
    if (metadata?.operation === "admin.principal.create" && metadata.role && isAdminRole(metadata.role)) {
      return metadata.role;
    }
  }
  return null;
}

async function main(): Promise<void> {
  const principals = await prisma.adminPrincipal.findMany({
    where: { status: "active" },
    select: {
      id: true,
      grants: {
        where: { status: "active", revokedAt: null },
        select: { permission: true },
      },
    },
  });

  const roles = Object.keys(ADMIN_ROLES).filter(isAdminRole);
  let updated = 0;
  let addedGrants = 0;
  let skipped = 0;

  for (const principal of principals) {
    const current = new Set(principal.grants.map((grant) => grant.permission));
    const auditedRole = await roleFromAudit(principal.id);
    let chosen: { role: string; missing: string[] } | null = null;

    if (auditedRole) {
      const missing = permissionsForRole(auditedRole).filter((permission) => !current.has(permission));
      chosen = { role: auditedRole, missing };
    } else {
      for (const role of roles) {
        const rolePermissions = new Set<string>(ADMIN_ROLES[role]);
        const isSubset = [...current].every((permission) => rolePermissions.has(permission));
        if (!isSubset) continue;
        const missing = [...rolePermissions].filter((permission) => !current.has(permission));
        if (!chosen || missing.length < chosen.missing.length) {
          chosen = { role, missing };
        }
      }
    }

    if (!chosen || chosen.missing.length === 0) {
      skipped += 1;
      if (!chosen) {
        console.warn(`跳过 principal ${principal.id}：无法确定角色（无创建审计且授权不匹配任何角色），需人工确认`);
      }
      continue;
    }

    console.log(
      `principal ${principal.id} 推断角色=${chosen.role}，补 ${chosen.missing.length} 条授权：${chosen.missing.join(", ")}`,
    );
    if (!dryRun) {
      for (const permission of chosen.missing) {
        await prisma.adminGrant.create({
          data: {
            id: `adg_${randomUUID()}`,
            principalId: principal.id,
            permission,
            scopeType: "global",
            scopeId: "*",
            grantedBy: "policy-v3-backfill",
          },
        });
        addedGrants += 1;
      }
    } else {
      addedGrants += chosen.missing.length;
    }
    updated += 1;
  }

  console.log(
    `${dryRun ? "[dry-run] " : ""}检查 principal ${principals.length} 个，需回填 ${updated} 个，新增授权 ${addedGrants} 条，跳过 ${skipped} 个`,
  );
}

main()
  .catch((error) => {
    console.error(error);
    process.exitCode = 1;
  })
  .finally(async () => {
    await prisma.$disconnect();
  });
