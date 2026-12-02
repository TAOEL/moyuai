import fs from "node:fs";
import path from "node:path";

/*
 * 这是静态顺序检查，不启动 main.ts，也不连接数据库。
 * 目的：防止以后有人把 3002 守卫挪到 NestFactory.create 之后，
 * 让“先连库、后拦截”重新出现。
 */
describe("main.ts 3002 guard order", () => {
  const source = fs.readFileSync(path.resolve(__dirname, "../../src/main.ts"), "utf8");

  it("checks the effective PORT from process env, not the module-time config snapshot", () => {
    expect(source).toContain("const effectivePort = Number(process.env.PORT ?? 3000)");
    expect(source).toContain("effectivePort === 3002");
  });

  it("places assertVerifyDatabaseUrl before NestFactory.create", () => {
    const guardIndex = source.indexOf("assertVerifyDatabaseUrl(process.env.DATABASE_URL)");
    const nestIndex = source.indexOf("NestFactory.create<");
    expect(guardIndex).toBeGreaterThan(-1);
    expect(nestIndex).toBeGreaterThan(-1);
    expect(guardIndex).toBeLessThan(nestIndex);
  });
});
