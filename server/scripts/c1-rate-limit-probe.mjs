import fs from "node:fs";
import path from "node:path";
import { spawn } from "node:child_process";
import { PrismaClient } from "@prisma/client";

const serverRoot = path.resolve(import.meta.dirname, "..");
const keys = JSON.parse(
  fs.readFileSync(path.join(serverRoot, "test", ".keys", "test-signing-keys.json"), "utf8"),
);

const DATABASE_URL =
  "postgresql://designstudio:designstudio@127.0.0.1:5432/designstudio_test?schema=public";
const baseEnv = {
  ...process.env,
  NODE_ENV: "test",
  DATABASE_URL,
  RATE_LIMIT_DISABLED: "false",
  EMAIL_TOKEN_TTL_SECONDS: "86400",
  PASSWORD_RESET_TOKEN_TTL_SECONDS: "3600",
  LICENSE_TOKEN_TTL_SECONDS: "86400",
  LICENSE_VALID_DAYS: "365",
  OFFLINE_GRACE_SECONDS: "604800",
  OFFLINE_GRANT_MAX_SECONDS: "604800",
  LICENSE_KEY_ID: "license-2026-11",
  OFFLINE_GRANT_KEY_ID: "offline-2026-11",
  OFFLINE_GRANT_DISTRIBUTED_KEY_IDS: "offline-2026-11,offline-2026-12",
  MAX_ACTIVE_DEVICES_PER_PRODUCT: "3",
  DEFAULT_PRODUCT_ID: "prod_designstudio",
  DEFAULT_PRODUCT_CODE: "designstudio",
  DEV_EXPOSE_EMAIL_TOKENS: "false",
  LICENSE_JWT_PRIVATE_KEY: keys.onlinePrivate,
  LICENSE_JWT_PUBLIC_KEY: keys.onlinePublic,
  OFFLINE_GRANT_PRIVATE_KEY: keys.offlinePrivate,
  OFFLINE_GRANT_PUBLIC_KEY: keys.offlinePublic,
};

const children = [];
const prisma = new PrismaClient({ datasources: { db: { url: DATABASE_URL } } });

function startInstance(port) {
  const child = spawn(process.execPath, ["dist/main.js"], {
    cwd: serverRoot,
    env: { ...baseEnv, PORT: String(port) },
    stdio: ["ignore", "pipe", "pipe"],
  });
  const logs = [];
  child.stdout.on("data", (chunk) => logs.push(String(chunk)));
  child.stderr.on("data", (chunk) => logs.push(String(chunk)));
  children.push(child);
  return { child, logs, port };
}

async function waitForHealth(instance, timeoutMs = 30000) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    if (instance.child.exitCode !== null) {
      throw new Error(`instance ${instance.port} exited: ${instance.logs.join("")}`);
    }
    try {
      const response = await fetch(`http://127.0.0.1:${instance.port}/health`);
      if (response.status === 200) return;
    } catch {
      // still booting
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  throw new Error(`instance ${instance.port} did not become healthy`);
}

async function login(port, email) {
  const response = await fetch(`http://127.0.0.1:${port}/auth/login`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ email, password: "Wrong-Password-123" }),
  });
  const body = await response.json().catch(() => ({}));
  return { status: response.status, code: body?.error?.code, retryAfter: body?.error?.details?.retryAfterSeconds };
}

async function stopAll() {
  for (const child of children) {
    if (child.exitCode === null) child.kill();
  }
  await prisma.$disconnect().catch(() => undefined);
}

try {
  await prisma.rateLimitBucket.deleteMany({});
  const email = `cross-process-${Date.now()}@example.test`;

  const a = startInstance(18101);
  await waitForHealth(a);
  const b = startInstance(18102);
  await waitForHealth(b);

  const aResults = [];
  for (let index = 0; index < 6; index += 1) {
    aResults.push(await login(a.port, email));
  }
  const bResult = await login(b.port, email);
  const buckets = await prisma.rateLimitBucket.findMany({ orderBy: { windowStart: "desc" }, take: 5 });

  const result = {
    probe: "c1-6-cross-process-shared-rate-limit",
    instances: [a.port, b.port],
    sequenceOnA: aResults.map((item) => `${item.status}:${item.code ?? "ok"}`),
    firstRequestOnB: `${bResult.status}:${bResult.code ?? "ok"}`,
    retryAfterSeconds: aResults.at(-1)?.retryAfter,
    sharedBuckets: buckets.length,
    persistedCounter: buckets[0]?.count ?? null,
  };
  console.log(JSON.stringify(result));

  if (aResults.slice(0, 5).some((item) => item.status !== 401)) {
    throw new Error("the first five login attempts on instance A were not accepted by the auth layer");
  }
  if (aResults[5]?.status !== 429 || aResults[5]?.code !== "RATE_LIMITED") {
    throw new Error("instance A did not enforce the login limit");
  }
  if (bResult.status !== 429 || bResult.code !== "RATE_LIMITED") {
    throw new Error("instance B did not observe the shared counter");
  }
  if (!buckets.some((bucket) => bucket.count >= 6)) {
    throw new Error("no shared RateLimitBucket row reached the expected counter");
  }
} finally {
  await stopAll();
}
