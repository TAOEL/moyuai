import fs from "node:fs";
import path from "node:path";

/*
 * 只做源码契约检查，不连数据库。
 * 真正“测试后没有残留”的证据由 phase C 的 e2e afterAll 计数断言提供；
 * 这里防止以后有人删掉 cleanup 或改回 TRUNCATE。
 */
describe("e2e cleanup contract", () => {
  const read = (name: string) =>
    fs.readFileSync(path.resolve(__dirname, "..", name), "utf8");

  it("payment tracks created IDs and deletes subscription/event/order/plan/user", () => {
    const source = read("payment.e2e-spec.ts");
    expect(source).toContain("cleanupCreatedFixtures");
    expect(source).toContain("subscription.deleteMany");
    expect(source).toContain("paymentEvent.deleteMany");
    expect(source).toContain("order.deleteMany");
    expect(source).toContain("plan.deleteMany");
    expect(source).toContain("user.deleteMany");
    expect(source).toContain("finally");
  });

  it("commerce deletes moduleGrant/subscription/plan/user/module and audit/notification", () => {
    const source = read("commerce-lifecycle.e2e-spec.ts");
    expect(source).toContain("cleanupCreatedFixtures");
    expect(source).toContain("moduleGrant.deleteMany");
    expect(source).toContain("subscription.deleteMany");
    expect(source).toContain("plan.deleteMany");
    expect(source).toContain("user.deleteMany");
    expect(source).toContain("module.deleteMany");
    expect(source).toContain("auditEvent.deleteMany");
    expect(source).toContain("notificationOutbox.deleteMany");
    expect(source).toContain("finally");
  });

  it("admin-rate-limit deletes buckets/grants/principals/users and no longer TRUNCATEs", () => {
    const source = read("admin-rate-limit.e2e-spec.ts");
    expect(source).toContain("cleanupCreatedFixtures");
    expect(source).toContain("rateLimitBucket.deleteMany");
    expect(source).toContain("adminGrant.deleteMany");
    expect(source).toContain("adminPrincipal.deleteMany");
    expect(source).toContain("user.deleteMany");
    expect(source).not.toContain("$executeRawUnsafe");
    expect(source).toContain("finally");
  });
});
