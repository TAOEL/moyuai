import fs from "node:fs";
import path from "node:path";
import { randomUUID } from "node:crypto";

function loadEnv(): void {
  const envPath = path.resolve(process.cwd(), ".env");
  if (!fs.existsSync(envPath)) return;
  for (const line of fs.readFileSync(envPath, "utf8").split(/\r?\n/)) {
    const trimmed = line.trim();
    if (!trimmed || trimmed.startsWith("#")) continue;
    const index = trimmed.indexOf("=");
    if (index < 1) continue;
    const key = trimmed.slice(0, index).trim();
    let value = trimmed.slice(index + 1).trim();
    if (
      (value.startsWith("\"") && value.endsWith("\"")) ||
      (value.startsWith("'") && value.endsWith("'"))
    ) {
      value = value.slice(1, -1);
    }
    if (!(key in process.env)) process.env[key] = value.replace(/\\n/g, "\n");
  }
}

loadEnv();

async function main(): Promise<void> {
  const approvalId = process.argv[2];
  const privateKeyFile = process.argv[3];
  if (!approvalId || !privateKeyFile) {
    throw new Error(
      "usage: admin-key-rotate <approvalId> <privateKeyFile>",
    );
  }
  const privateKeyPem = fs.readFileSync(privateKeyFile, "utf8");
  if (!privateKeyPem.includes("PRIVATE KEY")) {
    throw new Error("privateKeyFile must contain a PEM private key");
  }

  // Required after loadEnv() so config.ts sees .env values.
  const { NestFactory } = require("@nestjs/core");
  const { AppModule } = require("../src/app.module");
  const { AdminKeyRotationService } = require("../src/admin/admin-key-rotation.service");

  const app = await NestFactory.createApplicationContext(AppModule, { logger: false });
  try {
    const rotation = app.get(AdminKeyRotationService);
    const result = await rotation.execute({
      approvalId,
      privateKeyPem,
      correlationId: `admin-key-rotate-${randomUUID()}`,
    });
    process.stdout.write(`${JSON.stringify(result)}\n`);
  } finally {
    await app.close();
  }
}

main().catch((error: unknown) => {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exitCode = 1;
});
