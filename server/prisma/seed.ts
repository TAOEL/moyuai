import { createHash } from "node:crypto";
import { PrismaClient } from "@prisma/client";
import { loadEnv } from "../src/config";

loadEnv();

const prisma = new PrismaClient();

async function main(): Promise<void> {
  const productId = process.env.DEFAULT_PRODUCT_ID ?? "prod_designstudio";
  const productCode = process.env.DEFAULT_PRODUCT_CODE ?? "designstudio";
  const activationCode = process.env.SEED_ACTIVATION_CODE ?? "ACT-EXAMPLE-ONLY";

  await prisma.product.upsert({
    where: { id: productId },
    update: {
      code: productCode,
      name: "DESIGN STUDIO",
      status: "active",
      defaultEntitlements: [
        { key: "core.app", value: true },
        { key: "host.bridge", value: true },
        { key: "host.cdr", value: true },
        { key: "host.photoshop", value: true },
        { key: "host.illustrator", value: true },
        { key: "max.objects", value: 1000 },
      ],
      offlineGraceSeconds: 604800,
      offlineAllowedEntitlements: ["core.app", "host.bridge", "host.cdr", "max.objects"],
    },
    create: {
      id: productId,
      code: productCode,
      name: "DESIGN STUDIO",
      status: "active",
      defaultEntitlements: [
        { key: "core.app", value: true },
        { key: "host.bridge", value: true },
        { key: "host.cdr", value: true },
        { key: "host.photoshop", value: true },
        { key: "host.illustrator", value: true },
        { key: "max.objects", value: 1000 },
      ],
      offlineGraceSeconds: 604800,
      offlineAllowedEntitlements: ["core.app", "host.bridge", "host.cdr", "max.objects"],
    },
  });

  const codeHash = createHash("sha256").update(activationCode, "utf8").digest("hex");
  await prisma.activationCode.upsert({
    where: { codeHash },
    update: { productId },
    create: {
      id: `ac_${codeHash.slice(0, 24)}`,
      codeHash,
      productId,
      status: "available",
    },
  });

  // eslint-disable-next-line no-console
  console.log(`Seeded product ${productId} and activation code ${activationCode}`);
}

main()
  .catch((error) => {
    // eslint-disable-next-line no-console
    console.error(error);
    process.exitCode = 1;
  })
  .finally(async () => {
    await prisma.$disconnect();
  });
