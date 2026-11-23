import { Type } from "class-transformer";
import {
  ArrayMaxSize,
  ArrayMinSize,
  IsArray,
  IsBoolean,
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

  @IsString()
  @Matches(/^\d{6}$/)
  totp: string;
}

export class AdminRefreshDto {
  @IsString()
  @IsNotEmpty()
  refreshToken: string;
}

export class AdminStepUpDto {
  @IsString()
  @Matches(/^\d{6}$/)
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
