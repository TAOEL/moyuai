import { URL } from "node:url";

/**
 * 测试库/验证实例数据库 URL 守卫。
 *
 * 为什么放在 src 而不是 test：
 * - e2e 的 setupFiles、3002 包装脚本、通用 main.ts 都要用同一套规则；
 * - main.ts 不能反向依赖 test 目录，否则生产构建会把测试基础设施带进去。
 *
 * 规则必须同时覆盖 host、port、协议和数据库名：
 * 只检查数据库名时，`remote-prod/moyu_test` 会被误放行，后续 TRUNCATE 可能落到远程库。
 */
export const TEST_DATABASE_NAME = "moyu_test";
export const TEST_DATABASE_PORT = 5432;
export const TEST_DATABASE_HOSTS = ["127.0.0.1", "localhost", "::1"] as const;

function normalizeHostname(hostname: string): string {
  const lower = hostname.toLowerCase();
  // WHATWG URL 对 IPv6 hostname 会保留方括号（如 "[::1]"），这里统一去掉。
  return lower.startsWith("[") && lower.endsWith("]") ? lower.slice(1, -1) : lower;
}

function assertLocalTestDatabaseUrl(rawUrl: string | undefined): URL {
  if (!rawUrl) {
    throw new Error("Refusing database operation: DATABASE_URL is empty");
  }

  let parsed: URL;
  try {
    parsed = new URL(rawUrl);
  } catch {
    throw new Error("Refusing database operation: DATABASE_URL is not a valid URL");
  }

  if (parsed.protocol !== "postgresql:" && parsed.protocol !== "postgres:") {
    throw new Error(
      `Refusing database operation: DATABASE_URL must be PostgreSQL, received ${parsed.protocol}`,
    );
  }

  const hostname = normalizeHostname(parsed.hostname);
  if (!TEST_DATABASE_HOSTS.includes(hostname as (typeof TEST_DATABASE_HOSTS)[number])) {
    throw new Error(
      `Refusing database operation: host must be one of ${TEST_DATABASE_HOSTS.join(", ")}, received ${JSON.stringify(hostname)}`,
    );
  }

  // URL 省略端口时，PostgreSQL 默认就是 5432；空端口按 5432 处理，显式端口必须精确为 5432。
  const effectivePort = parsed.port === "" ? TEST_DATABASE_PORT : Number(parsed.port);
  if (!Number.isInteger(effectivePort) || effectivePort !== TEST_DATABASE_PORT) {
    throw new Error(
      `Refusing database operation: port must be ${TEST_DATABASE_PORT}, received ${JSON.stringify(parsed.port || "default")}`,
    );
  }

  const databaseName = decodeURIComponent(parsed.pathname.replace(/^\/+/, ""));
  if (databaseName !== TEST_DATABASE_NAME) {
    throw new Error(
      `Refusing database operation: database must be ${TEST_DATABASE_NAME}, received ${JSON.stringify(databaseName)}`,
    );
  }

  return parsed;
}

/** e2e 专用：除 URL 规则外，还要求 NODE_ENV 精确等于 test。 */
export function assertTestDatabaseUrl(
  rawUrl: string | undefined = process.env.DATABASE_URL,
  nodeEnv: string | undefined = process.env.NODE_ENV,
): URL {
  if (nodeEnv !== "test") {
    throw new Error(
      `Refusing destructive test operations: NODE_ENV must be "test", received ${JSON.stringify(nodeEnv)}`,
    );
  }
  return assertLocalTestDatabaseUrl(rawUrl);
}

/** 3002 验证实例专用：3002 不是测试进程本身，但数据库 URL 必须满足同一套本机测试库规则。 */
export function assertVerifyDatabaseUrl(
  rawUrl: string | undefined = process.env.DATABASE_URL,
): URL {
  return assertLocalTestDatabaseUrl(rawUrl);
}
