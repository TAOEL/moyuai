// 本地开发用：向本地库补一个一次性激活码。
// 仅供本地/验收环境使用；生产环境或非 localhost 连接会被拒绝。
import fs from "node:fs";
import path from "node:path";
import crypto from "node:crypto";
import { PrismaClient } from "@prisma/client";

const envPath = path.resolve(process.cwd(), ".env");
const envText = fs.existsSync(envPath) ? fs.readFileSync(envPath, "utf8") : "";
const envLines = envText.split(/\r?\n/);
const readEnv = (key) => {
  const line = envLines.find((item) => item.startsWith(`${key}=`));
  return line ? line.slice(key.length + 1).replace(/^"|"$/g, "") : "";
};

if (readEnv("NODE_ENV") === "production") {
  throw new Error("seed-activation-code refuses to run with NODE_ENV=production");
}
const databaseUrl = readEnv("DATABASE_URL");
if (!/^postgresql:\/\/[^@]*@(127\.0\.0\.1|localhost):/.test(databaseUrl)) {
  throw new Error("seed-activation-code only accepts a localhost database");
}
process.env.DATABASE_URL = databaseUrl;

const code = process.argv[2];
if (!code) {
  console.error("usage: node scripts/seed-activation-code.mjs <CODE> [productId]");
  process.exit(1);
}
const productId = process.argv[3] || "prod_designstudio";
const codeHash = crypto.createHash("sha256").update(code, "utf8").digest("hex");
const prisma = new PrismaClient();

try {
  const existing = await prisma.activationCode.findUnique({ where: { codeHash } });
  if (existing) {
    console.log(`exists code=${code} status=${existing.status}`);
  } else {
    const created = await prisma.activationCode.create({
      data: {
        id: "ac_" + crypto.randomBytes(8).toString("hex"),
        codeHash,
        productId,
        status: "available",
      },
    });
    console.log(`created code=${code} id=${created.id} status=${created.status}`);
  }
} finally {
  await prisma.$disconnect();
}
