import {
  IsBoolean,
  IsEmail,
  IsOptional,
  IsString,
  Length,
  MaxLength,
} from "class-validator";

export class RegisterDto {
  @IsEmail()
  @MaxLength(254)
  email!: string;

  @IsString()
  // 密码最短 8 位（与 PasswordService 的策略保持一致）
  @Length(8, 128)
  password!: string;

  @IsString()
  @Length(1, 80)
  displayName!: string;
}

export class LoginDto {
  @IsEmail()
  @MaxLength(254)
  email!: string;

  @IsString()
  @Length(1, 128)
  password!: string;
}

export class RefreshDto {
  @IsString()
  @Length(32, 512)
  refreshToken!: string;
}

export class LogoutDto {
  @IsOptional()
  @IsBoolean()
  allSessions?: boolean;
}

export class VerifyEmailDto {
  @IsString()
  @Length(32, 512)
  token!: string;
}

export class ResendVerificationDto {
  @IsEmail()
  @MaxLength(254)
  email!: string;
}

export class PasswordResetRequestDto {
  @IsEmail()
  @MaxLength(254)
  email!: string;
}

export class PasswordResetConfirmDto {
  @IsString()
  @Length(32, 512)
  token!: string;

  @IsString()
  // 重置密码同样放宽到最短 8 位
  @Length(8, 128)
  newPassword!: string;
}

export class PatchProfileDto {
  @IsOptional()
  @IsString()
  // 与注册一致：1–80，内容由 ContentSafetyService.validateNickname 统一校验
  @Length(1, 80)
  displayName?: string;
}
