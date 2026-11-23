import { Module } from "@nestjs/common";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { ContentSafetyModule } from "../content-safety/content-safety.module";
import { AuthController, MeController } from "./auth.controller";
import { AuthService } from "./auth.service";
import { EmailService } from "./email.service";

@Module({
  imports: [ContentSafetyModule],
  controllers: [AuthController, MeController],
  providers: [AuthService, EmailService, AccessTokenGuard, DeviceSessionGuard],
  exports: [AuthService, EmailService],
})
export class AuthModule {}
