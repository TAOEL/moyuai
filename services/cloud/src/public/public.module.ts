import { Module } from "@nestjs/common";
import { PublicNavigationController } from "./public-navigation.controller";
import { PublicNavigationService } from "./public-navigation.service";

@Module({
  controllers: [PublicNavigationController],
  providers: [PublicNavigationService],
})
export class PublicModule {}
