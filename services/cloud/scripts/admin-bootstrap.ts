import { NestFactory } from "@nestjs/core";
import { AppModule } from "../src/app.module";
import { AdminBootstrapService } from "../src/admin/admin-bootstrap.service";

/**
 * 首个管理员 CLI。三个子命令：
 * - token：旧的一次性 token（人工核对邮箱后 consume）；
 * - setup-token：浏览器首次引导链接（token 放在 #fragment，不进服务端访问日志）；
 * - consume：用 token 给已存在的用户直接授予 owner（紧急恢复通道）。
 *
 * --base-url 只影响打印出来的链接文本（用户端地址），token 仍由服务端生成并只落 hash。
 */
function arg(name: string): string | null {
  const index = process.argv.indexOf(`--${name}`);
  return index >= 0 ? (process.argv[index + 1] ?? null) : null;
}

async function main(): Promise<void> {
  const command = process.argv[2];
  const app = await NestFactory.createApplicationContext(AppModule, { logger: false });
  try {
    const bootstrap = app.get(AdminBootstrapService);
    if (command === "token") {
      const token = await bootstrap.createToken();
      process.stdout.write(
        `${JSON.stringify({ token: token.token, expiresAt: token.expiresAt.toISOString() })}\n`,
      );
      return;
    }
    if (command === "setup-token") {
      const token = await bootstrap.createSetupTicket();
      const baseUrl = (arg("base-url") ?? "http://127.0.0.1:3001").replace(/\/+$/, "");
      process.stdout.write(
        `${JSON.stringify({
          token: token.token,
          expiresAt: token.expiresAt.toISOString(),
          // #fragment 不会被浏览器发给服务器，也不会进 Referer
          url: `${baseUrl}/admin-setup#ticket=${token.token}`,
        })}\n`,
      );
      return;
    }
    if (command === "consume") {
      const token = process.argv[3];
      const email = process.argv[4];
      if (!token || !email) {
        throw new Error("usage: admin-bootstrap consume <token> <email>");
      }
      const result = await bootstrap.consumeToken(token, email);
      process.stdout.write(
        `${JSON.stringify({
          principalId: result.principalId,
          userId: result.userId,
          role: result.role,
          mfaSecret: result.mfaSecret,
          recoveryCodes: result.recoveryCodes,
        })}\n`,
      );
      return;
    }
    throw new Error("usage: admin-bootstrap <token|setup-token|consume> ...");
  } finally {
    await app.close();
  }
}

main().catch((error: unknown) => {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exitCode = 1;
});
