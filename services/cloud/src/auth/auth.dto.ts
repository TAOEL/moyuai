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
  // 200 是注册表允许的配置上限（content.nicknameMaxLength 的 max），
  // 真正的阈值由后台「昵称最长字数」决定，服务层按配置拒绝；配置在 2–200 内都完整生效
  @Length(1, 200)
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
  // 与注册一致：200 是配置上限的硬顶，内容与真实长度由 ContentSafetyService 按后台配置校验
  @Length(1, 200)
  displayName?: string;

  // 头像外链。允许传空字符串表示清除，因此这里不限制最短长度，只限制总长防止塞大字符串。
  @IsOptional()
  @IsString()
  @MaxLength(2048)
  avatarUrl?: string;
}
