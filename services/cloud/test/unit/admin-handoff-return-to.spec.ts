import { AdminHandoffService } from "../../src/admin/admin-handoff.service";

/*
 * returnTo 是「开放重定向」最容易漏的一处：服务端拼回调地址、前端再跳一次，
 * 两处都必须只认站内相对路径。这里锁死服务端的判定，防止后续改动放松成 startsWith("/")。
 */
describe("AdminHandoffService.sanitizeReturnTo", () => {
  // 构造只需要这一个纯方法，依赖全部留空；任何实现里出现依赖调用都会被这条测试暴露成报错
  const service = new AdminHandoffService(
    {} as never,
    {} as never,
    {} as never,
    {} as never,
    {} as never,
    {} as never,
    {} as never,
  );

  it("接受站内相对路径", () => {
    expect(service.sanitizeReturnTo("/overview")).toBe("/overview");
    expect(service.sanitizeReturnTo("/orders?status=paid")).toBe("/orders?status=paid");
    expect(service.sanitizeReturnTo("  /users  ")).toBe("/users");
  });

  it("拒绝站外与协议相对地址", () => {
    expect(service.sanitizeReturnTo("//evil.example/x")).toBeNull();
    expect(service.sanitizeReturnTo("https://evil.example")).toBeNull();
    expect(service.sanitizeReturnTo("/\\evil.example")).toBeNull();
    expect(service.sanitizeReturnTo("javascript:alert(1)")).toBeNull();
    expect(service.sanitizeReturnTo("overview")).toBeNull();
  });

  it("拒绝回到回调路由自身（避免环）", () => {
    expect(service.sanitizeReturnTo("/admin-next/sso-callback")).toBeNull();
  });

  it("拒绝超长与空值", () => {
    expect(service.sanitizeReturnTo("/" + "a".repeat(400))).toBeNull();
    expect(service.sanitizeReturnTo("")).toBeNull();
    expect(service.sanitizeReturnTo(null)).toBeNull();
    expect(service.sanitizeReturnTo(undefined)).toBeNull();
  });
});
