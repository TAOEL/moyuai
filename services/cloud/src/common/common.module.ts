import { Global, Module } from "@nestjs/common";
import { AuditService } from "./audit.service";
import { IdempotencyService } from "./idempotency.service";
import { PasswordService } from "./password.service";
import { RateLimitService } from "./rate-limit.service";
import { TokenService } from "./token.service";

@Global()
@Module({
  providers: [AuditService, IdempotencyService, PasswordService, RateLimitService, TokenService],
  exports: [AuditService, IdempotencyService, PasswordService, RateLimitService, TokenService],
})
export class CommonModule {}
