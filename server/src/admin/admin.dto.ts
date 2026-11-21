import { Type } from "class-transformer";
import {
  ArrayMaxSize,
  ArrayMinSize,
  IsArray,
  IsBoolean,
  IsEmail,
  IsIn,
  IsInt,
  IsNotEmpty,
  IsOptional,
  IsString,
  Length,
  Matches,
  Max,
  Min,
  ValidateNested,
} from "class-validator";

export class AdminLoginDto {
  @IsEmail()
  email: string;

  @IsString()
  @Length(15, 128)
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

  @IsInt()
  @Min(0)
  @Max(604800)
  offlineGraceSeconds: number;

  @IsArray()
  @ArrayMaxSize(20)
  @IsString({ each: true })
  offlineAllowedEntitlements: string[];
}

export class AdminKeyRotationRequestDto extends AdminReasonDto {
  @IsIn(["online", "offline"])
  keyType: "online" | "offline";

  @IsString()
  @Matches(/^(license|offline)-\d{4}-\d{2}$/)
  kid: string;

  @IsString()
  @IsNotEmpty()
  publicKeyPem: string;
}
