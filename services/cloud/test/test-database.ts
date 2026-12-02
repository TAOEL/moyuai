/**
 * e2e 测试库守卫入口。
 *
 * 真正实现放在 src/config/database-url-guard.ts：
 * - e2e setupFiles 通过这里调用；
 * - 3002 包装脚本和 main.ts 也使用同一实现；
 * - 避免 main.ts 反向依赖 test 目录。
 */
export {
  assertTestDatabaseUrl,
  assertVerifyDatabaseUrl,
  TEST_DATABASE_HOSTS,
  TEST_DATABASE_NAME,
  TEST_DATABASE_PORT,
} from "../src/config/database-url-guard";
