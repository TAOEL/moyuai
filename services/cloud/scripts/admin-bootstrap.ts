import { NestFactory } from "@nestjs/core";
import { AppModule } from "../src/app.module";
import { AdminBootstrapService } from "../src/admin/admin-bootstrap.service";

async function main(): Promise<void> {
  const command = process.argv[2];
  const app = await NestFactory.createApplicationContext(AppModule, { logger: false });
  try {
    const bootstrap = app.get(AdminBootstrapService);
    if (command === "token") {
      const token = await bootstrap.createToken();
      process.stdout.write(
        `${JSON.stringify({ token: token.token, expiresAt: token.expiresAt.toISOString() })}\n`,
      );
      return;
    }
    if (command === "consume") {
      const token = process.argv[3];
      const email = process.argv[4];
      if (!token || !email) {
        throw new Error("usage: admin-bootstrap consume <token> <email>");
      }
      const result = await bootstrap.consumeToken(token, email);
      process.stdout.write(
        `${JSON.stringify({
          principalId: result.principalId,
          userId: result.userId,
          role: result.role,
          mfaSecret: result.mfaSecret,
          recoveryCodes: result.recoveryCodes,
        })}\n`,
      );
      return;
    }
    throw new Error("usage: admin-bootstrap <token|consume> ...");
  } finally {
    await app.close();
  }
}

main().catch((error: unknown) => {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exitCode = 1;
});
