import { Body, Controller, Get, HttpCode, Post, Req } from "@nestjs/common";
import type { Request } from "express";
import { AdminBootstrapService } from "../admin/admin-bootstrap.service";
import type { AuthenticatedRequest } from "../common/access-token.guard";
import { AppError } from "../common/errors";
import { RateLimitService } from "../common/rate-limit.service";
import { AdminSetupDto } from "./web-setup.dto";
import { isTrustedOrigin } from "./web-origin";

/*
 * 首次管理员初始化入口（挂在 3001 用户端，登录页探测 + setup 页提交）。
 * 为什么公开：此时库里还没有任何管理员，没有任何登录态可用；
 * 因此安全由「一次性 ticket + Origin + 限流 + 服务端事务锁 + 永久完成标记」共同保证，
 * 状态探测只用于页面展示，绝不作为是否允许创建的判断依据。
 */
@Controller("web")
export class WebSetupController {
  constructor(
    private readonly bootstrap: AdminBootstrapService,
    private readonly rateLimit: RateLimitService,
  ) {}

  /** 公开探测：只回是否还需要初始化（demo 相关字段由任务线 B 在其上追加）。 */
  @Get("setup/status")
  async status() {
    return this.bootstrap.getSetupStatus();
  }

  @Post("admin-setup")
  @HttpCode(201)
  async setup(@Body() body: AdminSetupDto, @Req() request: Request) {
    if (!isTrustedOrigin(request)) {
      throw new AppError("FORBIDDEN", "首次初始化请求来源不可信");
    }
    const ip = request.ip ?? request.socket.remoteAddress ?? "unknown";
    await this.rateLimit.assertScope("adminSetup", `admin-setup:${ip}`);
    const result = await this.bootstrap.completeFirstRunSetup(
      {
        ticket: body.ticket.trim(),
        email: body.email,
        password: body.password,
        displayName: body.displayName,
      },
      // 与其它接口共用 x-correlation-id，审计据此把一次初始化的日志串起来
      (request as AuthenticatedRequest).correlationId ?? "corr-setup",
    );
    // 不签发任何 session：创建成功只回身份与一次性的 MFA 材料，让用户回 /login 正常登录
    return {
      userId: result.userId,
      principalId: result.principalId,
      email: result.email,
      displayName: result.displayName,
      mfa: { secret: result.mfaSecret, recoveryCodes: result.recoveryCodes },
    };
  }
}
