import { Module } from "@nestjs/common";
import { CommonModule } from "../common/common.module";
import { CommerceModule } from "../commerce/commerce.module";
import { PrismaModule } from "../prisma/prisma.module";
import { PaymentsController } from "./payments.controller";
import { PaymentsService } from "./payments.service";

@Module({
  imports: [PrismaModule, CommonModule, CommerceModule],
  controllers: [PaymentsController],
  providers: [PaymentsService],
  exports: [PaymentsService],
})
export class PaymentsModule {}
