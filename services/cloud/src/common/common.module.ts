import { Global, Module } from "@nestjs/common";
import { AuditService } from "./audit.service";
import { DemoModePolicy } from "./demo-mode.policy";
import { IdempotencyService } from "./idempotency.service";
import { PasswordService } from "./password.service";
import { RateLimitService } from "./rate-limit.service";
import { TokenService } from "./token.service";

@Global()
@Module({
  providers: [AuditService, IdempotencyService, PasswordService, RateLimitService, TokenService, DemoModePolicy],
  exports: [AuditService, IdempotencyService, PasswordService, RateLimitService, TokenService, DemoModePolicy],
})
export class CommonModule {}
