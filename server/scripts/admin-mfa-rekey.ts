import { NestFactory } from "@nestjs/core";
import { AppModule } from "../src/app.module";
import { AdminSecretService } from "../src/admin/admin-secret.service";
import { PrismaService } from "../src/prisma/prisma.service";

async function main(): Promise<void> {
  const app = await NestFactory.createApplicationContext(AppModule, { logger: false });
  try {
    const prisma = app.get(PrismaService);
    const secrets = app.get(AdminSecretService);
    const rows = await prisma.adminPrincipal.findMany({
      select: { id: true, mfaSecretEncrypted: true },
      orderBy: { id: "asc" },
    });

    const undecryptable: string[] = [];
    for (const row of rows) {
      if (secrets.usesActiveKey(row.mfaSecretEncrypted)) continue;
      try {
        secrets.decrypt(row.mfaSecretEncrypted);
      } catch {
        undecryptable.push(row.id);
      }
    }
    if (undecryptable.length > 0) {
      throw new Error(
        `MFA rekey aborted; ${undecryptable.length} principal(s) cannot be decrypted with the configured keys: ${undecryptable.join(",")}`,
      );
    }

    let rotated = 0;
    let skipped = 0;
    await prisma.$transaction(async (tx) => {
      for (const row of rows) {
        if (secrets.usesActiveKey(row.mfaSecretEncrypted)) {
          skipped += 1;
          continue;
        }
        const plaintext = secrets.decrypt(row.mfaSecretEncrypted);
        await tx.adminPrincipal.update({
          where: { id: row.id },
          data: { mfaSecretEncrypted: secrets.encrypt(plaintext) },
        });
        rotated += 1;
      }
    });

    process.stdout.write(
      `${JSON.stringify({
        activeKeyId: secrets.activeKeyId(),
        rotated,
        skipped,
        total: rows.length,
      })}\n`,
    );
  } finally {
    await app.close();
  }
}

main().catch((error: unknown) => {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exitCode = 1;
});
