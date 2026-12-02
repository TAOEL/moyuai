import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";
import { TokenService } from "../common/token.service";
import { PrismaService } from "../prisma/prisma.service";

@Injectable()
export class WebSessionService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
  ) {}

  /**
   * 为什么单独补写 CSRF 哈希：AuthService.createSession/rotateRefresh 不写 csrfHash，
   * 为保持"插件路径零改动"，web 登录/刷新后由本服务按新 accessToken 定位会话并补写。
   * 改了会影响什么：若将来 AuthService 原生支持 csrfHash，可删除本方法改为参数传入。
   */
  async issueCsrfToken(accessToken: string): Promise<string> {
    const csrfToken = this.tokens.opaque("wcsrf");
    const record = await this.prisma.accessToken.findUnique({
      where: { tokenHash: this.tokens.hash(accessToken) },
      select: { sessionId: true },
    });
    if (!record) throw new AppError("TOKEN_REVOKED", "Web access token is not recognized");
    await this.prisma.session.update({
      where: { id: record.sessionId },
      data: { csrfHash: this.tokens.hash(csrfToken) },
    });
    return csrfToken;
  }

  /**
   * 为什么每次刷新用随机幂等键，而不是从 refreshToken 派生固定键：
   * 派生固定键会让 24h 内的凭证重放先被幂等表拦成 409，
   * 推迟 SESSION_REUSE_DETECTED 的"被盗即撤销整个会话"响应；
   * 随机键保持严格重放检测。跨标签页并发刷新由前端 SDK 单飞处理（T-WEB-03），
   * 与 admin-web 现有行为一致。
   */
  newRefreshIdempotencyKey(): string {
    return this.tokens.id("idem");
  }

  /**
   * 为什么在 BFF 层先断言会话类型：AuthService.refresh 只拒绝 admin 会话，
   * 插件 refresh token 若被塞进 web Cookie 也能轮换成功；
   * 这里提前拒绝，保证 /web/bff/refresh 只服务 web 会话（三端隔离）。
   */
  async assertWebRefreshToken(refreshToken: string): Promise<void> {
    const record = await this.prisma.refreshToken.findUnique({
      where: { tokenHash: this.tokens.hash(refreshToken) },
      include: { session: { select: { sessionType: true } } },
    });
    if (record && record.session.sessionType !== "web") {
      throw new AppError("FORBIDDEN", "Web refresh token required");
    }
  }
}