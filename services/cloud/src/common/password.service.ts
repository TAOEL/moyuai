import { Injectable } from "@nestjs/common";
import argon2 from "argon2";
import { SettingsService } from "../settings/settings.service";
import { AppError } from "./errors";

// 密码长度上下限已改为后台可配置（settings.registry: auth.passwordMinLength / auth.passwordMaxLength），
// 原产品决策为最短 8 位，现作为注册表里的默认值保留。

// P0 local deny list. Production should replace this with a breached-password service/feed.
const DENY_LIST = new Set([
  "passwordpassword",
  "passwordpassword1",
  "123456789012345",
  "qwertyuiopasdfg",
  "letmeinletmein",
  "changemechangeme",
  "adminadminadmin",
  "moyumoyu",
]);

@Injectable()
export class PasswordService {
  constructor(private readonly settings: SettingsService) {}

  // 改成 async：长度门槛从后台设置里取，管理端调整后下一次校验立即生效
  async validatePolicy(password: string): Promise<void> {
    const minLength = await this.settings.getNumber("auth.passwordMinLength");
    const maxLength = await this.settings.getNumber("auth.passwordMaxLength");
    if (password.length < minLength || password.length > maxLength) {
      throw new AppError(
        "INVALID_ARGUMENT",
        `密码长度需在 ${minLength}-${maxLength} 位之间`,
      );
    }
    if (DENY_LIST.has(password.toLowerCase())) {
      throw new AppError("INVALID_ARGUMENT", "这个密码太常见，请换一个");
    }
  }

  async hash(password: string): Promise<string> {
    return argon2.hash(password, {
      type: argon2.argon2id,
      memoryCost: 19456,
      timeCost: 2,
      parallelism: 1,
      hashLength: 32,
    });
  }

  async verify(hash: string, password: string): Promise<boolean> {
    try {
      return await argon2.verify(hash, password);
    } catch {
      return false;
    }
  }
}
