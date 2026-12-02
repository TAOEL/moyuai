import { ContentSafetyService } from "../../src/content-safety/content-safety.service";

// 昵称校验的规则表：这里锁的是"哪些必须拒、哪些必须放行"，不测 HTTP 层。
// 阈值走后台配置；单测固定成产品默认值，避免数据库连接影响规则断言。
const settings = {
  getNumber: async (key: string) => {
    if (key === "content.nicknameMaxLength") return 32;
    if (key === "content.maxLinks") return 3;
    return 30;
  },
};
const service = new ContentSafetyService(settings as never);

describe("昵称内容校验（本地规则版）", () => {
  it("去掉首尾空白（含全角空格）后原样通过", async () => {
    const result = await service.validateNickname("  　张三　  ");
    expect(result.reasons).toEqual([]);
    expect(result.value).toBe("张三");
  });

  it("空或纯空白 -> empty", async () => {
    expect((await service.validateNickname("")).reasons).toContain("empty");
    expect((await service.validateNickname("   ")).reasons).toContain("empty");
    expect((await service.validateNickname("　　")).reasons).toContain("empty");
  });

  it("纯 emoji 或纯标点 -> symbols-only（产品口径 2026-11-23 确认拒绝）", async () => {
    expect((await service.validateNickname("🐱")).reasons).toContain("symbols-only");
    expect((await service.validateNickname("🎉🎉")).reasons).toContain("symbols-only");
    expect((await service.validateNickname("!!!")).reasons).toContain("symbols-only");
  });

  it("控制字符与零宽字符 -> control-character", async () => {
    expect((await service.validateNickname("张三\n李四")).reasons).toContain("control-character");
    expect((await service.validateNickname("张三\u200B")).reasons).toContain("control-character");
    expect((await service.validateNickname("张\u0000三")).reasons).toContain("control-character");
  });

  it("命中违禁词 -> prohibited（只回类别，不回显词）", async () => {
    const result = await service.validateNickname("刷单王");
    expect(result.reasons).toContain("prohibited:fraud");
    expect(result.reasons.join(",")).not.toContain("刷单");
  });

  it("昵称里出现手机号 -> 直接拒绝并打 nickname- 前缀（不做脱敏）", async () => {
    const result = await service.validateNickname("联系13800138000");
    expect(result.reasons).toContain("nickname-pii:phone");
    expect(result.value).toContain("13800138000");
  });

  it("身份证号 -> nickname-pii:id-card", async () => {
    expect((await service.validateNickname("110101199001010011")).reasons).toContain(
      "nickname-pii:id-card",
    );
  });

  it("重复字符刷屏 -> spam", async () => {
    expect((await service.validateNickname(`张${"三".repeat(40)}`)).reasons).toContain(
      "spam:repeated-characters",
    );
  });

  it("链接超过 3 条 -> link-flood", async () => {
    const text = "http://a http://b http://c http://d";
    const result = await service.validateNickname(text);
    expect(result.reasons.some((r) => r.startsWith("link-flood:"))).toBe(true);
  });

  it("正常中文 / 中英混合 / 带数字昵称通过", async () => {
    for (const name of ["设计小王", "Designer 王", "王小明2026"]) {
      const result = await service.validateNickname(name);
      expect(result.reasons).toEqual([]);
      expect(result.value).toBe(name);
    }
  });
});
