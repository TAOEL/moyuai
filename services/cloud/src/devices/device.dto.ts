import { IsIn, IsString, Length, MaxLength } from "class-validator";

export class DeviceRegisterDto {
  @IsString()
  @Length(8, 64)
  installId!: string;

  @IsString()
  @Length(1, 80)
  deviceName!: string;

  @IsIn(["windows"])
  platform!: "windows";

  @IsIn(["cdr", "photoshop", "illustrator"])
  host!: "cdr" | "photoshop" | "illustrator";

  @IsString()
  @Length(1, 32)
  appVersion!: string;

  @IsIn(["RS256"])
  keyAlgorithm!: "RS256";

  @IsString()
  @Length(32, 4096)
  publicKey!: string;
}

export class DeviceChallengeQueryDto {
  @IsIn(["license.activate", "license.refresh", "license.ensure"])
  operation!: "license.activate" | "license.refresh" | "license.ensure";
}
