import { IsOptional, IsString, MaxLength, MinLength } from "class-validator";

/**
 * 首次管理员初始化提交。
 * 为什么 password 只做长度和字符串校验、不在这里做策略：8–128 位与常见密码清单
 * 由 PasswordService 统一判定，避免同一套口令规则出现两份实现。
 */
export class AdminSetupDto {
  @IsString()
  @MinLength(32)
  @MaxLength(512)
  ticket!: string;

  @IsString()
  @MinLength(3)
  @MaxLength(254)
  email!: string;

  @IsString()
  @MinLength(1)
  @MaxLength(256)
  password!: string;

  @IsOptional()
  @IsString()
  @MaxLength(80)
  displayName?: string;
}
