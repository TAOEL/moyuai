import { Module } from "@nestjs/common";
import { AuthModule } from "../auth/auth.module";
import { WebBffController } from "./web-bff.controller";
import { WebMeController } from "./web-me.controller";
import { WebSessionService } from "./web-session.service";
import { WebTokenGuard } from "./web-token.guard";

/**
 * T-WEB-01：用户端网页会话模块。只依赖 AuthModule 的服务层，
 * 不依赖 AdminModule/DevicesModule，保持三端边界清晰。
 * PrismaService/AuditService/TokenService 由全局模块提供。
 */
@Module({
  imports: [AuthModule],
  controllers: [WebBffController, WebMeController],
  providers: [WebTokenGuard, WebSessionService],
})
export class WebModule {}