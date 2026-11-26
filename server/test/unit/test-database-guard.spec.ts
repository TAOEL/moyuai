import { assertTestDatabaseUrl, assertVerifyDatabaseUrl } from "../test-database";

/*
 * 这些断言保护的是“测试库隔离”本身：
 * URL 写错时必须在执行任何 TRUNCATE 之前失败，而不是等到数据已经被删掉才发现。
 * 只检查库名是不够的：远程 host 上也可以有一个叫 moyu_test 的库。
 */
describe("test database guard", () => {
  it("accepts the dedicated local moyu_test database in test environment", () => {
    const parsed = assertTestDatabaseUrl(
      "postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_test?schema=public",
      "test",
    );
    expect(parsed.pathname).toBe("/moyu_test");
  });

  it("accepts localhost and IPv6 loopback with an implicit/default 5432 port", () => {
    expect(() =>
      assertTestDatabaseUrl(
        "postgresql://designstudio:designstudio@localhost/moyu_test?schema=public",
        "test",
      ),
    ).not.toThrow();
    expect(() =>
      assertTestDatabaseUrl(
        "postgresql://designstudio:designstudio@[::1]/moyu_test?schema=public",
        "test",
      ),
    ).not.toThrow();
  });

  it("refuses moyu_local even when NODE_ENV looks like test", () => {
    expect(() =>
      assertTestDatabaseUrl(
        "postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_local?schema=public",
        "test",
      ),
    ).toThrow(/database must be moyu_test/);
  });

  it("refuses a remote host even when the database name is moyu_test", () => {
    expect(() =>
      assertTestDatabaseUrl(
        "postgresql://designstudio:designstudio@10.0.0.8:5432/moyu_test?schema=public",
        "test",
      ),
    ).toThrow(/host must be one of/);
  });

  it("refuses a non-5432 port, including explicit port strings", () => {
    expect(() =>
      assertTestDatabaseUrl(
        "postgresql://designstudio:designstudio@127.0.0.1:5433/moyu_test?schema=public",
        "test",
      ),
    ).toThrow(/port must be 5432/);
  });

  it("refuses a non-PostgreSQL protocol", () => {
    expect(() =>
      assertTestDatabaseUrl(
        "mysql://designstudio:designstudio@127.0.0.1:5432/moyu_test",
        "test",
      ),
    ).toThrow(/must be PostgreSQL/);
  });

  it("refuses a non-test environment before touching the database", () => {
    expect(() =>
      assertTestDatabaseUrl(
        "postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_test?schema=public",
        "production",
      ),
    ).toThrow(/NODE_ENV must be "test"/);
  });

  it("refuses an empty or malformed URL", () => {
    expect(() => assertTestDatabaseUrl(undefined, "test")).toThrow(/DATABASE_URL is empty/);
    expect(() => assertTestDatabaseUrl("not-a-url", "test")).toThrow(/not a valid URL/);
  });

  it("allows the 3002 verifier to use the same local moyu_test rules", () => {
    expect(() =>
      assertVerifyDatabaseUrl(
        "postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_test?schema=public",
      ),
    ).not.toThrow();
  });

  it("refuses the 3002 verifier when it points at moyu_local, remote host or wrong port", () => {
    expect(() =>
      assertVerifyDatabaseUrl(
        "postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_local?schema=public",
      ),
    ).toThrow(/database must be moyu_test/);
    expect(() =>
      assertVerifyDatabaseUrl(
        "postgresql://designstudio:designstudio@10.0.0.8:5432/moyu_test?schema=public",
      ),
    ).toThrow(/host must be one of/);
    expect(() =>
      assertVerifyDatabaseUrl(
        "postgresql://designstudio:designstudio@127.0.0.1:5433/moyu_test?schema=public",
      ),
    ).toThrow(/port must be 5432/);
  });
});
