/**
 * 本地开发：把 .local/admin-bootstrap.json 里的 MFA 明文密钥重新加密写回数据库。
 *
 * 为什么需要：本机 ADMIN_MFA_ENCRYPTION_KEY 换过一轮，历史管理员记录的密文解不开，
 * 表现为后台登录直接 500「Admin MFA secret could not be decrypted」。
 * 这里只修本地开发库的引导管理员，不动其它账号，也不打印密钥。
 *
 * 用法（server 目录）：npx ts-node scripts/dev-reset-admin-mfa.ts
 */
import fs from "node:fs";
import path from "node:path";
import { NestFactory } from "@nestjs/core";
import { AppModule } from "../src/app.module";
import { AdminSecretService } from "../src/admin/admin-secret.service";
import { PrismaService } from "../src/prisma/prisma.service";

async function main(): Promise<void> {
  const bootstrapPath = path.resolve(process.cwd(), ".local/admin-bootstrap.json");
  if (!fs.existsSync(bootstrapPath)) throw new Error("missing .local/admin-bootstrap.json");
  const bootstrap = JSON.parse(fs.readFileSync(bootstrapPath, "utf8")) as {
    principalId?: string;
    mfaSecret?: string;
  };
  if (!bootstrap.principalId || !bootstrap.mfaSecret) {
    throw new Error("admin-bootstrap.json 缺少 principalId 或 mfaSecret");
  }

  const app = await NestFactory.createApplicationContext(AppModule, { logger: false });
  try {
    const prisma = app.get(PrismaService);
    const secrets = app.get(AdminSecretService);
    await prisma.adminPrincipal.update({
      where: { id: bootstrap.principalId },
      data: { mfaSecretEncrypted: secrets.encrypt(bootstrap.mfaSecret) },
    });
    process.stdout.write(`${JSON.stringify({ principalId: bootstrap.principalId, ok: true })}\n`);
  } finally {
    await app.close();
  }
}

main().catch((error) => {
  process.stderr.write(`failed: ${error instanceof Error ? error.message : String(error)}\n`);
  process.exitCode = 1;
});
