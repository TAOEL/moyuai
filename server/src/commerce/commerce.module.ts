import { Module } from "@nestjs/common";
import { AccessTokenGuard } from "../common/access-token.guard";
import { PrismaModule } from "../prisma/prisma.module";
import { CommerceController } from "./commerce.controller";
import { CommerceService } from "./commerce.service";

@Module({
  imports: [PrismaModule],
  controllers: [CommerceController],
  providers: [CommerceService, AccessTokenGuard],
  exports: [CommerceService],
})
export class CommerceModule {}
