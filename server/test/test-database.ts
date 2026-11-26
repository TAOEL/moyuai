/**
 * 测试数据库守卫：e2e 会 TRUNCATE 多张表，必须先证明当前连接就是 moyu_test。
 * 为什么单独放在 test 目录：这是测试基础设施，不进入生产构建，也不能让业务代码依赖测试环境。
 */
export function assertTestDatabaseUrl(
  rawUrl: string | undefined = process.env.DATABASE_URL,
  nodeEnv: string | undefined = process.env.NODE_ENV,
): URL {
  if (nodeEnv !== "test") {
    throw new Error(
      `Refusing destructive test operations: NODE_ENV must be "test", received ${JSON.stringify(nodeEnv)}`,
    );
  }
  if (!rawUrl) {
    throw new Error("Refusing destructive test operations: DATABASE_URL is empty");
  }

  let parsed: URL;
  try {
    parsed = new URL(rawUrl);
  } catch {
    throw new Error("Refusing destructive test operations: DATABASE_URL is not a valid URL");
  }

  if (parsed.protocol !== "postgresql:" && parsed.protocol !== "postgres:") {
    throw new Error(
      `Refusing destructive test operations: DATABASE_URL must be PostgreSQL, received ${parsed.protocol}`,
    );
  }

  const databaseName = decodeURIComponent(parsed.pathname.replace(/^\/+/, ""));
  if (databaseName !== "moyu_test") {
    throw new Error(
      `Refusing destructive test operations: database must be moyu_test, received ${JSON.stringify(databaseName)}`,
    );
  }

  return parsed;
}
