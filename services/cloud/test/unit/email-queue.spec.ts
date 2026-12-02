import { EmailService } from "../../src/auth/email.service";

/*
 * 认证邮件入队的最小单测：
 * 改造前 EmailService 只把 token 存进内存 + 打日志，邮件从未产生；
 * 这里锁住"真的写进 NotificationOutbox、正文含验证码、且不带密码"这条合同，
 * 防止以后有人为了省事把入队改回日志。
 */
class FakePrisma {
  readonly rows: Array<Record<string, unknown>> = [];
  failNext = false;

  readonly notificationOutbox = {
    create: async (args: { data: Record<string, unknown> }) => {
      if (this.failNext) throw new Error("db down");
      this.rows.push(args.data);
      return args.data;
    },
  };
}

const fakeTokens = {
  id: (prefix: string) => `${prefix}_unit`,
};

/** 入队是 fire-and-forget，等一个宏任务让 create 的 promise 落地。 */
const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

describe("EmailService 认证邮件入队", () => {
  it("验证邮件把验证码写进队列，正文说明用途与有效期", async () => {
    const prisma = new FakePrisma();
    const service = new EmailService(prisma as never, fakeTokens as never);

    service.sendVerification("User@Example.test", "verify-token-xyz");
    await flush();

    expect(prisma.rows).toHaveLength(1);
    const row = prisma.rows[0];
    expect(row.event).toBe("auth.verification");
    expect(row.channel).toBe("email");
    expect(row.recipient).toBe("User@Example.test");
    expect(row.status).toBe("queued");
    expect(row.body).toContain("verify-token-xyz");
    expect(row.body).toContain("邮箱验证");
    expect(row.body).toContain("一次性");
    // 落地页链接必须带 token，否则用户点开只能看到"链接不完整"。
    expect(row.body).toContain("/verify-email?token=verify-token-xyz");
  });

  it("链接主机取 APP_BASE_URL，并去掉末尾多余斜杠", async () => {
    const prisma = new FakePrisma();
    const service = new EmailService(prisma as never, fakeTokens as never);
    process.env.APP_BASE_URL = "https://console.example.test/";
    try {
      service.sendVerification("user@example.test", "verify-token-abc");
      await flush();
      expect(prisma.rows[0].body).toContain(
        "https://console.example.test/verify-email?token=verify-token-abc",
      );
      expect(prisma.rows[0].body).not.toContain("test//verify-email");
    } finally {
      delete process.env.APP_BASE_URL;
    }
  });

  it("重置密码邮件写明不改密码，且带可点链接与验证码", async () => {
    const prisma = new FakePrisma();
    const service = new EmailService(prisma as never, fakeTokens as never);

    service.sendPasswordReset("user@example.test", "reset-token-abc");
    await flush();

    expect(prisma.rows).toHaveLength(1);
    const row = prisma.rows[0];
    expect(row.event).toBe("auth.password_reset");
    expect(row.body).toContain("reset-token-abc");
    expect(row.body).toContain("密码不会被修改");
    // 重置链接必须指向 /reset-password，并且带 token（缺一个页面就只会说"链接不完整"）。
    expect(row.body).toContain("/reset-password?token=reset-token-abc");
  });

  it("入队失败只留痕，不把异常抛回注册流程", async () => {
    const prisma = new FakePrisma();
    prisma.failNext = true;
    const service = new EmailService(prisma as never, fakeTokens as never);

    expect(() => service.sendVerification("user@example.test", "token")).not.toThrow();
    await flush();
    expect(prisma.rows).toHaveLength(0);
    // 内存缓存仍然保留，DEV 调试与 e2e 取码不受影响。
    expect(service.lastTokenFor("USER@example.test")?.token).toBe("token");
  });
});
