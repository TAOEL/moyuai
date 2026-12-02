import { Body, Controller, Headers, HttpCode, Post, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminCreditAdjustDto } from "./admin-credit.dto";
import { CurrentAdmin } from "./current-admin.decorator";
import { IdempotencyService } from "../common/idempotency.service";
import { CreditsService } from "../credits/credits.service";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/credits")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminCreditController {
  constructor(
    private readonly credits: CreditsService,
    private readonly idempotency: IdempotencyService,
  ) {}

  @Post("adjust")
  @HttpCode(200)
  @RequireAdminPermission("credit.adjust", true)
  adjust(
    @Body() body: AdminCreditAdjustDto,
    @Headers("idempotency-key") idempotencyKey: string | undefined,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    // 幂等键必填：重复请求重放同一结果，换 body 复用同一键返回冲突。
    return this.idempotency.run({
      scope: "admin",
      endpoint: "credit.adjust",
      key: idempotencyKey,
      body,
      credentialResponse: false,
      handler: () =>
        this.credits.adjust({
          userId: body.userId,
          amount: body.amount,
          reason: body.reason,
          refType: body.refType,
          refId: body.refId,
          idempotencyKey: idempotencyKey!.trim(),
          actorUserId: admin.userId,
          correlationId: correlationOf(request),
        }),
    });
  }
}
