import { IsIn, IsOptional, IsString, Length, Matches, ValidateIf } from "class-validator";

export class LicenseActivateDto {
  @IsString()
  @Matches(/^prod_[A-Za-z0-9_-]{3,64}$/)
  productId!: string;

  @IsOptional()
  @IsString()
  @Length(8, 128)
  activationCode?: string;

  @IsString()
  @Matches(/^dev_[A-Za-z0-9_-]{8,64}$/)
  deviceId!: string;

  @IsString()
  @Matches(/^chl_[A-Za-z0-9_-]{8,64}$/)
  challengeId!: string;

  @IsString()
  @Length(32, 1024)
  signature!: string;

  @IsIn(["activationCode", "existingLicense"])
  authorizationSource!: "activationCode" | "existingLicense";
}

export class LicenseRefreshDto {
  @IsString()
  @Matches(/^prod_[A-Za-z0-9_-]{3,64}$/)
  productId!: string;

  @IsString()
  @Matches(/^dev_[A-Za-z0-9_-]{8,64}$/)
  deviceId!: string;

  @IsString()
  @Matches(/^chl_[A-Za-z0-9_-]{8,64}$/)
  challengeId!: string;

  @IsString()
  @Length(32, 1024)
  signature!: string;

  @IsString()
  @Length(20, 8192)
  licenseToken!: string;
}

export class LicenseStatusQueryDto {
  @IsString()
  @Matches(/^prod_[A-Za-z0-9_-]{3,64}$/)
  productId!: string;

  @IsString()
  @Matches(/^dev_[A-Za-z0-9_-]{8,64}$/)
  deviceId!: string;
}

export class OfflineGrantRequestDto {
  @IsString()
  @Matches(/^prod_[A-Za-z0-9_-]{3,64}$/)
  productId!: string;

  @IsString()
  @Matches(/^dev_[A-Za-z0-9_-]{8,64}$/)
  deviceId!: string;
}

export class ProductQueryDto {
  @IsString()
  @Matches(/^prod_[A-Za-z0-9_-]{3,64}$/)
  productId!: string;
}
