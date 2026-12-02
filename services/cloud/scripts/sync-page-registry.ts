/**
 * T-WEB-04：页面注册清单同步 CLI（仿 admin-bootstrap 模式，非 HTTP 接口）。
 * 用法：npm run sync:page-registry -- [registryJsonPath]
 * 库选择：环境变量 DATABASE_URL（loadEnv 不覆盖已存在的值），默认 .env 的 moyu_local。
 *
 * 为什么只写 registrationStatus/registrySyncedAt 两个字段（docs/15 §9 硬约束）：
 * enabled/accessPolicy/导航归 Admin 与种子管，代码清单只证明"路由真实存在"。
 * 为什么差异写入：AC-04-03 要求重复同步行数/字段不变——已 registered 且有时间戳的行跳过，
 * 否则每次跑都刷新 registrySyncedAt 就破坏幂等验收。
 * 清单外页面：不删行；若曾被标 registered 则回置 unverified（清单是唯一事实源）。
 */
import fs from "node:fs";
import path from "node:path";
import { PrismaClient } from "@prisma/client";
import { loadEnv } from "../src/config";

loadEnv();

interface RegistryEntry {
  pageKey: string;
  route: string;
}

interface RegistryFile {
  version: number;
  pages: RegistryEntry[];
}

async function main(): Promise<void> {
  const registryPath =
    process.argv[2] ?? path.resolve(__dirname, "../../../contracts/page-registry.v1.json");
  const registry = JSON.parse(fs.readFileSync(registryPath, "utf8")) as RegistryFile;
  if (registry.version !== 1 || !Array.isArray(registry.pages)) {
    throw new Error(`unsupported registry file: ${registryPath}`);
  }
  const prisma = new PrismaClient();
  try {
    const rows = await prisma.pageConfigPage.findMany();
    const byKey = new Map(rows.filter((r) => r.pageKey).map((r) => [r.pageKey as string, r]));
    const registryKeys = new Set(registry.pages.map((p) => p.pageKey));
    const now = new Date();
    let registered = 0;
    let kept = 0;
    let reverted = 0;
    let missing = 0;

    for (const entry of registry.pages) {
      const row = byKey.get(entry.pageKey);
      if (!row) {
        // 清单有、库没有：说明种子没追加（D5），报错退出而不是擅自建行
        missing += 1;
        console.error(`MISSING ${entry.pageKey} (${entry.route})：先跑 prisma seed 追加页面`);
        continue;
      }
      if (row.registrationStatus !== "registered" || row.registrySyncedAt === null) {
        await prisma.pageConfigPage.update({
          where: { id: row.id },
          data: { registrationStatus: "registered", registrySyncedAt: now },
        });
        registered += 1;
        console.log(`REGISTERED ${entry.pageKey}`);
      } else {
        kept += 1;
      }
    }

    for (const row of rows) {
      if (row.pageKey && !registryKeys.has(row.pageKey) && row.registrationStatus === "registered") {
        await prisma.pageConfigPage.update({
          where: { id: row.id },
          data: { registrationStatus: "unverified", registrySyncedAt: null },
        });
        reverted += 1;
        console.log(`REVERTED ${row.pageKey}（清单外，回置 unverified）`);
      }
    }

    console.log(
      JSON.stringify({ registered, kept, reverted, missing, totalRows: rows.length }),
    );
    if (missing > 0) process.exitCode = 1;
  } finally {
    await prisma.$disconnect();
  }
}

main().catch((error: unknown) => {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exitCode = 1;
});