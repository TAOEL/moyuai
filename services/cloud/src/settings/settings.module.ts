import { Global, Module } from "@nestjs/common";
import { SettingsService } from "./settings.service";

/*
 * 设为全局模块：登录、授权、管理员校验等多处都要读开关，
 * 每个模块单独 import 会增加耦合，这里统一导出 SettingsService 供全局注入。
 */
@Global()
@Module({
  providers: [SettingsService],
  exports: [SettingsService],
})
export class SettingsModule {}
