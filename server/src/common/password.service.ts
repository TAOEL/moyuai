import { Injectable } from "@nestjs/common";
import argon2 from "argon2";
import { AppError } from "./errors";

// 产品决策（2026-11-21）：本地/早期阶段放宽密码门槛，最短 8 位即可，降低使用成本
const MIN_PASSWORD_LENGTH = 8;
const MAX_PASSWORD_LENGTH = 128;

// P0 local deny list. Production should replace this with a breached-password service/feed.
const DENY_LIST = new Set([
  "passwordpassword",
  "passwordpassword1",
  "123456789012345",
  "qwertyuiopasdfg",
  "letmeinletmein",
  "changemechangeme",
  "adminadminadmin",
  "designstudiodesign",
]);

@Injectable()
export class PasswordService {
  validatePolicy(password: string): void {
    if (password.length < MIN_PASSWORD_LENGTH || password.length > MAX_PASSWORD_LENGTH) {
      throw new AppError(
        "INVALID_ARGUMENT",
        `Password must be ${MIN_PASSWORD_LENGTH}-${MAX_PASSWORD_LENGTH} characters`,
      );
    }
    if (DENY_LIST.has(password.toLowerCase())) {
      throw new AppError("INVALID_ARGUMENT", "Password is too common");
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
