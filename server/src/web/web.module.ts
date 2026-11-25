import { Module } from "@nestjs/common";
import { AuthModule } from "../auth/auth.module";
import { CommerceModule } from "../commerce/commerce.module";
import { CreditsModule } from "../credits/credits.module";
import { DevicesModule } from "../devices/devices.module";
import { EntitlementsModule } from "../entitlements/entitlements.module";
import { WebAccountController } from "./web-account.controller";
import { WebAccountService } from "./web-account.service";
import { WebBffController } from "./web-bff.controller";
import { WebMeController } from "./web-me.controller";
import { WebPublicAuthController } from "./web-public-auth.controller";
import { WebSessionService } from "./web-session.service";
import { WebTokenGuard } from "./web-token.guard";

/**
 * T-WEB-08：账户 BFF 复用 Commerce/Entitlements/Devices 的服务层，
 * 但不复用它们的控制器，避免插件 Token 守卫与网页 Cookie 会话混淆。
 */
@Module({
  imports: [AuthModule, CommerceModule, CreditsModule, EntitlementsModule, DevicesModule],
  controllers: [WebBffController, WebMeController, WebAccountController, WebPublicAuthController],
  providers: [WebTokenGuard, WebSessionService, WebAccountService],
})
export class WebModule {}
