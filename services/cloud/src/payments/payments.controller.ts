import { Body, Controller, Headers, HttpCode, Param, Post, Req } from "@nestjs/common";
import type { Request } from "express";
import { PaymentsService } from "./payments.service";

function clientIp(request: Request): string {
  return request.ip || request.socket?.remoteAddress || "unknown";
}

@Controller("payments")
export class PaymentsController {
  constructor(private readonly payments: PaymentsService) {}

  /**
   * 支付渠道回调入口。这里没有后台登录态，安全性完全依赖 provider 的签名校验：
   * - 未配置的渠道 403，人工渠道不接回调；
   * - 错签/缺签 401；
   * - 同一 provider+eventId 幂等；乱序事件不把 paid 回退。
   */
  @Post("webhook/:provider")
  @HttpCode(200)
  webhook(
    @Param("provider") provider: string,
    @Body() body: unknown,
    @Headers() headers: Record<string, string | undefined>,
    @Req() request: Request,
  ) {
    return this.payments.handleWebhook(provider, body, headers, {
      ip: clientIp(request),
      correlationId: (request as Request & { correlationId?: string }).correlationId ?? "corr-unknown",
    });
  }
}
