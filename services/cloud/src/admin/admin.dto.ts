import { Type } from "class-transformer";
import {
  ArrayMaxSize,
  ArrayMinSize,
  IsArray,
  IsDefined,
  IsEmail,
  IsIn,
  IsNotEmpty,
  IsOptional,
  IsString,
  Length,
  Matches,
  ValidateNested,
} from "class-validator";

export class AdminLoginDto {
  @IsEmail()
  email: string;

  @IsString()
  // 2026-11-23 用户决定：口令下限统一为 8 位（原 D33 的 15 位作废），与插件侧 RegisterDto 口径一致。
  @Length(8, 128)
  password: string;

  // 允许空串：本地联调可用 REQUIRE_ADMIN_TOTP=false 关闭动态口令；默认开启时仍必须是 6 位数字。
  @IsString()
  @Matches(/^(\d{6})?$/)
  totp: string;
}

export class AdminRefreshDto {
  @IsString()
  @IsNotEmpty()
  refreshToken: string;
}

/**
 * SSO 兑换请求：前台签发的一次性交接码 + 可选的动态口令。
 * 动态口令只在后台设置 admin.requireTotp 开启时必填（与 /admin/auth/login 一致），
 * 关闭时允许不传，避免演示/内网环境多一步。
 */
export class AdminSsoExchangeDto {
  @IsString()
  @Length(8, 256)
  code: string;

  @IsOptional()
  @IsString()
  @Matches(/^(\d{6})?$/)
  totp?: string;
}

export class AdminStepUpDto {
  // 同 AdminLoginDto：关闭 REQUIRE_ADMIN_TOTP 时允许留空。
  @IsString()
  @Matches(/^(\d{6})?$/)
  totp: string;
}

export class AdminReasonDto {
  @IsString()
  @Length(1, 256)
  reason: string;
}

export class AdminLicenseExtendDto extends AdminReasonDto {
  @IsString()
  @IsNotEmpty()
  validTo: string;
}

export class AdminPrincipalCreateDto extends AdminReasonDto {
  @IsString()
  @IsNotEmpty()
  userId: string;

  @IsIn(["owner", "ops", "secops", "auditor"])
  role: string;
}

export class AdminGrantDto extends AdminReasonDto {
  @IsString()
  @IsNotEmpty()
  permission: string;

  @IsIn(["global", "product"])
  scopeType: string;

  @IsOptional()
  @IsString()
  scopeId?: string;
}

export class AdminEntitlementDto {
  @IsString()
  @IsNotEmpty()
  key: string;

  @IsNotEmpty()
  value: boolean | string | number;
}

export class AdminProductPolicyDto extends AdminReasonDto {
  @IsArray()
  @ArrayMinSize(1)
  @ArrayMaxSize(50)
  @ValidateNested({ each: true })
  @Type(() => AdminEntitlementDto)
  defaultEntitlements: AdminEntitlementDto[];
}

export class AdminKeyRotationRequestDto extends AdminReasonDto {
  @IsIn(["online"])
  keyType: "online";

  @IsString()
  @Matches(/^license-\d{4}-\d{2}$/)
  kid: string;

  @IsString()
  @IsNotEmpty()
  publicKeyPem: string;
}

/**
 * 系统设置的写请求：值类型由注册表决定（布尔/数字/字符串/枚举），
 * 所以这里只要求"有值"，具体类型与范围由 SettingsService 按注册表校验，
 * 避免每加一种类型就要改一次 DTO。
 */
export class AdminSettingUpdateDto {
  @IsDefined()
  value: boolean | number | string;
}
