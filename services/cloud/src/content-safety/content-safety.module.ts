import { Module } from "@nestjs/common";
import { ContentSafetyService } from "./content-safety.service";

@Module({
  providers: [ContentSafetyService],
  exports: [ContentSafetyService],
})
export class ContentSafetyModule {}
